using System.Data;
using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Orders.Bll.Dtos;
using Orders.Bll.Mapping;
using Orders.Bll.Services;
using Orders.Dal.Abstractions;
using Orders.Domain.Exceptions;
using Orders.Domain.Models;

namespace Orders.Tests;

public class OrderServiceTests
{
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IOrderRepository> _orders = new();
    private readonly Mock<IProductRepository> _products = new();
    private readonly Mock<ICustomerRepository> _customers = new();
    private readonly OrderService _sut;

    public OrderServiceTests()
    {
        _uow.SetupGet(u => u.Orders).Returns(_orders.Object);
        _uow.SetupGet(u => u.Products).Returns(_products.Object);
        _uow.SetupGet(u => u.Customers).Returns(_customers.Object);
        var mapper = new MapperConfiguration(c => c.AddProfile<OrdersProfile>(), NullLoggerFactory.Instance).CreateMapper();
        _sut = new OrderService(_uow.Object, mapper);
    }

    [Fact]
    public async Task Confirm_missing_order_throws_NotFound_and_rolls_back()
    {
        _orders.Setup(o => o.GetWithItemsAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync((Order?)null);

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.ConfirmAsync(42, default));

        _uow.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        _uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Confirm_with_insufficient_stock_throws_Conflict_and_rolls_back()
    {
        var order = new Order { Id = 1, Status = OrderStatus.New, Items = { new OrderItem { ProductId = 7, ProductName = "Монітор", Quantity = 99 } } };
        _orders.Setup(o => o.GetWithItemsAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        _products.Setup(p => p.DecrementStockAsync(7, 99, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        await Assert.ThrowsAsync<BusinessConflictException>(() => _sut.ConfirmAsync(1, default));

        _orders.Verify(o => o.ConfirmAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        _uow.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        _uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Confirm_happy_path_commits()
    {
        var order = new Order { Id = 1, Status = OrderStatus.New, Items = { new OrderItem { ProductId = 7, Quantity = 1 } } };
        _orders.Setup(o => o.GetWithItemsAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        _products.Setup(p => p.DecrementStockAsync(7, 1, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await _sut.ConfirmAsync(1, default);

        _uow.Verify(u => u.BeginTransactionAsync(IsolationLevel.ReadCommitted, It.IsAny<CancellationToken>()), Times.Once);
        _uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_takes_name_and_price_snapshot_from_products()
    {
        _customers.Setup(c => c.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new Customer { Id = 1 });
        _products.Setup(p => p.GetByIdsAsync(It.IsAny<IEnumerable<long>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Product { Id = 5, Name = "Мишка", Price = 450, Stock = 10 }]);
        _orders.Setup(o => o.AddAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>())).ReturnsAsync(100);
        _orders.Setup(o => o.GetWithItemsAsync(100, It.IsAny<CancellationToken>())).ReturnsAsync(new Order { Id = 100 });
        OrderItem? saved = null;
        _orders.Setup(o => o.AddItemAsync(It.IsAny<OrderItem>(), It.IsAny<CancellationToken>())).Callback<OrderItem, CancellationToken>((i, _) => saved = i);

        await _sut.CreateAsync(new CreateOrderDto { CustomerId = 1, Items = { new CreateOrderItemDto { ProductId = 5, Quantity = 2 } } }, default);

        Assert.NotNull(saved);
        Assert.Equal("Мишка", saved!.ProductName);
        Assert.Equal(450, saved.UnitPrice);
        _uow.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_for_missing_customer_throws_NotFound()
    {
        _customers.Setup(c => c.GetByIdAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync((Customer?)null);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.CreateAsync(new CreateOrderDto { CustomerId = 9, Items = { new CreateOrderItemDto { ProductId = 1, Quantity = 1 } } }, default));
    }
}
