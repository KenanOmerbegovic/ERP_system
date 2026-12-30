using System.Globalization;
using Erp.Modules.Sales.Domain.CreditNotes;
using Erp.Modules.Warehouse.Application.Abstractions;
using Erp.Modules.Warehouse.Domain.Stock;
using Erp.Modules.Warehouse.Domain.StockDocuments;
using Erp.Seeder.Data;
using Microsoft.Extensions.DependencyInjection;
using OfferStatus = Erp.Modules.Sales.Domain.Offers.OfferStatus;
using PurchaseStatus = Erp.Modules.Purchasing.Domain.DocumentStatus;
using SalesStatus = Erp.Modules.Sales.Domain.DocumentStatus;

namespace Erp.Seeder.Simulation;

/// <summary>
/// FR-GEN-03 for a simulated year. Every problem is reported, none stops the others. The rules are written out here
/// again (average cost, PDV, numbering) instead of calling the modules, so a module's mistake cannot confirm itself.
/// </summary>
internal static class SimulationChecks
{
    public static async Task<IReadOnlyList<string>> RunAsync(
        IServiceProvider services, SimulationOptions options, SeedData data, SeededCompany company, TradingTally tally, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(tally);

        var problems = new List<string>(await OutboxDrain.CheckAsync(services, cancellationToken));
        await using var scope = services.CreateAsyncScope();
        var documents = await SimulatedDocuments.ReadAsync(scope.ServiceProvider, company, cancellationToken);

        await StockChecks.CheckLedgerAsync(scope.ServiceProvider.GetRequiredService<IWarehouseDbContext>(), company, problems, cancellationToken);
        CheckStockHistory(documents, problems);
        CheckNumbers(documents, options.Year, problems);
        CheckStockDocuments(documents, problems);
        CheckStornos(documents, problems);
        CheckInvoiceTotals(documents, tally, problems);
        CheckCommandLog(documents, problems);
        var stored = documents.ToFacts(company);
        CompareFacts(tally.Facts, stored, problems);
        CompareMargins(
            ExpectedAnswers.From(tally.Facts, data, options).GrossMarginByArticleGroup,
            ExpectedAnswers.Margins(stored, article => documents.ArticleGroups[article]),
            problems);
        return problems;
    }

    /// <summary>
    /// Replays all movements in the order they were posted: stock (and each LOT) never drops below zero on the way, and
    /// everything issued or transferred left at the weighted-average cost of that moment.
    /// </summary>
    private static void CheckStockHistory(SimulatedDocuments documents, List<string> problems)
    {
        var byId = documents.StockDocuments.ToDictionary(document => document.Id);
        foreach (var item in documents.Movements.GroupBy(movement => (movement.StorehouseId, movement.ArticleId)))
        {
            var (quantity, value) = (0m, 0m);
            var lots = new Dictionary<Guid, decimal>();
            foreach (var movement in item.OrderBy(movement => movement.PostedAt))
            {
                var document = byId.GetValueOrDefault(movement.DocumentId);
                var name = document?.Number ?? movement.DocumentId.ToString();
                if (document is { IsStorno: false } && movement.Quantity < 0m)
                {
                    var expected = -movement.Quantity == quantity ? value : quantity == 0m ? 0m : StockBook.ToFening(value * -movement.Quantity / quantity);
                    if (-movement.Value != expected)
                    {
                        problems.Add($"Average cost: {name} took {-movement.Value} KM out of stock, the weighted average gives {expected} KM.");
                    }
                }

                quantity += movement.Quantity;
                value += movement.Value;
                if (movement.LotId is { } lot)
                {
                    lots[lot] = lots.GetValueOrDefault(lot) + movement.Quantity;
                }

                if (quantity < 0m || value < 0m || (movement.LotId is { } moved && lots[moved] < 0m))
                {
                    problems.Add($"Negative stock: after {name} there were {quantity} worth {value} KM of article {movement.ArticleId}.");
                }
            }
        }
    }

