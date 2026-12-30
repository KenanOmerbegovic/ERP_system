using Erp.Modules.Core.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Erp.Integration.Tests;

/// <summary>FR-MD-05: upgrading a database that already has articles. Needs Docker running.</summary>
public sealed class ArticleGroupMigrationTests : IAsyncLifetime
{
    private const string Before = "AddVatRatesAndArticleVatCode";

    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task FR_MD_05_existing_articles_move_into_their_companys_default_group()
    {
        // Same options as CoreModule.
        await using var db = new CoreDbContext(new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(_database.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Before);
        await ExecuteAsync(
            """
            INSERT INTO core.companies (id, company_id, name, tax_id, address, postal_code, city)
            SELECT ('00000000-0000-0000-0000-00000000000' || n)::uuid, ('00000000-0000-0000-0000-00000000000' || n)::uuid, 'Firma ' || n, '420000000000' || n, 'Titova 1', '71000', 'Sarajevo' FROM generate_series(1, 3) n;
            INSERT INTO core.units_of_measure (id, company_id, code, name) SELECT id, id, 'kom', 'Komad' FROM core.companies;
            INSERT INTO core.articles (id, company_id, code, name, type, tracking_type, unit_of_measure_id, is_active)
            SELECT gen_random_uuid(), c.id, 'A' || n, 'Artikal', 'Goods', 'None', c.id, TRUE
            FROM core.companies c CROSS JOIN generate_series(1, 2) n WHERE c.name <> 'Firma 3';
            """);

        await migrator.MigrateAsync();

        var groups = await db.ArticleGroups.AsNoTracking().ToListAsync();
        Assert.Equal(2, groups.Count); // the third company has no articles, so it gets no group
        Assert.All(groups, group => Assert.Equal(("OSTALO", "Ostalo", true), (group.Code, group.Name, group.IsActive)));
        var articles = await db.Articles.AsNoTracking().ToListAsync();
        Assert.Equal(4, articles.Count);
        Assert.All(articles, article => Assert.Equal(article.CompanyId, groups.Single(group => group.Id == article.ArticleGroupId).CompanyId));

        var missing = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("UPDATE core.articles SET article_group_id = NULL"));
        Assert.Equal(PostgresErrorCodes.NotNullViolation, missing.SqlState);

        await migrator.MigrateAsync(Before); // Down
        await migrator.MigrateAsync();
        Assert.Equal(4, await db.Articles.CountAsync());
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
