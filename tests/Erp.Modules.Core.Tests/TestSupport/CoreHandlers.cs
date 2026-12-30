using Erp.Modules.Core.Application.ArticleGroups;
using Erp.Modules.Core.Application.Articles;
using Erp.Modules.Core.Application.BusinessPartners;
using Erp.Modules.Core.Application.Companies;
using Erp.Modules.Core.Application.UnitsOfMeasure;
using Erp.Modules.Core.Domain.Articles;
using Erp.Modules.Core.Infrastructure;
using Erp.SharedKernel.Domain;

namespace Erp.Modules.Core.Tests.TestSupport;

/// <summary>Handlers wired to one test database, plus helpers that create prerequisite data through them.</summary>
internal sealed class CoreHandlers(CoreDbContext db)
{
    private static readonly FakeTaxIdentifierRules TaxRules = FakeTaxIdentifierRules.Instance;

    public FakeClock Clock { get; } = new();

    public CreateCompanyHandler CreateCompany => new(db, new CreateCompanyValidator(TaxRules), Clock);

    public UpdateCompanyHandler UpdateCompany => new(db, new UpdateCompanyValidator(TaxRules), Clock);

    public GetCompanyHandler GetCompany { get; } = new(db);

    public CreateBusinessPartnerHandler CreateBusinessPartner => new(db, new CreateBusinessPartnerValidator(TaxRules), TaxRules, Clock);

    public UpdateBusinessPartnerHandler UpdateBusinessPartner => new(db, new UpdateBusinessPartnerValidator(TaxRules), TaxRules, Clock);

    public ListBusinessPartnersHandler ListBusinessPartners { get; } = new(db, new ListBusinessPartnersValidator());

    public CreateUnitOfMeasureHandler CreateUnitOfMeasure { get; } = new(db, new CreateUnitOfMeasureValidator());

    public UpdateUnitOfMeasureHandler UpdateUnitOfMeasure { get; } = new(db, new UpdateUnitOfMeasureValidator());

    public ListUnitsOfMeasureHandler ListUnitsOfMeasure { get; } = new(db);

    public CreateArticleGroupHandler CreateArticleGroup { get; } = new(db, new CreateArticleGroupValidator());

    public UpdateArticleGroupHandler UpdateArticleGroup { get; } = new(db, new UpdateArticleGroupValidator());

    public ListArticleGroupsHandler ListArticleGroups { get; } = new(db);

    public CreateArticleHandler CreateArticle => new(db, new CreateArticleValidator(), Clock);

    public UpdateArticleHandler UpdateArticle => new(db, new UpdateArticleValidator(), Clock);

    public ListArticlesHandler ListArticles { get; } = new(db, new ListArticlesValidator());

    public async Task<CompanyId> ACompanyAsync(string taxId = "4200000000001", string name = "Firma d.o.o.")
    {
        var result = await CreateCompany.HandleAsync(Commands.CreateCompany(taxId: taxId, name: name), CancellationToken.None);
        return result.Value;
    }

    public async Task<Guid> AUnitAsync(CompanyId companyId, string code = "kom", string name = "Komad")
    {
        var result = await CreateUnitOfMeasure.HandleAsync(new CreateUnitOfMeasure(companyId, code, name), CancellationToken.None);
        return result.Value;
    }

    /// <summary>The company's group with this code; created on first use.</summary>
    public async Task<Guid> AGroupAsync(CompanyId companyId, string code = "G01", string name = "Grupa")
    {
        var existing = await ListArticleGroups.HandleAsync(new ListArticleGroups(companyId), CancellationToken.None);
        if (existing.Value.FirstOrDefault(group => group.Code == code) is { } found)
        {
            return found.Id;
        }

        var result = await CreateArticleGroup.HandleAsync(new CreateArticleGroup(companyId, code, name, IsActive: true), CancellationToken.None);
        return result.Value;
    }

    public async Task<Guid> APartnerAsync(CompanyId companyId, string code = "K001", string name = "Kupac d.o.o.")
    {
        var result = await CreateBusinessPartner.HandleAsync(
            Commands.CreateBusinessPartner(companyId, code: code, name: name),
            CancellationToken.None);
        return result.Value;
    }

    public async Task<Guid> AnArticleAsync(CompanyId companyId, Guid unitId, string code = "A001", string name = "Artikal")
    {
        var result = await CreateArticle.HandleAsync(
            new CreateArticle(companyId, code, name, ArticleType.Goods, TrackingType.None, unitId, await AGroupAsync(companyId), DefaultVatCode: null, IsActive: true),
            CancellationToken.None);
        return result.Value;
    }
}
