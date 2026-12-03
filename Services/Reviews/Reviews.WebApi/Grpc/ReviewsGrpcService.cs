using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using MediatR;
using Reviews.Application.Reviews.Queries;
using Reviews.Grpc;

namespace Reviews.WebApi.Grpc;

/// <summary>gRPC-адаптер над тими самими MediatR-запитами, що й REST-контролер (CQRS, Лаб. 04).</summary>
public sealed class ReviewsGrpcService(ISender sender) : ReviewsService.ReviewsServiceBase
{
    public override async Task<ProductsReviewsReply> GetForProducts(GetForProductsRequest request, ServerCallContext context)
    {
        if (request.ProductIds.Count is 0 or > 100) throw new RpcException(new Status(StatusCode.InvalidArgument, "1..100 product ids expected"));
        if (request.ProductIds.Any(id => id <= 0)) throw new RpcException(new Status(StatusCode.InvalidArgument, "Product ids must be positive"));
        var latestCount = request.LatestCount is > 0 and <= 20 ? request.LatestCount : 3;
        var ct = context.CancellationToken;

        var reply = new ProductsReviewsReply();
        foreach (var productId in request.ProductIds.Distinct())
        {
            var rating = await sender.Send(new GetProductRatingQuery(productId), ct);
            var latest = await sender.Send(new GetReviewsListQuery(ProductId: productId, PageSize: latestCount), ct);
            var item = new ProductReviews { ProductId = productId, AverageRating = rating.Average, ReviewsCount = rating.ReviewsCount };
            item.Latest.AddRange(latest.Items.Select(r => new Review
            {
                Id = r.Id, ProductId = r.ProductId, AuthorName = r.AuthorName, Rating = r.Rating, Text = r.Text,
                CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc))
            }));
            reply.Products.Add(item);
        }
        return reply;
    }
}
