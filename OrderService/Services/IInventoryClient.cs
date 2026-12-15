namespace SCM_4107.OrderService.Services;

public interface IInventoryClient
{
    Task<InventoryOperationResult> GetStockAsync(string resourceId, CancellationToken cancellationToken);
    Task<InventoryOperationResult> ReserveAsync(string resourceId, int quantity, CancellationToken cancellationToken);
    Task<InventoryOperationResult> AdjustAsync(string resourceId, int delta, CancellationToken cancellationToken);
    Task<InventoryOperationResult> ReleaseAsync(
        string resourceId,
        int quantity,
        string transactionId,
        CancellationToken cancellationToken);
}

public sealed record InventoryOperationResult(
    bool Success,
    int Quantity,
    string Message);
