using Erp.SharedKernel.Domain;

namespace Erp.Modules.Core.Domain.ArticleGroups;

/// <summary>What articles are reported by, e.g. gross margin per group. A flat list; every article is in exactly one group.</summary>
public sealed class ArticleGroup : AggregateRoot<Guid>
{
    private ArticleGroup(Guid id, CompanyId companyId, string code, string name, bool isActive)
        : base(id, companyId)
    {
        Update(code, name, isActive);
    }

    private ArticleGroup()
    {
    }

    /// <summary>Unique per company.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>An inactive group keeps its articles but takes no new ones.</summary>
    public bool IsActive { get; private set; }

    public static ArticleGroup Create(CompanyId companyId, string code, string name, bool isActive) =>
        new(Guid.CreateVersion7(), companyId, code, name, isActive);

    public void Update(string code, string name, bool isActive)
    {
        Code = Text.Required(code);
        Name = Text.Required(name);
        IsActive = isActive;
    }
}
