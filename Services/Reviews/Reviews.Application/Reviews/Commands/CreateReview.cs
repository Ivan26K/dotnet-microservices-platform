using AutoMapper;
using FluentValidation;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Common.Models;
using Reviews.Domain.Entities;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;
using Reviews.Domain.ValueObjects;
using MediatR;

namespace Reviews.Application.Reviews.Commands;

public record CreateReviewCommand(long ProductId, string ProductName, decimal ProductPrice,
    string AuthorId, string AuthorName, int Rating, string Text, List<string>? Pros) : ICommand<ReviewDto>;

public sealed class CreateReviewCommandValidator : AbstractValidator<CreateReviewCommand>
{
    public CreateReviewCommandValidator(IReviewRepository reviews)
    {
        RuleFor(x => x.ProductId).GreaterThan(0);
        RuleFor(x => x.ProductName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ProductPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.AuthorId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.AuthorName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Rating).InclusiveBetween(1, 5);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(2000);
        RuleForEach(x => x.Pros).NotEmpty().MaximumLength(100);
        // асинхронне правило із запитом до MongoDB: один відгук автора на товар
        RuleFor(x => x).MustAsync(async (cmd, ct) => !await reviews.ExistsAsync(cmd.ProductId, cmd.AuthorId, ct))
            .WithName("AuthorId").WithMessage("Цей автор уже залишив відгук на товар");
    }
}

public sealed class CreateReviewCommandHandler(IReviewRepository reviews, IMapper mapper) : IRequestHandler<CreateReviewCommand, ReviewDto>
{
    public async Task<ReviewDto> Handle(CreateReviewCommand cmd, CancellationToken ct)
    {
        var review = new Review(cmd.ProductId, new ProductSnapshot(cmd.ProductName, cmd.ProductPrice),
            new Author(cmd.AuthorId, cmd.AuthorName), new Rating(cmd.Rating), cmd.Text, cmd.Pros);
        await reviews.AddAsync(review, ct);   // DuplicateKey (unique-індекс) → 409 у WebApi
        return mapper.Map<ReviewDto>(review);
    }
}
