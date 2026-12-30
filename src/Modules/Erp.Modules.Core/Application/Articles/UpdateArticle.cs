using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Core.Application.Common;
using Erp.Modules.Core.Domain.Articles;
using Erp.SharedKernel.Domain;
using Erp.SharedKernel.Results;
using Erp.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Application.Articles;

public sealed record UpdateArticle(
    CompanyId CompanyId,
    Guid ArticleId,
    string Code,
    string Name,
    ArticleType Type,
    Guid UnitOfMeasureId,
    Guid ArticleGroupId,
    string? DefaultVatCode,
    bool IsActive) : IArticleFields;

internal sealed class UpdateArticleValidator : AbstractValidator<UpdateArticle>
{
    public UpdateArticleValidator()
    {
        Include(new ArticleFieldsValidator());
    }
}

public sealed class UpdateArticleHandler(ICoreDbContext db, IValidator<UpdateArticle> validator, IClock clock)
{
    public async Task<Result> HandleAsync(UpdateArticle command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToValidationError();
        }

        var article = await db.Articles.FirstOrDefaultAsync(
            a => a.CompanyId == command.CompanyId && a.Id == command.ArticleId,
            cancellationToken);
        if (article is null)
        {
            return CoreErrors.ArticleNotFound;
        }

        if (command.Type == ArticleType.Service && article.TrackingType != TrackingType.None)
        {
            return CoreErrors.ServiceCannotBeTracked;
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

        // An article may stay in a group that was deactivated later.
        if (!group.IsActive && article.ArticleGroupId != group.Id)
        {
            return CoreErrors.ArticleGroupInactive;
        }

        if (!await db.VatCodeExistsAsync(command.CompanyId, command.DefaultVatCode, cancellationToken))
        {
            return CoreErrors.ArticleVatCodeNotFound;
        }

        var code = command.Code.Trim();
        if (await db.Articles.AnyAsync(
                a => a.CompanyId == command.CompanyId && a.Code == code && a.Id != command.ArticleId,
                cancellationToken))
        {
            return CoreErrors.DuplicateArticleCode;
        }

        article.Update(code, command.Name, command.Type, command.UnitOfMeasureId, command.ArticleGroupId, command.DefaultVatCode, command.IsActive);
        db.AddIntegrationEvent(article.ToUpdatedEvent(clock.UtcNow));
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