    /// <summary>PREFIX-2025-00001, 00002, … per document type, without gaps or repeats, all dated in the simulated year.</summary>
    private static void CheckNumbers(SimulatedDocuments documents, int year, List<string> problems)
    {
        void Check(string kind, IEnumerable<(string? Number, DateOnly Date)> numbered)
        {
            var counters = new List<int>();
            foreach (var (number, date) in numbered)
            {
                var parts = number?.Split('-') ?? [];
                if (date.Year != year || parts.Length < 3 || parts[^2] != year.ToString(CultureInfo.InvariantCulture)
                    || !int.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var counter))
                {
                    problems.Add($"Numbering: {kind} '{number}' of {date:yyyy-MM-dd} is not numbered in {year}.");
                    continue;
                }

                counters.Add(counter);
            }

            counters.Sort();
            for (var index = 0; index < counters.Count; index++)
            {
                if (counters[index] != index + 1)
                {
                    problems.Add($"Numbering: {kind} should continue with {index + 1} but has {counters[index]} (a gap or a repeated number).");
                    break;
                }
            }
        }

        Check("purchase orders", documents.PurchaseOrders.Where(d => d.Status == PurchaseStatus.Confirmed).Select(d => (d.Number, d.OrderDate)));
        Check("goods receipts", documents.GoodsReceipts.Where(d => d.Status == PurchaseStatus.Confirmed).Select(d => (d.Number, d.ReceiptDate)));
        Check("supplier invoices", documents.SupplierInvoices.Where(d => d.Status == PurchaseStatus.Confirmed).Select(d => (d.Number, d.InvoiceDate)));
        Check("offers", documents.Offers.Where(d => d.Status != OfferStatus.Draft).Select(d => (d.Number, d.OfferDate)));
        Check("sales orders", documents.SalesOrders.Where(d => d.Status == SalesStatus.Confirmed).Select(d => (d.Number, d.OrderDate)));
        Check("delivery notes", documents.DeliveryNotes.Where(d => d.Status == SalesStatus.Confirmed).Select(d => (d.Number, d.DeliveryDate)));
        Check("invoices", documents.SalesInvoices.Where(d => d.Status == SalesStatus.Confirmed).Select(d => (d.Number, d.InvoiceDate)));
        Check("credit notes", documents.CreditNotes.Where(d => d.Status == SalesStatus.Confirmed).Select(d => (d.Number, d.CreditNoteDate)));
        foreach (var type in documents.StockDocuments.Where(d => d.Status == StockDocumentStatus.Confirmed).GroupBy(d => d.Type))
        {
            Check($"stock documents ({type.Key})", type.Select(d => (d.Number, d.DocumentDate)));
        }

