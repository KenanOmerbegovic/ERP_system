using System.Globalization;
using Erp.Seeder.Data;
using Microsoft.Extensions.Hosting;

namespace Erp.Seeder.Simulation;

/// <summary>A finished simulation and what its self-checks found.</summary>
internal sealed record SimulationOutcome(SeedData Data, SeededCompany Company, TradingTally Tally, IReadOnlyList<string> Problems);

/// <summary>One simulated year: prepare the database, seed the company, trade day by day, drain the outboxes, check, write the expected answers.</summary>
internal static class SimulationRun
{
    /// <summary>A mistake can show up in many places; the report stays readable.</summary>
    private const int MaxReportedProblems = 50;

    /// <param name="host">Built with <paramref name="clock"/>, so the modules live in the simulated year.</param>
    public static async Task<int> ExecuteAsync(IHost host, SimulatedClock clock, SimulationOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);

        SimulationOutcome outcome;
        try
        {
            outcome = await SimulateAsync(host, clock, options, output, cancellationToken);
        }
        catch (SeedFailedException failure)
        {
            await output.WriteLineAsync(failure.Message);
            if (!options.Reset)
            {
                await output.WriteLineAsync("If an earlier run stopped halfway, run again with --reset.");
            }

            return SeedRun.Failed;
        }

        if (outcome.Problems.Count > 0)
        {
            await output.WriteLineAsync($"Self-checks failed with {outcome.Problems.Count} problem(s); no expected answers were written:");
            foreach (var problem in outcome.Problems.Take(MaxReportedProblems))
            {
                await output.WriteLineAsync($"  {problem}");
            }

            if (outcome.Problems.Count > MaxReportedProblems)
            {
                await output.WriteLineAsync($"  … and {outcome.Problems.Count - MaxReportedProblems} more.");
            }

            return SeedRun.Failed;
        }

        var answers = ExpectedAnswers.From(outcome.Tally.Facts, outcome.Data, options);
        var path = Path.GetFullPath(options.OutputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, answers.ToJson(), cancellationToken);
        await PrintSummaryAsync(outcome.Data, answers, path, output);
        return SeedRun.Succeeded;
    }

    public static async Task<SimulationOutcome> SimulateAsync(
        IHost host, SimulatedClock clock, SimulationOptions options, TextWriter progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(options);

        var data = TradingYear.Prepare(options);
        await DevelopmentDatabase.PrepareAsync(host.Services, data.Company.TaxId, options.Reset, cancellationToken);

        // Started only now: the outbox processors need the migrated tables.
        await host.StartAsync(cancellationToken);
        try
        {
            var company = await new MockDataSeeder(host.Services).SeedAsync(data, options.Password, cancellationToken);
            var tally = await TradingYear.RunAsync(options, data, company, clock, host.Services, progress, cancellationToken);
            await OutboxDrain.WaitAsync(host.Services, cancellationToken); // what is left, if anything, the checks report
            return new SimulationOutcome(
                data, company, tally, await SimulationChecks.RunAsync(host.Services, options, data, company, tally, cancellationToken));
        }
        finally
        {
            await host.StopAsync(CancellationToken.None);
        }
    }

    private static async Task PrintSummaryAsync(SeedData data, ExpectedAnswers answers, string path, TextWriter output)
    {
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"Simulated {answers.Year} for {data.Company.Name} (JIB {data.Company.TaxId}, seed {answers.Seed}, scale {answers.Scale}): " +
            $"{answers.Documents.Values.Sum()} documents, revenue {answers.Revenue.Total} KM, purchases {answers.Purchases.Total} KM. Self-checks passed."));
        await output.WriteLineAsync(string.Join(", ", answers.Documents.Select(kind => $"{kind.Key} {kind.Value}")));
        await output.WriteLineAsync($"Expected answers: {path}");
        await output.WriteLineAsync($"Administrator (password as given): {data.Administrator.Email}");
    }
}
