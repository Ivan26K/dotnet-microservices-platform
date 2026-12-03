using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Orders.Bll.Services;
using Orders.Domain.Exceptions;
using Orders.Grpc;

namespace Orders.Api.Grpc;

/// <summary>gRPC-адаптер над IOrderService (Лаб. 02): доменні винятки → RpcException з правильним кодом.</summary>
public sealed class OrdersGrpcService(IOrderService orders) : OrdersService.OrdersServiceBase
{
    public override async Task<OrderReply> GetOrder(GetOrderRequest request, ServerCallContext context)
    {
        if (request.Id <= 0) throw new RpcException(new Status(StatusCode.InvalidArgument, "Id must be positive"));
        try
        {
            var o = await orders.GetAsync(request.Id, context.CancellationToken);
            var reply = new OrderReply
            {
                Id = o.Id, CustomerId = o.CustomerId, Status = o.Status, Total = (double)o.Total,
                CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(o.CreatedAt, DateTimeKind.Utc))
            };
            reply.Items.AddRange(o.Items.Select(i => new OrderItem
            {
                ProductId = i.ProductId, ProductName = i.ProductName, UnitPrice = (double)i.UnitPrice, Quantity = i.Quantity
            }));
            return reply;
        }
        catch (NotFoundException ex)
        {
            throw new RpcException(new Status(StatusCode.NotFound, ex.Message));
        }
    }
}
