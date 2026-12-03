using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting.Messaging;
using RabbitMQ.Client;

namespace Orders.Api.Messaging;

/// <summary>
/// Черга orders.catalog-sync: оновлює локальну копію довідника Products (Name/Price за CatalogId).
/// Ціни в оформлених замовленнях (OrderItems.UnitPrice) не змінюються. Ідемпотентність — ProcessedEvents
/// (PK EventId) у тій самій транзакції, що й бізнес-зміна.
/// </summary>
public sealed class CatalogSyncConsumer(IConnection connection, IServiceScopeFactory scopes, ILogger<CatalogSyncConsumer> logger)
    : RabbitMqConsumer(connection, scopes, logger)
{
    protected override string Queue => "orders.catalog-sync";

    protected override async Task HandleAsync(string type, ReadOnlyMemory<byte> body, IServiceProvider services, CancellationToken ct)
    {
        var cs = services.GetRequiredService<IConfiguration>().GetConnectionString("OrdersDb")!;
        await using var conn = new SqlConnection(cs);
        await conn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        IntegrationEvent evt = type switch
        {
            nameof(ProductPriceChanged) => JsonSerializer.Deserialize<ProductPriceChanged>(body.Span, RabbitMqEventPublisher.Json)!,
            nameof(ProductRenamed) => JsonSerializer.Deserialize<ProductRenamed>(body.Span, RabbitMqEventPublisher.Json)!,
            _ => throw new PermanentMessageException($"Unknown event type '{type}'")
        };
        if (evt.EventId == Guid.Empty) throw new PermanentMessageException("EventId is missing");

        var inserted = await conn.ExecuteAsync(
            "INSERT INTO dbo.ProcessedEvents (EventId, EventType) SELECT @Id, @Type WHERE NOT EXISTS (SELECT 1 FROM dbo.ProcessedEvents WHERE EventId = @Id)",
            new { Id = evt.EventId, Type = type }, tx);
        if (inserted == 0)
        {
            logger.LogInformation("Duplicate {EventType} {EventId} skipped", type, evt.EventId);
            await tx.RollbackAsync(ct);
            return;
        }

        var rows = evt switch
        {
            ProductPriceChanged p => await conn.ExecuteAsync(
                "UPDATE dbo.Products SET Price = @NewPrice, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = N'catalog-sync' WHERE CatalogId = @ProductId",
                new { p.NewPrice, p.ProductId }, tx),
            ProductRenamed r => await conn.ExecuteAsync(
                "UPDATE dbo.Products SET Name = @NewName, UpdatedAt = SYSUTCDATETIME(), UpdatedBy = N'catalog-sync' WHERE CatalogId = @ProductId",
                new { r.NewName, r.ProductId }, tx),
            _ => 0
        };
        await tx.CommitAsync(ct);
        logger.LogInformation("Applied {EventType} {EventId} to Products: {Rows} row(s)", type, evt.EventId, rows);
    }
}
