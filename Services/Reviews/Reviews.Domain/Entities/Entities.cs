using MongoDB.Bson;
using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.ValueObjects;

namespace Reviews.Domain.Entities;

/// <summary>Відгук — корінь агрегату; коментарі вбудовані масивом (embedding).</summary>
public class Review : BaseEntity
{
    private readonly List<Comment> _comments = new();

    public long ProductId { get; private set; }                  // посилання на Catalog (без FK)
    public ProductSnapshot Product { get; private set; } = null!; // денормалізований знімок
    public Author Author { get; private set; } = null!;
    public Rating Rating { get; private set; } = null!;
    public string Text { get; private set; } = "";
    public List<string> Pros { get; private set; } = new();       // гнучка схема: є не в усіх документах
    public IReadOnlyCollection<Comment> Comments => _comments.AsReadOnly();

    private Review() { }                                          // для десеріалізації

    public Review(long productId, ProductSnapshot product, Author author, Rating rating, string text, IEnumerable<string>? pros = null)
    {
        if (productId <= 0) throw new DomainException("ProductId має бути додатним");
        if (string.IsNullOrWhiteSpace(text)) throw new DomainException("Текст відгуку обов'язковий");
        ProductId = productId; Product = product; Author = author; Rating = rating; Text = text.Trim();
        Pros = pros?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList() ?? new();
    }

    public void Edit(Rating rating, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new DomainException("Текст відгуку обов'язковий");
        Rating = rating; Text = text.Trim();
        Touch();
    }

    public Comment AddComment(Author author, string text)
    {
        if (_comments.Count >= 100) throw new DomainException("Забагато коментарів до відгуку");
        var comment = new Comment(author, text);
        _comments.Add(comment);
        Touch();
        return comment;
    }

    public void RemoveComment(ObjectId commentId, string requestedByUserId)
    {
        var c = _comments.FirstOrDefault(x => x.Id == commentId) ?? throw new NotFoundException(nameof(Comment), commentId);
        if (c.Author.UserId != requestedByUserId && Author.UserId != requestedByUserId)
            throw new DomainException("Видалити коментар може лише його автор або автор відгуку");
        _comments.Remove(c);
        Touch();
    }
}

/// <summary>Коментар — вкладена сутність з власним Id.</summary>
public class Comment
{
    public ObjectId Id { get; private set; } = ObjectId.GenerateNewId();
    public Author Author { get; private set; } = null!;
    public string Text { get; private set; } = "";
    public DateTime At { get; private set; } = DateTime.UtcNow;

    private Comment() { }

    internal Comment(Author author, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new DomainException("Текст коментаря обов'язковий");
        if (text.Length > 1000) throw new DomainException("Коментар ≤ 1000 символів");
        Author = author; Text = text.Trim();
    }
}

/// <summary>Профіль рецензента (колекція users; referencing з reviews.author.userId).</summary>
public class ReviewerProfile : BaseEntity
{
    public string DisplayName { get; private set; } = "";
    public long? CustomerId { get; private set; }                 // Id з OrdersDb (без FK)
    public string? Country { get; private set; }

    private ReviewerProfile() { }

    public ReviewerProfile(string displayName, long? customerId, string? country = null)
    {
        if (string.IsNullOrWhiteSpace(displayName)) throw new DomainException("DisplayName обов'язковий");
        DisplayName = displayName; CustomerId = customerId; Country = country;
    }

    public void Rename(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) throw new DomainException("DisplayName обов'язковий");
        DisplayName = displayName; Touch();
    }
}
