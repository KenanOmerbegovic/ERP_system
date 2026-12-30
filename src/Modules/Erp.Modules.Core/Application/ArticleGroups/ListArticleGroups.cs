using Erp.Modules.Core.Application.Abstractions;
using Erp.Modules.Core.Application.Common;
using Erp.Modules.Core.Contracts.ArticleGroups;
using Erp.SharedKernel.Domain;
using Erp.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Core.Application.ArticleGroups;

/// <summary>All article groups of a company, inactive ones too, ordered by code. Companies have few groups, so this is not paged.</summary>
public sealed record ListArticleGroups(CompanyId CompanyId);

public sealed class ListArticleGroupsHandler(ICoreDbContext db)
{
    public async Task<Result<IReadOnlyList<ArticleGroupResponse>>> HandleAsync(
        ListArticleGroups query,
        CancellationToken cancellationToken)
    {
        if (!await db.CompanyExistsAsync(query.CompanyId, cancellationToken))
        {
            return CoreErrors.CompanyNotFound;
        }

        var groups = await db.ArticleGroups.AsNoTracking()
            .Where(g => g.CompanyId == query.CompanyId)
            .OrderBy(g => g.Code)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<ArticleGroupResponse>>(
            groups.Select(g => new ArticleGroupResponse(g.Id, g.Code, g.Name, g.IsActive)).ToList());
    }
}
