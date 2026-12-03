using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Domain.ValueObjects;
using Reviews.Infrastructure.Persistence;

namespace Reviews.Infrastructure.Seeding;

/// <summary>Створює складені, унікальні й text-індекси (ідемпотентно — CreateMany не дублює існуючі).</summary>
public sealed class IndexCreationService(MongoDbContext context, ILogger<IndexCreationService> logger)
{
    public async Task CreateIndexesAsync(CancellationToken ct = default)
    {
        var r = Builders<Review>.IndexKeys;
        await context.Reviews.Indexes.CreateManyAsync(
        [
            // один відгук автора на товар
            new CreateIndexModel<Review>(r.Ascending(x => x.ProductId).Ascending(x => x.Author.UserId),
                new CreateIndexOptions { Unique = true, Name = "ux_product_author" }),
            // відгуки товару, новіші першими (GET /api/reviews?productId=)
            new CreateIndexModel<Review>(r.Ascending(x => x.ProductId).Descending(x => x.CreatedAt),
                new CreateIndexOptions { Name = "ix_product_createdAt" }),
            // фільтр за оцінкою
            new CreateIndexModel<Review>(r.Ascending("rating").Descending(x => x.CreatedAt), new CreateIndexOptions { Name = "ix_rating" }),
            // повнотекстовий пошук
            new CreateIndexModel<Review>(r.Text(x => x.Text).Text("productSnapshot.name"),
                new CreateIndexOptions { Name = "tx_text_product", DefaultLanguage = "none" })
        ], ct);

        await context.Users.Indexes.CreateOneAsync(new CreateIndexModel<ReviewerProfile>(
            Builders<ReviewerProfile>.IndexKeys.Ascending(u => u.CustomerId),
            new CreateIndexOptions<ReviewerProfile> { Unique = true, Name = "ux_customerId",
                PartialFilterExpression = Builders<ReviewerProfile>.Filter.Exists(u => u.CustomerId) }), cancellationToken: ct);

        logger.LogInformation("MongoDB indexes ensured");
    }
}

public interface IDataSeeder
{
    Task SeedAsync(CancellationToken ct = default);
}

/// <summary>Ідемпотентний сідінг: InsertMany лише тих документів, яких ще немає (за природним ключем productId + author.userId).</summary>
public sealed class ReviewSeeder(MongoDbContext context, ILogger<ReviewSeeder> logger) : IDataSeeder
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var ivan = new Author("customer-1", "Іван П.");
        var conor = new Author("customer-2", "Conor O'Brien");
        var olena = new Author("customer-3", "Олена К.");
        var laptop = new ProductSnapshot("Ноутбук Lenovo IdeaPad 5", 32000m);
        var mouse = new ProductSnapshot("Мишка Logitech M185", 450m);
        var monitor = new ProductSnapshot("Монітор Dell P2422H", 8500m);

        var r1 = new Review(1, laptop, ivan, new Rating(5), "Чудовий ноутбук, швидкий і тихий", ["екран", "батарея"]);
        r1.AddComment(conor, "Згоден, батарея тримає довго!");
        var candidates = new List<Review>
        {
            r1,
            new(1, laptop, conor, new Rating(4), "Good value for money, a bit heavy"),
            new(1, laptop, olena, new Rating(3), "Нормальний, але гріється під навантаженням"),
            new(4, mouse, ivan, new Rating(5), "Проста й надійна мишка"),
            new(4, mouse, olena, new Rating(4), "Зручна, але коліщатко шумне", ["ціна"]),
            new(8, monitor, conor, new Rating(5), "Great colors and stand"),
        };

        var existingKeys = (await context.Reviews.Find(FilterDefinition<Review>.Empty)
                .Project(r => new { r.ProductId, r.Author.UserId }).ToListAsync(ct))
            .Select(k => (k.ProductId, k.UserId)).ToHashSet();
        var toInsert = candidates.Where(c => !existingKeys.Contains((c.ProductId, c.Author.UserId))).ToList();
        if (toInsert.Count > 0) await context.Reviews.InsertManyAsync(toInsert, cancellationToken: ct);

        var users = new[] { new ReviewerProfile("Іван П.", 1), new ReviewerProfile("Conor O'Brien", 2, "IE"), new ReviewerProfile("Олена К.", 3) };
        var existingCustomers = (await context.Users.Find(FilterDefinition<ReviewerProfile>.Empty).Project(u => u.CustomerId).ToListAsync(ct)).ToHashSet();
        var newUsers = users.Where(u => !existingCustomers.Contains(u.CustomerId)).ToList();
        if (newUsers.Count > 0) await context.Users.InsertManyAsync(newUsers, cancellationToken: ct);

        logger.LogInformation("Reviews seed: inserted {Reviews} reviews and {Users} users", toInsert.Count, newUsers.Count);
    }
}
