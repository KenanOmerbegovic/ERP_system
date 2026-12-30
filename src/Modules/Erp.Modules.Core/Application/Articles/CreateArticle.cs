using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Core.Application.Common;
using Erp.Modules.Core.Domain.Articles;
using Erp.SharedKernel.Domain;
using Erp.SharedKernel.Results;
using Erp.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Application.Articles;

public sealed record CreateArticle(
    CompanyId CompanyId,
    string Code,
    string Name,
    ArticleType Type,
    TrackingType TrackingType,
    Guid UnitOfMeasureId,
    Guid ArticleGroupId,
    string? DefaultVatCode,
    bool IsActive) : IArticleFields;

internal sealed class CreateArticleValidator : AbstractValidator<CreateArticle>
{
    public CreateArticleValidator()
    {
        Include(new ArticleFieldsValidator());
        RuleFor(x => x.TrackingType).IsInEnum();
        RuleFor(x => x.TrackingType)
            .Equal(TrackingType.None)
            .When(x => x.Type == ArticleType.Service)
            .WithErrorCode(CoreErrors.ServiceCannotBeTracked.Code)
            .WithMessage(CoreErrors.ServiceCannotBeTracked.Message);
    }
}

public sealed class CreateArticleHandler(ICoreDbContext db, IValidator<CreateArticle> validator, IClock clock)
{
    public async Task<Result<Guid>> HandleAsync(CreateArticle command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToValidationError();
        }

        if (!await db.CompanyExistsAsync(command.CompanyId, cancellationToken))
        {
            return CoreErrors.CompanyNotFound;
        }

        if (!await db.UnitsOfMeasure.AnyAsync(
                u => u.CompanyId == command.CompanyId && u.Id == command.UnitOfMeasureId,
                cancellationToken))
        {
            return CoreErrors.ArticleUnitOfMeasureNotFound;
        }

        var group = await db.ArticleGroups.AsNoTracking().FirstOrDefaultAsync(
            g => g.CompanyId == command.CompanyId && g.Id == command.ArticleGroupId,
            cancellationToken);
        if (group is null)
        {
            return CoreErrors.ArticleGroupOfArticleNotFound;
        }

        if (!group.IsActive)
        {
            return CoreErrors.ArticleGroupInactive;
        }

        if (!await db.VatCodeExistsAsync(command.CompanyId, command.DefaultVatCode, cancellationToken))
        {
            return CoreErrors.ArticleVatCodeNotFound;
        }

        var code = command.Code.Trim();
        if (await db.Articles.AnyAsync(a => a.CompanyId == command.CompanyId && a.Code == code, cancellationToken))
        {
            return CoreErrors.DuplicateArticleCode;
        }

        var article = Article.Create(
            command.CompanyId, code, command.Name, command.Type, command.TrackingType, command.UnitOfMeasureId, command.ArticleGroupId, command.DefaultVatCode, command.IsActive);
        db.Articles.Add(article);
        db.AddIntegrationEvent(article.ToCreatedEvent(clock.UtcNow));
        await db.SaveChangesAsync(cancellationToken);
        return article.Id;
    }
}
