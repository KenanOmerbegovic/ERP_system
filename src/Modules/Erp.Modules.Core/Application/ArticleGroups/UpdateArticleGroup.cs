using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Core.Application.Common;
using Erp.SharedKernel.Domain;
using Erp.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Application.ArticleGroups;

public sealed record UpdateArticleGroup(CompanyId CompanyId, Guid ArticleGroupId, string Code, string Name, bool IsActive)
    : IArticleGroupFields;

internal sealed class UpdateArticleGroupValidator : AbstractValidator<UpdateArticleGroup>
{
    public UpdateArticleGroupValidator()
    {
        Include(new ArticleGroupFieldsValidator());
    }
}

public sealed class UpdateArticleGroupHandler(ICoreDbContext db, IValidator<UpdateArticleGroup> validator)
{
    public async Task<Result> HandleAsync(UpdateArticleGroup command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToValidationError();
        }

        var group = await db.ArticleGroups.FirstOrDefaultAsync(
            g => g.CompanyId == command.CompanyId && g.Id == command.ArticleGroupId,
            cancellationToken);
        if (group is null)
        {
            return CoreErrors.ArticleGroupNotFound;
        }

        var code = command.Code.Trim();
        if (await db.ArticleGroups.AnyAsync(
                g => g.CompanyId == command.CompanyId && g.Code == code && g.Id != command.ArticleGroupId,
                cancellationToken))
        {
            return CoreErrors.DuplicateArticleGroupCode;
        }

        group.Update(code, command.Name, command.IsActive);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
