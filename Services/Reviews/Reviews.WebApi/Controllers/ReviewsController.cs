using MediatR;
using Microsoft.AspNetCore.Mvc;
using Reviews.Application.Common.Models;
using Reviews.Application.Reviews.Commands;
using Reviews.Application.Reviews.Queries;

namespace Reviews.WebApi.Controllers;

/// <summary>Контролер лише надсилає команди/запити через ISender — жодної логіки й доступу до БД.</summary>
[ApiController]
[Route("api/reviews")]
[Produces("application/json")]
public class ReviewsController(ISender sender) : ControllerBase
{
    /// <summary>Список з фільтрами, сортуванням і пагінацією (виконуються в MongoDB).</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ReviewDto>>> GetList([FromQuery] GetReviewsListQuery query, CancellationToken ct)
        => Ok(await sender.Send(query, ct));

    [HttpGet("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReviewDetailsDto>> GetById(string id, CancellationToken ct)
        => Ok(await sender.Send(new GetReviewByIdQuery(id), ct));

    /// <summary>Повнотекстовий пошук (text-індекс).</summary>
    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<ReviewDto>>> Search([FromQuery] string q, [FromQuery] int limit = 20, CancellationToken ct = default)
        => Ok(await sender.Send(new SearchReviewsQuery(q, limit), ct));

    /// <summary>Рейтинг товару (aggregation pipeline).</summary>
    [HttpGet("~/api/products/{productId:long}/rating")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductRatingDto>> GetProductRating(long productId, CancellationToken ct)
        => Ok(await sender.Send(new GetProductRatingQuery(productId), ct));

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewDto>> Create(CreateReviewCommand command, CancellationToken ct)
    {
        var created = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);   // Location з рядковим ObjectId
    }

    public record UpdateReviewRequest(int Rating, string Text, int ExpectedVersion);

    /// <summary>Оновлення з оптимістичною конкурентністю: застаріла expectedVersion → 409.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewDto>> Update(string id, UpdateReviewRequest body, CancellationToken ct)
        => Ok(await sender.Send(new UpdateReviewCommand(id, body.Rating, body.Text, body.ExpectedVersion), ct));

    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        await sender.Send(new DeleteReviewCommand(id), ct);
        return NoContent();
    }

    public record AddCommentRequest(string AuthorId, string AuthorName, string Text);

    [HttpPost("{id}/comments")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CommentDto>> AddComment(string id, AddCommentRequest body, CancellationToken ct)
    {
        var comment = await sender.Send(new AddCommentCommand(id, body.AuthorId, body.AuthorName, body.Text), ct);
        return CreatedAtAction(nameof(GetById), new { id }, comment);
    }
}
