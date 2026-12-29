using Erp.Modules.Sales.Application.CreditNotes;
using Erp.Modules.Sales.Application.Invoices;
using Erp.Modules.Sales.Domain.CreditNotes;
using Erp.Modules.Sales.Domain.Deliveries;

namespace Erp.Seeder.Simulation;

/// <summary>
/// Customers ask for offers or order directly, more in some months than in others. Orders are delivered from stock, whole
/// or in parts, and each delivery is invoiced; services go on the order's first invoice. Mistakes and complaints follow:
/// reversed deliveries and invoices (then done again), returned goods, value reductions, and reversed credit notes.
/// </summary>
internal sealed class SalesActivity : ISimulationActivity
{
    /// <summary>After this many days without stock a customer stops waiting; the order stays open.</summary>
    private const int MaxDeliveryAttempts = 8;

    /// <summary>Share of the year's deals per month: a quiet winter, a busy spring and autumn, and a December peak.</summary>
    private static readonly double[] Season = [0.60, 0.70, 0.95, 1.05, 1.15, 1.10, 0.95, 0.80, 1.10, 1.15, 1.10, 1.35];

    private readonly SimulationContext _context;
    private readonly Dictionary<DateOnly, int> _deals;
    private readonly Every _splitDelivery;
    private readonly Every _deliveryStorno;
    private readonly Every _invoiceStorno;
    private readonly Every _return;
    private readonly Every _reduction;
    private readonly Every _returnStorno;
    private readonly Every _reductionStorno;

