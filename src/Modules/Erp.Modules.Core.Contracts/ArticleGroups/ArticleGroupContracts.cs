namespace Erp.Modules.Core.Contracts.ArticleGroups;

/// <summary>Body of create and update requests.</summary>
public sealed record ArticleGroupRequest(string Code, string Name, bool IsActive);

public sealed record ArticleGroupResponse(Guid Id, string Code, string Name, bool IsActive);
