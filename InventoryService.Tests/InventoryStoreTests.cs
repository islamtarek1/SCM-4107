using SCM_4107.InventoryService.Data;

namespace InventoryService.Tests;

public class InventoryStoreTests
{
    private static InventoryStore CreateStore()
    {
        var initial = new Dictionary<string, int>
        {
            ["4107-R1"] = 4127,
            ["4107-R2"] = 4132,
            ["4107-R3"] = 4137
        };
        var minimum = new Dictionary<string, int>
        {
            ["4107-R1"] = 2
        };

        return new InventoryStore(initial, minimum);
    }

    [Fact]
    public void InitialQuantities_AreLoaded()
    {
        var store = CreateStore();

        Assert.True(store.TryGet("4107-R1", out int r1));
        Assert.True(store.TryGet("4107-R2", out int r2));
        Assert.True(store.TryGet("4107-R3", out int r3));
        Assert.Equal(4127, r1);
        Assert.Equal(4132, r2);
        Assert.Equal(4137, r3);
    }

    [Fact]
    public void R1_CannotFallBelowMinimum()
    {
        var store = CreateStore();
        Assert.True(store.TryReserve("4107-R1", 4125, out int remaining));
        Assert.Equal(2, remaining);

        Assert.False(store.TryReserve("4107-R1", 1, out remaining));
        Assert.Equal(2, remaining);
    }

    [Fact]
    public void RejectedOperationsLeaveStateUnchanged()
    {
        var store = CreateStore();

        Assert.False(store.TryReserve("4107-R1", 4126, out _));
        Assert.True(store.TryGet("4107-R1", out int r1));
        Assert.Equal(4127, r1);

        Assert.False(store.TryAdjust("4107-R2", -4133, out _));
        Assert.True(store.TryGet("4107-R2", out int r2));
        Assert.Equal(4132, r2);

        Assert.False(store.TryReserve("missing", 1, out _));
        Assert.False(store.TryReserve("4107-R3", 0, out _));
    }

    [Fact]
    public void PositiveAdjustment_IncreasesStock()
    {
        var store = CreateStore();

        Assert.True(store.TryAdjust("4107-R2", 25, out int adjusted));
        Assert.Equal(4157, adjusted);
    }

    [Fact]
    public void NegativeAdjustment_DecreasesStockWithinMinimum()
    {
        var store = CreateStore();

        Assert.True(store.TryAdjust("4107-R1", -100, out int adjusted));
        Assert.Equal(4027, adjusted);
        Assert.False(store.TryAdjust("4107-R1", -4026, out adjusted));
        Assert.Equal(4027, adjusted);
    }

    [Fact]
    public void ZeroAdjustment_IsRejectedWithoutChangingState()
    {
        var store = CreateStore();

        Assert.False(store.TryAdjust("4107-R1", 0, out int adjusted));
        Assert.Equal(4127, adjusted);
        Assert.True(store.TryGet("4107-R1", out int current));
        Assert.Equal(4127, current);
    }

    [Fact]
    public void OverflowAdjustment_IsRejectedWithoutChangingState()
    {
        var store = CreateStore();

        Assert.False(store.TryAdjust("4107-R3", int.MaxValue, out int adjusted));
        Assert.Equal(4137, adjusted);
        Assert.True(store.TryGet("4107-R3", out int current));
        Assert.Equal(4137, current);
    }

    [Fact]
    public void Reset_RestoresInitialQuantities()
    {
        var store = CreateStore();
        Assert.True(store.TryReserve("4107-R1", 100, out _));
        Assert.True(store.TryAdjust("4107-R2", -32, out _));
        Assert.True(store.TryRelease("4107-R3", 10, "release-reset-test", out _));

        store.Reset();

        Assert.True(store.TryGet("4107-R1", out int r1));
        Assert.True(store.TryGet("4107-R2", out int r2));
        Assert.True(store.TryGet("4107-R3", out int r3));
        Assert.Equal(4127, r1);
        Assert.Equal(4132, r2);
        Assert.Equal(4137, r3);
    }

    [Fact]
    public async Task ResetDoesNotInterleaveWithConcurrentMutation()
    {
        var store = CreateStore();
        var tasks = new List<Task>();

        for (int i = 0; i < 20; i++)
        {
            tasks.Add(Task.Run(() => store.TryAdjust("4107-R2", 1, out _)));
            tasks.Add(Task.Run(() => store.Reset()));
        }

        await Task.WhenAll(tasks);

        Assert.True(store.TryGet("4107-R1", out int r1));
        Assert.True(store.TryGet("4107-R2", out int r2));
        Assert.True(store.TryGet("4107-R3", out int r3));
        Assert.InRange(r1, 2, 4127);
        Assert.InRange(r2, 0, 4152);
        Assert.Equal(4137, r3);
    }

    [Fact]
    public void DuplicateRelease_IsRejectedAndStateIsUnchanged()
    {
        var store = CreateStore();

        Assert.True(store.TryRelease("4107-R2", 15, "transaction-1", out int firstRelease));
        Assert.Equal(4147, firstRelease);
        Assert.False(store.TryRelease("4107-R2", 15, "transaction-1", out int duplicateRelease));
        Assert.Equal(4147, duplicateRelease);
        Assert.True(store.TryGet("4107-R2", out int current));
        Assert.Equal(4147, current);
    }

    [Fact]
    public void ReleaseRequiresTransactionId()
    {
        var store = CreateStore();

        Assert.False(store.TryRelease("4107-R2", 10, "", out int remaining));
        Assert.Equal(4132, remaining);
        Assert.True(store.TryGet("4107-R2", out int current));
        Assert.Equal(4132, current);
    }
}
