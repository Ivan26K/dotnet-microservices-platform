using System.Text.Json;
using Microsoft.Extensions.Hosting.Messaging;
using MongoDB.Bson;
using MongoDB.Driver;
using RabbitMQ.Client;
using Reviews.Infrastructure.Persistence;

namespace Reviews.WebApi.Messaging;

/// <summary>
/// Черга reviews.catalog-sync: перейменування товару оновлює productSnapshot.name в усіх відгуках (UpdateMany).
/// Ідемпотентність — колекція processedEvents (_id = EventId; дублікат ключа → подію вже оброблено).
/// </summary>
public sealed class CatalogSyncConsumer(IConnection connection, IServiceScopeFactory scopes, ILogger<CatalogSyncConsumer> logger)
    : RabbitMqConsumer(connection, scopes, logger)
{
    protected override string Queue => "reviews.catalog-sync";

    protected override async Task HandleAsync(string type, ReadOnlyMemory<byte> body, IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<MongoDbContext>().Database;
        IntegrationEvent evt = type switch
        {
            nameof(ProductRenamed) => JsonSerializer.Deserialize<ProductRenamed>(body.Span, RabbitMqEventPublisher.Json)!,
            nameof(ProductPriceChanged) => JsonSerializer.Deserialize<ProductPriceChanged>(body.Span, RabbitMqEventPublisher.Json)!,
            _ => throw new PermanentMessageException($"Unknown event type '{type}'")
        };

        try
        {
            await db.GetCollection<BsonDocument>("processedEvents").InsertOneAsync(
                new BsonDocument { ["_id"] = evt.EventId.ToString(), ["type"] = type, ["processedAt"] = DateTime.UtcNow }, cancellationToken: ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            logger.LogInformation("Duplicate {EventType} {EventId} skipped", type, evt.EventId);
            return;
        }

        var reviews = db.GetCollection<BsonDocument>("reviews");
        var result = evt switch
        {
            ProductRenamed r => await reviews.UpdateManyAsync(Builders<BsonDocument>.Filter.Eq("productId", r.ProductId),
                Builders<BsonDocument>.Update.Set("productSnapshot.name", r.NewName).CurrentDate("updatedAt"), cancellationToken: ct),
            ProductPriceChanged p => await reviews.UpdateManyAsync(Builders<BsonDocument>.Filter.Eq("productId", p.ProductId),
                Builders<BsonDocument>.Update.Set("productSnapshot.price", new BsonDecimal128(p.NewPrice)), cancellationToken: ct),
            _ => null
        };
        logger.LogInformation("Applied {EventType} {EventId} to reviews: {Modified} document(s)", type, evt.EventId, result?.ModifiedCount ?? 0);
    }
}