    public SalesActivity(SimulationContext context, int year, int deals)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _deals = Plan(year, deals);
        _splitDelivery = new Every(5, context.Random.Int(0, 3));
        _deliveryStorno = new Every(25, context.Random.Int(3, 12));
        _invoiceStorno = new Every(24, context.Random.Int(3, 12));
        _return = new Every(12, context.Random.Int(1, 5));
        _reduction = new Every(20, context.Random.Int(2, 8));
        _returnStorno = new Every(6, context.Random.Int(0, 2));
        _reductionStorno = new Every(5, context.Random.Int(0, 2));
    }

    public async Task RunAsync(DateOnly today, CancellationToken cancellationToken)
    {
        for (var deal = 0; deal < _deals.GetValueOrDefault(today); deal++)
        {
            await StartDealAsync(today, cancellationToken);
        }
    }

    private Dictionary<DateOnly, int> Plan(int year, int deals)
    {
        var plan = new Dictionary<DateOnly, int>();
        for (var month = 1; month <= 12; month++)
        {
            // The opening stock is taken on 1 January, before anything is sold.
            var days = Enumerable.Range(1, DateTime.DaysInMonth(year, month)).Select(day => new DateOnly(year, month, day))
                .Where(date => Schedule.IsBusinessDay(date) && date.DayOfYear > 1).ToArray();
            var count = (int)Math.Round(deals * Season[month - 1] / Season.Sum(), MidpointRounding.AwayFromZero);
            for (var deal = 0; deal < count; deal++)
            {
                var date = _context.Random.ArrayElement(days);
                plan[date] = plan.GetValueOrDefault(date) + 1;
            }
        }

        return plan;
    }

    private async Task StartDealAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var random = _context.Random;
        var customer = _context.Catalog.Customer(random);
        var warehouse = _context.Catalog.Warehouse(random);
        var lines = _context.Catalog.PickGoods(warehouse, random.Int(1, 4), random)
            .Select(article => new TradeLine(
                article.Code,
                article.Tradable(_context.Catalog.Target(warehouse, article.Code) * random.Decimal(0.03m, 0.25m)),
                Math.Max(0.01m, StockBook.ToFening(article.BasePrice * random.Decimal(0.95m, 1.05m)))))
            .ToList();
        if (_context.Catalog.Services.Count > 0 && random.Bool(0.25f))
        {
            var service = random.ArrayElement(_context.Catalog.Services.ToArray());
            lines.Add(new TradeLine(service.Code, random.Int(1, 8), service.BasePrice));
        }

        if (random.Bool())
        {
            await OrderAsync(customer, warehouse, null, lines, today, cancellationToken);
            return;
        }

        var offer = await _context.Commands.SendOfferAsync(customer, today, lines, cancellationToken);
        _context.Tally.Count(DocumentKinds.Offers);
        var answerOn = BusinessDay(today.AddDays(random.Int(1, 10)));
        switch (random.Int(0, 9))
        {
            case 0: // no answer
                break;
            case 1 or 2:
                _context.Schedule.On(answerOn, async ct =>
                {
                    await _context.Commands.RejectOfferAsync(offer, ct);
                    _context.Tally.Count(DocumentKinds.OffersRejected);
                });
                break;
            default:
                _context.Schedule.On(answerOn, ct => OrderAsync(customer, warehouse, offer, lines, answerOn, ct));
                break;
        }
    }

    private async Task OrderAsync(string customer, string warehouse, Guid? offer, IReadOnlyList<TradeLine> lines, DateOnly today, CancellationToken cancellationToken)
    {
        var ids = await _context.Commands.OrderFromCustomerAsync(customer, warehouse, today, offer, lines, cancellationToken);
        _context.Tally.Count(DocumentKinds.SalesOrders);
        var order = new Order(ids.Id, customer, warehouse, lines.Select((line, index) => new OrderLine(ids.LineIds[index], line)).ToList());
        ScheduleDelivery(order, today, _context.Random.Int(1, 4), split: _splitDelivery.Next(), attempt: 1);
    }

    private void ScheduleDelivery(Order order, DateOnly today, int days, bool split, int attempt)
    {
        var date = BusinessDay(today.AddDays(days));
        _context.Schedule.On(date, ct => DeliverAsync(order, date, split, attempt, ct));
    }

    /// <summary>Delivers what is in stock of what is still open (about half of it when <paramref name="split"/>); the rest follows later.</summary>
    private async Task DeliverAsync(Order order, DateOnly today, bool split, int attempt, CancellationToken cancellationToken)
    {
        var lines = new List<DeliveryLine>();
        foreach (var line in order.Goods(_context.Catalog).Where(line => line.Open > 0m))
        {
            var article = _context.Catalog.Articles[line.Trade.Article];
            var wanted = split && line.Open > 1m ? article.Tradable(line.Open / 2m) : line.Open;
            if (_context.Stock.Pick(order.Warehouse, article.Code, wanted, today) is { } goods)
            {
                lines.Add(new DeliveryLine(line, goods));
            }
        }

        if (lines.Count == 0)
        {
            if (attempt < MaxDeliveryAttempts)
            {
                ScheduleDelivery(order, today, 5, split: false, attempt + 1);
            }

            return;
        }

        var ids = await _context.Commands.DeliverAsync(
            order.Id, order.Warehouse, today,
            lines.Select(line => new DeliveryNoteLineInput(line.Order.Id, line.Goods.Quantity, line.Goods.Lot, line.Goods.Serials)).ToList(),
            cancellationToken);
        _context.Tally.Count(DocumentKinds.DeliveryNotes);
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            line.Id = ids.LineIds[index];
            line.Cost = _context.Stock.Issue(order.Warehouse, line.Article, line.Goods);
            line.Order.Open -= line.Goods.Quantity;
            _context.Tally.AddCost(today, line.Article, line.Cost);
        }

        if (_deliveryStorno.Next())
        {
            var next = BusinessDay(today.AddDays(1));
            _context.Schedule.On(next, ct => ReverseDeliveryAsync(order, ids.Id, lines, next, ct));
            return;
        }

        var invoiceOn = BusinessDay(today.AddDays(_context.Random.Int(1, 5)));
        _context.Schedule.On(invoiceOn, ct => InvoiceAsync(order, lines, invoiceOn, ct));
        if (order.Goods(_context.Catalog).Any(line => line.Open > 0m))
        {
            ScheduleDelivery(order, today, _context.Random.Int(6, 14), split: false, attempt: 1);
        }
    }

    private async Task ReverseDeliveryAsync(Order order, Guid deliveryNoteId, List<DeliveryLine> lines, DateOnly today, CancellationToken cancellationToken)
    {
        await _context.Commands.ReverseDeliveryAsync(deliveryNoteId, cancellationToken);
        _context.Tally.Count(DocumentKinds.DeliveryNoteStornos);
        foreach (var line in lines)
        {
            _context.Stock.Receive(order.Warehouse, line.Article, line.Goods, line.Cost);
            line.Order.Open += line.Goods.Quantity;
            _context.Tally.AddCost(today, line.Article, -line.Cost);
        }

        ScheduleDelivery(order, today, 1, split: false, attempt: 1);
    }

    private async Task InvoiceAsync(Order order, List<DeliveryLine> deliveries, DateOnly today, CancellationToken cancellationToken)
    {
        var services = order.ServicesInvoiced ? [] : order.Services(_context.Catalog).ToList();
        order.ServicesInvoiced = true;
        var lines = deliveries.Select(line => new InvoiceLine(line.Order, line, line.Goods.Quantity))
            .Concat(services.Select(line => new InvoiceLine(line, null, line.Trade.Quantity)))
            .ToList();
        var invoice = await IssueInvoiceAsync(order, lines, today, cancellationToken);

        var random = _context.Random;
        if (_invoiceStorno.Next())
        {
            var next = BusinessDay(today.AddDays(random.Int(1, 3)));
            _context.Schedule.On(next, async ct =>
            {
                await _context.Commands.ReverseInvoiceAsync(invoice.Id, ct);
                _context.Tally.Count(DocumentKinds.SalesInvoiceStornos);
                AddRevenue(order, lines, next, today, sign: -1);
                await IssueInvoiceAsync(order, lines, next, ct);
            });
        }
        else if (_return.Next())
        {
            var next = BusinessDay(today.AddDays(random.Int(4, 20)));
            var index = random.Int(0, deliveries.Count - 1);
            _context.Schedule.On(next, ct => ReturnAsync(order, invoice, index, deliveries[index], today, next, ct));
        }
        else if (_reduction.Next())
        {
            var next = BusinessDay(today.AddDays(random.Int(3, 15)));
            var index = random.Int(0, lines.Count - 1);
            _context.Schedule.On(next, ct => ReduceAsync(order, invoice, index, lines[index], today, next, ct));
        }
    }

    private async Task<DocumentIds> IssueInvoiceAsync(Order order, List<InvoiceLine> lines, DateOnly today, CancellationToken cancellationToken)
    {
        var invoice = await _context.Commands.InvoiceCustomerAsync(
            order.Id, today,
            lines.Select(line => line.Delivery is { } delivery
                ? new SalesInvoiceDraftLine(delivery.Id, null, line.Quantity)
                : new SalesInvoiceDraftLine(null, line.Order.Id, line.Quantity)).ToList(),
            cancellationToken);
        _context.Tally.Count(DocumentKinds.SalesInvoices);
        AddRevenue(order, lines, today, today, sign: 1);
        return invoice;
    }

    private void AddRevenue(Order order, List<InvoiceLine> lines, DateOnly date, DateOnly invoiceDate, int sign)
    {
        foreach (var line in lines)
        {
            _context.Tally.AddRevenue(date, invoiceDate, order.Customer, line.Order.Trade.Article, line.Net, sign);
        }
    }

    /// <summary>Part of one delivered line comes back, at the invoice price for the customer and at the delivery's unit cost for stock.</summary>
    private async Task ReturnAsync(
        Order order, DocumentIds invoice, int lineIndex, DeliveryLine delivered, DateOnly invoiceDate, DateOnly today, CancellationToken cancellationToken)
    {
        var article = _context.Catalog.Articles[delivered.Article];
        var quantity = Math.Min(delivered.Goods.Quantity, article.Tradable(delivered.Goods.Quantity * _context.Random.Decimal(0.1m, 0.6m)));
        var goods = new GoodsPick(quantity, delivered.Goods.Lot, delivered.Goods.Serials.Take((int)quantity).ToList());
        var net = StockBook.ToFening(quantity * delivered.Order.Trade.UnitPrice);
        var unitCost = Math.Round(delivered.Cost / delivered.Goods.Quantity, 4, MidpointRounding.AwayFromZero);
        var cost = StockBook.ToFening(quantity * unitCost);

        var id = await _context.Commands.CreditAsync(
            invoice.Id, today, order.Warehouse, new CreditNoteDraftLine(invoice.LineIds[lineIndex], CreditKind.Return, quantity, null, goods.Serials), cancellationToken);
        _context.Tally.Count(DocumentKinds.Returns);
        _context.Stock.Receive(order.Warehouse, delivered.Article, goods, cost);
        _context.Tally.AddRevenue(today, invoiceDate, order.Customer, delivered.Article, net, sign: -1);
        _context.Tally.AddCost(today, delivered.Article, -cost);

        if (!_returnStorno.Next())
        {
            return;
        }

        var next = BusinessDay(today.AddDays(1));
        _context.Schedule.On(next, async ct =>
        {
            if (!_context.Stock.CanTakeBack(order.Warehouse, delivered.Article, goods, cost))
            {
                _returnStorno.Postpone();
                return;
            }

            await _context.Commands.ReverseCreditNoteAsync(id, ct);
            _context.Tally.Count(DocumentKinds.ReturnStornos);
            _context.Stock.TakeBack(order.Warehouse, delivered.Article, goods, cost);
            _context.Tally.AddRevenue(next, invoiceDate, order.Customer, delivered.Article, net, sign: 1);
            _context.Tally.AddCost(next, delivered.Article, cost);
        });
    }

    private async Task ReduceAsync(
        Order order, DocumentIds invoice, int lineIndex, InvoiceLine line, DateOnly invoiceDate, DateOnly today, CancellationToken cancellationToken)
    {
        var amount = StockBook.ToFening(line.Net * _context.Random.Decimal(0.05m, 0.15m));
        if (amount == 0m)
        {
            _reduction.Postpone();
            return;
        }

        var article = line.Order.Trade.Article;
        var id = await _context.Commands.CreditAsync(
            invoice.Id, today, null, new CreditNoteDraftLine(invoice.LineIds[lineIndex], CreditKind.ValueReduction, null, amount, []), cancellationToken);
        _context.Tally.Count(DocumentKinds.ValueReductions);
        _context.Tally.AddRevenue(today, invoiceDate, order.Customer, article, amount, sign: -1);

        if (_reductionStorno.Next())
        {
            var next = BusinessDay(today.AddDays(_context.Random.Int(1, 5)));
            _context.Schedule.On(next, async ct =>
            {
                await _context.Commands.ReverseCreditNoteAsync(id, ct);
                _context.Tally.Count(DocumentKinds.ValueReductionStornos);
                _context.Tally.AddRevenue(next, invoiceDate, order.Customer, article, amount, sign: 1);
            });
        }
    }

    private static DateOnly BusinessDay(DateOnly date) => Schedule.IsBusinessDay(date) ? date : date.AddDays(1);

    private sealed record Order(Guid Id, string Customer, string Warehouse, IReadOnlyList<OrderLine> Lines)
    {
        public bool ServicesInvoiced { get; set; }

        public IEnumerable<OrderLine> Goods(Catalog catalog) => Lines.Where(line => !catalog.Articles[line.Trade.Article].IsService);

        public IEnumerable<OrderLine> Services(Catalog catalog) => Lines.Where(line => catalog.Articles[line.Trade.Article].IsService);
    }

    private sealed class OrderLine(Guid id, TradeLine trade)
    {
        public Guid Id { get; } = id;

        public TradeLine Trade { get; } = trade;

        /// <summary>Ordered and not delivered yet.</summary>
        public decimal Open { get; set; } = trade.Quantity;
    }

    private sealed class DeliveryLine(OrderLine order, GoodsPick goods)
    {
        public Guid Id { get; set; }

        public OrderLine Order { get; } = order;

        public string Article => Order.Trade.Article;

        public GoodsPick Goods { get; } = goods;

        public decimal Cost { get; set; }
    }

    private sealed record InvoiceLine(OrderLine Order, DeliveryLine? Delivery, decimal Quantity)
    {
        public decimal Net => StockBook.ToFening(Quantity * Order.Trade.UnitPrice);
    }
}
