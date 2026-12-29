using Erp.Modules.Purchasing.Application.Abstractions;
using Erp.Modules.Purchasing.Application.Invoices;
using Erp.Modules.Purchasing.Application.Orders;
using Erp.Modules.Purchasing.Application.Receipts;
using Erp.Modules.Purchasing.Domain.Receipts;
using Erp.Modules.Sales.Application.Abstractions;
using Erp.Modules.Sales.Application.Common;
using Erp.Modules.Sales.Application.CreditNotes;
using Erp.Modules.Sales.Application.Deliveries;
using Erp.Modules.Sales.Application.Invoices;
using Erp.Modules.Sales.Application.Offers;
using Erp.Modules.Sales.Application.Orders;
using Erp.Modules.Sales.Domain.Deliveries;
using Erp.Modules.Warehouse.Application.StockDocuments;
using Erp.Modules.Warehouse.Domain.StockDocuments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Seeder.Simulation;

/// <summary>A created document and the ids of its lines, in line order. Ids are all the simulator reads back.</summary>
internal sealed record DocumentIds(Guid Id, IReadOnlyList<Guid> LineIds);

internal sealed record TradeLine(string Article, decimal Quantity, decimal UnitPrice);

/// <summary>
/// The modules' own commands, in business codes: each document is created as a draft and confirmed, as a user would.
/// The simulator checks its own books first, so a command that is refused is a bug (here or in a module) and ends the run.
/// </summary>
internal sealed class TradingCommands(IServiceProvider services, SeededCompany company)
{
    private readonly CommandSender _commands = new(services);

    public async Task<DocumentIds> OrderFromSupplierAsync(string supplier, string warehouse, DateOnly date, IReadOnlyList<TradeLine> lines, CancellationToken cancellationToken)
    {
        var step = $"Purchase order to {supplier} on {date:yyyy-MM-dd}";
        var id = await _commands.SendAsync<CreatePurchaseOrderHandler, Guid>(
            (handler, ct) => handler.HandleAsync(
                new CreatePurchaseOrder(
                    company.CompanyId, company.PartnerIds[supplier], date, date.AddDays(7), company.WarehouseIds[warehouse], null,
                    lines.Select(line => new PurchaseOrderDraftLine(company.ArticleIds[line.Article], line.Quantity, line.UnitPrice, null)).ToList()),
                ct),
            step,
            cancellationToken);
        await _commands.SendAsync<ConfirmPurchaseOrderHandler>(
            (handler, ct) => handler.HandleAsync(new ConfirmPurchaseOrder(company.CompanyId, id), ct), step, cancellationToken);
        return new DocumentIds(id, await ReadAsync<IPurchasingDbContext>(
            db => db.PurchaseOrders.Where(order => order.Id == id).SelectMany(order => order.Lines).OrderBy(line => line.LineNumber).Select(line => line.Id), cancellationToken));
    }

    public async Task<DocumentIds> ReceiveAsync(Guid orderId, string warehouse, DateOnly date, IReadOnlyList<GoodsReceiptLineInput> lines, CancellationToken cancellationToken)
    {
        var step = $"Goods receipt on {date:yyyy-MM-dd}";
        var id = await _commands.SendAsync<CreateGoodsReceiptHandler, Guid>(
            (handler, ct) => handler.HandleAsync(
                new CreateGoodsReceipt(company.CompanyId, orderId, company.WarehouseIds[warehouse], date, null, lines), ct),
            step,
            cancellationToken);
        await _commands.SendAsync<ConfirmGoodsReceiptHandler>(
            (handler, ct) => handler.HandleAsync(new ConfirmGoodsReceipt(company.CompanyId, id), ct), step, cancellationToken);
        return new DocumentIds(id, await ReadAsync<IPurchasingDbContext>(
            db => db.GoodsReceipts.Where(receipt => receipt.Id == id).SelectMany(receipt => receipt.Lines).OrderBy(line => line.LineNumber).Select(line => line.Id), cancellationToken));
    }

