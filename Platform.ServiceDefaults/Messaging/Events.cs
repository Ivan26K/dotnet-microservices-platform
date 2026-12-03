namespace Microsoft.Extensions.Hosting.Messaging;

/// <summary>
/// Базова інтеграційна подія: незмінна, самодостатня, з EventId (ідемпотентність), OccurredAt і CorrelationId.
/// Еволюція контракту: нові поля лише додаються; наявні не перейменовуються й не видаляються.
/// </summary>
public abstract record IntegrationEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
    public string? CorrelationId { get; init; }
}

/// <summary>Ціну товару в Каталозі змінено (routing key product.price_changed).</summary>
public sealed record ProductPriceChanged(long ProductId, decimal OldPrice, decimal NewPrice) : IntegrationEvent
{
    public const string RoutingKey = "product.price_changed";
}

/// <summary>Товар у Каталозі перейменовано (routing key product.renamed).</summary>
public sealed record ProductRenamed(long ProductId, string OldName, string NewName) : IntegrationEvent
{
    public const string RoutingKey = "product.renamed";
}
