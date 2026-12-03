using MongoDB.Bson;
using Reviews.Domain.Entities;

namespace Reviews.Domain.Interfaces;

/// <summary>Контракт запису (реалізація — Infrastructure, MongoDB Driver).</summary>
public interface IReviewRepository
{
    Task<Review?> GetByIdAsync(ObjectId id, CancellationToken ct = default);
    Task<bool> ExistsAsync(long productId, string authorUserId, CancellationToken ct = default);
    Task AddAsync(Review review, CancellationToken ct = default);
    /// <summary>Оптимістична конкурентність: оновлює лише документ з очікуваною Version, інакше ConflictException.</summary>
    Task UpdateAsync(Review review, CancellationToken ct = default);
    Task<bool> DeleteAsync(ObjectId id, CancellationToken ct = default);
}

public interface IReviewerRepository
{
    Task<ReviewerProfile?> GetByIdAsync(ObjectId id, CancellationToken ct = default);
    Task AddAsync(ReviewerProfile profile, CancellationToken ct = default);
}
