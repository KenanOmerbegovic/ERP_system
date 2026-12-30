using Erp.Modules.Core.Application.ArticleGroups;
using Erp.Modules.Core.Contracts;
using Erp.Modules.Core.Contracts.ArticleGroups;
using Erp.Modules.Core.Contracts.Common;
using Erp.Modules.Identity.Contracts.Authorization;
using Erp.SharedKernel.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Erp.Modules.Core.Endpoints;

internal static class ArticleGroupEndpoints
{
    public static void MapArticleGroupEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/companies/{companyId:guid}/article-groups").WithTags("Article groups");

        // Whoever may see articles may see the groups they are in; only changing groups needs its own permission.
        group.MapGet("/", async (Guid companyId, ListArticleGroupsHandler handler, CancellationToken cancellationToken) =>
            HttpResults.Ok(await handler.HandleAsync(new ListArticleGroups(new CompanyId(companyId)), cancellationToken)))
            .WithName("ListArticleGroups")
            .RequireAuthorization(PermissionPolicy.For(CorePermissions.ArticlesRead))
            .Produces<IReadOnlyList<ArticleGroupResponse>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/", async (
            Guid companyId,
            ArticleGroupRequest request,
            CreateArticleGroupHandler handler,
            CancellationToken cancellationToken) =>
            HttpResults.Created(await handler.HandleAsync(
                new CreateArticleGroup(new CompanyId(companyId), request.Code, request.Name, request.IsActive),
                cancellationToken)))
            .WithName("CreateArticleGroup")
            .RequireAuthorization(PermissionPolicy.For(CorePermissions.ArticleGroupsManage))
            .Produces<CreatedResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPut("/{articleGroupId:guid}", async (
            Guid companyId,
            Guid articleGroupId,
            ArticleGroupRequest request,
            UpdateArticleGroupHandler handler,
            CancellationToken cancellationToken) =>
            HttpResults.NoContent(await handler.HandleAsync(
                new UpdateArticleGroup(new CompanyId(companyId), articleGroupId, request.Code, request.Name, request.IsActive),
                cancellationToken)))
            .WithName("UpdateArticleGroup")
            .RequireAuthorization(PermissionPolicy.For(CorePermissions.ArticleGroupsManage))
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
