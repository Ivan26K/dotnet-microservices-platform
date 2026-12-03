using Microsoft.Data.SqlClient;
using Orders.Domain.Exceptions;

namespace Orders.Dal;

/// <summary>SqlException → доменні винятки (THROW 50001/50002, UNIQUE 2601/2627).</summary>
public static class SqlErrorMapper
{
    public static async Task<T> Wrap<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (SqlException ex) { throw Map(ex); }
    }

    public static async Task Wrap(Func<Task> action)
    {
        try { await action(); }
        catch (SqlException ex) { throw Map(ex); }
    }

    public static Exception Map(SqlException ex) => ex.Number switch
    {
        50001 => new NotFoundException(ex.Message, ex),
        50002 => new BusinessConflictException(ex.Message, ex),
        2601 or 2627 => new BusinessConflictException("Порушення унікальності", ex),
        547 => new BusinessConflictException("Порушення зовнішнього ключа", ex),
        _ => ex
    };
}