        // The simulator confirms everything it creates, so a draft or a half-confirmed document is a mistake.
        var unfinished = documents.PurchaseOrders.Count(d => d.Status != PurchaseStatus.Confirmed)
            + documents.GoodsReceipts.Count(d => d.Status != PurchaseStatus.Confirmed)
            + documents.SupplierInvoices.Count(d => d.Status != PurchaseStatus.Confirmed)
            + documents.Offers.Count(d => d.Status == OfferStatus.Draft)
            + documents.SalesOrders.Count(d => d.Status != SalesStatus.Confirmed)
            + documents.DeliveryNotes.Count(d => d.Status != SalesStatus.Confirmed)
            + documents.SalesInvoices.Count(d => d.Status != SalesStatus.Confirmed)
            + documents.CreditNotes.Count(d => d.Status != SalesStatus.Confirmed)
            + documents.StockDocuments.Count(d => d.Status != StockDocumentStatus.Confirmed);
        if (unfinished > 0)
        {
            problems.Add($"{unfinished} document(s) were left unconfirmed.");
        }
    }

    /// <summary>Every receipt, delivery and return has exactly one stock document with the same goods and values; no stock document lacks its source.</summary>
    private static void CheckStockDocuments(SimulatedDocuments documents, List<string> problems)
    {
        var bySource = documents.StockDocuments.Where(d => d.SourceDocumentId is not null).ToLookup(d => d.SourceDocumentId!.Value);
        var sources = new HashSet<Guid>();

        void Check(
            Guid id, string? number, StockDocumentType type, Guid? warehouseId, Guid? stockDocumentId, DateOnly date, IEnumerable<(Guid Article, decimal Quantity, string? Lot, decimal? Value)> lines)
        {
            sources.Add(id);
            var matches = bySource[id].ToList();
            if (matches.Count != 1)
            {
                problems.Add($"Stock documents: {number} has {matches.Count}, expected exactly one.");
                return;
            }

            var stock = matches[0];
            var stocked = stock.Lines.Select(l => (l.ArticleId, l.Quantity, l.LotNumber, l.Value));
            if (stock.Id != stockDocumentId || stock.Type != type || stock.DocumentDate != date
                || (type == StockDocumentType.Issue ? stock.SourceStorehouseId : stock.TargetStorehouseId) != warehouseId
                || !SameLines(lines, stocked))
            {
                problems.Add($"Stock documents: {stock.Number} does not match {number}.");
            }
        }

        foreach (var receipt in documents.GoodsReceipts)
        {
            Check(receipt.Id, receipt.Number, StockDocumentType.Receipt, receipt.WarehouseId, receipt.StockDocumentId, receipt.ReceiptDate,
                receipt.Lines.Select(l => (l.ArticleId, l.Quantity, l.LotNumber, l.Value)));
        }

        foreach (var note in documents.DeliveryNotes)
        {
            Check(note.Id, note.Number, StockDocumentType.Issue, note.WarehouseId, note.StockDocumentId, note.DeliveryDate,
                note.Lines.Select(l => (l.ArticleId, l.Quantity, l.LotNumber, l.CostValue)));
        }

        foreach (var credit in documents.CreditNotes.Where(credit => credit.HasReturns))
        {
            Check(credit.Id, credit.Number, StockDocumentType.Receipt, credit.WarehouseId, credit.StockDocumentId, credit.CreditNoteDate,
                credit.ReturnLines.Select(l => (l.ArticleId, l.Quantity, l.LotNumber, l.ReturnedCostValue)));
        }

        foreach (var orphan in documents.StockDocuments.Where(d => d.SourceDocumentId is { } source && !sources.Contains(source)))
        {
            problems.Add($"Stock documents: {orphan.Number} belongs to no receipt, delivery or return.");
        }
    }

    /// <summary>A storno has its original's lines and amounts, moves the stock exactly the other way, and each names the other.</summary>
    private static void CheckStornos(SimulatedDocuments documents, List<string> problems)
    {
        void Check<TDocument, TLine>(
            IReadOnlyList<TDocument> all,
            Func<TDocument, (Guid Id, string? Number, Guid? Reverses, Guid? ReversedBy, DateOnly Date)> about,
            Func<TDocument, IEnumerable<TLine>> lines)
            where TLine : IComparable<TLine>
        {
            var byId = all.ToDictionary(document => about(document).Id);
            foreach (var document in all)
            {
                var (id, number, reverses, reversedBy, date) = about(document);
                if (reversedBy is { } by && (!byId.TryGetValue(by, out var claimed) || about(claimed).Reverses != id))
                {
                    problems.Add($"Stornos: {number} says it is reversed, but the storno does not name it.");
                }

                if (reverses is not { } originalId)
                {
                    continue;
                }

                if (!byId.TryGetValue(originalId, out var original))
                {
                    problems.Add($"Stornos: {number} reverses a document that does not exist.");
                    continue;
                }

                var reversed = about(original);
                if (reversed.ReversedBy != id || date < reversed.Date || !lines(document).Order().SequenceEqual(lines(original).Order()))
                {
                    problems.Add($"Stornos: {number} does not reverse {reversed.Number} exactly.");
                }
            }
        }

        static string Serials(IReadOnlyList<string> serials) => string.Join(',', serials.Order(StringComparer.Ordinal));

        Check(documents.GoodsReceipts, d => (d.Id, d.Number, d.ReversesReceiptId, d.ReversedByReceiptId, d.ReceiptDate),
            d => d.Lines.Select(l => (l.ArticleId, l.OrderLineId, l.Quantity, l.Value ?? 0m, l.LotNumber ?? "", Serials(l.SerialNumbers))));
        Check(documents.SupplierInvoices, d => (d.Id, d.Number, d.ReversesInvoiceId, d.ReversedByInvoiceId, d.InvoiceDate),
            d => d.Lines.Select(l => (l.ArticleId, l.ReceiptLineId, l.Quantity, l.UnitPrice, l.VatRate, l.VatAmount)));
        Check(documents.DeliveryNotes, d => (d.Id, d.Number, d.ReversesDeliveryNoteId, d.ReversedByDeliveryNoteId, d.DeliveryDate),
            d => d.Lines.Select(l => (l.ArticleId, l.OrderLineId, l.Quantity, l.CostValue ?? 0m, l.LotNumber ?? "", Serials(l.SerialNumbers))));
        Check(documents.SalesInvoices, d => (d.Id, d.Number, d.ReversesInvoiceId, d.ReversedByInvoiceId, d.InvoiceDate),
            d => d.Lines.Select(l => (l.ArticleId, l.OrderLineId, l.Quantity, l.UnitPrice, l.VatRate, l.VatAmount)));
        Check(documents.CreditNotes, d => (d.Id, d.Number, d.ReversesCreditNoteId, d.ReversedByCreditNoteId, d.CreditNoteDate),
            d => d.Lines.Select(l => (l.InvoiceLineId, l.Quantity, l.NetAmount, l.VatAmount, l.ReturnedCostValue ?? 0m, l.LotNumber ?? "", Serials(l.SerialNumbers))));
        Check(documents.StockDocuments, d => (d.Id, d.Number, d.ReversesDocumentId, d.ReversedByDocumentId, d.DocumentDate),
            d => d.Lines.Select(l => (l.ArticleId, l.Quantity, l.Value ?? 0m, l.LotNumber ?? "", Serials(l.SerialNumbers))));

        var movements = documents.Movements.ToLookup(movement => movement.DocumentId);
        foreach (var storno in documents.StockDocuments.Where(document => document.IsStorno))
        {
            static IEnumerable<(Guid, Guid, Guid, decimal, decimal)> Moves(IEnumerable<StockMovement> moves, decimal sign) =>
                moves.Select(m => (m.StorehouseId, m.ArticleId, m.LotId ?? Guid.Empty, sign * m.Quantity, sign * m.Value)).Order();

            if (!Moves(movements[storno.Id], -1m).SequenceEqual(Moves(movements[storno.ReversesDocumentId!.Value], 1m)))
            {
                problems.Add($"Stornos: the stock movements of {storno.Number} are not the opposite of its original's.");
            }
        }
    }

    /// <summary>Lines are quantity × price; PDV is each line at the rate valid on the document's (for corrections the invoice's) date; totals are the sums.</summary>
    private static void CheckInvoiceTotals(SimulatedDocuments documents, TradingTally tally, List<string> problems)
    {
        void Check(
            string? number, DateOnly vatDate, decimal net, decimal vat, decimal gross,
            IEnumerable<(decimal? Expected, decimal Net, string Code, decimal Rate, decimal Vat)> lines, IEnumerable<(string Code, decimal Rate, decimal Base, decimal Vat)> totals)
        {
            var all = lines.ToList();
            var linesRight = all.All(line =>
                line.Rate == tally.VatRate(line.Code, vatDate) && line.Vat == StockBook.ToFening(line.Net * line.Rate) && (line.Expected ?? line.Net) == line.Net);
            var perRate = all.GroupBy(line => (line.Code, line.Rate)).Select(group => (group.Key.Code, group.Key.Rate, group.Sum(line => line.Net), group.Sum(line => line.Vat)));
            if (!linesRight || net != all.Sum(line => line.Net) || vat != all.Sum(line => line.Vat) || gross != net + vat || !perRate.Order().SequenceEqual(totals.Order()))
            {
                problems.Add($"Invoice totals: {number} is not the sum of its lines plus PDV at the rate of {vatDate:yyyy-MM-dd}.");
            }
        }

        var purchases = documents.SupplierInvoices.ToDictionary(invoice => invoice.Id);
        foreach (var d in documents.SupplierInvoices)
        {
            var vatDate = d.ReversesInvoiceId is { } id && purchases.TryGetValue(id, out var original) ? original.InvoiceDate : d.InvoiceDate;
            Check(d.Number, vatDate, d.NetAmount, d.VatAmount, d.GrossAmount,
                d.Lines.Select(l => ((decimal?)StockBook.ToFening(l.Quantity * l.UnitPrice), l.NetAmount, l.VatCode, l.VatRate, l.VatAmount)),
                d.VatTotals.Select(t => (t.VatCode, t.Rate, t.Base, t.VatAmount)));
        }

        var invoices = documents.SalesInvoices.ToDictionary(invoice => invoice.Id);
        foreach (var d in documents.SalesInvoices)
        {
            var vatDate = d.ReversesInvoiceId is { } id && invoices.TryGetValue(id, out var original) ? original.InvoiceDate : d.InvoiceDate;
            Check(d.Number, vatDate, d.NetAmount, d.VatAmount, d.GrossAmount,
                d.Lines.Select(l => ((decimal?)StockBook.ToFening(l.Quantity * l.UnitPrice), l.NetAmount, l.VatCode, l.VatRate, l.VatAmount)),
                d.VatTotals.Select(t => (t.VatCode, t.Rate, t.Base, t.VatAmount)));
        }

        foreach (var d in documents.CreditNotes)
        {
            if (!invoices.TryGetValue(d.InvoiceId, out var invoice))
            {
                problems.Add($"Invoice totals: {d.Number} corrects an invoice that does not exist.");
                continue;
            }

            Check(d.Number, invoice.InvoiceDate, d.NetAmount, d.VatAmount, d.GrossAmount,
                d.Lines.Select(l => (l.Kind == CreditKind.Return ? StockBook.ToFening(l.Quantity * l.UnitPrice) : (decimal?)null, l.NetAmount, l.VatCode, l.VatRate, l.VatAmount)),
                d.VatTotals.Select(t => (t.VatCode, t.Rate, t.Base, t.VatAmount)));
        }
    }

    private static void CheckCommandLog(SimulatedDocuments documents, List<string> problems)
    {
        var open = documents.CommandLog.Count(entry => !entry.IsCompleted);
        if (open > 0)
        {
            problems.Add($"Command log: {open} command(s) of other modules were not completed.");
        }

        var logged = documents.CommandLog.Where(entry => entry.IsCompleted).Select(entry => entry.DocumentId!.Value).Order();
        if (!logged.SequenceEqual(documents.StockDocuments.Where(d => d.IsOwnedByAnotherModule).Select(d => d.Id).Order()))
        {
            problems.Add("Command log: its documents are not the stock documents other modules created.");
        }
    }

    /// <summary>The simulator's tally against the database, down to customer, article and month.</summary>
    internal static void CompareFacts(TradingFacts expected, TradingFacts actual, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        void Compare<TFact>(string what, IEnumerable<TFact> tallied, IEnumerable<TFact> stored, Func<TFact, string> key, Func<TFact, (decimal, decimal)> amounts)
        {
            Dictionary<string, (decimal First, decimal Second)> Sum(IEnumerable<TFact> facts) => facts.GroupBy(key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => (group.Sum(fact => amounts(fact).Item1), group.Sum(fact => amounts(fact).Item2)), StringComparer.Ordinal);

            var (want, have) = (Sum(tallied), Sum(stored));
            foreach (var name in want.Keys.Union(have.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var (tally, database) = (want.GetValueOrDefault(name), have.GetValueOrDefault(name));
                if (tally != database)
                {
                    problems.Add($"Tally, {what} {name}: expected {tally.First} / {tally.Second}, the database has {database.First} / {database.Second}.");
                }
            }
        }

        Compare("revenue and PDV", expected.Revenue, actual.Revenue, f => $"{f.Date:yyyy-MM} {f.Customer} {f.Article}", f => (f.Net, f.Vat));
        Compare("cost of goods sold", expected.Costs, actual.Costs, f => $"{f.Date:yyyy-MM} {f.Article}", f => (f.Cost, 0m));
        Compare("purchases and PDV", expected.Purchases, actual.Purchases, f => $"{f.Date:yyyy-MM} {f.Supplier} {f.Article}", f => (f.Net, f.Vat));
        Compare("stock quantity and value", expected.Stock, actual.Stock, f => $"{f.Warehouse} {f.Article}", f => (f.Quantity, f.Value));
        Compare("documents", expected.Documents, actual.Documents, f => f.Key, f => (f.Value, 0m));
    }

    /// <summary>The margins written to expected-answers.json against those of the stored documents in the articles' stored groups.</summary>
    internal static void CompareMargins(IReadOnlyList<GroupMargin> expected, IReadOnlyList<GroupMargin> actual, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        static string Describe(GroupMargin? margin) => margin is null ? "nothing" : $"'{margin.Group}' {margin.Revenue} - {margin.Cost} = {margin.Margin}";

        var (want, have) = (expected.ToDictionary(margin => margin.Code, StringComparer.Ordinal), actual.ToDictionary(margin => margin.Code, StringComparer.Ordinal));
        foreach (var code in want.Keys.Union(have.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var (tally, database) = (want.GetValueOrDefault(code), have.GetValueOrDefault(code));
            if (tally != database)
            {
                problems.Add($"Margin of article group {code}: expected {Describe(tally)}, the database has {Describe(database)}.");
            }
        }
    }

    private static bool SameLines(
        IEnumerable<(Guid Article, decimal Quantity, string? Lot, decimal? Value)> first, IEnumerable<(Guid Article, decimal Quantity, string? Lot, decimal? Value)> second) =>
        first.Order().SequenceEqual(second.Order());
}
