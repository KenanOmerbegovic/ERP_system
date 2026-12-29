using Bogus;
using Erp.Seeder.Data;

namespace Erp.Seeder.Simulation;

/// <summary>Simulates the year day by day: first what earlier documents lead to, then each activity in a fixed order.</summary>
internal static class TradingYear
{
    /// <summary>At least this many LOT and this many serial tracked articles, so a small year trades both.</summary>
    private const int MinimumTracked = 3;

    /// <summary>
    /// The master data of the stage 1 seeder, opened on 1 January of the simulated year. An article costs the same in
    /// every warehouse, and the standard PDV rate rises in July. The rise is fictional: it shows that documents use the
    /// rate valid on their date.
    /// </summary>
    public static SeedData Prepare(SimulationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var opening = new DateOnly(options.Year, 1, 1);
        var data = SeedDataGenerator.Generate(options.Profile.MasterData, options.Seed, opening, MinimumTracked);
        var costs = data.OpeningReceipts.SelectMany(receipt => receipt.Lines)
            .GroupBy(line => line.ArticleCode, StringComparer.Ordinal)
            .ToDictionary(lines => lines.Key, lines => lines.First().UnitCost, StringComparer.Ordinal);
        return data with
        {
            OpeningReceipts = data.OpeningReceipts
                .Select(receipt => receipt with { Lines = receipt.Lines.Select(line => line with { UnitCost = costs[line.ArticleCode] }).ToList() })
                .ToList(),
            VatRates = [.. data.VatRates, new VatRateSeed(SeedDataGenerator.StandardVatCode, "Opća stopa PDV-a", 0.18m, new DateOnly(options.Year, 7, 1))],
            PurchaseOrders = [],
            Offers = [],
            SalesOrders = [],
        };
    }

    public static async Task<TradingTally> RunAsync(
        SimulationOptions options, SeedData data, SeededCompany company, SimulatedClock clock, IServiceProvider services, TextWriter progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(progress);

        var firstDay = new DateOnly(options.Year, 1, 1);
        var lastDay = new DateOnly(options.Year, 12, 31);
        var tally = new TradingTally(data.VatRates);
        foreach (var receipt in data.OpeningReceipts)
        {
            tally.Count(DocumentKinds.OpeningReceipts);
            foreach (var line in receipt.Lines)
            {
                tally.Stock.Receive(receipt.WarehouseCode, line.ArticleCode, new GoodsPick(line.Quantity, line.LotNumber, line.SerialNumbers), line.Value, line.LotExpiryDate);
            }
        }

        var random = new Randomizer(options.Seed);
        var context = new SimulationContext(data, new TradingCommands(services, company), random, new Catalog(data, random), tally, new Schedule(lastDay));
        ISimulationActivity[] activities =
        [
            new TransferActivity(context),
            new PurchasingActivity(context),
            new SalesActivity(context, options.Year, options.Profile.Deals),
        ];

        for (var today = firstDay.AddDays(1); today <= lastDay; today = today.AddDays(1))
        {
            if (today.Day == 1)
            {
                await progress.WriteLineAsync($"Simulated until {today.AddDays(-1):yyyy-MM-dd}: {tally.Facts.Documents.Values.Sum()} documents.");
            }

            clock.MoveTo(today);
            await context.Schedule.RunDueAsync(today, cancellationToken);
            if (!Schedule.IsBusinessDay(today))
            {
                continue;
            }

            foreach (var activity in activities)
            {
                await activity.RunAsync(today, cancellationToken);
            }
        }

        return tally;
    }
}
