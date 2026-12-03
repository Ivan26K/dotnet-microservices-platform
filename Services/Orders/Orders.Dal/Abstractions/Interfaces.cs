using System.Data;
using Orders.Domain.Models;

namespace Orders.Dal.Abstractions;

public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);
    Task<long> AddAsync(T entity, CancellationToken ct = default);
    Task<bool> DeleteAsync(long id, CancellationToken ct = default);
}

/// <summary>Реалізація на чистому ADO.NET — свідомо НЕ успадковує IGenericRepository.</summary>
public interface ICustomerRepository
{
    Task<Customer?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken ct = default);
    Task<long> AddAsync(Customer customer, CancellationToken ct = default);
    Task<bool> UpdateAsync(Customer customer, CancellationToken ct = default);
    Task<bool> DeleteAsync(long id, CancellationToken ct = default);
}

public interface IProductRepository : IGenericRepository<Product>
{
    Task<bool> UpdateAsync(Product product, CancellationToken ct = default);
    Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken ct = default);
    /// <summary>Атомарно зменшує залишок; false — якщо товару не вистачає.</summary>
    Task<bool> DecrementStockAsync(long productId, int quantity, CancellationToken ct = default);
}

public interface IOrderRepository : IGenericRepository<Order>
{
    /// <summary>Замовлення з позиціями одним запитом (Dapper multi-mapping).</summary>
    Task<Order?> GetWithItemsAsync(long id, CancellationToken ct = default);
    Task<IReadOnlyList<Order>> GetByCustomerAsync(long customerId, CancellationToken ct = default);
    Task AddItemAsync(OrderItem item, CancellationToken ct = default);
    /// <summary>Виклик usp_ConfirmOrder (CommandType.StoredProcedure).</summary>
    Task ConfirmAsync(long orderId, CancellationToken ct = default);
}

public interface IUnitOfWork : IAsyncDisposable
{
    ICustomerRepository Customers { get; }
    IProductRepository Products { get; }
    IOrderRepository Orders { get; }

    Task BeginTransactionAsync(IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default);
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}

/// <summary>Спільний контекст: репозиторії отримують з’єднання й поточну транзакцію, а не рядок підключення.</summary>
public interface IDbSession
{
    Task<IDbConnection> GetOpenConnectionAsync(CancellationToken ct);
    IDbTransaction? Transaction { get; }
}
