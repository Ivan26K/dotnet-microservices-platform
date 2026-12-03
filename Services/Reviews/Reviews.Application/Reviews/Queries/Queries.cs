using FluentValidation;
using MediatR;
using MongoDB.Bson;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Common.Models;
using Reviews.Domain.Exceptions;

namespace Reviews.Application.Reviews.Queries;

// ---------- GetById
public record GetReviewByIdQuery(string Id) : IQuery<ReviewDetailsDto>;

public sealed class GetReviewByIdQueryValidator : AbstractValidator<GetReviewByIdQuery>
{
    public GetReviewByIdQueryValidator()
        => RuleFor(x => x.Id).Must(id => ObjectId.TryParse(id, out _)).WithMessage("Id має бути коректним ObjectId");
}

public sealed class GetReviewByIdQueryHandler(IReviewQueries queries) : IRequestHandler<GetReviewByIdQuery, ReviewDetailsDto>
{
    public async Task<ReviewDetailsDto> Handle(GetReviewByIdQuery q, CancellationToken ct)
        => await queries.GetByIdAsync(q.Id, ct) ?? throw new NotFoundException("Review", q.Id);
}

// ---------- GetList (фільтр + сортування + пагінація виконуються в MongoDB)
public record GetReviewsListQuery(long? ProductId = null, int? MinRating = null, string? AuthorId = null,
    string SortBy = "createdAt", string SortDir = "desc", int Page = 1, int PageSize = 10) : IQuery<PagedResult<ReviewDto>>;

public sealed class GetReviewsListQueryValidator : AbstractValidator<GetReviewsListQuery>
{
    public GetReviewsListQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.MinRating).InclusiveBetween(1, 5).When(x => x.MinRating is not null);
        RuleFor(x => x.SortBy).Must(s => s is "createdAt" or "rating").WithMessage("sortBy: createdAt | rating");
        RuleFor(x => x.SortDir).Must(s => s is "asc" or "desc").WithMessage("sortDir: asc | desc");
    }
}

public sealed class GetReviewsListQueryHandler(IReviewQueries queries) : IRequestHandler<GetReviewsListQuery, PagedResult<ReviewDto>>
{
    public Task<PagedResult<ReviewDto>> Handle(GetReviewsListQuery q, CancellationToken ct)
        => queries.GetListAsync(new ReviewListFilter(q.ProductId, q.MinRating, q.AuthorId, q.SortBy, q.SortDir, q.Page, Math.Clamp(q.PageSize, 1, 100)), ct);
}

// ---------- Рейтинг товару (aggregation pipeline)
public record GetProductRatingQuery(long ProductId) : IQuery<ProductRatingDto>;

public sealed class GetProductRatingQueryValidator : AbstractValidator<GetProductRatingQuery>
{
    public GetProductRatingQueryValidator() => RuleFor(x => x.ProductId).GreaterThan(0);
}

public sealed class GetProductRatingQueryHandler(IReviewQueries queries) : IRequestHandler<GetProductRatingQuery, ProductRatingDto>
{
    public async Task<ProductRatingDto> Handle(GetProductRatingQuery q, CancellationToken ct)
        => await queries.GetProductRatingAsync(q.ProductId, ct) ?? throw new NotFoundException("Rating for product", q.ProductId);
}

// ---------- Повнотекстовий пошук (text-індекс)
public record SearchReviewsQuery(string Text, int Limit = 20) : IQuery<IReadOnlyList<ReviewDto>>;

public sealed class SearchReviewsQueryValidator : AbstractValidator<SearchReviewsQuery>
{
    public SearchReviewsQueryValidator()
    {
        RuleFor(x => x.Text).NotEmpty().MinimumLength(2).MaximumLength(100);
        RuleFor(x => x.Limit).InclusiveBetween(1, 100);
    }
}

public sealed class SearchReviewsQueryHandler(IReviewQueries queries) : IRequestHandler<SearchReviewsQuery, IReadOnlyList<ReviewDto>>
{
    public Task<IReadOnlyList<ReviewDto>> Handle(SearchReviewsQuery q, CancellationToken ct) => queries.SearchAsync(q.Text, q.Limit, ct);
}
