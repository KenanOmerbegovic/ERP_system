using System.Globalization;
using Erp.Modules.Core.Domain.Articles;
using Erp.Modules.Purchasing.Application.Invoices;
using Erp.Modules.Purchasing.Domain.Receipts;

namespace Erp.Seeder.Simulation;

/// <summary>
/// Twice a week each warehouse orders what runs low, one order per supplier. Goods arrive after some days, sometimes in
/// two deliveries, and are invoiced. Now and then a receipt or an invoice was entered wrongly: it is reversed and entered
/// again. Some invoices charge another price than ordered.
/// </summary>
internal sealed class PurchasingActivity : ISimulationActivity
{
    private const int MaxLines = 8;

    private readonly SimulationContext _context;
    private readonly Dictionary<(string Warehouse, string Article), decimal> _onOrder = [];
    private readonly Dictionary<string, int> _serials = new(StringComparer.Ordinal);
    private readonly Every _receiptStorno;
    private readonly Every _invoiceStorno;
    private readonly Every _priceDifference;
    private readonly Every _splitDelivery;
    private int _lots;
    private int _supplierInvoices;

    public PurchasingActivity(SimulationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _receiptStorno = new Every(10, context.Random.Int(1, 4));
        _invoiceStorno = new Every(12, context.Random.Int(1, 4));
        _priceDifference = new Every(6, context.Random.Int(0, 3));
        _splitDelivery = new Every(4, context.Random.Int(0, 3));

        // Opening stock used up the first serial numbers of each article.
        foreach (var line in context.Data.OpeningReceipts.SelectMany(receipt => receipt.Lines))
        {
            _serials[line.ArticleCode] = _serials.GetValueOrDefault(line.ArticleCode) + line.SerialNumbers.Count;
        }
    }

    public async Task RunAsync(DateOnly today, CancellationToken cancellationToken)
    {
        if (today.DayOfWeek is not (DayOfWeek.Monday or DayOfWeek.Thursday))
        {
            return;
        }

        foreach (var warehouse in _context.Data.Warehouses.Select(warehouse => warehouse.Code))
        {
            var low = _context.Catalog.Assortment(warehouse)
                .Where(article => Expected(warehouse, article.Code, today) < _context.Catalog.ReorderPoint(warehouse, article.Code))
                .ToList();
            foreach (var order in low.GroupBy(article => article.Supplier, StringComparer.Ordinal).SelectMany(group => group.Chunk(MaxLines)))
            {
                await OrderAsync(order[0].Supplier, warehouse, order, today, cancellationToken);
            }
        }
    }

    /// <summary>What a warehouse will have to sell once open orders arrive.</summary>
    private decimal Expected(string warehouse, string article, DateOnly today) =>
        _context.Stock.Saleable(warehouse, article, today) + _onOrder.GetValueOrDefault((warehouse, article));

    private async Task OrderAsync(string supplier, string warehouse, IReadOnlyList<ArticleProfile> articles, DateOnly today, CancellationToken cancellationToken)
    {
        var random = _context.Random;
        var lines = articles.Select(article =>
        {
            var quantity = article.Tradable((_context.Catalog.Target(warehouse, article.Code) * random.Decimal(1.0m, 1.4m)) - Expected(warehouse, article.Code, today));

            // Purchase prices creep up over the year and vary from order to order, so the average cost moves.
            var price = article.BaseCost * (1m + (0.004m * today.Month) + random.Decimal(-0.03m, 0.03m));
            return new TradeLine(article.Code, quantity, Math.Max(0.01m, StockBook.ToFening(price)));
        }).ToList();

        var ids = await _context.Commands.OrderFromSupplierAsync(supplier, warehouse, today, lines, cancellationToken);
        _context.Tally.Count(DocumentKinds.PurchaseOrders);
        var order = new Order(ids.Id, supplier, warehouse, lines.Select((line, index) => new OrderLine(ids.LineIds[index], line)).ToList());
        foreach (var line in lines)
        {
            _onOrder[(warehouse, line.Article)] = _onOrder.GetValueOrDefault((warehouse, line.Article)) + line.Quantity;
        }

        var arrival = today.AddDays(random.Int(3, 9));
        if (!_splitDelivery.Next())
        {
            _context.Schedule.On(arrival, ct => ReceiveAsync(order, Goods(order, line => line.Quantity), arrival, ct));
            return;
        }

        var first = order.Lines.ToDictionary(line => line.Id, line => _context.Catalog.Articles[line.Trade.Article] is var article && line.Trade.Quantity > 1m
            ? article.Tradable(line.Trade.Quantity / 2m)
            : line.Trade.Quantity);
        _context.Schedule.On(arrival, ct => ReceiveAsync(order, Goods(order, line => first[order.LineOf(line).Id]), arrival, ct));
        if (order.Lines.Any(line => line.Trade.Quantity > first[line.Id]))
        {
            var rest = arrival.AddDays(random.Int(5, 12));
            _context.Schedule.On(rest, ct => ReceiveAsync(order, Goods(order, line => line.Quantity - first[order.LineOf(line).Id]), rest, ct));
        }
    }

