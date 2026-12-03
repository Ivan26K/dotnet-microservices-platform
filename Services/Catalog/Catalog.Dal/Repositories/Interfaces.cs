using Ardalis.Specification;
using Catalog.Domain.Entities;

namespace Catalog.Dal.Repositories;

public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(T entity, CancellationToken ct = default);
    void Update(T entity);
    void Delete(T entity);
    /// <summary>Застосовує специфікацію (Where/Include/OrderBy/Skip/Take) — одним SQL-запитом.</summary>
    Task<IReadOnlyList<T>> ListAsync(ISpecification<T> spec, CancellationToken ct = default);
    /// <summary>Кількість за критеріями специфікації (без Skip/Take) — для totalCount.</summary>
    Task<int> CountAsync(ISpecification<T> spec, CancellationToken ct = default);
}

public interface IProductRepository : IGenericRepository<Product>
{
    /// <summary>Eager Loading: товар з Detail, Category, Brand, Tags одним запитом.</summary>
    Task<Product?> GetWithDetailsAsync(int id, CancellationToken ct = default);
    Task<bool> ExistsBySkuAsync(string sku, CancellationToken ct = default);
}

public interface ICategoryRepository : IGenericRepository<Category>
{
    /// <summary>Explicit Loading: категорія, потім окремим запитом — її товари.</summary>
    Task<Category?> GetWithProductsAsync(int id, CancellationToken ct = default);
    Task<bool> ExistsAsync(int id, CancellationToken ct = default);
}

public interface IProductTagRepository : IGenericRepository<ProductTag>
{
    /// <summary>LINQ to Entities через проміжну сутність M:N і її власне поле AddedAt.</summary>
    Task<IReadOnlyList<Product>> GetRecentlyTaggedAsync(string tagName, DateTime since, CancellationToken ct = default);
}

public interface IUnitOfWork
{
    IProductRepository Products { get; }
    ICategoryRepository Categories { get; }
    IProductTagRepository ProductTags { get; }
    IGenericRepository<Tag> Tags { get; }
    /// <summary>Єдина точка збереження: усі зміни — в одній транзакції.</summary>
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
