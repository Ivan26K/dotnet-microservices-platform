using AutoMapper;
using Orders.Bll.Dtos;
using Orders.Dal.Abstractions;
using Orders.Domain.Exceptions;
using Orders.Domain.Models;

namespace Orders.Bll.Services;

public interface ICustomerService
{
    Task<IReadOnlyList<CustomerDto>> GetAllAsync(CancellationToken ct);
    Task<CustomerDto> GetAsync(long id, CancellationToken ct);
    Task<CustomerDto> CreateAsync(CreateCustomerDto dto, CancellationToken ct);
    Task UpdateAsync(long id, CreateCustomerDto dto, CancellationToken ct);
    Task DeleteAsync(long id, CancellationToken ct);
}

public interface IProductService
{
    Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken ct);
    Task<ProductDto> GetAsync(long id, CancellationToken ct);
    Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct);
    Task UpdateAsync(long id, CreateProductDto dto, CancellationToken ct);
    Task DeleteAsync(long id, CancellationToken ct);
}

public interface IOrderService
{
    Task<IReadOnlyList<OrderDto>> GetAllAsync(CancellationToken ct);
    Task<OrderDto> GetAsync(long id, CancellationToken ct);
    Task<OrderDto> CreateAsync(CreateOrderDto dto, CancellationToken ct);
    Task ConfirmAsync(long id, CancellationToken ct);
    Task DeleteAsync(long id, CancellationToken ct);
}

public sealed class CustomerService(IUnitOfWork uow, IMapper mapper) : ICustomerService
{
    public async Task<IReadOnlyList<CustomerDto>> GetAllAsync(CancellationToken ct) =>
        mapper.Map<List<CustomerDto>>(await uow.Customers.GetAllAsync(ct));

    public async Task<CustomerDto> GetAsync(long id, CancellationToken ct) =>
        mapper.Map<CustomerDto>(await uow.Customers.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"Клієнта {id} не знайдено"));

    public async Task<CustomerDto> CreateAsync(CreateCustomerDto dto, CancellationToken ct)
    {
        var id = await uow.Customers.AddAsync(mapper.Map<Customer>(dto), ct);
        return await GetAsync(id, ct);
    }

    public async Task UpdateAsync(long id, CreateCustomerDto dto, CancellationToken ct)
    {
        var c = mapper.Map<Customer>(dto); c.Id = id;
        if (!await uow.Customers.UpdateAsync(c, ct)) throw new NotFoundException($"Клієнта {id} не знайдено");
    }

    public async Task DeleteAsync(long id, CancellationToken ct)
    {
        if (!await uow.Customers.DeleteAsync(id, ct)) throw new NotFoundException($"Клієнта {id} не знайдено");
    }
}

public sealed class ProductService(IUnitOfWork uow, IMapper mapper) : IProductService
{
    public async Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken ct) =>
        mapper.Map<List<ProductDto>>(await uow.Products.GetAllAsync(ct));

    public async Task<ProductDto> GetAsync(long id, CancellationToken ct) =>
        mapper.Map<ProductDto>(await uow.Products.GetByIdAsync(id, ct)
            ?? throw new NotFoundException($"Товар {id} не знайдено"));

    public async Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct)
    {
        var id = await uow.Products.AddAsync(mapper.Map<Product>(dto), ct);
        return await GetAsync(id, ct);
    }

    public async Task UpdateAsync(long id, CreateProductDto dto, CancellationToken ct)
    {
        var p = mapper.Map<Product>(dto); p.Id = id;
        if (!await uow.Products.UpdateAsync(p, ct)) throw new NotFoundException($"Товар {id} не знайдено");
    }

    public async Task DeleteAsync(long id, CancellationToken ct)
    {
        if (!await uow.Products.DeleteAsync(id, ct)) throw new NotFoundException($"Товар {id} не знайдено");
    }
}

public sealed class OrderService(IUnitOfWork uow, IMapper mapper) : IOrderService
{
    public async Task<IReadOnlyList<OrderDto>> GetAllAsync(CancellationToken ct) =>
        mapper.Map<List<OrderDto>>(await uow.Orders.GetAllAsync(ct));

    public async Task<OrderDto> GetAsync(long id, CancellationToken ct) =>
        mapper.Map<OrderDto>(await uow.Orders.GetWithItemsAsync(id, ct)
            ?? throw new NotFoundException($"Замовлення {id} не знайдено"));

    /// <summary>Створення замовлення: Orders + OrderItems в одній транзакції; назва й ціна — знімок з Products.</summary>
    public async Task<OrderDto> CreateAsync(CreateOrderDto dto, CancellationToken ct)
    {
        if (dto.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
            throw new ValidationException("Товар не може повторюватися в замовленні");

        await uow.BeginTransactionAsync(ct: ct);
        try
        {
            _ = await uow.Customers.GetByIdAsync(dto.CustomerId, ct)
                ?? throw new NotFoundException($"Клієнта {dto.CustomerId} не знайдено");

            var products = (await uow.Products.GetByIdsAsync(dto.Items.Select(i => i.ProductId), ct)).ToDictionary(p => p.Id);
            var items = dto.Items.Select(i =>
            {
                if (!products.TryGetValue(i.ProductId, out var p)) throw new NotFoundException($"Товар {i.ProductId} не знайдено");
                return new OrderItem { ProductId = p.Id, ProductName = p.Name, UnitPrice = p.Price, Quantity = i.Quantity };
            }).ToList();

            var order = new Order { CustomerId = dto.CustomerId, Status = OrderStatus.New, Total = items.Sum(i => i.UnitPrice * i.Quantity) };
            var orderId = await uow.Orders.AddAsync(order, ct);
            foreach (var item in items) { item.OrderId = orderId; await uow.Orders.AddItemAsync(item, ct); }

            await uow.CommitAsync(ct);
            return await GetAsync(orderId, ct);
        }
        catch { await uow.RollbackAsync(ct); throw; }
    }

    /// <summary>Підтвердження: процедура змінює статус, сервіс зменшує залишки; брак товару — відкат усього.</summary>
    public async Task ConfirmAsync(long id, CancellationToken ct)
    {
        await uow.BeginTransactionAsync(ct: ct);
        try
        {
            var order = await uow.Orders.GetWithItemsAsync(id, ct) ?? throw new NotFoundException($"Замовлення {id} не знайдено");
            await uow.Orders.ConfirmAsync(id, ct); // THROW 50001/50002 → NotFound/BusinessConflict
            foreach (var item in order.Items)
                if (!await uow.Products.DecrementStockAsync(item.ProductId, item.Quantity, ct))
                    throw new BusinessConflictException($"Недостатньо товару «{item.ProductName}» на складі");
            await uow.CommitAsync(ct);
        }
        catch { await uow.RollbackAsync(ct); throw; }
    }

    public async Task DeleteAsync(long id, CancellationToken ct)
    {
        var order = await uow.Orders.GetByIdAsync(id, ct) ?? throw new NotFoundException($"Замовлення {id} не знайдено");
        if (order.Status == OrderStatus.Confirmed) throw new BusinessConflictException("Підтверджене замовлення не можна видалити");
        await uow.Orders.DeleteAsync(id, ct);
    }
}
