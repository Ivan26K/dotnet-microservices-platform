using AutoMapper;
using Catalog.Bll.Dtos;
using Catalog.Bll.Mapping;
using Catalog.Bll.Services;
using Catalog.Bll.Specifications;
using Catalog.Bll.Validation;
using Catalog.Dal;
using Catalog.Dal.Repositories;
using Catalog.Domain.Entities;
using Catalog.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Catalog.Tests;

public class ProductEntityTests
{
    [Fact] public void Price_must_be_positive() => Assert.Throws<DomainException>(() => new Product("A-1", "X", 0, 1));

    [Fact]
    public void RemoveStock_more_than_available_throws()
    {
        var p = new Product("A-1", "X", 10, 1);
        p.AddStock(2);
        Assert.Throws<DomainException>(() => p.RemoveStock(3));
        p.RemoveStock(2);
        Assert.Equal(0, p.AvailableStock);
    }
}

public class MappingAndValidationTests
{
    [Fact]
    public void AutoMapper_configuration_is_valid()
        => new MapperConfiguration(c => c.AddProfile<CatalogProfile>(), NullLoggerFactory.Instance).AssertConfigurationIsValid();

    [Fact]
    public void Empty_name_and_bad_sku_fail_validation()
    {
        var r = new CreateProductDtoValidator().Validate(new CreateProductDto { Sku = "bad sku", Name = "", Price = 0, CategoryId = 1 });
        Assert.Contains(r.Errors, e => e.PropertyName == "Name");
        Assert.Contains(r.Errors, e => e.PropertyName == "Sku");
        Assert.Contains(r.Errors, e => e.PropertyName == "Price");
    }
}

public class ProductServiceTests : IDisposable
{
    private readonly CatalogDbContext _db;
    private readonly ProductService _sut;

    public ProductServiceTests()
    {
        _db = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _db.Database.EnsureCreated();   // HasData-довідники
        var mapper = new MapperConfiguration(c => c.AddProfile<CatalogProfile>(), NullLoggerFactory.Instance).CreateMapper();
        _sut = new ProductService(new UnitOfWork(_db), mapper);
    }

    [Fact]
    public async Task Create_duplicate_sku_throws_Conflict()
    {
        var dto = new CreateProductDto { Sku = "NB-777", Name = "Laptop", Price = 100, CategoryId = 1 };
        await _sut.CreateAsync(dto, default);
        await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateAsync(dto, default));
    }

    [Fact]
    public async Task Get_missing_product_throws_NotFound()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => _sut.GetByIdAsync(999, default));

    [Fact]
    public async Task Paging_returns_total_count_of_all_matching_rows()
    {
        await DbInitializer.SeedAsync(_db, NullLogger.Instance);
        await DbInitializer.SeedAsync(_db, NullLogger.Instance);  // ідемпотентність: без дублів
        var page = await _sut.GetListAsync(new ProductQuery(Page: 2, PageSize: 5), default);
        Assert.Equal(12, page.TotalCount);
        Assert.Equal(5, page.Items.Count);
        Assert.Equal(3, page.TotalPages);
        Assert.True(page.HasNext && page.HasPrevious);
    }

    [Fact]
    public async Task Filter_and_sort_by_price_desc()
    {
        await DbInitializer.SeedAsync(_db, NullLogger.Instance);
        var page = await _sut.GetListAsync(new ProductQuery(CategoryId: 3, SortBy: "price", SortDir: "desc"), default);
        Assert.Equal(3, page.TotalCount);
        Assert.True(page.Items.Zip(page.Items.Skip(1)).All(x => x.First.Price >= x.Second.Price));
    }

    public void Dispose() => _db.Dispose();
}
