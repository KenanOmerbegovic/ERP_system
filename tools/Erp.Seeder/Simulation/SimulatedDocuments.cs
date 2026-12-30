using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Purchasing.Application.Abstractions;
using Erp.Modules.Purchasing.Domain.Invoices;
using Erp.Modules.Purchasing.Domain.Orders;
using Erp.Modules.Purchasing.Domain.Receipts;
using Erp.Modules.Sales.Application.Abstractions;
using Erp.Modules.Sales.Domain.CreditNotes;
using Erp.Modules.Sales.Domain.Deliveries;
using Erp.Modules.Sales.Domain.Invoices;
using Erp.Modules.Sales.Domain.Offers;
using Erp.Modules.Sales.Domain.Orders;
using Erp.Modules.Warehouse.Application.Abstractions;
using Erp.Modules.Warehouse.Domain.Commands;
using Erp.Modules.Warehouse.Domain.Stock;
using Erp.Modules.Warehouse.Domain.StockDocuments;
using Erp.Seeder.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PurchaseStatus = Erp.Modules.Purchasing.Domain.DocumentStatus;
using SalesStatus = Erp.Modules.Sales.Domain.DocumentStatus;

namespace Erp.Seeder.Simulation;

/// <summary>Everything the modules stored for the simulated company, read once for all self-checks. <see cref="ArticleGroups"/> is by article code.</summary>
internal sealed record SimulatedDocuments(
    IReadOnlyList<PurchaseOrder> PurchaseOrders,
    IReadOnlyList<GoodsReceipt> GoodsReceipts,
    IReadOnlyList<SupplierInvoice> SupplierInvoices,
    IReadOnlyList<Offer> Offers,
    IReadOnlyList<SalesOrder> SalesOrders,
    IReadOnlyList<DeliveryNote> DeliveryNotes,
    IReadOnlyList<SalesInvoice> SalesInvoices,
    IReadOnlyList<CreditNote> CreditNotes,
    IReadOnlyList<StockDocument> StockDocuments,
    IReadOnlyList<StockMovement> Movements,
    IReadOnlyList<StockItem> StockItems,
    IReadOnlyList<CommandLogEntry> CommandLog,
    IReadOnlyDictionary<string, ArticleGroupSeed> ArticleGroups)
{
    public static async Task<SimulatedDocuments> ReadAsync(IServiceProvider provider, SeededCompany company, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);
        var core = provider.GetRequiredService<ICoreDbContext>();
        var purchasing = provider.GetRequiredService<IPurchasingDbContext>();
        var sales = provider.GetRequiredService<ISalesDbContext>();
        var warehouse = provider.GetRequiredService<IWarehouseDbContext>();
        var id = company.CompanyId;
        return new SimulatedDocuments(
            await purchasing.PurchaseOrders.AsNoTracking().Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await purchasing.GoodsReceipts.AsNoTracking().Include(d => d.Lines).Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await purchasing.SupplierInvoices.AsNoTracking().Include(d => d.Lines).Include(d => d.VatTotals).AsSplitQuery().Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await sales.Offers.AsNoTracking().Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await sales.SalesOrders.AsNoTracking().Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await sales.DeliveryNotes.AsNoTracking().Include(d => d.Lines).Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await sales.SalesInvoices.AsNoTracking().Include(d => d.Lines).Include(d => d.VatTotals).AsSplitQuery().Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await sales.CreditNotes.AsNoTracking().Include(d => d.Lines).Include(d => d.VatTotals).AsSplitQuery().Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await warehouse.StockDocuments.AsNoTracking().Include(d => d.Lines).Where(d => d.CompanyId == id).ToListAsync(cancellationToken),
            await warehouse.StockMovements.AsNoTracking().Where(m => m.CompanyId == id).ToListAsync(cancellationToken),
            await warehouse.StockItems.AsNoTracking().Where(i => i.CompanyId == id).ToListAsync(cancellationToken),
            await warehouse.CommandLog.AsNoTracking().Where(c => c.CompanyId == id).ToListAsync(cancellationToken),
            await core.Articles.AsNoTracking().Where(a => a.CompanyId == id)
                .Join(core.ArticleGroups, a => a.ArticleGroupId, g => g.Id, (a, g) => new { Article = a.Code, g.Code, g.Name })
                .ToDictionaryAsync(a => a.Article, a => new ArticleGroupSeed(a.Code, a.Name), StringComparer.Ordinal, cancellationToken));
    }

    /// <summary>The year as the database tells it, in the same form as the simulator's tally.</summary>
    public TradingFacts ToFacts(SeededCompany company)
    {
        ArgumentNullException.ThrowIfNull(company);
        var articles = company.ArticleIds.ToDictionary(entry => entry.Value, entry => entry.Key);
        var partners = company.PartnerIds.ToDictionary(entry => entry.Value, entry => entry.Key);
        var warehouses = company.WarehouseIds.ToDictionary(entry => entry.Value, entry => entry.Key);
        var invoices = SalesInvoices.Where(d => d.Status == SalesStatus.Confirmed).ToList();
        var credits = CreditNotes.Where(d => d.Status == SalesStatus.Confirmed).ToList();
        var deliveries = DeliveryNotes.Where(d => d.Status == SalesStatus.Confirmed).ToList();
        var receipts = GoodsReceipts.Where(d => d.Status == PurchaseStatus.Confirmed).ToList();
        var bills = SupplierInvoices.Where(d => d.Status == PurchaseStatus.Confirmed).ToList();
        var stock = StockDocuments.Where(d => d.Status == StockDocumentStatus.Confirmed && !d.IsOwnedByAnotherModule && !d.IsStorno).ToList();

        var revenue = invoices.SelectMany(d => d.Lines.Select(l => (Sign: d.IsStorno ? -1m : 1m, d.InvoiceDate, d.CustomerId, l.ArticleId, l.NetAmount, l.VatAmount)))
            .Concat(credits.SelectMany(d => d.Lines.Select(l => (Sign: d.IsStorno ? 1m : -1m, d.CreditNoteDate, d.CustomerId, l.ArticleId, l.NetAmount, l.VatAmount))))
            .Select(l => new RevenueFact(l.Item2, partners[l.CustomerId], articles[l.ArticleId], l.Sign * l.NetAmount, l.Sign * l.VatAmount))
            .ToList();
        var costs = deliveries.SelectMany(d => d.Lines.Select(l => new CostFact(d.DeliveryDate, articles[l.ArticleId], (d.IsStorno ? -1m : 1m) * (l.CostValue ?? 0m))))
            .Concat(credits.SelectMany(d => d.ReturnLines.Select(l => new CostFact(d.CreditNoteDate, articles[l.ArticleId], (d.IsStorno ? 1m : -1m) * (l.ReturnedCostValue ?? 0m)))))
            .ToList();
        var purchases = bills.SelectMany(d => d.Lines.Select(l =>
        {
            var sign = d.IsStorno ? -1m : 1m;
            return new PurchaseFact(d.InvoiceDate, partners[d.SupplierId], articles[l.ArticleId], sign * l.NetAmount, sign * l.VatAmount);
        })).ToList();
        return new TradingFacts(
            revenue,
            costs,
            purchases,
            StockItems.Where(i => i.Quantity != 0m).Select(i => new StockFact(warehouses[i.StorehouseId], articles[i.ArticleId], i.Quantity, i.Value)).ToList(),
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [DocumentKinds.OpeningReceipts] = stock.Count(d => d.Type == StockDocumentType.Receipt),
                [DocumentKinds.Transfers] = stock.Count(d => d.Type == StockDocumentType.Transfer),
                [DocumentKinds.PurchaseOrders] = PurchaseOrders.Count(d => d.Status == PurchaseStatus.Confirmed),
                [DocumentKinds.GoodsReceipts] = receipts.Count(d => !d.IsStorno),
                [DocumentKinds.GoodsReceiptStornos] = receipts.Count(d => d.IsStorno),
                [DocumentKinds.SupplierInvoices] = bills.Count(d => !d.IsStorno),
                [DocumentKinds.SupplierInvoiceStornos] = bills.Count(d => d.IsStorno),
                [DocumentKinds.Offers] = Offers.Count(d => d.Status != OfferStatus.Draft),
                [DocumentKinds.OffersRejected] = Offers.Count(d => d.Status == OfferStatus.Rejected),
                [DocumentKinds.SalesOrders] = SalesOrders.Count(d => d.Status == SalesStatus.Confirmed),
                [DocumentKinds.DeliveryNotes] = deliveries.Count(d => !d.IsStorno),
                [DocumentKinds.DeliveryNoteStornos] = deliveries.Count(d => d.IsStorno),
                [DocumentKinds.SalesInvoices] = invoices.Count(d => !d.IsStorno),
                [DocumentKinds.SalesInvoiceStornos] = invoices.Count(d => d.IsStorno),
                [DocumentKinds.Returns] = credits.Count(d => !d.IsStorno && d.HasReturns),
                [DocumentKinds.ReturnStornos] = credits.Count(d => d.IsStorno && d.HasReturns),
                [DocumentKinds.ValueReductions] = credits.Count(d => !d.IsStorno && !d.HasReturns),
                [DocumentKinds.ValueReductionStornos] = credits.Count(d => d.IsStorno && !d.HasReturns),
            });
    }
}
