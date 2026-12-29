using Erp.Modules.Core;
using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Core.Infrastructure;
using Erp.Modules.Identity;
using Erp.Modules.Identity.Infrastructure;
using Erp.Modules.Purchasing;
using Erp.Modules.Purchasing.Infrastructure;
using Erp.Modules.Sales;
using Erp.Modules.Sales.Infrastructure;
using Erp.Modules.Warehouse;
using Erp.Modules.Warehouse.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Erp.Seeder;

/// <summary>
/// Readies the database before seeding. Only local databases are accepted, and --reset, which deletes data, only
/// touches <see cref="DevelopmentName"/> and databases named as throwaway ones.
/// </summary>
internal static class DevelopmentDatabase
{
    public const string DevelopmentName = "erp_dev";

    /// <summary>Databases in test containers are named with this prefix; "postgres", the usual default, exists on every server.</summary>
    public const string TestNamePrefix = "erp_test_";

    private static readonly string[] LocalHosts = ["localhost", "127.0.0.1", "::1"];

    private const string DropSchemas =
        "DROP SCHEMA IF EXISTS " + CoreDbContext.Schema + " CASCADE; " +
        "DROP SCHEMA IF EXISTS " + IdentityDbContext.Schema + " CASCADE; " +
        "DROP SCHEMA IF EXISTS " + WarehouseDbContext.Schema + " CASCADE; " +
        "DROP SCHEMA IF EXISTS " + PurchasingDbContext.Schema + " CASCADE; " +
        "DROP SCHEMA IF EXISTS " + SalesDbContext.Schema + " CASCADE;";

    /// <summary>Why the seeder must not run against this database, or null. Decided from the connection string, before connecting.</summary>
    public static string? Refusal(string? connectionString, bool reset)
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        if (target.Host is null || !LocalHosts.Contains(target.Host, StringComparer.OrdinalIgnoreCase))
        {
            return $"The seeder only writes to a local database; the connection string points at '{target.Host}'.";
        }

        var resettable = target.Database is { } name
            && (name == DevelopmentName || name.StartsWith(TestNamePrefix, StringComparison.Ordinal));
        return reset && !resettable
            ? $"--reset deletes all data, so it only runs on the local database '{DevelopmentName}' or a test database named " +
              $"'{TestNamePrefix}*'; the connection string points at '{target.Database}' on '{target.Host}'. Nothing was changed."
            : null;
    }

    public static async Task PrepareAsync(IServiceProvider services, string companyTaxId, bool reset, CancellationToken cancellationToken)
    {
        var connectionString = services.GetRequiredService<IConfiguration>().GetConnectionString(CoreModule.ConnectionStringName);
        if (Refusal(connectionString, reset) is { } refusal)
        {
            throw new SeedFailedException(refusal);
        }

        if (reset)
        {
            await using var scope = services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<CoreDbContext>().Database;

            // A database that does not exist yet has nothing to drop; migrating creates it.
            if (await database.GetService<IRelationalDatabaseCreator>().ExistsAsync(cancellationToken))
            {
                await database.ExecuteSqlRawAsync(DropSchemas, cancellationToken);
            }
        }

        await services.MigrateCoreDatabaseAsync(cancellationToken);
        await services.MigrateIdentityDatabaseAsync(cancellationToken);
        await services.MigrateWarehouseDatabaseAsync(cancellationToken);
        await services.MigratePurchasingDatabaseAsync(cancellationToken);
        await services.MigrateSalesDatabaseAsync(cancellationToken);

        await using (var scope = services.CreateAsyncScope())
        {
            var core = scope.ServiceProvider.GetRequiredService<ICoreDbContext>();
            if (await core.Companies.AnyAsync(company => company.TaxId == companyTaxId, cancellationToken))
            {
                throw new SeedFailedException($"The mock company (JIB {companyTaxId}) is already seeded. Run with --reset to start over.");
            }
        }
    }
}