    public Task ReverseReceiptAsync(Guid receiptId, CancellationToken cancellationToken) =>
        _commands.SendAsync<StornoGoodsReceiptHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new StornoGoodsReceipt(company.CompanyId, receiptId), ct), "Storno of a goods receipt", cancellationToken);

    public async Task<Guid> RegisterSupplierInvoiceAsync(
        Guid orderId, string supplierNumber, DateOnly date, IReadOnlyList<SupplierInvoiceDraftLine> lines, CancellationToken cancellationToken)
    {
        var step = $"Supplier invoice {supplierNumber}";
        var id = await _commands.SendAsync<CreateSupplierInvoiceHandler, Guid>(
            (handler, ct) => handler.HandleAsync(
                new CreateSupplierInvoice(company.CompanyId, orderId, supplierNumber, date, date.AddDays(30), null, lines), ct),
            step,
            cancellationToken);
        await _commands.SendAsync<ConfirmSupplierInvoiceHandler>(
            (handler, ct) => handler.HandleAsync(new ConfirmSupplierInvoice(company.CompanyId, id), ct), step, cancellationToken);
        return id;
    }

    public Task ReverseSupplierInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        _commands.SendAsync<StornoSupplierInvoiceHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new StornoSupplierInvoice(company.CompanyId, invoiceId), ct), "Storno of a supplier invoice", cancellationToken);

    public async Task TransferAsync(
        string from, string to, DateOnly date, IReadOnlyList<(string Article, GoodsPick Goods)> lines, CancellationToken cancellationToken)
    {
        var step = $"Transfer from {from} to {to} on {date:yyyy-MM-dd}";
        var id = await _commands.SendAsync<CreateStockDocumentHandler, Guid>(
            (handler, ct) => handler.HandleAsync(
                new CreateStockDocument(
                    company.CompanyId, StockDocumentType.Transfer, date, company.WarehouseIds[from], company.WarehouseIds[to], null,
                    lines.Select(line => new StockLineInput(company.ArticleIds[line.Article], line.Goods.Quantity, null, line.Goods.Lot, null, line.Goods.Serials)).ToList()),
                ct),
            step,
            cancellationToken);
        await _commands.SendAsync<ConfirmStockDocumentHandler>(
            (handler, ct) => handler.HandleAsync(new ConfirmStockDocument(company.CompanyId, id), ct), step, cancellationToken);
    }

    public async Task<Guid> SendOfferAsync(string customer, DateOnly date, IReadOnlyList<TradeLine> lines, CancellationToken cancellationToken)
    {
        var step = $"Offer to {customer} on {date:yyyy-MM-dd}";
        var id = await _commands.SendAsync<CreateOfferHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new CreateOffer(company.CompanyId, company.PartnerIds[customer], date, date.AddDays(15), null, Draft(lines)), ct),
            step,
            cancellationToken);
        await _commands.SendAsync<SendOfferHandler>((handler, ct) => handler.HandleAsync(new SendOffer(company.CompanyId, id), ct), step, cancellationToken);
        return id;
    }

    public Task RejectOfferAsync(Guid offerId, CancellationToken cancellationToken) =>
        _commands.SendAsync<RejectOfferHandler>((handler, ct) => handler.HandleAsync(new RejectOffer(company.CompanyId, offerId), ct), "Reject an offer", cancellationToken);

    /// <summary>A confirmed sales order, from an accepted offer when <paramref name="offerId"/> is given.</summary>
    public async Task<DocumentIds> OrderFromCustomerAsync(
        string customer, string warehouse, DateOnly date, Guid? offerId, IReadOnlyList<TradeLine> lines, CancellationToken cancellationToken)
    {
        var step = $"Sales order of {customer} on {date:yyyy-MM-dd}";
        var warehouseId = company.WarehouseIds[warehouse];
        var id = offerId is { } offer
            ? await _commands.SendAsync<AcceptOfferHandler, Guid>(
                (handler, ct) => handler.HandleAsync(new AcceptOffer(company.CompanyId, offer, date, warehouseId), ct), step, cancellationToken)
            : await _commands.SendAsync<CreateSalesOrderHandler, Guid>(
                (handler, ct) => handler.HandleAsync(new CreateSalesOrder(company.CompanyId, company.PartnerIds[customer], date, warehouseId, null, Draft(lines)), ct),
                step,
                cancellationToken);
        await _commands.SendAsync<ConfirmSalesOrderHandler>((handler, ct) => handler.HandleAsync(new ConfirmSalesOrder(company.CompanyId, id), ct), step, cancellationToken);
        return new DocumentIds(id, await ReadAsync<ISalesDbContext>(
            db => db.SalesOrders.Where(order => order.Id == id).SelectMany(order => order.Lines).OrderBy(line => line.LineNumber).Select(line => line.Id), cancellationToken));
    }

    public async Task<DocumentIds> DeliverAsync(Guid orderId, string warehouse, DateOnly date, IReadOnlyList<DeliveryNoteLineInput> lines, CancellationToken cancellationToken)
    {
        var step = $"Delivery note on {date:yyyy-MM-dd}";
        var id = await _commands.SendAsync<CreateDeliveryNoteHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new CreateDeliveryNote(company.CompanyId, orderId, company.WarehouseIds[warehouse], date, null, lines), ct),
            step,
            cancellationToken);
        await _commands.SendAsync<ConfirmDeliveryNoteHandler>(
            (handler, ct) => handler.HandleAsync(new ConfirmDeliveryNote(company.CompanyId, id), ct), step, cancellationToken);
        return new DocumentIds(id, await ReadAsync<ISalesDbContext>(
            db => db.DeliveryNotes.Where(note => note.Id == id).SelectMany(note => note.Lines).OrderBy(line => line.LineNumber).Select(line => line.Id), cancellationToken));
    }

    public Task ReverseDeliveryAsync(Guid deliveryNoteId, CancellationToken cancellationToken) =>
        _commands.SendAsync<StornoDeliveryNoteHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new StornoDeliveryNote(company.CompanyId, deliveryNoteId), ct), "Storno of a delivery note", cancellationToken);

    public async Task<DocumentIds> InvoiceCustomerAsync(Guid orderId, DateOnly date, IReadOnlyList<SalesInvoiceDraftLine> lines, CancellationToken cancellationToken)
    {
        var step = $"Invoice on {date:yyyy-MM-dd}";
        var id = await _commands.SendAsync<CreateSalesInvoiceHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new CreateSalesInvoice(company.CompanyId, orderId, date, date.AddDays(15), null, lines), ct), step, cancellationToken);
        await _commands.SendAsync<ConfirmSalesInvoiceHandler>(
            (handler, ct) => handler.HandleAsync(new ConfirmSalesInvoice(company.CompanyId, id), ct), step, cancellationToken);
        return new DocumentIds(id, await ReadAsync<ISalesDbContext>(
            db => db.SalesInvoices.Where(invoice => invoice.Id == id).SelectMany(invoice => invoice.Lines).OrderBy(line => line.LineNumber).Select(line => line.Id), cancellationToken));
    }

    public Task ReverseInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        _commands.SendAsync<StornoSalesInvoiceHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new StornoSalesInvoice(company.CompanyId, invoiceId), ct), "Storno of an invoice", cancellationToken);

    /// <param name="returnTo">The warehouse returned goods go to; null for a value reduction.</param>
    public async Task<Guid> CreditAsync(Guid invoiceId, DateOnly date, string? returnTo, CreditNoteDraftLine line, CancellationToken cancellationToken)
    {
        var step = $"Credit note on {date:yyyy-MM-dd}";
        var id = await _commands.SendAsync<CreateCreditNoteHandler, Guid>(
            (handler, ct) => handler.HandleAsync(
                new CreateCreditNote(company.CompanyId, invoiceId, date, returnTo is null ? null : company.WarehouseIds[returnTo], "Reklamacija kupca", [line]), ct),
            step,
            cancellationToken);
        await _commands.SendAsync<ConfirmCreditNoteHandler>(
            (handler, ct) => handler.HandleAsync(new ConfirmCreditNote(company.CompanyId, id), ct), step, cancellationToken);
        return id;
    }

    public Task ReverseCreditNoteAsync(Guid creditNoteId, CancellationToken cancellationToken) =>
        _commands.SendAsync<StornoCreditNoteHandler, Guid>(
            (handler, ct) => handler.HandleAsync(new StornoCreditNote(company.CompanyId, creditNoteId), ct), "Storno of a credit note", cancellationToken);

    private List<SalesDraftLine> Draft(IReadOnlyList<TradeLine> lines) =>
        lines.Select(line => new SalesDraftLine(company.ArticleIds[line.Article], line.Quantity, line.UnitPrice, null)).ToList();

    private async Task<IReadOnlyList<Guid>> ReadAsync<TDbContext>(Func<TDbContext, IQueryable<Guid>> query, CancellationToken cancellationToken)
        where TDbContext : notnull
    {
        await using var scope = services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<TDbContext>()).ToListAsync(cancellationToken);
    }
}
