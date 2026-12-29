using Erp.Modules.Core;
using Erp.Seeder.Simulation;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Erp.Seeder.Tests.Simulation;

/// <summary>
/// Three small simulated years on one throwaway PostgreSQL, each in its own database and run side by side: seed 42
/// twice, and seed 7. Takes about a minute, once for all tests of the class.
/// </summary>
public sealed class SimulatedYears : IAsyncLifetime
{
    private const string OtherSeedDatabase = "erp_test_seed7";

    // Nothing here has to survive a crash, so PostgreSQL need not wait for the disk.
    private readonly PostgreSqlContainer _server = new PostgreSqlBuilder("pgvector/pgvector:pg17")
        .WithCommand("-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off")
        .Build();

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"erp-simulation-{Guid.NewGuid():N}");
    private SimulationOutcome? _other;
    private int _copies;

    internal (int ExitCode, string Output, string Answers) First { get; private set; }

    internal (int ExitCode, string Output, string Answers) Second { get; private set; }

    internal SimulationOutcome Other => _other ?? throw new InvalidOperationException("Not simulated.");

    internal SimulationOptions OtherOptions { get; } = Options(7, "unused.json");

    public async Task InitializeAsync()
    {
        await _server.StartAsync();
        var first = RunAsync("erp_test_seed42a");
        var second = RunAsync("erp_test_seed42b");
        var other = SimulateOtherAsync();
        await Task.WhenAll(first, second, other);
        (First, Second, _other) = (await first, await second, await other);
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Runs the self-checks on a copy of the seed 7 year after changing it behind the modules' back.</summary>
    internal async Task<IReadOnlyList<string>> CheckAfterAsync(string sql)
    {
        var copy = $"erp_test_tampered{++_copies}";
        NpgsqlConnection.ClearAllPools(); // a database in use cannot be copied
        await ExecuteAsync("postgres", $"CREATE DATABASE {copy} TEMPLATE {OtherSeedDatabase}");
        Assert.True(await ExecuteAsync(copy, sql) > 0, "The tampering changed nothing.");

        using var host = Host(copy, new SimulatedClock(new DateOnly(2025, 12, 31)));
        return await SimulationChecks.RunAsync(host.Services, OtherOptions, Other.Data, Other.Company, Other.Tally, CancellationToken.None);
    }

    private static SimulationOptions Options(int seed, string output) => new(2025, seed, SeedSize.Small, "simulation test password", Reset: true, output);

    private async Task<(int ExitCode, string Output, string Answers)> RunAsync(string database)
    {
        var path = Path.Combine(_folder, $"{database}.json");
        var clock = new SimulatedClock(new DateOnly(2025, 1, 1));
        using var host = Host(database, clock);
        var output = new StringWriter();
        var exitCode = await SimulationRun.ExecuteAsync(host, clock, Options(42, path), output, CancellationToken.None);
        return (exitCode, output.ToString(), File.Exists(path) ? await File.ReadAllTextAsync(path) : string.Empty);
    }

    private async Task<SimulationOutcome> SimulateOtherAsync()
    {
        var clock = new SimulatedClock(new DateOnly(2025, 1, 1));
        using var host = Host(OtherSeedDatabase, clock);
        return await SimulationRun.SimulateAsync(host, clock, OtherOptions, TextWriter.Null, CancellationToken.None);
    }

    private IHost Host(string database, SimulatedClock clock) => SeederHost.Build(
        new Dictionary<string, string?> { [$"ConnectionStrings:{CoreModule.ConnectionStringName}"] = ConnectionString(database) }, clock);

    private async Task<int> ExecuteAsync(string database, string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString(database) + ";Pooling=false");
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync();
    }

    private string ConnectionString(string database) => new NpgsqlConnectionStringBuilder(_server.GetConnectionString()) { Database = database }.ConnectionString;
}
