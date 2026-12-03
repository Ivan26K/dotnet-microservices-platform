using Catalog.Bll.Dtos;
using Catalog.Bll.Services;
using Catalog.Domain.Exceptions;
using Catalog.Grpc;
using Grpc.Core;

namespace Catalog.Api.Grpc;

/// <summary>gRPC-адаптер над тим самим IProductService (з кешем), що й REST-контролер.</summary>
public sealed class CatalogGrpcService(IProductService products, ILogger<CatalogGrpcService> logger) : CatalogService.CatalogServiceBase
{
    public override async Task<ProductReply> GetProduct(GetProductRequest request, ServerCallContext context)
    {
        if (request.Id <= 0) throw new RpcException(new Status(StatusCode.InvalidArgument, "Id must be positive"));
        try
        {
            return ToReply(await products.GetByIdAsync(request.Id, context.CancellationToken));
        }
        catch (EntityNotFoundException ex)
        {
            throw new RpcException(new Status(StatusCode.NotFound, ex.Message));
        }
    }

    public override async Task<ProductsReply> GetProductsByIds(GetProductsByIdsRequest request, ServerCallContext context)
    {
        if (request.Ids.Count is 0 or > 100) throw new RpcException(new Status(StatusCode.InvalidArgument, "1..100 ids expected"));
        if (request.Ids.Any(id => id <= 0)) throw new RpcException(new Status(StatusCode.InvalidArgument, "Ids must be positive"));

        var reply = new ProductsReply();
        foreach (var id in request.Ids.Distinct())
        {
            try { reply.Products.Add(ToReply(await products.GetByIdAsync(id, context.CancellationToken))); }
            catch (EntityNotFoundException) { logger.LogDebug("Product {ProductId} not found for gRPC batch", id); }
        }
        return reply;
    }

    private static ProductReply ToReply(ProductDetailsDto p) => new()
    {
        Id = p.Id, Name = p.Name, Sku = p.Sku, Price = (double)p.Price, AvailableStock = p.AvailableStock,
        Category = p.CategoryName ?? "", Brand = p.BrandName ?? ""
    };
}
