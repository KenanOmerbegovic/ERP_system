using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Erp.Seeder.Data;

namespace Erp.Seeder.Simulation;

internal sealed record PeriodAmount(string Period, decimal Amount);

internal sealed record RankedAmount(int Rank, string Code, string Name, decimal Amount);

internal sealed record NamedAmount(string Code, string Name, decimal Amount);

internal sealed record UnitQuantity(string Unit, decimal Quantity);

internal sealed record WarehouseStock(string Code, string Name, decimal Quantity, IReadOnlyList<UnitQuantity> QuantityByUnit, decimal Value);

internal sealed record GroupMargin(string Code, string Group, decimal Revenue, decimal Cost, decimal Margin, decimal? MarginPercent);

internal sealed record RevenueAnswers(decimal Total, IReadOnlyList<PeriodAmount> ByMonth, IReadOnlyList<PeriodAmount> ByQuarter);

internal sealed record PurchaseAnswers(decimal Total, IReadOnlyList<NamedAmount> BySupplier);

internal sealed record CorrectionAnswers(int Returns, int Stornos, IReadOnlyDictionary<string, int> StornosByKind);

/// <summary>
/// The answers to typical questions about the simulated year, for evaluating the AI assistant. Amounts are KM without
/// PDV. The same facts always give the same text: everything is sorted, and there are no ids or timestamps.
/// </summary>
internal sealed record ExpectedAnswers(
    int Year,
    int Seed,
    string Scale,
    string Company,
    string Currency,
    IReadOnlyDictionary<string, string> Definitions,
    RevenueAnswers Revenue,
    IReadOnlyList<RankedAmount> TopCustomers,
    IReadOnlyList<RankedAmount> TopArticles,
    PurchaseAnswers Purchases,
    IReadOnlyList<WarehouseStock> StockAtYearEnd,
    IReadOnlyList<GroupMargin> GrossMarginByArticleGroup,
    CorrectionAnswers Corrections,
    IReadOnlyDictionary<string, int> Documents)
{
    private const int TopCount = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Bosnian letters stay readable; the file is not embedded in HTML
    };

    public static ExpectedAnswers From(TradingFacts facts, SeedData data, SimulationOptions options)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(options);

        var articles = data.Articles.ToDictionary(article => article.Code, StringComparer.Ordinal);
        var partners = data.Partners.ToDictionary(partner => partner.Code, partner => partner.Name, StringComparer.Ordinal);
        var groups = data.ArticleGroups.ToDictionary(group => group.Name, StringComparer.Ordinal);
        string ArticleName(string code) => articles[code].Name;

        var byMonth = facts.Revenue.ToLookup(fact => fact.Date.Month, fact => fact.Net);
        var months = Enumerable.Range(1, 12).Select(month => (Month: month, Amount: byMonth[month].Sum())).ToList();
        var stornosByKind = DocumentKinds.Stornos.ToDictionary(kind => kind, kind => facts.Documents.GetValueOrDefault(kind), StringComparer.Ordinal);
        return new ExpectedAnswers(
            options.Year,
            options.Seed,
            options.ScaleName,
            data.Company.Name,
            "BAM",
            Definitions: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["revenue"] = "Invoices minus credit notes and stornos, without PDV, by the date of each document.",
                ["purchases"] = "Registered supplier invoices minus stornos, without PDV.",
                ["stockAtYearEnd"] = "On 31 December, at weighted-average cost. quantity adds up different units; use quantityByUnit to compare.",
                ["grossMargin"] = "Revenue minus the cost of delivered goods (less returns), by document date. Each article counts in the group it belongs to at year end.",
                ["returns"] = "Credit notes that returned goods, including those reversed later.",
            },
            new RevenueAnswers(
                Km(months.Sum(month => month.Amount)),
                months.Select(month => new PeriodAmount(string.Create(CultureInfo.InvariantCulture, $"{options.Year}-{month.Month:D2}"), Km(month.Amount))).ToList(),
                months.GroupBy(month => ((month.Month - 1) / 3) + 1)
                    .Select(quarter => new PeriodAmount(string.Create(CultureInfo.InvariantCulture, $"{options.Year}-Q{quarter.Key}"), Km(quarter.Sum(month => month.Amount))))
                    .ToList()),
            Top(facts.Revenue.GroupBy(fact => fact.Customer, fact => fact.Net), code => partners[code]),
            Top(facts.Revenue.GroupBy(fact => fact.Article, fact => fact.Net), ArticleName),
            new PurchaseAnswers(
                Km(facts.Purchases.Sum(fact => fact.Net)),
                facts.Purchases.GroupBy(fact => fact.Supplier, fact => fact.Net)
                    .Select(group => new NamedAmount(group.Key, partners[group.Key], Km(group.Sum())))
                    .OrderBy(supplier => supplier.Code, StringComparer.Ordinal)
                    .ToList()),
            data.Warehouses.Select(warehouse =>
            {
                var stock = facts.Stock.Where(fact => fact.Warehouse == warehouse.Code).ToList();
                return new WarehouseStock(
                    warehouse.Code,
                    warehouse.Name,
                    Plain(stock.Sum(fact => fact.Quantity)),
                    stock.GroupBy(fact => articles[fact.Article].UnitCode, StringComparer.Ordinal)
                        .OrderBy(unit => unit.Key, StringComparer.Ordinal)
                        .Select(unit => new UnitQuantity(unit.Key, Plain(unit.Sum(fact => fact.Quantity))))
                        .ToList(),
                    Km(stock.Sum(fact => fact.Value)));
            }).ToList(),
            Margins(facts, code => groups[articles[code].Group]),
            new CorrectionAnswers(facts.Documents.GetValueOrDefault(DocumentKinds.Returns), stornosByKind.Values.Sum(), stornosByKind),
            DocumentKinds.All.ToDictionary(kind => kind, kind => facts.Documents.GetValueOrDefault(kind), StringComparer.Ordinal));
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json) + "\n";

    /// <param name="groupOf">The group of an article code: the seeder's own for the answers, the stored one for the self-check.</param>
    internal static List<GroupMargin> Margins(TradingFacts facts, Func<string, ArticleGroupSeed> groupOf)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(groupOf);

        var revenue = facts.Revenue.ToLookup(fact => groupOf(fact.Article), fact => fact.Net);
        var costs = facts.Costs.ToLookup(fact => groupOf(fact.Article), fact => fact.Cost);
        return revenue.Select(group => group.Key).Union(costs.Select(group => group.Key))
            .OrderBy(group => group.Code, StringComparer.Ordinal)
            .Select(group =>
            {
                var net = revenue[group].Sum();
                var margin = net - costs[group].Sum();
                return new GroupMargin(group.Code, group.Name, Km(net), Km(costs[group].Sum()), Km(margin), net == 0m ? null : Km(100m * margin / net));
            })
            .ToList();
    }

    private static List<RankedAmount> Top(IEnumerable<IGrouping<string, decimal>> groups, Func<string, string> nameOf) =>
        groups.Select(group => (Code: group.Key, Amount: group.Sum()))
            .OrderByDescending(entry => entry.Amount)
            .ThenBy(entry => entry.Code, StringComparer.Ordinal)
            .Take(TopCount)
            .Select((entry, index) => new RankedAmount(index + 1, entry.Code, nameOf(entry.Code), Km(entry.Amount)))
            .ToList();

    /// <summary>Always two decimals, so equal amounts are written alike however they were added up.</summary>
    private static decimal Km(decimal amount) => StockBook.ToFening(amount) + 0.00m;

    /// <summary>Without trailing zeros: 5.00 becomes 5.</summary>
    private static decimal Plain(decimal quantity) => quantity / 1.0000000000000000000000000000m;
}
