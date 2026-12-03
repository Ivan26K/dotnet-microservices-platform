using System.ComponentModel.DataAnnotations;

namespace Orders.Bll.Dtos;

public record CustomerDto(long Id, string FullName, string Email, DateTime CreatedAt);

public class CreateCustomerDto
{
    [Required, StringLength(200, MinimumLength = 2)] public string FullName { get; set; } = "";
    [Required, EmailAddress, StringLength(200)] public string Email { get; set; } = "";
}

public record ProductDto(long Id, string Name, decimal Price, int Stock);

public class CreateProductDto
{
    [Required, StringLength(200, MinimumLength = 1)] public string Name { get; set; } = "";
    [Range(0, 10_000_000)] public decimal Price { get; set; }
    [Range(0, int.MaxValue)] public int Stock { get; set; }
}

public record OrderItemDto(long ProductId, string ProductName, decimal UnitPrice, int Quantity);

public record OrderDto(long Id, long CustomerId, string Status, DateTime CreatedAt, decimal Total, IReadOnlyList<OrderItemDto> Items);

public class CreateOrderItemDto
{
    [Range(1, long.MaxValue)] public long ProductId { get; set; }
    [Range(1, 1000)] public int Quantity { get; set; }
}

public class CreateOrderDto
{
    [Range(1, long.MaxValue)] public long CustomerId { get; set; }
    [Required, MinLength(1)] public List<CreateOrderItemDto> Items { get; set; } = new();
}
