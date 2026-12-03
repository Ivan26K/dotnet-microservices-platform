using System.Data;
using Dapper;
using Orders.Dal.Abstractions;
using Orders.Domain.Models;

namespace Orders.Dal.Dapper;

public sealed class DapperOrderRepository(IDbSession session) : BaseDapperRepository<Order>(session), IOrderRepository
{
    protected override string Table => "dbo.Orders";
    protected override string SelectColumns => "Id, CustomerId, Status, CreatedAt, Total";
    protected override string InsertSql =>
        "INSERT INTO dbo.Orders (CustomerId, Status, Total) OUTPUT INSERTED.Id VALUES (@CustomerId, @Status, @Total)";

    public async Task<Order?> GetWithItemsAsync(long id, CancellationToken ct = default)
    {
        const string sql = """
            SELECT o.Id, o.CustomerId, o.Status, o.CreatedAt, o.Total,
                   i.Id, i.OrderId, i.ProductId, i.ProductName, i.UnitPrice, i.Quantity
            FROM dbo.Orders o
            LEFT JOIN dbo.OrderItems i ON i.OrderId = o.Id
            WHERE o.Id = @id AND o.IsDeleted = 0
            ORDER BY i.Id
            """;
        Order? result = null;
        await (await Conn(ct)).QueryAsync<Order, OrderItem, Order>(Cmd(sql, new { id }, ct), (o, i) =>
        {
            result ??= o;
            if (i is not null) result.Items.Add(i);
            return result;
        }, splitOn: "Id");
        return result;
    }

    public async Task<IReadOnlyList<Order>> GetByCustomerAsync(long customerId, CancellationToken ct = default) =>
        (await (await Conn(ct)).QueryAsync<Order>(Cmd(
            $"SELECT {SelectColumns} FROM {Table} WHERE CustomerId = @customerId AND IsDeleted = 0 ORDER BY CreatedAt DESC", new { customerId }, ct))).AsList();

    public Task AddItemAsync(OrderItem item, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
        await (await Conn(ct)).ExecuteAsync(Cmd("""
            INSERT INTO dbo.OrderItems (OrderId, ProductId, ProductName, UnitPrice, Quantity)
            VALUES (@OrderId, @ProductId, @ProductName, @UnitPrice, @Quantity)
            """, item, ct)));

    public Task ConfirmAsync(long orderId, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
        await (await Conn(ct)).ExecuteAsync(Cmd("dbo.usp_ConfirmOrder", new { OrderId = orderId }, ct, CommandType.StoredProcedure)));
}
