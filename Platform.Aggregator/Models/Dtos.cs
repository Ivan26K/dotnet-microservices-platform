namespace Platform.Aggregator.Models;

// Вхідні DTO — лише ті поля, що потрібні картці замовлення
public record OrderItemDto(long ProductId, string ProductName, decimal UnitPrice, int Quantity);
public record OrderDto(long Id, long CustomerId, string Status, DateTime CreatedAt, decimal Total, IReadOnlyList<OrderItemDto> Items);
public record ProductDto(int Id, string Sku, string Name, decimal Price, int AvailableStock, string? CategoryName, string? BrandName);
public record ReviewDto(string Id, long ProductId, string AuthorName, int Rating, string Text, DateTime CreatedAt);
public record ProductRatingDto(long ProductId, double Average, int ReviewsCount);

// Композитна відповідь — бізнес-сценарій «повна картка замовлення»
public record FullOrderDto(
    OrderSummary Order,
    IReadOnlyList<OrderLine> Lines,
    IReadOnlyList<string> Warnings);

public record OrderSummary(long Id, long CustomerId, string Status, DateTime CreatedAt, decimal Total);

public record OrderLine(
    long ProductId, string ProductName, int Quantity, decimal UnitPrice,
    CatalogInfo? Catalog,                 // актуальні дані з catalog-api (null, якщо сервіс недоступний)
    ReviewsInfo? Reviews);                // відгуки з reviews-api (null, якщо сервіс недоступний)

public record CatalogInfo(string Sku, decimal CurrentPrice, int AvailableStock, string? Category, string? Brand);
public record ReviewsInfo(double? AverageRating, int Count, IReadOnlyList<ReviewDto> Latest);
