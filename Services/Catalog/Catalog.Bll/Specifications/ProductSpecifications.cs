using Ardalis.Specification;
using Catalog.Bll.Dtos;
using Catalog.Domain.Entities;

namespace Catalog.Bll.Specifications;

/// <summary>Фільтрація + сортування (лише дозволені поля) + пагінація. Виконується на рівні SQL.</summary>
public sealed class ProductsFilterSpec : Specification<Product>
{
    public ProductsFilterSpec(ProductQuery q, bool paged = true)
    {
        Query.AsNoTracking().Include(p => p.Category).Include(p => p.Brand);

        if (!string.IsNullOrWhiteSpace(q.Search))
            Query.Where(p => p.Name.Contains(q.Search) || p.Sku.Contains(q.Search));
        if (q.CategoryId is not null) Query.Where(p => p.CategoryId == q.CategoryId);
        if (q.MinPrice is not null) Query.Where(p => p.Price >= q.MinPrice);
        if (q.MaxPrice is not null) Query.Where(p => p.Price <= q.MaxPrice);
        if (q.InStock == true) Query.Where(p => p.AvailableStock > 0);

        var desc = string.Equals(q.SortDir, "desc", StringComparison.OrdinalIgnoreCase);
        switch (q.SortBy?.ToLowerInvariant())
        {
            case "price": if (desc) Query.OrderByDescending(p => p.Price).ThenBy(p => p.Id); else Query.OrderBy(p => p.Price).ThenBy(p => p.Id); break;
            case "createdat": if (desc) Query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id); else Query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id); break;
            default: if (desc) Query.OrderByDescending(p => p.Name).ThenBy(p => p.Id); else Query.OrderBy(p => p.Name).ThenBy(p => p.Id); break;
        }

        if (paged) Query.Skip((q.EffectivePage - 1) * q.EffectivePageSize).Take(q.EffectivePageSize);
    }
}

/// <summary>Друга специфікація — «закінчуються на складі»: інші критерії, той самий WithSpecification без змін у репозиторії.</summary>
public sealed class LowStockProductsSpec : Specification<Product>
{
    public LowStockProductsSpec(int threshold)
    {
        Query.AsNoTracking()
             .Include(p => p.Category)
             .Where(p => p.AvailableStock <= threshold)
             .OrderBy(p => p.AvailableStock).ThenBy(p => p.Name);
    }
}
