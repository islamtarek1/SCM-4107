using System.ComponentModel.DataAnnotations;

namespace SCM_4107.OrderService.Models;

public sealed class CreateTransactionRequest
{
    [Required]
    public string ResourceId { get; init; } = "";

    [Range(1, int.MaxValue)]
    public int Quantity { get; init; }
}

public sealed class UpdateTransactionRequest
{
    [Range(1, int.MaxValue)]
    public int Quantity { get; init; }
}
