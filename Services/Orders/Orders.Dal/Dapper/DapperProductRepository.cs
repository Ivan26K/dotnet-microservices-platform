using Dapper;
using Orders.Dal.Abstractions;
using Orders.Domain.Models;

namespace Orders.Dal.Dapper;

public sealed class DapperProductRepository(IDbSession session) : BaseDapperRepository<Product>(session), IProductRepository
{
    protected override string Table => "dbo.Products";
    protected override string SelectColumns => "Id, Name, Price, Stock";
    protected override string InsertSql =>
        "INSERT INTO dbo.Products (Name, Price, Stock) OUTPUT INSERTED.Id VALUES (@Name, @Price, @Stock)";

    public Task<bool> UpdateAsync(Product p, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
        await (await Conn(ct)).ExecuteAsync(Cmd(
            "UPDATE dbo.Products SET Name = @Name, Price = @Price, Stock = @Stock, UpdatedAt = SYSUTCDATETIME() WHERE Id = @Id AND IsDeleted = 0", p, ct)) > 0);

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken ct = default) =>
        (await (await Conn(ct)).QueryAsync<Product>(Cmd(
            $"SELECT {SelectColumns} FROM {Table} WHERE Id IN @ids AND IsDeleted = 0", new { ids = ids.Distinct().ToArray() }, ct))).AsList();

    public async Task<bool> DecrementStockAsync(long productId, int quantity, CancellationToken ct = default) =>
        await (await Conn(ct)).ExecuteAsync(Cmd(
            "UPDATE dbo.Products SET Stock = Stock - @quantity, UpdatedAt = SYSUTCDATETIME() WHERE Id = @productId AND IsDeleted = 0 AND Stock >= @quantity",
            new { productId, quantity }, ct)) == 1;
}
