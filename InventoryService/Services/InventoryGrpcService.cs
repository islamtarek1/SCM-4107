using Grpc.Core;
using SCM_4107.InventoryService.Data;

namespace SCM_4107.InventoryService;

public class InventoryGrpcService : Inventory.InventoryBase
{
    private readonly InventoryStore _inventory;

    public InventoryGrpcService(InventoryStore inventory)
    {
        _inventory = inventory;
    }

    public override Task<StockResponse> GetStock(
        StockRequest request, ServerCallContext context)
    {
        if (!_inventory.TryGet(request.ResourceId, out int quantity))
            throw new RpcException(new Status(StatusCode.NotFound, "Resource not found"));

        return Task.FromResult(new StockResponse
        {
            ResourceId = request.ResourceId,
            AvailableQuantity = quantity
        });
    }

    public override Task<ReserveResponse> ReserveStock(
        ReserveRequest request, ServerCallContext context)
    {
        if (!_inventory.ContainsResource(request.ResourceId))
            return Task.FromResult(new ReserveResponse { Success = false, Message = "Resource not found" });

        if (request.Quantity <= 0)
            return Task.FromResult(new ReserveResponse { Success = false, Message = "Invalid quantity" });

        int remaining;
        if (!_inventory.TryReserve(request.ResourceId, request.Quantity, out remaining))
            return Task.FromResult(new ReserveResponse
            {
                Success = false,
                Message = "Insufficient stock",
                RemainingQuantity = _inventory.TryGet(request.ResourceId, out int current) ? current : 0
            });

        return Task.FromResult(new ReserveResponse
        {
            Success = true,
            Message = "Stock reserved successfully",
            RemainingQuantity = remaining
        });
    }

    public override Task<AdjustResponse> AdjustStock(
        AdjustRequest request, ServerCallContext context)
    {
        if (!_inventory.ContainsResource(request.ResourceId))
            return Task.FromResult(new AdjustResponse { Success = false, Message = "Resource not found" });

        if (request.Quantity == 0)
            return Task.FromResult(new AdjustResponse
            {
                Success = false,
                Message = "Invalid quantity",
                NewQuantity = _inventory.TryGet(request.ResourceId, out int current) ? current : 0
            });

        int newQuantity;
        if (!_inventory.TryAdjust(request.ResourceId, request.Quantity, out newQuantity))
            return Task.FromResult(new AdjustResponse
            {
                Success = false,
                Message = "Adjustment would violate minimum stock",
                NewQuantity = _inventory.TryGet(request.ResourceId, out int current) ? current : 0
            });

        return Task.FromResult(new AdjustResponse
        {
            Success = true,
            Message = "Stock adjusted successfully",
            NewQuantity = newQuantity
        });
    }

    public override Task<ReleaseResponse> ReleaseStock(
        ReleaseRequest request, ServerCallContext context)
    {
        if (!_inventory.ContainsResource(request.ResourceId))
            return Task.FromResult(new ReleaseResponse { Success = false, Message = "Resource not found" });

        if (request.Quantity <= 0)
            return Task.FromResult(new ReleaseResponse { Success = false, Message = "Invalid quantity" });

        if (string.IsNullOrWhiteSpace(request.TransactionId))
            return Task.FromResult(new ReleaseResponse { Success = false, Message = "Transaction ID is required" });

        int remaining;
        if (!_inventory.TryRelease(
            request.ResourceId,
            request.Quantity,
            request.TransactionId,
            out remaining))
        {
            return Task.FromResult(new ReleaseResponse
            {
                Success = false,
                Message = "Duplicate or failed release",
                RemainingQuantity = remaining
            });
        }

        return Task.FromResult(new ReleaseResponse
        {
            Success = true,
            Message = "Stock released successfully",
            RemainingQuantity = remaining
        });
    }

    public override Task<ResetResponse> ResetInventory(
        ResetRequest request, ServerCallContext context)
    {
        _inventory.Reset();

        return Task.FromResult(new ResetResponse
        {
            Success = true,
            Message = "Inventory reset successfully"
        });
    }
}