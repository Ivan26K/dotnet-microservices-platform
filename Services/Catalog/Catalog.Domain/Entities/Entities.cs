using Catalog.Domain.Exceptions;

namespace Catalog.Domain.Entities;

/// <summary>Товар — аналог CatalogItem з eShop: стан змінюється лише методами.</summary>
public class Product
{
    public int Id { get; private set; }
    public string Sku { get; private set; } = "";
    public string Name { get; private set; } = "";
    public decimal Price { get; private set; }
    public int AvailableStock { get; private set; }
    public int CategoryId { get; private set; }
    public Category Category { get; private set; } = null!;          // N:1
    public int? BrandId { get; private set; }
    public Brand? Brand { get; private set; }                         // N:1 (nullable)
    public DateTime CreatedAt { get; private set; }
    public ProductDetail? Detail { get; private set; }                // 1:1
    public List<ProductTag> ProductTags { get; } = new();             // M:N через проміжну сутність

    private Product() { }                                             // для EF Core

    public Product(string sku, string name, decimal price, int categoryId, int? brandId = null)
    {
        if (string.IsNullOrWhiteSpace(sku)) throw new DomainException("SKU обов'язковий");
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Назва обов'язкова");
        if (price <= 0) throw new DomainException("Ціна має бути додатною");
        Sku = sku; Name = name; Price = price; CategoryId = categoryId; BrandId = brandId;
        CreatedAt = DateTime.UtcNow;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Назва обов'язкова");
        Name = name;
    }

    public void ChangePrice(decimal newPrice)
    {
        if (newPrice <= 0) throw new DomainException("Ціна має бути додатною");
        Price = newPrice;
    }

    public void AddStock(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Кількість має бути додатною");
        AvailableStock += quantity;
    }

    public void RemoveStock(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Кількість має бути додатною");
        if (AvailableStock < quantity) throw new DomainException($"Доступно лише {AvailableStock} од.");
        AvailableStock -= quantity;
    }

    public void SetDetail(string description, int? weightGrams, int warrantyMonths)
    {
        if (warrantyMonths is < 0 or > 120) throw new DomainException("Гарантія 0–120 місяців");
        Detail ??= new ProductDetail { ProductId = Id };
        Detail.Description = description; Detail.WeightGrams = weightGrams; Detail.WarrantyMonths = warrantyMonths;
    }

    public void AddTag(int tagId)
    {
        if (ProductTags.Any(t => t.TagId == tagId)) throw new DomainException("Тег уже додано");
        ProductTags.Add(new ProductTag { TagId = tagId, AddedAt = DateTime.UtcNow });
    }
}

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public List<Product> Products { get; } = new();                   // 1:N
}

public class Brand
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>1:1 — PK є водночас FK на Product.</summary>
public class ProductDetail
{
    public int ProductId { get; set; }
    public string Description { get; set; } = "";
    public int? WeightGrams { get; set; }
    public int WarrantyMonths { get; set; } = 12;
}

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public List<ProductTag> ProductTags { get; } = new();
}

/// <summary>Проміжна сутність M:N зі складеним ключем і власним полем AddedAt.</summary>
public class ProductTag
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int TagId { get; set; }
    public Tag Tag { get; set; } = null!;
    public DateTime AddedAt { get; set; }
}