    /// <summary>The goods of one delivery, with new LOT and serial numbers; lines with nothing in this delivery are left out.</summary>
    private List<Arrival> Goods(Order order, Func<TradeLine, decimal> quantityOf)
    {
        var arrivals = new List<Arrival>();
        foreach (var line in order.Lines)
        {
            var quantity = quantityOf(line.Trade);
            if (quantity <= 0m)
            {
                continue;
            }

            var tracking = _context.Catalog.Articles[line.Trade.Article].Seed.Tracking;
            var serials = new List<string>();
            if (tracking == TrackingType.Serial)
            {
                var last = _serials.GetValueOrDefault(line.Trade.Article);
                serials.AddRange(Enumerable.Range(last + 1, (int)quantity).Select(number => string.Create(CultureInfo.InvariantCulture, $"SN-{line.Trade.Article}-{number:D4}")));
                _serials[line.Trade.Article] = last + (int)quantity;
            }

            var lot = tracking == TrackingType.Lot ? string.Create(CultureInfo.InvariantCulture, $"N{++_lots:D5}") : null;
            arrivals.Add(new Arrival(line, new GoodsPick(quantity, lot, serials), lot is null ? null : _context.Random.Int(180, 540)));
        }

        return arrivals;
    }

    private async Task ReceiveAsync(Order order, List<Arrival> goods, DateOnly planned, CancellationToken cancellationToken)
    {
        var today = BusinessDay(planned);
        var expiries = goods.Select(arrival => arrival.ShelfLife is { } days ? today.AddDays(days) : (DateOnly?)null).ToList();
        await ReceiveAsync(order, goods, expiries, today, mayBeWrong: true, cancellationToken);
    }

    private async Task ReceiveAsync(
        Order order, List<Arrival> goods, List<DateOnly?> expiries, DateOnly today, bool mayBeWrong, CancellationToken cancellationToken)
    {
        var receipt = await _context.Commands.ReceiveAsync(
            order.Id, order.Warehouse, today,
            goods.Select((arrival, index) => new GoodsReceiptLineInput(arrival.Line.Id, arrival.Goods.Quantity, arrival.Goods.Lot, expiries[index], arrival.Goods.Serials)).ToList(),
            cancellationToken);
        _context.Tally.Count(DocumentKinds.GoodsReceipts);
        for (var index = 0; index < goods.Count; index++)
        {
            var arrival = goods[index];
            _context.Stock.Receive(order.Warehouse, arrival.Line.Trade.Article, arrival.Goods, arrival.Value, expiries[index]);
            _onOrder[(order.Warehouse, arrival.Line.Trade.Article)] -= arrival.Goods.Quantity;
        }

        if (mayBeWrong && _receiptStorno.Next())
        {
            var next = BusinessDay(today.AddDays(1));
            _context.Schedule.On(next, ct => ReverseReceiptAsync(order, receipt, goods, expiries, next, ct));
            return;
        }

        ScheduleInvoice(order, receipt, goods, today);
    }

