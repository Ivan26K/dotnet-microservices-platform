using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Platform.Aggregator.Metrics;
using Platform.Aggregator.Models;
using Platform.Aggregator.Services;

namespace Platform.Aggregator.Controllers;

[ApiController]
[Route("api/aggregator")]
public class AggregatorController(CachedFullOrderService grpcCached, GrpcOrderAggregator grpc, HttpOrderAggregator http, AggregatorMetrics metrics) : ControllerBase
{
    /// <summary>Повна картка замовлення через gRPC + кеш Redis (30 с). Заголовок X-Cache: HIT/MISS.</summary>
    [HttpGet("orders/{id:long}/full")]
    [ProducesResponseType<FullOrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetFullOrder(long id, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var (dto, fromCache) = await grpcCached.GetAsync(id, ct);
        Response.Headers["X-Cache"] = fromCache ? "HIT" : "MISS";
        metrics.Record("grpc", fromCache ? "cache_hit" : Outcome(dto), sw.Elapsed.TotalMilliseconds);
        return dto is null ? NotFoundProblem(id) : Ok(dto);
    }

    /// <summary>Та сама агрегація через gRPC без кешу — для вимірювання.</summary>
    [HttpGet("orders/{id:long}/full-grpc")]
    public Task<IActionResult> GetFullOrderGrpc(long id, CancellationToken ct) => Measure("grpc", id, () => grpc.GetFullOrderAsync(id, ct));

    /// <summary>Агрегація через HTTP REST (Лаб. 05) без кешу — для порівняння затримок з gRPC.</summary>
    [HttpGet("orders/{id:long}/full-http")]
    public Task<IActionResult> GetFullOrderHttp(long id, CancellationToken ct) => Measure("http", id, () => http.GetFullOrderAsync(id, ct));

    private async Task<IActionResult> Measure(string transport, long id, Func<Task<FullOrderDto?>> call)
    {
        var sw = Stopwatch.StartNew();
        var dto = await call();
        metrics.Record(transport, Outcome(dto), sw.Elapsed.TotalMilliseconds);
        Response.Headers["X-Transport"] = transport;
        Response.Headers["X-Elapsed-Ms"] = sw.ElapsedMilliseconds.ToString();
        return dto is null ? NotFoundProblem(id) : Ok(dto);
    }

    private static string Outcome(FullOrderDto? dto) => dto is null ? "not_found" : dto.Warnings.Count > 0 ? "partial" : "full";

    private IActionResult NotFoundProblem(long id)
        => Problem(statusCode: 404, title: "Замовлення не знайдено", detail: $"Order {id} not found in orders-api");
}
