namespace Reviews.Application.Common.Models;

public record PagedResult<T>(IReadOnlyList<T> Items, long TotalCount, int Page, int PageSize)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
    public bool HasPrevious => Page > 1;
}

public record ReviewListFilter(long? ProductId, int? MinRating, string? AuthorId, string SortBy, string SortDir, int Page, int PageSize);

public record ReviewDto(string Id, long ProductId, string ProductName, string AuthorName, int Rating, string Text,
    int CommentsCount, DateTime CreatedAt, int Version);

public record CommentDto(string Id, string AuthorId, string AuthorName, string Text, DateTime At);

public record ReviewDetailsDto(string Id, long ProductId, string ProductName, decimal ProductPrice,
    string AuthorId, string AuthorName, int Rating, string Text, IReadOnlyList<string> Pros,
    IReadOnlyList<CommentDto> Comments, DateTime CreatedAt, DateTime? UpdatedAt, int Version);

public record ProductRatingDto(long ProductId, double Average, long ReviewsCount, IReadOnlyDictionary<int, long> Distribution);
