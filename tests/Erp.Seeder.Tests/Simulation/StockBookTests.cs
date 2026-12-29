using Erp.Seeder.Simulation;

namespace Erp.Seeder.Tests.Simulation;

/// <summary>Worked examples of the simulator's own stock records.</summary>
public sealed class StockBookTests
{
    private const string Warehouse = "MP01";
    private const string Article = "A00001";
    private static readonly DateOnly Today = new(2025, 5, 5);

    private readonly StockBook _stock = new();

    [Fact]
    public void Goods_leave_at_the_weighted_average_cost()
    {
        _stock.Receive(Warehouse, Article, Pieces(10m), 100m);
        _stock.Receive(Warehouse, Article, Pieces(5m), 80m);

        Assert.Equal(48m, _stock.Issue(Warehouse, Article, Pieces(4m))); // 180 KM / 15 = 12 KM each
        Assert.Equal((11m, 132m), Balance());
    }

    [Fact]
    public void The_last_piece_takes_the_rounding_rest()
    {
        _stock.Receive(Warehouse, Article, Pieces(3m), 10m);

        Assert.Equal(3.33m, _stock.Issue(Warehouse, Article, Pieces(1m)));
        Assert.Equal(3.34m, _stock.Issue(Warehouse, Article, Pieces(1m))); // 6.67 / 2 = 3.335, away from zero
        Assert.Equal(3.33m, _stock.Issue(Warehouse, Article, Pieces(1m)));
        Assert.Equal((0m, 0m), Balance());
    }

    [Fact]
    public void Goods_are_taken_back_only_at_their_full_value()
    {
        _stock.Receive(Warehouse, Article, Pieces(10m), 100m);
        Assert.True(_stock.CanTakeBack(Warehouse, Article, Pieces(10m), 100m));

        _stock.Issue(Warehouse, Article, Pieces(1m));
        Assert.False(_stock.CanTakeBack(Warehouse, Article, Pieces(10m), 100m)); // one piece is gone
        Assert.False(_stock.CanTakeBack(Warehouse, Article, Pieces(9m), 100m)); // the rest is worth 90
        Assert.Throws<InvalidOperationException>(() => _stock.TakeBack(Warehouse, Article, Pieces(9m), 100m));
    }

    [Fact]
    public void Never_issues_more_than_it_holds()
    {
        _stock.Receive(Warehouse, Article, Pieces(2m), 10m);

        Assert.Equal(2m, _stock.Pick(Warehouse, Article, 5m, Today)!.Quantity);
        Assert.Throws<InvalidOperationException>(() => _stock.Issue(Warehouse, Article, Pieces(3m)));
        Assert.Null(_stock.Pick("MP02", Article, 1m, Today));
    }

    [Fact]
    public void Picks_the_first_LOT_to_expire_that_covers_the_quantity_and_no_expired_one()
    {
        _stock.Receive(Warehouse, Article, new GoodsPick(50m, "OLD", []), 50m, Today.AddDays(-1));
        _stock.Receive(Warehouse, Article, new GoodsPick(3m, "SOON", []), 3m, Today.AddDays(10));
        _stock.Receive(Warehouse, Article, new GoodsPick(20m, "LATER", []), 20m, Today.AddDays(90));

        Assert.Equal(23m, _stock.Saleable(Warehouse, Article, Today));
        Assert.Equal("SOON", _stock.Pick(Warehouse, Article, 3m, Today)!.Lot);
        Assert.Equal("LATER", _stock.Pick(Warehouse, Article, 5m, Today)!.Lot);
        Assert.Equal((20m, "LATER"), (_stock.Pick(Warehouse, Article, 30m, Today)!.Quantity, _stock.Pick(Warehouse, Article, 30m, Today)!.Lot));
    }

    [Fact]
    public void Serial_numbers_leave_one_by_one()
    {
        _stock.Receive(Warehouse, Article, new GoodsPick(3m, null, ["SN-1", "SN-2", "SN-3"]), 30m);
        var picked = _stock.Pick(Warehouse, Article, 2m, Today)!;
        _stock.Issue(Warehouse, Article, picked);

        Assert.Equal(["SN-1", "SN-2"], picked.Serials);
        Assert.Equal(["SN-3"], _stock.Pick(Warehouse, Article, 2m, Today)!.Serials);
        Assert.False(_stock.CanTakeBack(Warehouse, Article, new GoodsPick(1m, null, ["SN-1"]), 10m));
    }

    private static GoodsPick Pieces(decimal quantity) => new(quantity, null, []);

    private (decimal Quantity, decimal Value) Balance() => (_stock.Quantity(Warehouse, Article), _stock.Value(Warehouse, Article));
}
