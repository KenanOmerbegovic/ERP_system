using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Core.Application.Common;
using Erp.Modules.Core.Domain.ArticleGroups;
using Erp.SharedKernel.Domain;
using Erp.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Application.ArticleGroups;

public sealed record CreateArticleGroup(CompanyId CompanyId, string Code, string Name, bool IsActive) : IArticleGroupFields;

internal sealed class CreateArticleGroupValidator : AbstractValidator<CreateArticleGroup>
{
    public CreateArticleGroupValidator()
    {
        Include(new ArticleGroupFieldsValidator());
    }
}

public sealed class CreateArticleGroupHandler(ICoreDbContext db, IValidator<CreateArticleGroup> validator)
{
    public async Task<Result<Guid>> HandleAsync(CreateArticleGroup command, CancellationToken cancellationToken)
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

        var code = command.Code.Trim();
        if (await db.ArticleGroups.AnyAsync(g => g.CompanyId == command.CompanyId && g.Code == code, cancellationToken))
        {
            return CoreErrors.DuplicateArticleGroupCode;
        }

        var group = ArticleGroup.Create(command.CompanyId, code, command.Name, command.IsActive);
        db.ArticleGroups.Add(group);
        await db.SaveChangesAsync(cancellationToken);
        return group.Id;
    }
}
