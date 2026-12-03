using System.Data;
using Microsoft.Data.SqlClient;
using Orders.Dal.Abstractions;
using Orders.Domain.Models;

namespace Orders.Dal.Ado;

/// <summary>Чистий ADO.NET: SqlCommand + параметри + SqlDataReader.</summary>
public sealed class AdoCustomerRepository(DbSession session) : ICustomerRepository
{
    private const string Columns = "Id, FullName, Email, CreatedAt";

    private async Task<SqlCommand> CreateAsync(string sql, CancellationToken ct)
    {
        var conn = await session.GetOpenSqlConnectionAsync(ct);
        return new SqlCommand(sql, conn, session.SqlTransaction);
    }

    private static Customer Read(SqlDataReader r) => new()
    {
        Id = r.GetInt64(0),
        FullName = r.GetString(1),
        Email = r.GetString(2),
        CreatedAt = r.GetDateTime(3)
    };

    public async Task<Customer?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        await using var cmd = await CreateAsync($"SELECT {Columns} FROM dbo.Customers WHERE Id = @Id AND IsDeleted = 0", ct);
        cmd.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Read(r) : null;
    }

    public async Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken ct = default)
    {
        await using var cmd = await CreateAsync($"SELECT {Columns} FROM dbo.Customers WHERE IsDeleted = 0 ORDER BY Id", ct);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<Customer>();
        while (await r.ReadAsync(ct)) list.Add(Read(r));
        return list;
    }

    public Task<long> AddAsync(Customer c, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
    {
        await using var cmd = await CreateAsync(
            "INSERT INTO dbo.Customers (FullName, Email) OUTPUT INSERTED.Id VALUES (@FullName, @Email)", ct);
        cmd.Parameters.Add("@FullName", SqlDbType.NVarChar, 200).Value = c.FullName;
        cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 200).Value = c.Email;
        return (long)(await cmd.ExecuteScalarAsync(ct))!;
    });

    public Task<bool> UpdateAsync(Customer c, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
    {
        await using var cmd = await CreateAsync(
            "UPDATE dbo.Customers SET FullName = @FullName, Email = @Email, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = N'api' WHERE Id = @Id AND IsDeleted = 0", ct);
        cmd.Parameters.Add("@Id", SqlDbType.BigInt).Value = c.Id;
        cmd.Parameters.Add("@FullName", SqlDbType.NVarChar, 200).Value = c.FullName;
        cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 200).Value = c.Email;
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    });

    /// <summary>М'яке видалення (IsDeleted = 1).</summary>
    public Task<bool> DeleteAsync(long id, CancellationToken ct = default) => SqlErrorMapper.Wrap(async () =>
    {
        await using var cmd = await CreateAsync("DELETE FROM dbo.Customers WHERE Id = @Id AND IsDeleted = 0", ct);
        cmd.Parameters.Add("@Id", SqlDbType.BigInt).Value = id;
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    });
}
