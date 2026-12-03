using Ardalis.Specification;
using Ardalis.Specification.EntityFrameworkCore;
using Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Dal.Repositories;

/// <summary>Async Generic Repository на DbSet&lt;T&gt;. Репозиторії НЕ зберігають зміни — це робить Unit of Work.</summary>
public class GenericRepository<T>(CatalogDbContext context) : IGenericRepository<T> where T : class
{
    protected readonly CatalogDbContext Context = context;
    protected readonly DbSet<T> Set = context.Set<T>();

    public async Task<T?> GetByIdAsync(int id, CancellationToken ct = default) => await Set.FindAsync([id], ct);
    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default) => await Set.AsNoTracking().ToListAsync(ct);
    public async Task AddAsync(T entity, CancellationToken ct = default) => await Set.AddAsync(entity, ct);
    public void Update(T entity) => Set.Update(entity);
    public void Delete(T entity) => Set.Remove(entity);

    public async Task<IReadOnlyList<T>> ListAsync(ISpecification<T> spec, CancellationToken ct = default)
        => await Set.WithSpecification(spec).ToListAsync(ct);

    public Task<int> CountAsync(ISpecification<T> spec, CancellationToken ct = default)
        => SpecificationEvaluator.Default.GetQuery(Set.AsQueryable(), spec, evaluateCriteriaOnly: true).CountAsync(ct);
}

public class ProductRepository(CatalogDbContext context) : GenericRepository<Product>(context), IProductRepository
{
    public Task<Product?> GetWithDetailsAsync(int id, CancellationToken ct = default)
        => Set.Include(p => p.Detail)
              .Include(p => p.Category)
              .Include(p => p.Brand)
              .Include(p => p.ProductTags).ThenInclude(pt => pt.Tag)
              .FirstOrDefaultAsync(p => p.Id == id, ct);                          // один SQL-запит з JOIN

    public Task<bool> ExistsBySkuAsync(string sku, CancellationToken ct = default) => Set.AnyAsync(p => p.Sku == sku, ct);
}

public class CategoryRepository(CatalogDbContext context) : GenericRepository<Category>(context), ICategoryRepository
{
    public async Task<Category?> GetWithProductsAsync(int id, CancellationToken ct = default)
    {
        var category = await Set.FirstOrDefaultAsync(c => c.Id == id, ct);          // 1-й SQL-запит
        if (category is null) return null;
        await Context.Entry(category).Collection(c => c.Products).LoadAsync(ct);    // 2-й SQL-запит — лише коли потрібно
        return category;
    }

    public Task<bool> ExistsAsync(int id, CancellationToken ct = default) => Set.AnyAsync(c => c.Id == id, ct);
}

public class ProductTagRepository(CatalogDbContext context) : GenericRepository<ProductTag>(context), IProductTagRepository
{
    public async Task<IReadOnlyList<Product>> GetRecentlyTaggedAsync(string tagName, DateTime since, CancellationToken ct = default)
        => await Set.Where(pt => pt.Tag.Name == tagName && pt.AddedAt >= since)
                    .OrderByDescending(pt => pt.AddedAt)
                    .Select(pt => pt.Product)
                    .AsNoTracking()
                    .ToListAsync(ct);
}

public class UnitOfWork(CatalogDbContext context) : IUnitOfWork
{
    public IProductRepository Products { get; } = new ProductRepository(context);
    public ICategoryRepository Categories { get; } = new CategoryRepository(context);
    public IProductTagRepository ProductTags { get; } = new ProductTagRepository(context);
    public IGenericRepository<Tag> Tags { get; } = new GenericRepository<Tag>(context);
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => context.SaveChangesAsync(ct);
}
