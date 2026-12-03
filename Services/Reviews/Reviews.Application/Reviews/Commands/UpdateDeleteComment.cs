using AutoMapper;
using FluentValidation;
using MediatR;
using MongoDB.Bson;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Common.Models;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;
using Reviews.Domain.ValueObjects;

namespace Reviews.Application.Reviews.Commands;

internal static class Rules
{
    public static IRuleBuilderOptions<T, string> MustBeObjectId<T>(this IRuleBuilder<T, string> rule)
        => rule.Must(id => ObjectId.TryParse(id, out _)).WithMessage("'{PropertyName}' має бути коректним ObjectId (24 hex-символи)");
}

// ---------- Update (з оптимістичною конкурентністю через ExpectedVersion)
public record UpdateReviewCommand(string Id, int Rating, string Text, int ExpectedVersion) : ICommand<ReviewDto>;

public sealed class UpdateReviewCommandValidator : AbstractValidator<UpdateReviewCommand>
{
    public UpdateReviewCommandValidator()
    {
        RuleFor(x => x.Id).MustBeObjectId();
        RuleFor(x => x.Rating).InclusiveBetween(1, 5);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0);
    }
}

public sealed class UpdateReviewCommandHandler(IReviewRepository reviews, IMapper mapper) : IRequestHandler<UpdateReviewCommand, ReviewDto>
{
    public async Task<ReviewDto> Handle(UpdateReviewCommand cmd, CancellationToken ct)
    {
        var review = await reviews.GetByIdAsync(ObjectId.Parse(cmd.Id), ct) ?? throw new NotFoundException(nameof(Review), cmd.Id);
        if (review.Version != cmd.ExpectedVersion)
            throw new ConflictException($"Відгук змінено іншим користувачем (поточна версія {review.Version}, очікувалась {cmd.ExpectedVersion})");
        review.Edit(new Rating(cmd.Rating), cmd.Text);
        await reviews.UpdateAsync(review, ct);   // фільтр { _id, version } на рівні MongoDB
        return mapper.Map<ReviewDto>(review);
    }
}

// ---------- Delete
public record DeleteReviewCommand(string Id) : ICommand;

public sealed class DeleteReviewCommandValidator : AbstractValidator<DeleteReviewCommand>
{
    public DeleteReviewCommandValidator() => RuleFor(x => x.Id).MustBeObjectId();
}

public sealed class DeleteReviewCommandHandler(IReviewRepository reviews) : IRequestHandler<DeleteReviewCommand>
{
    public async Task Handle(DeleteReviewCommand cmd, CancellationToken ct)
    {
        if (!await reviews.DeleteAsync(ObjectId.Parse(cmd.Id), ct)) throw new NotFoundException(nameof(Review), cmd.Id);
    }
}

// ---------- AddComment (зміна вкладеного масиву)
public record AddCommentCommand(string ReviewId, string AuthorId, string AuthorName, string Text) : ICommand<CommentDto>;

public sealed class AddCommentCommandValidator : AbstractValidator<AddCommentCommand>
{
    public AddCommentCommandValidator()
    {
        RuleFor(x => x.ReviewId).MustBeObjectId();
        RuleFor(x => x.AuthorId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.AuthorName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(1000);
    }
}

public sealed class AddCommentCommandHandler(IReviewRepository reviews, IMapper mapper) : IRequestHandler<AddCommentCommand, CommentDto>
{
    public async Task<CommentDto> Handle(AddCommentCommand cmd, CancellationToken ct)
    {
        var review = await reviews.GetByIdAsync(ObjectId.Parse(cmd.ReviewId), ct) ?? throw new NotFoundException(nameof(Review), cmd.ReviewId);
        var comment = review.AddComment(new Author(cmd.AuthorId, cmd.AuthorName), cmd.Text);
        await reviews.UpdateAsync(review, ct);
        return mapper.Map<CommentDto>(comment);
    }
}
