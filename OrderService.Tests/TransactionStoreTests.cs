using SCM_4107.OrderService.Services;

namespace OrderService.Tests;

public class TransactionStoreTests
{
    [Fact]
    public void CreateGetUpdateAndDeleteTransaction()
    {
        var store = new TransactionStore();

        var created = store.Create("4107-R2", 10);
        Assert.NotEqual("", created.Id);
        Assert.True(store.TryGet(created.Id, out var retrieved));
        Assert.Equal(created.Id, retrieved!.Id);

        Assert.True(store.TryUpdate(created.Id, 12, out var updated));
        Assert.Equal(12, updated!.Quantity);

        Assert.True(store.TryDelete(created.Id));
        Assert.False(store.TryGet(created.Id, out _));
    }
}
