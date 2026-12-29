using Erp.Seeder;

namespace Erp.Seeder.Tests;

public sealed class DevelopmentDatabaseTests
{
    [Theory]
    [InlineData("localhost", "erp_dev")]
    [InlineData("127.0.0.1", "erp_dev")]
    [InlineData("::1", "erp_dev")]
    [InlineData("localhost", "erp_test_seed")]
    public void Reset_is_allowed_on_local_development_and_test_databases(string host, string database) =>
        Assert.Null(Refusal(host, database, reset: true));

    [Theory]
    [InlineData("postgres")]
    [InlineData("erp")]
    [InlineData("erp_development")]
    [InlineData("ERP_DEV")] // PostgreSQL names are case-sensitive: another database
    [InlineData("my_erp_test_1")]
    public void Reset_is_refused_on_any_other_local_database(string database)
    {
        var refusal = Refusal("localhost", database, reset: true);

        Assert.Contains($"'{database}' on 'localhost'", refusal, StringComparison.Ordinal);
        Assert.Contains("erp_dev", refusal, StringComparison.Ordinal);
        Assert.Null(Refusal("localhost", database, reset: false));
    }

    [Theory]
    [InlineData("db.example.com")]
    [InlineData("localhost.example.com")]
    [InlineData("localhost,db.example.com")] // Npgsql takes several hosts
    public void Another_host_is_refused_whatever_the_database_is_called(string host)
    {
        Assert.Contains(host, Refusal(host, "erp_dev", reset: true), StringComparison.Ordinal);
        Assert.Contains(host, Refusal(host, "erp_dev", reset: false), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Host=localhost;Username=erp_dev")] // no database named
    [InlineData("Database=erp_dev")] // no host named
    public void Reset_is_refused_when_the_target_is_not_spelled_out(string? connectionString) =>
        Assert.NotNull(DevelopmentDatabase.Refusal(connectionString, reset: true));

    private static string? Refusal(string host, string database, bool reset) =>
        DevelopmentDatabase.Refusal($"Host={host};Database={database};Username=erp;Password=x", reset);
}
