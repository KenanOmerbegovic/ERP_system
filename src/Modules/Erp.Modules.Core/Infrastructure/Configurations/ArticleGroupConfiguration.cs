using Erp.Modules.Core.Domain;
using Erp.Modules.Core.Domain.ArticleGroups;
using Erp.Modules.Core.Domain.Companies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Core.Infrastructure.Configurations;

internal sealed class ArticleGroupConfiguration : IEntityTypeConfiguration<ArticleGroup>
{
    public void Configure(EntityTypeBuilder<ArticleGroup> builder)
    {
        builder.HasKey(g => g.Id);
        builder.HasOne<Company>().WithMany().HasForeignKey(g => g.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(g => g.Code).HasMaxLength(FieldLengths.Code);
        builder.Property(g => g.Name).HasMaxLength(FieldLengths.Name);
        builder.HasIndex(g => new { g.CompanyId, g.Code }).IsUnique();
        builder.Ignore(g => g.DomainEvents);
    }
}
