namespace SCM_4107.OrderService.Models;

public sealed class Transaction
{
    public required string Id { get; init; }
    public required string ResourceId { get; init; }
    public required int Quantity { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}
