using AutoMapper;
using Catalog.Bll.Dtos;
using Catalog.Bll.Specifications;
using Catalog.Dal.Repositories;
using Catalog.Domain.Entities;
using Catalog.Domain.Exceptions;

namespace Catalog.Bll.Services;

public interface IProductService
{
    Task<PagedResult<ProductDto>> GetListAsync(ProductQuery query, CancellationToken ct);
    Task<ProductDetailsDto> GetByIdAsync(int id, CancellationToken ct);
    Task<IReadOnlyList<ProductDto>> GetLowStockAsync(int threshold, CancellationToken ct);
    Task<IReadOnlyList<ProductDto>> GetRecentlyTaggedAsync(string tag, int days, CancellationToken ct);
    Task<ProductDto> CreateAsync(CreateProductDto input, CancellationToken ct);
    Task UpdateAsync(int id, UpdateProductDto input, CancellationToken ct);
    Task RemoveStockAsync(int id, int quantity, CancellationToken ct);
    Task AddStockAsync(int id, int quantity, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
}

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct);
    Task<CategoryWithProductsDto> GetWithProductsAsync(int id, CancellationToken ct);
}

/// <summary>Сервіс не звертається до EF напряму — лише через репозиторії та Unit of Work.</summary>
public sealed class ProductService(IUnitOfWork uow, IMapper mapper) : IProductService
{
    public async Task<PagedResult<ProductDto>> GetListAsync(ProductQuery q, CancellationToken ct)
    {
        var total = await uow.Products.CountAsync(new ProductsFilterSpec(q, paged: false), ct);   // COUNT(*) у БД
        var items = await uow.Products.ListAsync(new ProductsFilterSpec(q), ct);                  // OFFSET/FETCH у БД
        return new PagedResult<ProductDto>(mapper.Map<List<ProductDto>>(items), total, q.EffectivePage, q.EffectivePageSize);
    }

    public async Task<ProductDetailsDto> GetByIdAsync(int id, CancellationToken ct)
        => mapper.Map<ProductDetailsDto>(await uow.Products.GetWithDetailsAsync(id, ct)
           ?? throw new EntityNotFoundException(nameof(Product), id));

    public async Task<IReadOnlyList<ProductDto>> GetLowStockAsync(int threshold, CancellationToken ct)
        => mapper.Map<List<ProductDto>>(await uow.Products.ListAsync(new LowStockProductsSpec(threshold), ct));

    public async Task<IReadOnlyList<ProductDto>> GetRecentlyTaggedAsync(string tag, int days, CancellationToken ct)
        => mapper.Map<List<ProductDto>>(await uow.ProductTags.GetRecentlyTaggedAsync(tag, DateTime.UtcNow.AddDays(-days), ct));

    public async Task<ProductDto> CreateAsync(CreateProductDto input, CancellationToken ct)
    {
        // правила, що потребують даних з БД, — у сервісі
        if (await uow.Products.ExistsBySkuAsync(input.Sku, ct))
            throw new ConflictException($"Товар із SKU '{input.Sku}' уже існує");
        if (!await uow.Categories.ExistsAsync(input.CategoryId, ct))
            throw new ValidationException($"Категорії {input.CategoryId} не існує");

        var product = new Product(input.Sku, input.Name, input.Price, input.CategoryId, input.BrandId); // інваріанти — у сутності
        if (input.InitialStock > 0) product.AddStock(input.InitialStock);
        await uow.Products.AddAsync(product, ct);
        await uow.SaveChangesAsync(ct);
        return mapper.Map<ProductDto>(product);
    }

    public async Task UpdateAsync(int id, UpdateProductDto input, CancellationToken ct)
    {
        var product = await uow.Products.GetByIdAsync(id, ct) ?? throw new EntityNotFoundException(nameof(Product), id);
        product.Rename(input.Name);
        product.ChangePrice(input.Price);
        await uow.SaveChangesAsync(ct);
    }

    public async Task RemoveStockAsync(int id, int quantity, CancellationToken ct)
    {
        var product = await uow.Products.GetByIdAsync(id, ct) ?? throw new EntityNotFoundException(nameof(Product), id);
        product.RemoveStock(quantity);   // DomainException → 409
        await uow.SaveChangesAsync(ct);
    }

    public async Task AddStockAsync(int id, int quantity, CancellationToken ct)
    {
        var product = await uow.Products.GetByIdAsync(id, ct) ?? throw new EntityNotFoundException(nameof(Product), id);
        product.AddStock(quantity);
        await uow.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var product = await uow.Products.GetByIdAsync(id, ct) ?? throw new EntityNotFoundException(nameof(Product), id);
        uow.Products.Delete(product);
        await uow.SaveChangesAsync(ct);
    }
}

public sealed class CategoryService(IUnitOfWork uow, IMapper mapper) : ICategoryService
{
    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct)
        => mapper.Map<List<CategoryDto>>(await uow.Categories.GetAllAsync(ct));

    public async Task<CategoryWithProductsDto> GetWithProductsAsync(int id, CancellationToken ct)
        => mapper.Map<CategoryWithProductsDto>(await uow.Categories.GetWithProductsAsync(id, ct)
           ?? throw new EntityNotFoundException(nameof(Category), id));
}
