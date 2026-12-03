using System.Data;
using Microsoft.Extensions.Logging;
using Orders.Dal.Abstractions;

namespace Orders.Dal;

/// <summary>
/// Unit of Work: одне з’єднання, одна транзакція на всі репозиторії.
/// Рівень ізоляції за замовчуванням — READ COMMITTED: не дає «брудного читання»,
/// але менше блокує, ніж REPEATABLE READ / SERIALIZABLE. Для підтвердження
/// замовлення гонку за залишком закриває атомарний UPDATE ... WHERE Stock >= @qty,
/// тож вищий рівень (і більше блокувань) не потрібен.
/// </summary>
public sealed class UnitOfWork(
    DbSession session,
    ICustomerRepository customers,
    IProductRepository products,
    IOrderRepository orders,
    ILogger<UnitOfWork> logger) : IUnitOfWork
{
    public ICustomerRepository Customers { get; } = customers;
    public IProductRepository Products { get; } = products;
    public IOrderRepository Orders { get; } = orders;

    public async Task BeginTransactionAsync(IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default)
    {
        if (session.SqlTransaction is not null) throw new InvalidOperationException("Транзакцію вже відкрито");
        var conn = await session.GetOpenSqlConnectionAsync(ct);
        session.SqlTransaction = (Microsoft.Data.SqlClient.SqlTransaction)await conn.BeginTransactionAsync(isolation, ct);
        logger.LogDebug("Transaction started ({Isolation})", isolation);
    }

    public async Task CommitAsync(CancellationToken ct = default)
    {
        var tx = session.SqlTransaction ?? throw new InvalidOperationException("Немає активної транзакції");
        try { await tx.CommitAsync(ct); }
        finally { await tx.DisposeAsync(); session.SqlTransaction = null; }
    }

    public async Task RollbackAsync(CancellationToken ct = default)
    {
        var tx = session.SqlTransaction;
        if (tx is null) return;
        try { await tx.RollbackAsync(ct); logger.LogWarning("Transaction rolled back"); }
        finally { await tx.DisposeAsync(); session.SqlTransaction = null; }
    }

    // Гарантований Rollback, якщо Commit не викликали
    public async ValueTask DisposeAsync() => await RollbackAsync();
}
