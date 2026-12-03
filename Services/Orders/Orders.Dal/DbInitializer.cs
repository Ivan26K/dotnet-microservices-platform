using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Orders.Dal;

/// <summary>Виконує db/p1/schema.sql → procedures.sql → seed.sql (ідемпотентно) — для порожньої бази в контейнері Aspire.</summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IConfiguration config, ILogger logger, CancellationToken ct = default)
    {
        var cs = config.GetConnectionString("OrdersDb") ?? throw new InvalidOperationException("ConnectionStrings:OrdersDb не задано");
        var asm = Assembly.GetExecutingAssembly();
        var script = "";
        foreach (var name in new[] { "db.p1.schema.sql", "db.p1.procedures.sql", "db.p1.seed.sql" })
        {
            await using var stream = asm.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Немає ресурсу {name}");
            script += await new StreamReader(stream).ReadToEndAsync(ct) + "\nGO\n";
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync(ct);
                foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(batch)) continue;
                    await using var cmd = new SqlCommand(batch, conn);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                logger.LogInformation("Database schema is ready");
                return;
            }
            catch (SqlException ex) when (attempt < 10)
            {
                logger.LogWarning("DB not ready (attempt {Attempt}): {Message}", attempt, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }
    }
}
