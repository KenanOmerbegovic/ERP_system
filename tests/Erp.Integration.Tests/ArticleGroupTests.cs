using System.Net;
using System.Net.Http.Json;
using Erp.Integration.Tests.TestSupport;
using Erp.Modules.Core.Contracts;
using Erp.Modules.Core.Contracts.ArticleGroups;
using Erp.Modules.Core.Contracts.Articles;
using Erp.Modules.Core.Contracts.Common;
using Erp.Modules.Core.Contracts.UnitsOfMeasure;
using Erp.Modules.Identity.Contracts.Roles;
using Erp.Modules.Identity.Contracts.Users;

namespace Erp.Integration.Tests;

/// <summary>FR-MD-05 over HTTP.</summary>
[Collection(ApiCollection.Name)]
public sealed class ArticleGroupTests(ApiFactory factory)
{
    [Fact]
    public async Task FR_MD_05_groups_are_managed_and_every_article_belongs_to_one()
    {
        var (admin, companyId, _) = await factory.RegisterCompanyAsync("4200000000851");
        var api = $"/api/companies/{companyId}";
        var unitId = (await (await admin.PostJsonAsync($"{api}/units-of-measure", new UnitOfMeasureRequest("kom", "Komad"))).ReadAsync<CreatedResponse>()).Id;
        var groupId = (await (await admin.PostJsonAsync($"{api}/article-groups", new ArticleGroupRequest("ALAT", "Alati", true))).ReadAsync<CreatedResponse>()).Id;

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostJsonAsync($"{api}/article-groups", new ArticleGroupRequest("ALAT", "Isti", true))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(admin, $"{api}/article-groups/{groupId}", new ArticleGroupRequest("ALAT", "Alati i pribor", true))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(admin, $"{api}/article-groups/{Guid.NewGuid()}", new ArticleGroupRequest("X", "X", true))).StatusCode);
        var group = Assert.Single(await (await admin.GetAsync($"{api}/article-groups")).ReadAsync<List<ArticleGroupResponse>>());
        Assert.Equal(new ArticleGroupResponse(groupId, "ALAT", "Alati i pribor", true), group);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync($"{api}/articles", Article(unitId, Guid.Empty))).StatusCode);
        var unknown = await admin.PostJsonAsync($"{api}/articles", Article(unitId, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Contains("Article.GroupNotFound", await unknown.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.Created, (await admin.PostJsonAsync($"{api}/articles", Article(unitId, groupId))).StatusCode);
        var articles = await (await admin.GetAsync($"{api}/articles")).ReadAsync<PagedResponse<ArticleResponse>>();
        Assert.Equal(groupId, Assert.Single(articles.Items).ArticleGroupId);
    }

    [Fact]
    public async Task FR_MD_05_article_readers_see_groups_but_only_managers_change_them()
    {
        var (admin, companyId, _) = await factory.RegisterCompanyAsync("4200000000852");
        var (stranger, _, _) = await factory.RegisterCompanyAsync("4200000000853");
        var url = $"/api/companies/{companyId}/article-groups";
        var groupId = (await (await admin.PostJsonAsync(url, new ArticleGroupRequest("ALAT", "Alati", true))).ReadAsync<CreatedResponse>()).Id;

        // Writing articles does not include managing their groups.
        var editor = await MemberAsync(admin, companyId, "artikli", [CorePermissions.ArticlesRead, CorePermissions.ArticlesWrite]);
        Assert.Equal(HttpStatusCode.OK, (await editor.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostJsonAsync(url, new ArticleGroupRequest("KANC", "Kancelarija", true))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(editor, $"{url}/{groupId}", new ArticleGroupRequest("KANC", "Kancelarija", true))).StatusCode);

        var manager = await MemberAsync(admin, companyId, "grupe", [CorePermissions.ArticleGroupsManage]);
        Assert.Equal(HttpStatusCode.Created, (await manager.PostJsonAsync(url, new ArticleGroupRequest("KANC", "Kancelarija", true))).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.PostJsonAsync(url, new ArticleGroupRequest("X", "X", true))).StatusCode);
    }

    private static CreateArticleRequest Article(Guid unitId, Guid groupId) =>
        new("A1", "Vijak M8", ArticleKind.Goods, ArticleTracking.None, unitId, groupId, null, true);

    private static Task<HttpResponseMessage> PutAsync<T>(HttpClient client, string url, T body) =>
        client.PutAsync(url, JsonContent.Create(body, options: ApiClient.Json));

    private async Task<HttpClient> MemberAsync(HttpClient admin, Guid companyId, string name, IReadOnlyList<string> permissions)
    {
        var email = $"{name}.4200000000852@firma.ba";
        var role = await (await admin.PostJsonAsync($"/api/companies/{companyId}/roles", new RoleRequest(name, permissions))).ReadAsync<CreatedResponse>();
        await (await admin.PostJsonAsync($"/api/companies/{companyId}/users", new CreateUserRequest(email, name, ApiClient.Password, [role.Id]))).ReadAsync<CreatedResponse>();
        var member = factory.CreateBrowserClient();
        member.SignIn(await member.LoginAsync(email));
        return member;
    }
}
