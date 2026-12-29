using Erp.Seeder.Data;

namespace Erp.Seeder.Simulation;

/// <summary>
/// The independent record of the simulated year. It is written only from what the simulator decided (quantities, prices,
/// dates) and does its own arithmetic: PDV from the seeded rates, cost from <see cref="StockBook"/>. Nothing here may
/// come from the database or a module's answer.
/// </summary>
internal sealed class TradingTally(IReadOnlyList<VatRateSeed> vatRates)
{
    private readonly List<RevenueFact> _revenue = [];
    private readonly List<CostFact> _costs = [];
    private readonly List<PurchaseFact> _purchases = [];
    private readonly Dictionary<string, int> _documents = new(StringComparer.Ordinal);

    public StockBook Stock { get; } = new();

    public TradingFacts Facts => new(_revenue, _costs, _purchases, Stock.Facts.ToList(), _documents);

    /// <summary>The rate of <paramref name="code"/> in force on <paramref name="date"/>.</summary>
    public decimal VatRate(string code, DateOnly date) =>
        vatRates.Where(rate => rate.Code == code && rate.ValidFrom <= date).MaxBy(rate => rate.ValidFrom)?.Rate
        ?? throw new InvalidOperationException($"No rate for {code} on {date:yyyy-MM-dd}.");

    public decimal Vat(decimal net, DateOnly date) => StockBook.ToFening(net * VatRate(SeedDataGenerator.StandardVatCode, date));

    public void Count(string kind) => _documents[kind] = _documents.GetValueOrDefault(kind) + 1;

    /// <param name="vatDate">The date whose PDV rate applies: the invoice's own date, also for its stornos and credit notes.</param>
    /// <param name="sign">1 for an invoice, −1 for its storno or a credit note, 1 for a credit note's storno.</param>
    public void AddRevenue(DateOnly date, DateOnly vatDate, string customer, string article, decimal net, int sign) =>
        _revenue.Add(new RevenueFact(date, customer, article, sign * net, sign * Vat(net, vatDate)));

    public void AddCost(DateOnly date, string article, decimal cost) => _costs.Add(new CostFact(date, article, cost));

    public void AddPurchase(DateOnly date, DateOnly vatDate, string supplier, string article, decimal net, int sign) =>
        _purchases.Add(new PurchaseFact(date, supplier, article, sign * net, sign * Vat(net, vatDate)));
}
