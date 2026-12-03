using System.Diagnostics;
using System.Diagnostics.Metrics;
using Orders.Bll.Dtos;
using Orders.Bll.Services;

namespace Orders.Api.Metrics;

/// <summary>
/// Бізнес-метрики сервісу замовлень (Meter "Orders.Api" через IMeterFactory, Singleton).
/// Теги лише з малою кількістю значень: order.status, operation, result — жодних id.
/// </summary>
public sealed class OrdersMetrics
{
    public const string MeterName = "Orders.Api";
    private readonly Counter<long> _created;
    private readonly Counter<long> _confirmed;
    private readonly Counter<long> _deleted;
    private readonly Histogram<double> _duration;
    private int _pending;   // останнє відоме значення для ObservableGauge (оновлює PendingOrdersRefresher)

    public OrdersMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _created = meter.CreateCounter<long>("orders.created", unit: "{order}", description: "Створені замовлення");
        _confirmed = meter.CreateCounter<long>("orders.confirmed", unit: "{order}", description: "Підтверджені замовлення");
        _deleted = meter.CreateCounter<long>("orders.deleted", unit: "{order}");
        _duration = meter.CreateHistogram<double>("orders.operation.duration", unit: "ms", description: "Тривалість бізнес-операцій (успішних і невдалих)");
        meter.CreateObservableGauge("orders.pending", () => Volatile.Read(ref _pending), unit: "{order}", description: "Замовлення в статусі New (очікують підтвердження)");
    }

    public void Created(string status) => _created.Add(1, new KeyValuePair<string, object?>("order.status", status));
    public void Confirmed() => _confirmed.Add(1, new KeyValuePair<string, object?>("order.status", "Confirmed"));
    public void Deleted() => _deleted.Add(1);
    public void Duration(string operation, string result, double ms)
        => _duration.Record(ms, new KeyValuePair<string, object?>("operation", operation), new KeyValuePair<string, object?>("result", result));
    public void SetPending(int value) => Volatile.Write(ref _pending, value);
}

/// <summary>Декоратор IOrderService: лічильники й тривалість операцій без змін у BLL.</summary>
public sealed class MeteredOrderService(OrderService inner, OrdersMetrics metrics) : IOrderService
{
    public Task<IReadOnlyList<OrderDto>> GetAllAsync(CancellationToken ct) => inner.GetAllAsync(ct);
    public Task<OrderDto> GetAsync(long id, CancellationToken ct) => inner.GetAsync(id, ct);

    public Task<OrderDto> CreateAsync(CreateOrderDto dto, CancellationToken ct)
        => Measure("create", async () => { var o = await inner.CreateAsync(dto, ct); metrics.Created(o.Status); return o; });

    public Task ConfirmAsync(long id, CancellationToken ct)
        => Measure("confirm", async () => { await inner.ConfirmAsync(id, ct); metrics.Confirmed(); return true; });

    public Task DeleteAsync(long id, CancellationToken ct)
        => Measure("delete", async () => { await inner.DeleteAsync(id, ct); metrics.Deleted(); return true; });

    private async Task<T> Measure<T>(string operation, Func<Task<T>> action)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await action();
            metrics.Duration(operation, "success", sw.Elapsed.TotalMilliseconds);
            return result;
        }
        catch (Exception ex)
        {
            metrics.Duration(operation, ex.GetType().Name.Replace("Exception", "").ToLowerInvariant(), sw.Elapsed.TotalMilliseconds);
            throw;
        }
    }
}

/// <summary>Оновлює значення gauge orders.pending кожні 15 с (callback gauge не ходить у БД сам).</summary>
public sealed class PendingOrdersRefresher(IServiceScopeFactory scopes, OrdersMetrics metrics, ILogger<PendingOrdersRefresher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var all = await scope.ServiceProvider.GetRequiredService<IOrderService>().GetAllAsync(ct);
                metrics.SetPending(all.Count(o => o.Status == "New"));
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogDebug(ex, "Pending orders refresh failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
