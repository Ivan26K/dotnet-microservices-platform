using Microsoft.AspNetCore.Mvc;
using Platform.Aggregator.Models;
using Platform.Aggregator.Services;

namespace Platform.Aggregator.Controllers;

[ApiController]
[Route("api/aggregator")]
public class AggregatorController(OrderAggregator aggregator) : ControllerBase
{
    /// <summary>Повна картка замовлення: orders-api + catalog-api + reviews-api.</summary>
    [HttpGet("orders/{id:long}/full")]
    [ProducesResponseType<FullOrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetFullOrder(long id, CancellationToken ct)
        => await aggregator.GetFullOrderAsync(id, ct) is { } dto
            ? Ok(dto)
            : Problem(statusCode: 404, title: "Замовлення не знайдено", detail: $"Order {id} not found in orders-api");
}
