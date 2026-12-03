using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;

namespace Reviews.Infrastructure.Persistence;

public sealed class ReviewRepository(MongoDbContext context) : IReviewRepository
{
    private readonly IMongoCollection<Review> _reviews = context.Reviews;

    public async Task<Review?> GetByIdAsync(ObjectId id, CancellationToken ct = default)
        => await _reviews.Find(r => r.Id == id).FirstOrDefaultAsync(ct);

    public Task<bool> ExistsAsync(long productId, string authorUserId, CancellationToken ct = default)
        => _reviews.Find(r => r.ProductId == productId && r.Author.UserId == authorUserId).AnyAsync(ct);

    public Task AddAsync(Review review, CancellationToken ct = default)
        => _reviews.InsertOneAsync(review, cancellationToken: ct);

    /// <summary>Optimistic concurrency: ReplaceOne з фільтром { _id, version = очікувана }.</summary>
    public async Task UpdateAsync(Review review, CancellationToken ct = default)
    {
        var expectedVersion = review.Version;
        review.BumpVersion();
        var result = await _reviews.ReplaceOneAsync(r => r.Id == review.Id && r.Version == expectedVersion, review, cancellationToken: ct);
        if (result.MatchedCount == 0)
        {
            if (!await _reviews.Find(r => r.Id == review.Id).AnyAsync(ct)) throw new NotFoundException(nameof(Review), review.Id);
            throw new ConflictException("Відгук змінено паралельно — перечитайте його й повторіть");
        }
    }

    public async Task<bool> DeleteAsync(ObjectId id, CancellationToken ct = default)
        => (await _reviews.DeleteOneAsync(r => r.Id == id, ct)).DeletedCount > 0;
}

public sealed class ReviewerRepository(MongoDbContext context) : IReviewerRepository
{
    public async Task<ReviewerProfile?> GetByIdAsync(ObjectId id, CancellationToken ct = default)
        => await context.Users.Find(u => u.Id == id).FirstOrDefaultAsync(ct);

    public Task AddAsync(ReviewerProfile profile, CancellationToken ct = default)
        => context.Users.InsertOneAsync(profile, cancellationToken: ct);
}
