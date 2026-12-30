using Erp.Modules.Core.Application;
using Erp.Modules.Core.Application.Articles;
using Erp.Modules.Core.Contracts.Articles;
using Erp.Modules.Core.Domain.Articles;
using Erp.Modules.Core.Tests.TestSupport;
using Erp.SharedKernel.Domain;
using System.Text.Json;
using Erp.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Tests.Application;

public sealed class ArticleTests : IDisposable
{
    private readonly CoreTestDatabase _database = new();
    private readonly CoreHandlers _handlers;

    public ArticleTests()
    {
        _handlers = new CoreHandlers(_database.Db);
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Create_saves_article_with_unit()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);

        var result = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, " A001 ", "Vijak M8", ArticleType.Goods, TrackingType.None, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var article = await _database.Query().Articles.SingleAsync();
        Assert.Equal(companyId, article.CompanyId);
        Assert.Equal("A001", article.Code);
        Assert.Equal(ArticleType.Goods, article.Type);
        Assert.Equal(unitId, article.UnitOfMeasureId);
        Assert.True(article.IsActive);
    }

    [Fact]
    public async Task Create_rejects_unit_of_another_company()
    {
        var companyId = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var otherId = await _handlers.ACompanyAsync(taxId: "4200000000002");
        var foreignUnitId = await _handlers.AUnitAsync(otherId);

        var result = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, "A001", "Vijak", ArticleType.Goods, TrackingType.None, foreignUnitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.ArticleUnitOfMeasureNotFound);
    }

    [Fact]
    public async Task Create_validates_input()
    {
        var companyId = await _handlers.ACompanyAsync();

        var result = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, "", "", (ArticleType)99, TrackingType.None, Guid.Empty, Guid.Empty, DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.FailsValidation(result, "Code", "NotEmptyValidator");
        ResultAssert.FailsValidation(result, "Name", "NotEmptyValidator");
        ResultAssert.FailsValidation(result, "Type", "EnumValidator");
        ResultAssert.FailsValidation(result, "UnitOfMeasureId", "NotEmptyValidator");
        ResultAssert.FailsValidation(result, "ArticleGroupId", "NotEmptyValidator");
    }

    [Fact]
    public async Task Create_in_unknown_company_is_not_found()
    {
        var result = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(CompanyId.New(), "A001", "Vijak", ArticleType.Goods, TrackingType.None, Guid.NewGuid(), Guid.NewGuid(), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.CompanyNotFound);
    }

    [Fact]
    public async Task Create_rejects_duplicate_code_in_same_company()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);
        await _handlers.AnArticleAsync(companyId, unitId, code: "A001");

        var result = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, "A001", "Drugi", ArticleType.Service, TrackingType.None, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.DuplicateArticleCode);
    }

    [Fact]
    public async Task Update_changes_fields()
    {
        var companyId = await _handlers.ACompanyAsync();
        var komId = await _handlers.AUnitAsync(companyId, code: "kom");
        var hId = await _handlers.AUnitAsync(companyId, code: "h", name: "Sat");
        var articleId = await _handlers.AnArticleAsync(companyId, komId);

        var result = await _handlers.UpdateArticle.HandleAsync(
            new UpdateArticle(companyId, articleId, "U001", "Montaža", ArticleType.Service, hId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: false),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        var article = await _database.Query().Articles.SingleAsync();
        Assert.Equal("U001", article.Code);
        Assert.Equal("Montaža", article.Name);
        Assert.Equal(ArticleType.Service, article.Type);
        Assert.Equal(hId, article.UnitOfMeasureId);
        Assert.False(article.IsActive);
    }

    [Fact]
    public async Task Update_rejects_unit_of_another_company()
    {
        var companyId = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var otherId = await _handlers.ACompanyAsync(taxId: "4200000000002");
        var unitId = await _handlers.AUnitAsync(companyId);
        var foreignUnitId = await _handlers.AUnitAsync(otherId);
        var articleId = await _handlers.AnArticleAsync(companyId, unitId);

        var result = await _handlers.UpdateArticle.HandleAsync(
            new UpdateArticle(companyId, articleId, "A001", "Artikal", ArticleType.Goods, foreignUnitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.ArticleUnitOfMeasureNotFound);
    }

    [Fact]
    public async Task Update_rejects_code_of_another_article()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);
        await _handlers.AnArticleAsync(companyId, unitId, code: "A001");
        var secondId = await _handlers.AnArticleAsync(companyId, unitId, code: "A002");

        var result = await _handlers.UpdateArticle.HandleAsync(
            new UpdateArticle(companyId, secondId, "A001", "Artikal", ArticleType.Goods, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.DuplicateArticleCode);
    }

    [Fact]
    public async Task Update_cannot_reach_article_of_another_company()
    {
        var owner = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var other = await _handlers.ACompanyAsync(taxId: "4200000000002");
        var ownerUnit = await _handlers.AUnitAsync(owner);
        var otherUnit = await _handlers.AUnitAsync(other);
        var articleId = await _handlers.AnArticleAsync(owner, ownerUnit);

        var result = await _handlers.UpdateArticle.HandleAsync(
            new UpdateArticle(other, articleId, "A001", "Artikal", ArticleType.Goods, otherUnit, await _handlers.AGroupAsync(other), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.ArticleNotFound);
    }

    [Fact]
    public async Task Update_validates_input()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);
        var articleId = await _handlers.AnArticleAsync(companyId, unitId);

        var result = await _handlers.UpdateArticle.HandleAsync(
            new UpdateArticle(companyId, articleId, "A001", new string('x', 201), ArticleType.Goods, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.FailsValidation(result, "Name", "MaximumLengthValidator");
    }

    [Fact]
    public async Task List_returns_company_articles_with_search_and_paging()
    {
        var companyId = await _handlers.ACompanyAsync(taxId: "4200000000001");
        var otherId = await _handlers.ACompanyAsync(taxId: "4200000000002");
        var unitId = await _handlers.AUnitAsync(companyId);
        var otherUnitId = await _handlers.AUnitAsync(otherId);
        await _handlers.AnArticleAsync(companyId, unitId, code: "A003", name: "Vijak M10");
        await _handlers.AnArticleAsync(companyId, unitId, code: "A001", name: "Vijak M8");
        await _handlers.AnArticleAsync(companyId, unitId, code: "A002", name: "Matica M8");
        await _handlers.AnArticleAsync(otherId, otherUnitId, code: "A000", name: "Vijak tuđi");

        var result = await _handlers.ListArticles.HandleAsync(
            new ListArticles(companyId, "VIJAK", Page: 1, PageSize: 1),
            CancellationToken.None);

        var article = Assert.Single(result.Value.Items);
        Assert.Equal("A001", article.Code);
        Assert.Equal(ArticleKind.Goods, article.Type);
        Assert.Equal(2, result.Value.TotalCount);
    }

    [Fact]
    public async Task List_of_unknown_company_is_not_found()
    {
        var result = await _handlers.ListArticles.HandleAsync(
            new ListArticles(CompanyId.New(), null, 1, 50),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.CompanyNotFound);
    }

    [Fact]
    public async Task Create_saves_tracking_type_and_publishes_ArticleCreated()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);

        var result = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, "A001", "Laptop", ArticleType.Goods, TrackingType.Serial, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(TrackingType.Serial, (await _database.Query().Articles.SingleAsync()).TrackingType);
        var created = Assert.Single((await OutboxEventsAsync()).OfType<ArticleCreated>());
        Assert.Equal(result.Value, created.ArticleId);
        Assert.Equal(companyId.Value, created.CompanyId);
        Assert.Equal(ArticleTracking.Serial, created.Tracking);
        Assert.Equal(ArticleKind.Goods, created.Kind);
        Assert.Equal(unitId, created.UnitOfMeasureId);
    }

    [Theory]
    [InlineData(TrackingType.Lot)]
    [InlineData(TrackingType.Serial)]
    public async Task Create_rejects_tracked_service(TrackingType tracking)
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);

        var result = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, "U001", "Montaža", ArticleType.Service, tracking, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.FailsValidation(result, "TrackingType", CoreErrors.ServiceCannotBeTracked.Code);
    }

    [Fact]
    public async Task Update_keeps_tracking_type_and_publishes_ArticleUpdated()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);
        var created = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, "A001", "Brašno", ArticleType.Goods, TrackingType.Lot, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        var result = await _handlers.UpdateArticle.HandleAsync(
            new UpdateArticle(companyId, created.Value, "A001", "Brašno T-500", ArticleType.Goods, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: false),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(TrackingType.Lot, (await _database.Query().Articles.SingleAsync()).TrackingType);
        var updated = Assert.IsType<ArticleUpdated>((await OutboxEventsAsync())[^1]);
        Assert.Equal("Brašno T-500", updated.Name);
        Assert.Equal(ArticleTracking.Lot, updated.Tracking);
        Assert.False(updated.IsActive);
    }

    [Fact]
    public async Task Update_rejects_turning_tracked_article_into_service()
    {
        var companyId = await _handlers.ACompanyAsync();
        var unitId = await _handlers.AUnitAsync(companyId);
        var created = await _handlers.CreateArticle.HandleAsync(
            new CreateArticle(companyId, "A001", "Brašno", ArticleType.Goods, TrackingType.Lot, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        var result = await _handlers.UpdateArticle.HandleAsync(
            new UpdateArticle(companyId, created.Value, "A001", "Brašno", ArticleType.Service, unitId, await _handlers.AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);

        ResultAssert.Fails(result, CoreErrors.ServiceCannotBeTracked);
    }

    private async Task<IReadOnlyList<object>> OutboxEventsAsync() =>
        (await _database.Query().Set<OutboxMessage>().OrderBy(message => message.OccurredAt).ThenBy(message => message.Id).ToListAsync())
            .Select(message => JsonSerializer.Deserialize(message.Content, typeof(ArticleCreated).Assembly.GetType(message.Type)!, JsonSerializerOptions.Web)!)
            .ToList();
}
