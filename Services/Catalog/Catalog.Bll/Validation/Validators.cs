using Catalog.Bll.Dtos;
using FluentValidation;

namespace Catalog.Bll.Validation;

public class CreateProductDtoValidator : AbstractValidator<CreateProductDto>
{
    public CreateProductDtoValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().Matches("^[A-Z0-9-]+$").WithMessage("SKU: лише великі латинські літери, цифри та '-'");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Price).GreaterThan(0).LessThan(10_000_000);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.BrandId).GreaterThan(0).When(x => x.BrandId is not null);
    }
}

public class UpdateProductDtoValidator : AbstractValidator<UpdateProductDto>
{
    public UpdateProductDtoValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Price).GreaterThan(0).LessThan(10_000_000);
    }
}

public class ProductQueryValidator : AbstractValidator<ProductQuery>
{
    private static readonly string[] SortFields = ["name", "price", "createdat"];

    public ProductQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, ProductQuery.MaxPageSize);
        RuleFor(x => x.SortBy).Must(s => SortFields.Contains(s.ToLowerInvariant())).WithMessage("sortBy: name | price | createdAt");
        RuleFor(x => x.SortDir).Must(s => s is "asc" or "desc").WithMessage("sortDir: asc | desc");
        RuleFor(x => x).Must(x => x.MinPrice is null || x.MaxPrice is null || x.MinPrice <= x.MaxPrice)
            .WithName("MinPrice").WithMessage("minPrice не може перевищувати maxPrice");
    }
}
