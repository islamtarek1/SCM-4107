namespace SCM_4107.OrderService.WebSockets;

public sealed record TransactionNotification(
    string TransactionId,
    string ResourceId,
    string EventType,
    int RemainingCapacity);

public sealed record SubscriptionMessage(string? Type, string? ResourceId);

public sealed record SubscriptionResponse(
    string Type,
    string? ResourceId = null,
    string? Message = null);