    /// <summary>Only while the goods and their full value are still there; otherwise the receipt stays and a later one is reversed.</summary>
    private async Task ReverseReceiptAsync(
        Order order, DocumentIds receipt, List<Arrival> goods, List<DateOnly?> expiries, DateOnly today, CancellationToken cancellationToken)
    {
        if (!goods.All(arrival => _context.Stock.CanTakeBack(order.Warehouse, arrival.Line.Trade.Article, arrival.Goods, arrival.Value)))
        {
            _receiptStorno.Postpone();
            ScheduleInvoice(order, receipt, goods, today);
            return;
        }

        await _context.Commands.ReverseReceiptAsync(receipt.Id, cancellationToken);
        _context.Tally.Count(DocumentKinds.GoodsReceiptStornos);
        foreach (var arrival in goods)
        {
            _context.Stock.TakeBack(order.Warehouse, arrival.Line.Trade.Article, arrival.Goods, arrival.Value);
            _onOrder[(order.Warehouse, arrival.Line.Trade.Article)] += arrival.Goods.Quantity;
        }

        await ReceiveAsync(order, goods, expiries, today, mayBeWrong: false, cancellationToken);
    }

    private void ScheduleInvoice(Order order, DocumentIds receipt, List<Arrival> goods, DateOnly today)
    {
        var date = BusinessDay(today.AddDays(_context.Random.Int(2, 10)));
        var number = string.Create(CultureInfo.InvariantCulture, $"F-{date.Year}-{++_supplierInvoices:D5}");
        var prices = goods.Select(arrival => arrival.Line.Trade.UnitPrice).ToList();
        var charged = prices.ToList();
        if (_priceDifference.Next())
        {
            charged[0] = StockBook.ToFening(charged[0] * _context.Random.Decimal(1.02m, 1.06m));
        }

        _context.Schedule.On(date, ct => InvoiceAsync(order, receipt, goods, number, charged, prices, date, mayBeWrong: true, ct));
    }

    private async Task InvoiceAsync(
        Order order, DocumentIds receipt, List<Arrival> goods, string number, List<decimal> prices, List<decimal> orderPrices, DateOnly today, bool mayBeWrong, CancellationToken cancellationToken)
    {
        var id = await _context.Commands.RegisterSupplierInvoiceAsync(
            order.Id, number, today,
            goods.Select((arrival, index) => new SupplierInvoiceDraftLine(receipt.LineIds[index], arrival.Goods.Quantity, prices[index], null)).ToList(),
            cancellationToken);
        _context.Tally.Count(DocumentKinds.SupplierInvoices);
        Record(today, sign: 1);

        if (mayBeWrong && _invoiceStorno.Next())
        {
            var next = BusinessDay(today.AddDays(_context.Random.Int(1, 3)));
            _context.Schedule.On(next, async ct =>
            {
                await _context.Commands.ReverseSupplierInvoiceAsync(id, ct);
                _context.Tally.Count(DocumentKinds.SupplierInvoiceStornos);
                Record(next, sign: -1);
                await InvoiceAsync(order, receipt, goods, number, orderPrices, orderPrices, next, mayBeWrong: false, ct);
            });
        }

        void Record(DateOnly date, int sign)
        {
            for (var index = 0; index < goods.Count; index++)
            {
                var net = StockBook.ToFening(goods[index].Goods.Quantity * prices[index]);
                _context.Tally.AddPurchase(date, today, order.Supplier, goods[index].Line.Trade.Article, net, sign);
            }
        }
    }

    /// <summary>The day the schedule will really use: Monday for a Sunday.</summary>
    private static DateOnly BusinessDay(DateOnly date) => Schedule.IsBusinessDay(date) ? date : date.AddDays(1);

    private sealed record Order(Guid Id, string Supplier, string Warehouse, IReadOnlyList<OrderLine> Lines)
    {
        public OrderLine LineOf(TradeLine trade) => Lines.Single(line => line.Trade == trade);
    }

    private sealed record OrderLine(Guid Id, TradeLine Trade);

    private sealed record Arrival(OrderLine Line, GoodsPick Goods, int? ShelfLife)
    {
        public decimal Value => StockBook.ToFening(Goods.Quantity * Line.Trade.UnitPrice);
    }
}
