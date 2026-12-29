namespace Erp.Seeder.Simulation;

/// <summary>What one document line takes or brings: a quantity, for LOT tracked goods from one LOT, for serial tracked ones by number.</summary>
internal sealed record GoodsPick(decimal Quantity, string? Lot, IReadOnlyList<string> Serials);

/// <summary>
/// The simulator's own stock records, kept apart from the Warehouse module so the two can be compared: quantity and
/// value per warehouse and article at the weighted-average cost, plus LOTs and serial numbers. It is written from the
/// business rules in docs, not by calling the module.
/// </summary>
internal sealed class StockBook
{
    private readonly Dictionary<(string Warehouse, string Article), Position> _positions = [];
    private readonly Dictionary<(string Article, string Lot), DateOnly?> _expiry = [];

    public IEnumerable<StockFact> Facts => _positions
        .Where(entry => entry.Value.Quantity != 0m)
        .Select(entry => new StockFact(entry.Key.Warehouse, entry.Key.Article, entry.Value.Quantity, entry.Value.Value));

    public static decimal ToFening(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public decimal Quantity(string warehouse, string article) => Find(warehouse, article)?.Quantity ?? 0m;

    public decimal Value(string warehouse, string article) => Find(warehouse, article)?.Value ?? 0m;

    /// <summary>What can still be sold on <paramref name="date"/>: everything except expired LOTs.</summary>
    public decimal Saleable(string warehouse, string article, DateOnly date)
    {
        var position = Find(warehouse, article);
        return position is null ? 0m
            : position.Lots.Count == 0 ? position.Quantity
            : position.Lots.Where(lot => !IsExpired(article, lot.Key, date)).Sum(lot => lot.Value);
    }

    /// <summary>
    /// Up to <paramref name="quantity"/> of saleable goods, or null when there are none. Of LOT tracked goods one LOT is
    /// picked: the first to expire that covers the quantity, otherwise the largest.
    /// </summary>
    public GoodsPick? Pick(string warehouse, string article, decimal quantity, DateOnly date)
    {
        var position = Find(warehouse, article);
        if (position is null || quantity <= 0m)
        {
            return null;
        }

        if (position.Lots.Count > 0)
        {
            var lots = position.Lots.Where(lot => lot.Value > 0m && !IsExpired(article, lot.Key, date)).ToList();
            if (lots.Count == 0)
            {
                return null;
            }

            var covering = lots.Where(lot => lot.Value >= quantity).OrderBy(lot => _expiry[(article, lot.Key)] ?? DateOnly.MaxValue)
                .ThenBy(lot => lot.Key, StringComparer.Ordinal).ToList();
            var chosen = covering.Count > 0
                ? covering[0]
                : lots.OrderByDescending(lot => lot.Value).ThenBy(lot => lot.Key, StringComparer.Ordinal).First();
            return new GoodsPick(Math.Min(quantity, chosen.Value), chosen.Key, []);
        }

        if (position.Serials.Count > 0)
        {
            var serials = position.Serials.Take((int)quantity).ToList();
            return serials.Count == 0 ? null : new GoodsPick(serials.Count, null, serials);
        }

        return position.Quantity > 0m ? new GoodsPick(Math.Min(quantity, position.Quantity), null, []) : null;
    }

    public void Receive(string warehouse, string article, GoodsPick goods, decimal value, DateOnly? expiry = null)
    {
        ArgumentNullException.ThrowIfNull(goods);
        if (!_positions.TryGetValue((warehouse, article), out var position))
        {
            _positions[(warehouse, article)] = position = new Position();
        }

        position.Quantity += goods.Quantity;
        position.Value += value;
        if (goods.Lot is { } lot)
        {
            _expiry.TryAdd((article, lot), expiry);
            position.Lots[lot] = position.Lots.GetValueOrDefault(lot) + goods.Quantity;
        }

        foreach (var serial in goods.Serials)
        {
            if (!position.Serials.Add(serial))
            {
                throw new InvalidOperationException($"{serial} is already in {warehouse}.");
            }
        }
    }

    /// <summary>Goods out at the weighted-average cost (value ÷ quantity, in fening); the last piece takes what value is left.</summary>
    public decimal Issue(string warehouse, string article, GoodsPick goods)
    {
        ArgumentNullException.ThrowIfNull(goods);
        var position = Require(warehouse, article, goods);
        var value = goods.Quantity == position.Quantity ? position.Value : ToFening(position.Value * goods.Quantity / position.Quantity);
        Remove(position, goods, value);
        return value;
    }

    /// <summary>
    /// Whether goods that came in at <paramref name="value"/> can go out again at exactly that value. Not if some of them
    /// have left, or if the average moved so far that the stock no longer holds the value (a price difference).
    /// </summary>
    public bool CanTakeBack(string warehouse, string article, GoodsPick goods, decimal value)
    {
        ArgumentNullException.ThrowIfNull(goods);
        return Find(warehouse, article) is { } position
            && Holds(position, goods)
            && (goods.Quantity == position.Quantity ? position.Value == value : position.Value >= value);
    }

    public void TakeBack(string warehouse, string article, GoodsPick goods, decimal value)
    {
        if (!CanTakeBack(warehouse, article, goods, value))
        {
            throw new InvalidOperationException($"{article} in {warehouse} cannot be taken back at {value} KM.");
        }

        Remove(Require(warehouse, article, goods), goods, value);
    }

    private static bool Holds(Position position, GoodsPick goods) =>
        position.Quantity >= goods.Quantity
        && (goods.Lot is null || position.Lots.GetValueOrDefault(goods.Lot) >= goods.Quantity)
        && goods.Serials.All(position.Serials.Contains);

    private static void Remove(Position position, GoodsPick goods, decimal value)
    {
        position.Quantity -= goods.Quantity;
        position.Value -= value;
        if (goods.Lot is { } lot)
        {
            position.Lots[lot] -= goods.Quantity;
        }

        position.Serials.ExceptWith(goods.Serials);
    }

    private Position Require(string warehouse, string article, GoodsPick goods) =>
        Find(warehouse, article) is { } position && Holds(position, goods)
            ? position
            : throw new InvalidOperationException($"{warehouse} does not hold {goods.Quantity} of {article}.");

    private bool IsExpired(string article, string lot, DateOnly date) => _expiry[(article, lot)] < date;

    private Position? Find(string warehouse, string article) => _positions.GetValueOrDefault((warehouse, article));

    private sealed class Position
    {
        public decimal Quantity { get; set; }

        public decimal Value { get; set; }

        public SortedDictionary<string, decimal> Lots { get; } = new(StringComparer.Ordinal);

        public SortedSet<string> Serials { get; } = new(StringComparer.Ordinal);
    }
}
