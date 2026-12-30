using Erp.SharedKernel.Messaging;

namespace Erp.Modules.Core.Contracts.Articles;

/// <summary>An article was created. Modules that keep their own copy of articles (e.g. Warehouse) start from this.</summary>
/// <remarks><see cref="ArticleGroupId"/> is null only in events published before articles had groups.</remarks>
public sealed record ArticleCreated(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid CompanyId,
    Guid ArticleId,
    string Code,
    string Name,
    ArticleKind Kind,
    ArticleTracking Tracking,
    Guid UnitOfMeasureId,
    bool IsActive,
    string? DefaultVatCode = null,
    Guid? ArticleGroupId = null) : IIntegrationEvent;

/// <summary>An article's data changed; it carries the full current state. <see cref="Tracking"/> never changes.</summary>
/// <remarks><see cref="ArticleGroupId"/> is null only in events published before articles had groups.</remarks>
public sealed record ArticleUpdated(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid CompanyId,
    Guid ArticleId,
    string Code,
    string Name,
    ArticleKind Kind,
    ArticleTracking Tracking,
    Guid UnitOfMeasureId,
    bool IsActive,
    string? DefaultVatCode = null,
    Guid? ArticleGroupId = null) : IIntegrationEvent;
