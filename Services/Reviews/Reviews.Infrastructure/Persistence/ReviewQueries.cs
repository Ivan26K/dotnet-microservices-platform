using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Common.Models;

namespace Reviews.Infrastructure.Persistence;

/// <summary>
/// Сторона читання: агрегаційні конвеєри $match → $sort → $skip → $limit → $project.
/// З БД вибираються лише потрібні поля, одразу у формі DTO (без завантаження сутностей у пам'ять).
/// </summary>
public sealed class ReviewQueries(MongoDbContext context) : IReviewQueries
{
    private IMongoCollection<BsonDocument> Raw => context.Database.GetCollection<BsonDocument>("reviews");

    private static readonly BsonDocument ListProjection = new()
    {
        { "_id", 0 }, { "id", new BsonDocument("$toString", "$_id") }, { "productId", 1 },
        { "productName", "$productSnapshot.name" }, { "authorName", "$author.displayName" }, { "rating", 1 }, { "text", 1 },
        { "commentsCount", new BsonDocument("$size", new BsonDocument("$ifNull", new BsonArray { "$comments", new BsonArray() })) },
        { "createdAt", 1 }, { "version", 1 }
    };

    private static ReviewDto ToDto(BsonDocument d) => new(
        d["id"].AsString, d["productId"].ToInt64(), d["productName"].AsString, d["authorName"].AsString,
        d["rating"].ToInt32(), d["text"].AsString, d["commentsCount"].ToInt32(), d["createdAt"].ToUniversalTime(), d["version"].ToInt32());

    public async Task<PagedResult<ReviewDto>> GetListAsync(ReviewListFilter f, CancellationToken ct)
    {
        var fb = Builders<BsonDocument>.Filter;
        var filter = fb.Empty;
        if (f.ProductId is not null) filter &= fb.Eq("productId", f.ProductId.Value);
        if (f.MinRating is not null) filter &= fb.Gte("rating", f.MinRating.Value);
        if (!string.IsNullOrWhiteSpace(f.AuthorId)) filter &= fb.Eq("author.userId", f.AuthorId);

        var sortField = f.SortBy == "rating" ? "rating" : "createdAt";
        var sort = new BsonDocument { { sortField, f.SortDir == "asc" ? 1 : -1 }, { "_id", -1 } };

        var total = await Raw.CountDocumentsAsync(filter, cancellationToken: ct);
        var docs = await Raw.Aggregate()
            .Match(filter)
            .Sort(sort)
            .Skip((f.Page - 1) * f.PageSize)
            .Limit(f.PageSize)
            .Project(ListProjection)
            .ToListAsync(ct);
        return new PagedResult<ReviewDto>(docs.Select(ToDto).ToList(), total, f.Page, f.PageSize);
    }

    public async Task<ReviewDetailsDto?> GetByIdAsync(string id, CancellationToken ct)
    {
        var d = await Raw.Aggregate()
            .Match(new BsonDocument("_id", ObjectId.Parse(id)))
            .Project(new BsonDocument
            {
                { "_id", 0 }, { "id", new BsonDocument("$toString", "$_id") }, { "productId", 1 },
                { "productName", "$productSnapshot.name" }, { "productPrice", "$productSnapshot.price" },
                { "authorId", "$author.userId" }, { "authorName", "$author.displayName" }, { "rating", 1 }, { "text", 1 },
                { "pros", new BsonDocument("$ifNull", new BsonArray { "$pros", new BsonArray() }) },
                { "comments", new BsonDocument("$map", new BsonDocument
                    {
                        { "input", new BsonDocument("$ifNull", new BsonArray { "$comments", new BsonArray() }) }, { "as", "c" },
                        { "in", new BsonDocument { { "id", new BsonDocument("$toString", "$$c._id") }, { "authorId", "$$c.author.userId" },
                                                   { "authorName", "$$c.author.displayName" }, { "text", "$$c.text" }, { "at", "$$c.at" } } }
                    }) },
                { "createdAt", 1 }, { "updatedAt", 1 }, { "version", 1 }
            })
            .FirstOrDefaultAsync(ct);
        if (d is null) return null;

        return new ReviewDetailsDto(d["id"].AsString, d["productId"].ToInt64(), d["productName"].AsString,
            d["productPrice"].ToDecimal(), d["authorId"].AsString, d["authorName"].AsString, d["rating"].ToInt32(), d["text"].AsString,
            d["pros"].AsBsonArray.Select(p => p.AsString).ToList(),
            d["comments"].AsBsonArray.Select(c => c.AsBsonDocument).Select(c => new CommentDto(
                c["id"].AsString, c["authorId"].AsString, c["authorName"].AsString, c["text"].AsString, c["at"].ToUniversalTime())).ToList(),
            d["createdAt"].ToUniversalTime(), d.TryGetValue("updatedAt", out var u) && !u.IsBsonNull ? u.ToUniversalTime() : null,
            d["version"].ToInt32());
    }

    /// <summary>Aggregation pipeline: середня оцінка, кількість і розподіл за зірками.</summary>
    public async Task<ProductRatingDto?> GetProductRatingAsync(long productId, CancellationToken ct)
    {
        var groups = await Raw.Aggregate()
            .Match(new BsonDocument("productId", productId))
            .Group(new BsonDocument { { "_id", "$rating" }, { "count", new BsonDocument("$sum", 1) } })
            .ToListAsync(ct);
        if (groups.Count == 0) return null;
        var dist = groups.ToDictionary(g => g["_id"].ToInt32(), g => g["count"].ToInt64());
        var total = dist.Values.Sum();
        var avg = Math.Round(dist.Sum(kv => kv.Key * (double)kv.Value) / total, 2);
        return new ProductRatingDto(productId, avg, total, dist);
    }

    /// <summary>Повнотекстовий пошук через text-індекс, впорядкування за релевантністю.</summary>
    public async Task<IReadOnlyList<ReviewDto>> SearchAsync(string text, int limit, CancellationToken ct)
    {
        var docs = await Raw.Aggregate()
            .Match(new BsonDocument("$text", new BsonDocument("$search", text)))
            .Sort(new BsonDocument("score", new BsonDocument("$meta", "textScore")))
            .Limit(limit)
            .Project(ListProjection)
            .ToListAsync(ct);
        return docs.Select(ToDto).ToList();
    }
}
