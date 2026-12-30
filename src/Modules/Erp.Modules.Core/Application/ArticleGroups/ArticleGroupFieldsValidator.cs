using Erp.Modules.Core.Domain;
using FluentValidation;

namespace Erp.Modules.Core.Application.ArticleGroups;

public interface IArticleGroupFields
{
    string Code { get; }

    string Name { get; }

    bool IsActive { get; }
}

internal sealed class ArticleGroupFieldsValidator : AbstractValidator<IArticleGroupFields>
{
    public ArticleGroupFieldsValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(FieldLengths.Code);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(FieldLengths.Name);
    }
}
