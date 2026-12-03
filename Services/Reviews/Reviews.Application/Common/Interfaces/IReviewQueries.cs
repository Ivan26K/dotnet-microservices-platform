using Reviews.Application.Common.Models;

namespace Reviews.Application.Common.Interfaces;

/// <summary>Сторона читання CQRS: реалізація в Infrastructure робить проєкції, $match, skip/limit, aggregation.</summary>
public interface IReviewQueries
{
    Task<ReviewDetailsDto?> GetByIdAsync(string id, CancellationToken ct);
    Task<PagedResult<ReviewDto>> GetListAsync(ReviewListFilter filter, CancellationToken ct);
    Task<ProductRatingDto?> GetProductRatingAsync(long productId, CancellationToken ct);
    Task<IReadOnlyList<ReviewDto>> SearchAsync(string text, int limit, CancellationToken ct);
}
