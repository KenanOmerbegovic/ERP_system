namespace Erp.Seeder.Simulation;

/// <summary>Every other Wednesday the central warehouse sends goods it has plenty of to the others, first what they are short of.</summary>
internal sealed class TransferActivity(SimulationContext context) : ISimulationActivity
{
    private const int MaxLines = 4;

    public async Task RunAsync(DateOnly today, CancellationToken cancellationToken)
    {
        if (today.DayOfWeek != DayOfWeek.Wednesday || today.DayNumber / 7 % 2 != 0)
        {
            return;
        }

        var central = context.Data.Warehouses[0].Code;
        foreach (var target in context.Data.Warehouses.Skip(1).Select(warehouse => warehouse.Code))
        {
            var lines = new List<(string Article, GoodsPick Goods)>();
            var candidates = context.Catalog.Assortment(target)
                .Where(article => context.Stock.Saleable(central, article.Code, today) > context.Catalog.Target(central, article.Code) * 0.7m)
                .OrderBy(article => context.Stock.Saleable(target, article.Code, today) / context.Catalog.Target(target, article.Code))
                .ThenBy(article => article.Code, StringComparer.Ordinal)
                .Take(context.Random.Int(1, MaxLines));
            foreach (var article in candidates)
            {
                var quantity = article.Tradable(context.Stock.Saleable(central, article.Code, today) * context.Random.Decimal(0.1m, 0.3m));
                if (context.Stock.Pick(central, article.Code, quantity, today) is { } goods)
                {
                    lines.Add((article.Code, goods));
                }
            }

            if (lines.Count == 0)
            {
                continue;
            }

            await context.Commands.TransferAsync(central, target, today, lines, cancellationToken);
            context.Tally.Count(DocumentKinds.Transfers);
            foreach (var (article, goods) in lines)
            {
                context.Stock.Receive(target, article, goods, context.Stock.Issue(central, article, goods));
            }
        }
    }
}
