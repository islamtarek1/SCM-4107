using System.Collections.Concurrent;

namespace SCM_4107.InventoryService.Data;

public sealed class InventoryStore
{
    private readonly IReadOnlyDictionary<string, int> _initialQuantities;
    private readonly IReadOnlyDictionary<string, int> _minimumQuantities;
    private readonly ConcurrentDictionary<string, int> _quantities;
    private readonly object _mutationLock = new();
    private readonly HashSet<string> _completedReleases = new(StringComparer.Ordinal);

    public InventoryStore(
        IReadOnlyDictionary<string, int> initialQuantities,
        IReadOnlyDictionary<string, int> minimumQuantities)
    {
        ArgumentNullException.ThrowIfNull(initialQuantities);
        ArgumentNullException.ThrowIfNull(minimumQuantities);

        _initialQuantities = new Dictionary<string, int>(initialQuantities);
        _minimumQuantities = new Dictionary<string, int>(minimumQuantities);
        _quantities = new ConcurrentDictionary<string, int>(_initialQuantities);
    }

    public bool TryGet(string resourceId, out int quantity)
    {
        return _quantities.TryGetValue(resourceId, out quantity);
    }

    public bool ContainsResource(string resourceId)
    {
        return _quantities.ContainsKey(resourceId);
    }

    public bool TryReserve(string resourceId, int quantity, out int remainingQuantity)
    {
        if (quantity <= 0)
        {
            remainingQuantity = _quantities.TryGetValue(resourceId, out int invalidQuantity)
                ? invalidQuantity
                : 0;
            return false;
        }

        lock (_mutationLock)
        {
            if (!_quantities.TryGetValue(resourceId, out remainingQuantity))
                return false;

            int minimum = _minimumQuantities.TryGetValue(resourceId, out int configuredMinimum)
                ? configuredMinimum
                : 0;
            int result = remainingQuantity - quantity;

            if (result < minimum)
                return false;

            if (!_quantities.TryUpdate(resourceId, result, remainingQuantity))
                return false;

            remainingQuantity = result;
            return true;
        }
    }

    /// <summary>
    /// Applies a signed adjustment delta. Positive values increase stock and negative values decrease
    /// stock. Zero and arithmetic overflow are rejected, and the result must meet resource minimums.
    /// </summary>
    public bool TryAdjust(string resourceId, int quantity, out int adjustedQuantity)
    {
        if (quantity == 0)
        {
            adjustedQuantity = _quantities.TryGetValue(resourceId, out int zeroQuantity)
                ? zeroQuantity
                : 0;
            return false;
        }

        lock (_mutationLock)
        {
            if (!_quantities.TryGetValue(resourceId, out adjustedQuantity))
                return false;

            int minimum = _minimumQuantities.TryGetValue(resourceId, out int configuredMinimum)
                ? configuredMinimum
                : 0;
            int result;

            try
            {
                result = checked(adjustedQuantity + quantity);
            }
            catch (OverflowException)
            {
                return false;
            }

            if (result < minimum)
                return false;

            if (!_quantities.TryUpdate(resourceId, result, adjustedQuantity))
                return false;

            adjustedQuantity = result;
            return true;
        }
    }

    public bool TryRelease(
        string resourceId,
        int quantity,
        string transactionId,
        out int remainingQuantity)
    {
        if (string.IsNullOrWhiteSpace(transactionId))
        {
            remainingQuantity = _quantities.TryGetValue(resourceId, out int missingReleaseId)
                ? missingReleaseId
                : 0;
            return false;
        }

        if (quantity <= 0)
        {
            remainingQuantity = _quantities.TryGetValue(resourceId, out int invalidQuantity)
                ? invalidQuantity
                : 0;
            return false;
        }

        lock (_mutationLock)
        {
            if (!_quantities.TryGetValue(resourceId, out remainingQuantity))
                return false;

            if (_completedReleases.Contains(transactionId))
                return false;

            int result;

            try
            {
                result = checked(remainingQuantity + quantity);
            }
            catch (OverflowException)
            {
                return false;
            }

            if (!_quantities.TryUpdate(resourceId, result, remainingQuantity))
                return false;

            _completedReleases.Add(transactionId);
            remainingQuantity = result;
            return true;
        }
    }

    public void Reset()
    {
        lock (_mutationLock)
        {
            foreach (KeyValuePair<string, int> item in _initialQuantities)
                _quantities[item.Key] = item.Value;

            foreach (string resourceId in _quantities.Keys)
            {
                if (!_initialQuantities.ContainsKey(resourceId))
                    _quantities.TryRemove(resourceId, out _);
            }

            _completedReleases.Clear();
        }
    }
}