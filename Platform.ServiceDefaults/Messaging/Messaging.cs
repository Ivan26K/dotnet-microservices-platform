using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Microsoft.Extensions.Hosting.Messaging;

public static class MessagingTelemetry
{
    public const string SourceName = "Platform.Messaging";
    public static readonly ActivitySource Source = new(SourceName);
    public static readonly TextMapPropagator Propagator = Propagators.DefaultTextMapPropagator;   // W3C traceparent + baggage
}

/// <summary>Топологія оголошується в коді під час старту (ідемпотентно).</summary>
public static class Topology
{
    public const string Exchange = "catalog-events";                 // topic
    public const string DeadLetterExchange = "catalog-events.dlx";   // direct
    public const int MaxRetries = 3;

    public static async Task DeclareExchangesAsync(IChannel ch, CancellationToken ct)
    {
        await ch.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await ch.ExchangeDeclareAsync(DeadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);
    }

    /// <summary>Durable-черга споживача з DLX + її DLQ (&lt;queue&gt;.dlq) + bindings.</summary>
    public static async Task DeclareConsumerQueueAsync(IChannel ch, string queue, IEnumerable<string> bindingKeys, CancellationToken ct)
    {
        await DeclareExchangesAsync(ch, ct);
        var dlq = queue + ".dlq";
        await ch.QueueDeclareAsync(dlq, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await ch.QueueBindAsync(dlq, DeadLetterExchange, routingKey: queue, cancellationToken: ct);
        await ch.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments: new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = DeadLetterExchange,
            ["x-dead-letter-routing-key"] = queue
        }, cancellationToken: ct);
        foreach (var key in bindingKeys)
            await ch.QueueBindAsync(queue, Exchange, key, cancellationToken: ct);
    }
}

public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent @event, string routingKey, CancellationToken ct) where TEvent : IntegrationEvent;
}

/// <summary>
/// Публікація в topic exchange: JSON camelCase, persistent, MessageId = EventId, Type = назва події,
/// заголовки x-correlation-id і W3C traceparent (контекст трасування через брокер).
/// </summary>
public sealed class RabbitMqEventPublisher(IConnection connection, IHttpContextAccessor http, ILogger<RabbitMqEventPublisher> logger) : IEventPublisher, IAsyncDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IChannel? _channel;

    public async Task PublishAsync<TEvent>(TEvent @event, string routingKey, CancellationToken ct) where TEvent : IntegrationEvent
    {
        var correlationId = @event.CorrelationId ?? http.HttpContext?.Request.Headers[CorrelationIdMiddleware.HeaderName].ToString();
        if (string.IsNullOrEmpty(correlationId)) correlationId = Guid.NewGuid().ToString();
        @event = @event with { CorrelationId = correlationId };
        var type = typeof(TEvent).Name;

        using var activity = MessagingTelemetry.Source.StartActivity($"{Topology.Exchange} publish", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", Topology.Exchange);
        activity?.SetTag("messaging.rabbitmq.destination.routing_key", routingKey);
        activity?.SetTag("messaging.message.id", @event.EventId.ToString());

        var headers = new Dictionary<string, object?> { [CorrelationIdMiddleware.HeaderName.ToLowerInvariant()] = correlationId };
        MessagingTelemetry.Propagator.Inject(new PropagationContext(activity?.Context ?? Activity.Current?.Context ?? default, Baggage.Current),
            headers, (h, k, v) => h[k] = v);

        var props = new BasicProperties
        {
            MessageId = @event.EventId.ToString(),
            Type = type,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            CorrelationId = correlationId,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            Headers = headers
        };
        var body = JsonSerializer.SerializeToUtf8Bytes(@event, Json);

        await _lock.WaitAsync(ct);
        try
        {
            _channel ??= await CreateChannelAsync(ct);
            await _channel.BasicPublishAsync(Topology.Exchange, routingKey, mandatory: false, basicProperties: props, body: body, cancellationToken: ct);
        }
        finally { _lock.Release(); }

        logger.LogInformation("Published {EventType} {EventId} with {RoutingKey}, CorrelationId {CorrelationId}", type, @event.EventId, routingKey, correlationId);
    }

    private async Task<IChannel> CreateChannelAsync(CancellationToken ct)
    {
        var ch = await connection.CreateChannelAsync(cancellationToken: ct);
        await Topology.DeclareExchangesAsync(ch, ct);
        return ch;
    }

    public async ValueTask DisposeAsync() { if (_channel is not null) await _channel.DisposeAsync(); }
}

