using System.ComponentModel.DataAnnotations;

namespace Catalog.Bll.Dtos;

public record ProductDto(int Id, string Sku, string Name, decimal Price, int AvailableStock, int CategoryId, string? CategoryName, string? BrandName);

public record ProductDetailsDto(int Id, string Sku, string Name, decimal Price, int AvailableStock,
    string CategoryName, string? BrandName, string? Description, int? WarrantyMonths, IReadOnlyList<string> Tags);

public record CategoryDto(int Id, string Name, string Slug);
public record CategoryWithProductsDto(int Id, string Name, string Slug, IReadOnlyList<ProductDto> Products);

/// <summary>Прості правила — DataAnnotations; складні (формат SKU, існування категорії) — FluentValidation / сервіс.</summary>
public class CreateProductDto
{
    [Required, StringLength(50)] public string Sku { get; set; } = "";
    [Required, StringLength(200)] public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public int CategoryId { get; set; }
    public int? BrandId { get; set; }
    [Range(0, 100_000)] public int InitialStock { get; set; }
}

public class UpdateProductDto
{
    [Required, StringLength(200)] public string Name { get; set; } = "";
    public decimal Price { get; set; }
}

public class StockChangeDto
{
    [Range(1, 10_000)] public int Quantity { get; set; }
}

/// <summary>Параметри колекції: page з 1, pageSize ≤ 100, фільтри, sortBy ∈ {name, price, createdAt}, sortDir ∈ {asc, desc}.</summary>
public record ProductQuery(
    int Page = 1, int PageSize = 10, string? Search = null, int? CategoryId = null,
    decimal? MinPrice = null, decimal? MaxPrice = null, bool? InStock = null,
    string SortBy = "name", string SortDir = "asc")
{
    public const int MaxPageSize = 100;
    public int EffectivePageSize => Math.Clamp(PageSize, 1, MaxPageSize);
    public int EffectivePage => Math.Max(Page, 1);
}

public record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
    public bool HasPrevious => Page > 1;
}
