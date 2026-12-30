using System.Text.Json;
using Erp.Messaging.Outbox;
using Erp.Modules.Core.Application;
using Erp.Modules.Core.Application.ArticleGroups;
using Erp.Modules.Core.Application.Articles;
using Erp.Modules.Core.Contracts.Articles;
using Erp.Modules.Core.Domain.Articles;
using Erp.Modules.Core.Tests.TestSupport;
using Erp.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Tests.Application;

/// <summary>FR-MD-05: article groups, and the group every article belongs to.</summary>
public sealed class ArticleGroupTests : IDisposable
{
    private readonly CoreTestDatabase _database = new();
    private readonly CoreHandlers _handlers;

    public ArticleGroupTests()
    {
        _handlers = new CoreHandlers(_database.Db);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task FR_MD_05_create_saves_group_in_company()
    {
        var companyId = await _handlers.ACompanyAsync();

        var result = await _handlers.CreateArticleGroup.HandleAsync(
            new CreateArticleGroup(companyId, " ALAT ", " Alati ", IsActive: true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var group = await _database.Query().ArticleGroups.SingleAsync();
        Assert.Equal((companyId, "ALAT", "Alati", true), (group.CompanyId, group.Code, group.Name, group.IsActive));
    }

    [Fact]
    public async Task Create_validates_input()
    {
        var companyId = await _handlers.ACompanyAsync();

        var result = await _handlers.CreateArticleGroup.HandleAsync(
            new CreateArticleGroup(companyId, new string('x', 51), "", IsActive: true), CancellationToken.None);

        ResultAssert.FailsValidation(result, "Code", "MaximumLengthValidator");
        ResultAssert.FailsValidation(result, "Name", "NotEmptyValidator");
    }

    [Fact]
    public async Task Create_in_unknown_company_is_not_found()
    {
        var result = await _handlers.CreateArticleGroup.HandleAsync(
            new CreateArticleGroup(CompanyId.New(), "ALAT", "Alati", IsActive: true), CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.CompanyNotFound);
    }

    [Fact]
    public async Task Code_is_unique_within_a_company_only()
    {
        var companyId = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var otherId = await _handlers.ACompanyAsync(taxId: "4200000000002");
        await _handlers.AGroupAsync(companyId, code: "ALAT");

        ResultAssert.Fails(
            await _handlers.CreateArticleGroup.HandleAsync(new CreateArticleGroup(companyId, "ALAT", "Drugi", IsActive: true), CancellationToken.None),
            CoreErrors.DuplicateArticleGroupCode);
        Assert.True((await _handlers.CreateArticleGroup.HandleAsync(
            new CreateArticleGroup(otherId, "ALAT", "Alati", IsActive: true), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task FR_MD_05_update_changes_fields()
    {
        var companyId = await _handlers.ACompanyAsync();
        var groupId = await _handlers.AGroupAsync(companyId);

        var result = await _handlers.UpdateArticleGroup.HandleAsync(
            new UpdateArticleGroup(companyId, groupId, "KANC", "Kancelarija", IsActive: false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var group = await _database.Query().ArticleGroups.SingleAsync();
        Assert.Equal(("KANC", "Kancelarija", false), (group.Code, group.Name, group.IsActive));
    }

    [Fact]
    public async Task Update_rejects_code_of_another_group()
    {
        var companyId = await _handlers.ACompanyAsync();
        await _handlers.AGroupAsync(companyId, code: "ALAT");
        var secondId = await _handlers.AGroupAsync(companyId, code: "KANC");

        var result = await _handlers.UpdateArticleGroup.HandleAsync(
            new UpdateArticleGroup(companyId, secondId, "ALAT", "Kancelarija", IsActive: true), CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.DuplicateArticleGroupCode);
    }

    [Fact]
    public async Task Update_cannot_reach_group_of_another_company()
    {
        var owner = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var other = await _handlers.ACompanyAsync(taxId: "4200000000002");
        var groupId = await _handlers.AGroupAsync(owner);

        var result = await _handlers.UpdateArticleGroup.HandleAsync(
            new UpdateArticleGroup(other, groupId, "ALAT", "Alati", IsActive: true), CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.ArticleGroupNotFound);
    }

    [Fact]
    public async Task Update_validates_input()
    {
        var companyId = await _handlers.ACompanyAsync();
        var groupId = await _handlers.AGroupAsync(companyId);

        var result = await _handlers.UpdateArticleGroup.HandleAsync(
            new UpdateArticleGroup(companyId, groupId, "", "Alati", IsActive: true), CancellationToken.None);

        ResultAssert.FailsValidation(result, "Code", "NotEmptyValidator");
    }

    [Fact]
    public async Task List_returns_only_groups_of_the_company_ordered_by_code()
    {
        var companyId = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var otherId = await _handlers.ACompanyAsync(taxId: "4200000000002");
        await _handlers.AGroupAsync(companyId, code: "KANC");
        await _handlers.AGroupAsync(companyId, code: "ALAT");
        await _handlers.AGroupAsync(otherId, code: "HRANA");

        var result = await _handlers.ListArticleGroups.HandleAsync(new ListArticleGroups(companyId), CancellationToken.None);

        Assert.Equal(["ALAT", "KANC"], result.Value.Select(group => group.Code));
    }

    [Fact]
    public async Task List_of_unknown_company_is_not_found()
    {
        var result = await _handlers.ListArticleGroups.HandleAsync(new ListArticleGroups(CompanyId.New()), CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.CompanyNotFound);
    }

    [Fact]
    public async Task FR_MD_05_article_keeps_its_group_and_events_and_list_carry_it()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);
        var first = await _handlers.AGroupAsync(companyId, code: "ALAT");
        var second = await _handlers.AGroupAsync(companyId, code: "KANC");

        var created = await _handlers.CreateArticle.HandleAsync(Create(companyId, unitId, first), CancellationToken.None);
        Assert.True((await _handlers.UpdateArticle.HandleAsync(Update(companyId, created.Value, unitId, second), CancellationToken.None)).IsSuccess);

        var article = Assert.Single((await _handlers.ListArticles.HandleAsync(new ListArticles(companyId, null, 1, 50), CancellationToken.None)).Value.Items);
        Assert.Equal(second, article.ArticleGroupId);
        Assert.Equal(first, (await EventAsync<ArticleCreated>()).ArticleGroupId);
        Assert.Equal(second, (await EventAsync<ArticleUpdated>()).ArticleGroupId);
    }

    [Fact]
    public async Task FR_MD_05_article_cannot_use_a_group_of_another_company()
    {
        var companyId = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var otherId = await _handlers.ACompanyAsync(taxId: "4200000000002");
        var unitId = await _handlers.AUnitAsync(companyId);
        var foreignGroupId = await _handlers.AGroupAsync(otherId);
        var articleId = await _handlers.AnArticleAsync(companyId, unitId, code: "A002");

        ResultAssert.Fails(
            await _handlers.CreateArticle.HandleAsync(Create(companyId, unitId, foreignGroupId), CancellationToken.None), CoreErrors.ArticleGroupOfArticleNotFound);
        ResultAssert.Fails(
            await _handlers.UpdateArticle.HandleAsync(Update(companyId, articleId, unitId, foreignGroupId), CancellationToken.None), CoreErrors.ArticleGroupOfArticleNotFound);
    }

    [Fact]
    public async Task FR_MD_05_inactive_group_takes_no_new_articles_but_keeps_its_own()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);
        var retired = await _handlers.AGroupAsync(companyId, code: "STARO");
        var active = await _handlers.AGroupAsync(companyId, code: "ALAT");
        var inside = await _handlers.CreateArticle.HandleAsync(Create(companyId, unitId, retired, "A001"), CancellationToken.None);
        var outside = await _handlers.CreateArticle.HandleAsync(Create(companyId, unitId, active, "A002"), CancellationToken.None);
        await _handlers.UpdateArticleGroup.HandleAsync(new UpdateArticleGroup(companyId, retired, "STARO", "Staro", IsActive: false), CancellationToken.None);

        ResultAssert.Fails(
            await _handlers.CreateArticle.HandleAsync(Create(companyId, unitId, retired, "A003"), CancellationToken.None), CoreErrors.ArticleGroupInactive);
        ResultAssert.Fails(
            await _handlers.UpdateArticle.HandleAsync(Update(companyId, outside.Value, unitId, retired, "A002"), CancellationToken.None), CoreErrors.ArticleGroupInactive);
        Assert.True((await _handlers.UpdateArticle.HandleAsync(Update(companyId, inside.Value, unitId, retired, "A001"), CancellationToken.None)).IsSuccess);
    }

    /// <summary>Events already waiting in an outbox when the group was introduced have no such property.</summary>
    [Fact]
    public void Events_published_before_groups_existed_can_still_be_read()
    {
        const string content = """
            {"id":"0190a000-0000-7000-8000-000000000001","occurredAt":"2026-12-01T00:00:00+00:00","companyId":"0190a000-0000-7000-8000-000000000002",
             "articleId":"0190a000-0000-7000-8000-000000000003","code":"A001","name":"Vijak","kind":0,"tracking":0,
             "unitOfMeasureId":"0190a000-0000-7000-8000-000000000004","isActive":true,"defaultVatCode":"PDV17"}
            """;

        var created = JsonSerializer.Deserialize<ArticleCreated>(content, JsonSerializerOptions.Web)!;

        Assert.Equal("PDV17", created.DefaultVatCode);
        Assert.Null(created.ArticleGroupId);
    }

    private static CreateArticle Create(CompanyId companyId, Guid unitId, Guid groupId, string code = "A001") =>
        new(companyId, code, "Vijak", ArticleType.Goods, TrackingType.None, unitId, groupId, DefaultVatCode: null, IsActive: true);

    private static UpdateArticle Update(CompanyId companyId, Guid articleId, Guid unitId, Guid groupId, string code = "A001") =>
        new(companyId, articleId, code, "Vijak", ArticleType.Goods, unitId, groupId, DefaultVatCode: null, IsActive: true);

    private async Task<TEvent> EventAsync<TEvent>()
    {
        var name = typeof(TEvent).FullName;
        var message = await _database.Query().Set<OutboxMessage>().SingleAsync(message => message.Type == name);
        return JsonSerializer.Deserialize<TEvent>(message.Content, JsonSerializerOptions.Web)!;
    }
}
