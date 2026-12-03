using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;

namespace Reviews.Domain.ValueObjects;

/// <summary>Автор відгуку/коментаря — вкладений документ author.</summary>
public sealed class Author : ValueObject
{
    public string UserId { get; }
    public string DisplayName { get; }

    public Author(string userId, string displayName)
    {
        if (string.IsNullOrWhiteSpace(userId)) throw new DomainException("UserId обов'язковий");
        if (string.IsNullOrWhiteSpace(displayName)) throw new DomainException("DisplayName обов'язковий");
        if (displayName.Length > 100) throw new DomainException("DisplayName ≤ 100 символів");
        UserId = userId;
        DisplayName = displayName.Trim();
    }

    protected override IEnumerable<object?> GetEqualityComponents() { yield return UserId; yield return DisplayName; }
}

/// <summary>Оцінка 1–5.</summary>
public sealed class Rating : ValueObject
{
    public int Value { get; }

    public Rating(int value)
    {
        if (value is < 1 or > 5) throw new DomainException("Rating має бути від 1 до 5");
        Value = value;
    }

    protected override IEnumerable<object?> GetEqualityComponents() { yield return Value; }
    public override string ToString() => Value.ToString();
}

/// <summary>Знімок товару з Catalog (денормалізація за політикою з Лаб. 01): назва й ціна на момент відгуку.</summary>
public sealed class ProductSnapshot : ValueObject
{
    public string Name { get; }
    public decimal Price { get; }

    public ProductSnapshot(string name, decimal price)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Назва товару обов'язкова");
        if (price < 0) throw new DomainException("Ціна не може бути від'ємною");
        Name = name;
        Price = price;
    }

    protected override IEnumerable<object?> GetEqualityComponents() { yield return Name; yield return Price; }
}
