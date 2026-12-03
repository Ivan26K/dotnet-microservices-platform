using Dapper;
using Orders.Dal.Abstractions;

namespace Orders.Dal.Dapper;

/// <summary>Спільний CRUD на Dapper (видалення — м'яке, IsDeleted = 1). Назва таблиці — константа класу, не вхідні дані.</summary>
public abstract class BaseDapperRepository<T>(IDbSession session) : IGenericRepository<T> where T : class
{
    protected IDbSession Session { get; } = session;
    protected abstract string Table { get; }
    protected abstract string SelectColumns { get; }
    protected abstract string InsertSql { get; }

    protected async Task<System.Data.IDbConnection> Conn(CancellationToken ct) => await Session.GetOpenConnectionAsync(ct);
    protected CommandDefinition Cmd(string sql, object? args, CancellationToken ct,
        System.Data.CommandType type = System.Data.CommandType.Text) =>
        new(sql, args, Session.Transaction, commandType: type, cancellationToken: ct);

    public virtual async Task<T?> GetByIdAsync(long id, CancellationToken ct = default) =>
        await (await Conn(ct)).QuerySingleOrDefaultAsync<T>(Cmd($"SELECT {SelectColumns} FROM {Table} WHERE Id = @id AND IsDeleted = 0", new { id }, ct));

    public virtual async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default) =>
        (await (await Conn(ct)).QueryAsync<T>(Cmd($"SELECT {SelectColumns} FROM {Table} WHERE IsDeleted = 0 ORDER BY Id", null, ct))).AsList();

    public virtual Task<long> AddAsync(T entity, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
        await (await Conn(ct)).ExecuteScalarAsync<long>(Cmd(InsertSql, entity, ct)));

    public virtual Task<bool> DeleteAsync(long id, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
        await (await Conn(ct)).ExecuteAsync(Cmd($"UPDATE {Table} SET IsDeleted = 1, UpdatedAt = SYSUTCDATETIME() WHERE Id = @id AND IsDeleted = 0", new { id }, ct)) > 0);
}
