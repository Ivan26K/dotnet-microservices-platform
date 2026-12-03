using AutoMapper;
using Catalog.Bll.Dtos;
using Catalog.Domain.Entities;

namespace Catalog.Bll.Mapping;

public class CatalogProfile : Profile
{
    public CatalogProfile()
    {
        CreateMap<Product, ProductDto>()
            .ForCtorParam(nameof(ProductDto.CategoryName), o => o.MapFrom(s => s.Category != null ? s.Category.Name : null))
            .ForCtorParam(nameof(ProductDto.BrandName), o => o.MapFrom(s => s.Brand != null ? s.Brand.Name : null));
        CreateMap<Product, ProductDetailsDto>()
            .ForCtorParam(nameof(ProductDetailsDto.CategoryName), o => o.MapFrom(s => s.Category.Name))
            .ForCtorParam(nameof(ProductDetailsDto.BrandName), o => o.MapFrom(s => s.Brand != null ? s.Brand.Name : null))
            .ForCtorParam(nameof(ProductDetailsDto.Description), o => o.MapFrom(s => s.Detail != null ? s.Detail.Description : null))
            .ForCtorParam(nameof(ProductDetailsDto.WarrantyMonths), o => o.MapFrom(s => s.Detail != null ? (int?)s.Detail.WarrantyMonths : null))
            .ForCtorParam(nameof(ProductDetailsDto.Tags), o => o.MapFrom(s => s.ProductTags.Select(t => t.Tag.Name).ToList()));
        CreateMap<Category, CategoryDto>();
        CreateMap<Category, CategoryWithProductsDto>();
    }
}
