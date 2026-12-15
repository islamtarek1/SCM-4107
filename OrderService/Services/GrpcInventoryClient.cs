using Grpc.Core;
using SCM_4107.InventoryService;

namespace SCM_4107.OrderService.Services;

public sealed class GrpcInventoryClient : IInventoryClient
{
    private readonly Inventory.InventoryClient _client;

    public GrpcInventoryClient(Inventory.InventoryClient client)
    {
        _client = client;
    }

    public async Task<InventoryOperationResult> GetStockAsync(
        string resourceId,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.GetStockAsync(
                new StockRequest { ResourceId = resourceId },
                cancellationToken: cancellationToken);
            return new InventoryOperationResult(true, response.AvailableQuantity, "Stock retrieved");
        }
        catch (RpcException exception)
        {
            return new InventoryOperationResult(
                false,
                0,
                exception.StatusCode == StatusCode.NotFound
                    ? "Resource not found"
                    : "Inventory service unavailable");
        }
    }

    public async Task<InventoryOperationResult> ReserveAsync(
        string resourceId,
        int quantity,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.ReserveStockAsync(
                new ReserveRequest { ResourceId = resourceId, Quantity = quantity },
                cancellationToken: cancellationToken);
            return new InventoryOperationResult(response.Success, response.RemainingQuantity, response.Message);
        }
        catch (RpcException)
        {
            return new InventoryOperationResult(false, 0, "Inventory service unavailable");
        }
    }

    public async Task<InventoryOperationResult> AdjustAsync(
        string resourceId,
        int delta,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.AdjustStockAsync(
                new AdjustRequest { ResourceId = resourceId, Quantity = delta },
                cancellationToken: cancellationToken);
            return new InventoryOperationResult(response.Success, response.NewQuantity, response.Message);
        }
        catch (RpcException)
        {
            return new InventoryOperationResult(false, 0, "Inventory service unavailable");
        }
    }

    public async Task<InventoryOperationResult> ReleaseAsync(
        string resourceId,
        int quantity,
        string transactionId,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.ReleaseStockAsync(
                new ReleaseRequest
                {
                    ResourceId = resourceId,
                    Quantity = quantity,
                    TransactionId = transactionId
                },
                cancellationToken: cancellationToken);
            return new InventoryOperationResult(
                response.Success,
                response.RemainingQuantity,
                response.Message);
        }
        catch (RpcException)
        {
            return new InventoryOperationResult(false, 0, "Inventory service unavailable");
        }
    }
}