/// <summary>Постійна помилка (некоректне повідомлення) — одразу в DLQ без повторів.</summary>
public sealed class PermanentMessageException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Базовий споживач: власний канал, BasicQos(prefetch 10), autoAck: false. Обробник — у новому DI-scope.
/// Успіх → ack; некоректний JSON / PermanentMessageException → nack без requeue (DLX → DLQ);
/// тимчасовий збій → публікація копії з x-retry-count + 1 і ack оригіналу; після MaxRetries → nack → DLQ.
/// </summary>
public abstract class RabbitMqConsumer(IConnection connection, IServiceScopeFactory scopes, ILogger logger) : BackgroundService
{
    protected abstract string Queue { get; }
    protected virtual IEnumerable<string> BindingKeys => ["product.*"];

    /// <summary>Обробка однієї події; type — значення BasicProperties.Type.</summary>
    protected abstract Task HandleAsync(string type, ReadOnlyMemory<byte> body, IServiceProvider services, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        IChannel? channel = null;
        while (channel is null && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await Topology.DeclareConsumerQueueAsync(channel, Queue, BindingKeys, stoppingToken);
                await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 10, global: false, cancellationToken: stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("RabbitMQ not ready for {Queue}: {Error}", Queue, ex.Message);
                channel = null;
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
        if (channel is null) return;

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, ea) => OnMessageAsync(channel, ea, stoppingToken);
        await channel.BasicConsumeAsync(Queue, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("Consuming {Queue} (bindings {Bindings})", Queue, string.Join(",", BindingKeys));

        try { await Task.Delay(Timeout.Infinite, stoppingToken); }
        catch (OperationCanceledException) { }
        await channel.CloseAsync();
        await channel.DisposeAsync();
    }

    private async Task OnMessageAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var headers = ea.BasicProperties.Headers ?? new Dictionary<string, object?>();
        var parent = MessagingTelemetry.Propagator.Extract(default, headers,
            (h, k) => h.TryGetValue(k, out var v) && v is byte[] b ? [Encoding.UTF8.GetString(b)] : []);
        Baggage.Current = parent.Baggage;

        using var activity = MessagingTelemetry.Source.StartActivity($"{Queue} process", ActivityKind.Consumer, parent.ActivityContext);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", ea.Exchange);
        activity?.SetTag("messaging.rabbitmq.destination.routing_key", ea.RoutingKey);
        activity?.SetTag("messaging.message.id", ea.BasicProperties.MessageId);

        var correlationId = headers.TryGetValue("x-correlation-id", out var c) && c is byte[] cb ? Encoding.UTF8.GetString(cb) : ea.BasicProperties.CorrelationId;
        var retry = headers.TryGetValue("x-retry-count", out var r) ? Convert.ToInt32(r) : 0;
        var type = ea.BasicProperties.Type ?? "unknown";

        using (Serilog.Context.LogContext.PushProperty("CorrelationId", correlationId))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await HandleAsync(type, ea.Body, scope.ServiceProvider, ct);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
                logger.LogInformation("Handled {EventType} {MessageId} from {Queue} (attempt {Attempt})", type, ea.BasicProperties.MessageId, Queue, retry + 1);
            }
            catch (Exception ex) when (ex is JsonException or PermanentMessageException or NotSupportedException)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                logger.LogError("Permanent failure for {EventType} {MessageId} in {Queue}: {Error} → DLQ", type, ea.BasicProperties.MessageId, Queue, ex.Message);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                if (retry + 1 >= Topology.MaxRetries)
                {
                    logger.LogError(ex, "Giving up {EventType} {MessageId} after {Attempts} attempts → DLQ", type, ea.BasicProperties.MessageId, retry + 1);
                    await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, ct);
                    return;
                }
                // requeue не змінює повідомлення — публікуємо копію зі збільшеним лічильником прямо в чергу і підтверджуємо оригінал
                logger.LogWarning("Transient failure for {EventType} {MessageId} (attempt {Attempt}/{Max}): {Error}; retrying",
                    type, ea.BasicProperties.MessageId, retry + 1, Topology.MaxRetries, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, retry)), ct);
                var copyHeaders = new Dictionary<string, object?>(headers) { ["x-retry-count"] = retry + 1 };
                var props = new BasicProperties(ea.BasicProperties) { Headers = copyHeaders };
                await channel.BasicPublishAsync(exchange: "", routingKey: Queue, mandatory: false, basicProperties: props, body: ea.Body, cancellationToken: ct);
                await channel.BasicAckAsync(ea.DeliveryTag, multiple: false, ct);
            }
        }
    }
}

public static class MessagingExtensions
{
    /// <summary>IConnection від Aspire (один на застосунок) + publisher.</summary>
    public static TBuilder AddEventBus<TBuilder>(this TBuilder builder, string connectionName = "rabbitmq") where TBuilder : IHostApplicationBuilder
    {
        builder.AddRabbitMQClient(connectionName);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton<IEventPublisher, RabbitMqEventPublisher>();
        return builder;
    }
}
