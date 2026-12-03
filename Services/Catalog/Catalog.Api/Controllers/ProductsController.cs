using System.Text.Json;
using Catalog.Bll.Dtos;
using Catalog.Bll.Services;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace Catalog.Api.Controllers;

[ApiController]
[Route("api/products")]
[Produces("application/json")]
public class ProductsController(IProductService service) : ControllerBase
{
    /// <summary>Каталог з пагінацією, фільтрацією і сортуванням (виконуються в SQL).</summary>
    /// <remarks>Метадані сторінки — у тілі та в заголовку X-Pagination.</remarks>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ProductDto>>> GetList(
        [FromQuery] ProductQuery query, [FromServices] IValidator<ProductQuery> validator, CancellationToken ct)
    {
        var check = await validator.ValidateAsync(query, ct);
        if (!check.IsValid) return Problem400(check);

        var page = await service.GetListAsync(query, ct);
        Response.Headers["X-Pagination"] = JsonSerializer.Serialize(new
        { page.TotalCount, page.Page, page.PageSize, page.TotalPages, page.HasNext, page.HasPrevious });
        return Ok(page);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDetailsDto>> GetById(int id, CancellationToken ct)
        => Ok(await service.GetByIdAsync(id, ct));

    /// <summary>Друга специфікація: товари, що закінчуються.</summary>
    [HttpGet("low-stock")]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetLowStock([FromQuery] int threshold = 5, CancellationToken ct = default)
        => Ok(await service.GetLowStockAsync(threshold, ct));

    /// <summary>M:N через ProductTags: товари, яким тег додано за останні N днів.</summary>
    [HttpGet("tagged/{tag}")]
    public async Task<ActionResult<IReadOnlyList<ProductDto>>> GetRecentlyTagged(string tag, [FromQuery] int days = 30, CancellationToken ct = default)
        => Ok(await service.GetRecentlyTaggedAsync(tag, days, ct));

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> Create(
        CreateProductDto input, [FromServices] IValidator<CreateProductDto> validator, CancellationToken ct)
    {
        var check = await validator.ValidateAsync(input, ct);
        if (!check.IsValid) return Problem400(check);

        var created = await service.CreateAsync(input, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        int id, UpdateProductDto input, [FromServices] IValidator<UpdateProductDto> validator, CancellationToken ct)
    {
        var check = await validator.ValidateAsync(input, ct);
        if (!check.IsValid) return Problem400(check);
        await service.UpdateAsync(id, input, ct);
        return NoContent();
    }

    /// <summary>Списання залишку: брак → 409.</summary>
    [HttpPost("{id:int}/stock/remove")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveStock(int id, StockChangeDto input, CancellationToken ct)
    {
        await service.RemoveStockAsync(id, input.Quantity, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/stock/add")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AddStock(int id, StockChangeDto input, CancellationToken ct)
    {
        await service.AddStockAsync(id, input.Quantity, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }

    private ActionResult Problem400(ValidationResult result)
        => ValidationProblem(new ValidationProblemDetails(result.ToDictionary()));
}
