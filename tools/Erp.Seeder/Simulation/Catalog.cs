using Bogus;
using Erp.Modules.Core.Domain.Articles;
using Erp.Seeder.Data;

namespace Erp.Seeder.Simulation;

/// <summary>How one article is traded: its cost and price level, who supplies it and how well it sells.</summary>
internal sealed record ArticleProfile(ArticleSeed Seed, decimal BaseCost, decimal BasePrice, string Supplier, double Popularity)
{
    public string Code => Seed.Code;

    public bool IsService => Seed.Type == ArticleType.Service;

    public bool IsWhole => Seed.UnitCode is "kom" or "pak" || Seed.Tracking == TrackingType.Serial;

    /// <summary>A quantity this article can be traded in: whole pieces, or measured goods to one decimal.</summary>
    public decimal Tradable(decimal quantity) => IsWhole ? Math.Max(1m, Math.Floor(quantity)) : Math.Max(0.1m, Math.Round(quantity, 1, MidpointRounding.ToZero));
}

/// <summary>The trading habits of the simulated company, drawn once from the seed.</summary>
internal sealed class Catalog
{
    private readonly Dictionary<(string Warehouse, string Article), decimal> _targets = [];
    private readonly Dictionary<string, List<ArticleProfile>> _assortments = new(StringComparer.Ordinal);
    private readonly WeightedPick<string> _customers;
    private readonly WeightedPick<string> _warehouses;

    public Catalog(SeedData data, Randomizer random)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(random);

        var customers = data.Partners.Where(partner => partner is { IsCustomer: true, IsActive: true }).Select(partner => partner.Code).ToList();
        var suppliers = data.Partners.Where(partner => partner is { IsSupplier: true, IsActive: true }).Select(partner => partner.Code).ToArray();
        if (customers.Count == 0 || suppliers.Length == 0)
        {
            throw new SeedFailedException("This seed gives no active customers or suppliers to trade with; use another --seed.");
        }

        _customers = new WeightedPick<string>(Ranked(random.Shuffle(customers)));
        _warehouses = new WeightedPick<string>(data.Warehouses.Select((warehouse, index) => (warehouse.Code, index == 0 ? 2.0 : 1.0)));

        var costs = data.OpeningReceipts.SelectMany(receipt => receipt.Lines)
            .GroupBy(line => line.ArticleCode, StringComparer.Ordinal)
            .ToDictionary(lines => lines.Key, lines => lines.First().UnitCost, StringComparer.Ordinal);
        Articles = Ranked(random.Shuffle(data.Articles.Where(article => article.IsActive)))
            .Select(ranked =>
            {
                var cost = costs.GetValueOrDefault(ranked.Item.Code);
                var price = ranked.Item.Type == ArticleType.Service ? random.Decimal(20m, 90m) : cost * random.Decimal(1.12m, 1.45m);
                return new ArticleProfile(ranked.Item, cost, StockBook.ToFening(price), random.ArrayElement(suppliers), ranked.Weight);
            })
            .ToDictionary(article => article.Code, StringComparer.Ordinal);
        Services = Articles.Values.Where(article => article.IsService).OrderBy(article => article.Code, StringComparer.Ordinal).ToList();

        foreach (var receipt in data.OpeningReceipts)
        {
            foreach (var lines in receipt.Lines.GroupBy(line => line.ArticleCode, StringComparer.Ordinal))
            {
                var article = Articles[lines.Key];
                Stocks(receipt.WarehouseCode, article, Math.Max(lines.Sum(line => line.Quantity), MinimumTarget(article)));
            }
        }
    }

    public IReadOnlyDictionary<string, ArticleProfile> Articles { get; }

    public IReadOnlyList<ArticleProfile> Services { get; }

    public string Customer(Randomizer random) => _customers.Next(random);

    public string Warehouse(Randomizer random) => _warehouses.Next(random);

    /// <summary>The goods a warehouse carries.</summary>
    public IReadOnlyList<ArticleProfile> Assortment(string warehouse) => _assortments[warehouse];

    /// <summary>The usual stock of an article in a warehouse; it is reordered well below this.</summary>
    public decimal Target(string warehouse, string article) => _targets[(warehouse, article)];

    public decimal ReorderPoint(string warehouse, string article) => Target(warehouse, article) * 0.4m;

    /// <summary>Different goods of one warehouse, popular ones more often.</summary>
    public IReadOnlyList<ArticleProfile> PickGoods(string warehouse, int count, Randomizer random)
    {
        var assortment = Assortment(warehouse);
        var pick = new WeightedPick<ArticleProfile>(assortment.Select(article => (article, article.Popularity)));
        var picked = new List<ArticleProfile>();
        for (var attempt = 0; attempt < count * 10 && picked.Count < Math.Min(count, assortment.Count); attempt++)
        {
            var article = pick.Next(random);
            if (!picked.Contains(article))
            {
                picked.Add(article);
            }
        }

        return picked;
    }

    private static decimal MinimumTarget(ArticleProfile article) =>
        article.Seed.Tracking == TrackingType.Serial ? 8m : article.Seed.UnitCode is "t" or "m3" ? 5m : 30m;

    /// <summary>A few sell a lot and many sell a little: the weight falls with the rank.</summary>
    private static List<(T Item, double Weight)> Ranked<T>(IEnumerable<T> items) =>
        items.Select((item, index) => (item, 1.0 / Math.Pow(index + 1, 0.7))).ToList();

    private void Stocks(string warehouse, ArticleProfile article, decimal target)
    {
        if (!_assortments.TryGetValue(warehouse, out var assortment))
        {
            _assortments[warehouse] = assortment = [];
        }

        if (_targets.TryAdd((warehouse, article.Code), target))
        {
            assortment.Add(article);
        }
    }
}

/// <summary>Picks items in proportion to their weights.</summary>
internal sealed class WeightedPick<T>
{
    private readonly List<T> _items = [];
    private readonly List<double> _upTo = [];
    private readonly double _total;

    public WeightedPick(IEnumerable<(T Item, double Weight)> items)
    {
        foreach (var (item, weight) in items)
        {
            _total += weight;
            _items.Add(item);
            _upTo.Add(_total);
        }
    }

    public T Next(Randomizer random)
    {
        ArgumentNullException.ThrowIfNull(random);
        var index = _upTo.BinarySearch(random.Double(0, _total));
        return _items[Math.Min(index < 0 ? ~index : index, _items.Count - 1)];
    }
}
