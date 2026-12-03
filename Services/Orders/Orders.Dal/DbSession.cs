using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Orders.Dal.Abstractions;

namespace Orders.Dal;

/// <summary>Одне з’єднання на HTTP-запит (реєструється як Scoped).</summary>
public sealed class DbSession(IConfiguration configuration) : IDbSession, IAsyncDisposable
{
    private SqlConnection? _connection;
    public SqlTransaction? SqlTransaction { get; set; }
    public IDbTransaction? Transaction => SqlTransaction;

    public SqlConnection Connection => _connection ??= new SqlConnection(
        configuration.GetConnectionString("OrdersDb")
        ?? throw new InvalidOperationException("ConnectionStrings:OrdersDb не задано"));

    public async Task<SqlConnection> GetOpenSqlConnectionAsync(CancellationToken ct)
    {
        if (Connection.State != ConnectionState.Open) await Connection.OpenAsync(ct);
        return Connection;
    }

    public async Task<IDbConnection> GetOpenConnectionAsync(CancellationToken ct) => await GetOpenSqlConnectionAsync(ct);

    public async ValueTask DisposeAsync()
    {
        if (SqlTransaction is not null) await SqlTransaction.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}
