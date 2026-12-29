using Bogus;
using Erp.Seeder.Data;

namespace Erp.Seeder.Simulation;

/// <summary>What every activity shares: the company, the modules' commands, the random numbers, the books and the schedule.</summary>
internal sealed record SimulationContext(
    SeedData Data,
    TradingCommands Commands,
    Randomizer Random,
    Catalog Catalog,
    TradingTally Tally,
    Schedule Schedule)
{
    public StockBook Stock => Tally.Stock;
}

/// <summary>
/// One kind of business activity, given its turn on every business day. Later phases add theirs (payments, postings) to
/// the list in <see cref="TradingYear"/>: they react to documents by scheduling work, and record their own facts in the tally.
/// </summary>
internal interface ISimulationActivity
{
    Task RunAsync(DateOnly today, CancellationToken cancellationToken);
}
