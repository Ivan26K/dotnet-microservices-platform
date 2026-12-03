using AutoMapper;
using MongoDB.Bson;
using Reviews.Application.Common.Models;
using Reviews.Domain.Entities;

namespace Reviews.Application.Common.Mapping;

/// <summary>Entity → DTO: ObjectId → string, Value Objects (Author, Rating, ProductSnapshot) і вкладений масив коментарів.</summary>
public class ReviewsProfile : Profile
{
    public ReviewsProfile()
    {
        CreateMap<ObjectId, string>().ConvertUsing(id => id.ToString());

        CreateMap<Comment, CommentDto>()
            .ForCtorParam(nameof(CommentDto.AuthorId), o => o.MapFrom(c => c.Author.UserId))
            .ForCtorParam(nameof(CommentDto.AuthorName), o => o.MapFrom(c => c.Author.DisplayName));

        CreateMap<Review, ReviewDto>()
            .ForCtorParam(nameof(ReviewDto.ProductName), o => o.MapFrom(r => r.Product.Name))
            .ForCtorParam(nameof(ReviewDto.AuthorName), o => o.MapFrom(r => r.Author.DisplayName))
            .ForCtorParam(nameof(ReviewDto.Rating), o => o.MapFrom(r => r.Rating.Value))
            .ForCtorParam(nameof(ReviewDto.CommentsCount), o => o.MapFrom(r => r.Comments.Count));

        CreateMap<Review, ReviewDetailsDto>()
            .ForCtorParam(nameof(ReviewDetailsDto.ProductName), o => o.MapFrom(r => r.Product.Name))
            .ForCtorParam(nameof(ReviewDetailsDto.ProductPrice), o => o.MapFrom(r => r.Product.Price))
            .ForCtorParam(nameof(ReviewDetailsDto.AuthorId), o => o.MapFrom(r => r.Author.UserId))
            .ForCtorParam(nameof(ReviewDetailsDto.AuthorName), o => o.MapFrom(r => r.Author.DisplayName))
            .ForCtorParam(nameof(ReviewDetailsDto.Rating), o => o.MapFrom(r => r.Rating.Value));
    }
}
