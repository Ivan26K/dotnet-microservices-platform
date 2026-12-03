using AutoMapper;
using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reviews.Application.Common.Mapping;
using Reviews.Application.Reviews.Commands;
using Reviews.Application.Reviews.Queries;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;
using Reviews.Domain.ValueObjects;

namespace Reviews.Tests;

public class DomainTests
{
    [Fact] public void Rating_10_throws_DomainException() => Assert.Throws<DomainException>(() => new Rating(10));

    [Fact]
    public void Value_objects_compare_by_value()
    {
        Assert.Equal(new Author("u1", "Ivan"), new Author("u1", "Ivan"));
        Assert.NotEqual(new Author("u1", "Ivan"), new Author("u2", "Ivan"));
        Assert.True(new Rating(4) == new Rating(4));
    }

    [Fact]
    public void AddComment_updates_embedded_array_and_UpdatedAt()
    {
        var r = new Review(1, new ProductSnapshot("Laptop", 10), new Author("u1", "Ivan"), new Rating(5), "Nice");
        r.AddComment(new Author("u2", "Olena"), "Agree");
        Assert.Single(r.Comments);
        Assert.NotNull(r.UpdatedAt);
    }
}

public class ApplicationTests
{
    [Fact]
    public void AutoMapper_configuration_is_valid()
        => new MapperConfiguration(c => c.AddProfile<ReviewsProfile>(), NullLoggerFactory.Instance).AssertConfigurationIsValid();

    [Fact]
    public async Task Create_validator_rejects_rating_10_and_duplicate_author()
    {
        var repo = new Mock<IReviewRepository>();
        repo.Setup(r => r.ExistsAsync(1, "u1", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var result = await new CreateReviewCommandValidator(repo.Object)
            .ValidateAsync(new CreateReviewCommand(1, "Laptop", 10, "u1", "Ivan", 10, "text", null));
        Assert.Contains(result.Errors, e => e.PropertyName == "Rating");
        Assert.Contains(result.Errors, e => e.PropertyName == "AuthorId");
    }

    [Fact]
    public void GetById_validator_rejects_invalid_ObjectId()
        => Assert.False(new GetReviewByIdQueryValidator().Validate(new GetReviewByIdQuery("not-an-id")).IsValid);

    [Fact]
    public async Task Update_with_stale_version_throws_Conflict()
    {
        var review = new Review(1, new ProductSnapshot("Laptop", 10), new Author("u1", "Ivan"), new Rating(5), "Nice");
        review.BumpVersion();   // поточна версія 1
        var repo = new Mock<IReviewRepository>();
        repo.Setup(r => r.GetByIdAsync(review.Id, It.IsAny<CancellationToken>())).ReturnsAsync(review);
        var mapper = new MapperConfiguration(c => c.AddProfile<ReviewsProfile>(), NullLoggerFactory.Instance).CreateMapper();

        await Assert.ThrowsAsync<ConflictException>(() =>
            new UpdateReviewCommandHandler(repo.Object, mapper).Handle(new UpdateReviewCommand(review.Id.ToString(), 4, "edit", 0), default));
        repo.Verify(r => r.UpdateAsync(It.IsAny<Review>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
