using System.Collections.Concurrent;
using SCM_4107.OrderService.Models;

namespace SCM_4107.OrderService.Services;

public sealed class TransactionStore
{
    private readonly ConcurrentDictionary<string, Transaction> _transactions = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public Transaction Create(string resourceId, int quantity)
    {
        lock (_lock)
        {
            string id;
            do
            {
                id = Guid.NewGuid().ToString("D");
            } while (_transactions.ContainsKey(id));

            var now = DateTimeOffset.UtcNow;
            var transaction = new Transaction
            {
                Id = id,
                ResourceId = resourceId,
                Quantity = quantity,
                CreatedAt = now,
                UpdatedAt = now
            };

            _transactions[id] = transaction;
            return transaction;
        }
    }

    public bool TryGet(string id, out Transaction? transaction)
    {
        return _transactions.TryGetValue(id, out transaction);
    }

    public bool TryUpdate(string id, int quantity, out Transaction? transaction)
    {
        lock (_lock)
        {
            if (!_transactions.TryGetValue(id, out Transaction? existing) || existing is null)
            {
                transaction = null;
                return false;
            }

            transaction = new Transaction
            {
                Id = existing.Id,
                ResourceId = existing.ResourceId,
                Quantity = quantity,
                CreatedAt = existing.CreatedAt,
                UpdatedAt = DateTimeOffset.UtcNow
            };

            _transactions[id] = transaction;
            return true;
        }
    }

    public bool TryDelete(string id)
    {
        lock (_lock)
        {
            return _transactions.TryRemove(id, out _);
        }
    }

    public int Count => _transactions.Count;
}
