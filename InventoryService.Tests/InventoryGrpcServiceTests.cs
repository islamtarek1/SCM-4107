using Grpc.Core;
using SCM_4107.InventoryService;
using SCM_4107.InventoryService.Data;

namespace InventoryService.Tests;

public class InventoryGrpcServiceTests
{
    private static InventoryGrpcService CreateService()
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

        return new InventoryGrpcService(new InventoryStore(initial, minimum));
    }

    [Fact]
    public async Task GetStock_ReturnsStockForValidResource()
    {
        var service = CreateService();

        var response = await service.GetStock(
            new StockRequest { ResourceId = "4107-R2" },
            null!);

        Assert.Equal("4107-R2", response.ResourceId);
        Assert.Equal(4132, response.AvailableQuantity);
    }

    [Fact]
    public async Task GetStockRejectsInvalidResource()
    {
        var service = CreateService();

        try
        {
            await service.GetStock(
                new StockRequest { ResourceId = "invalid" },
                null!);
            Assert.Fail("GetStock should reject an invalid resource.");
        }
        catch (RpcException exception)
        {
            Assert.Equal(StatusCode.NotFound, exception.StatusCode);
        }
    }

    [Fact]
    public async Task ReserveStockRejectsInsufficientStockWithoutChangingInventory()
    {
        var service = CreateService();

        var response = await service.ReserveStock(
            new ReserveRequest { ResourceId = "4107-R1", Quantity = 4126 },
            null!);

        Assert.False(response.Success);
        Assert.Equal(4127, response.RemainingQuantity);

        var stock = await service.GetStock(
            new StockRequest { ResourceId = "4107-R1" },
            null!);
        Assert.Equal(4127, stock.AvailableQuantity);
    }

    [Fact]
    public async Task ReserveStockRejectsInvalidQuantityWithoutChangingInventory()
    {
        var service = CreateService();

        var response = await service.ReserveStock(
            new ReserveRequest { ResourceId = "4107-R2", Quantity = 0 },
            null!);

        Assert.False(response.Success);
        var stock = await service.GetStock(
            new StockRequest { ResourceId = "4107-R2" },
            null!);
        Assert.Equal(4132, stock.AvailableQuantity);
    }

    [Fact]
    public async Task AdjustStockHonorsSignedDeltaAndR1Minimum()
    {
        var service = CreateService();

        var positive = await service.AdjustStock(
            new AdjustRequest { ResourceId = "4107-R2", Quantity = 10 },
            null!);
        Assert.True(positive.Success);
        Assert.Equal(4142, positive.NewQuantity);

        var negative = await service.AdjustStock(
            new AdjustRequest { ResourceId = "4107-R1", Quantity = -4125 },
            null!);
        Assert.True(negative.Success);
        Assert.Equal(2, negative.NewQuantity);

        var belowMinimum = await service.AdjustStock(
            new AdjustRequest { ResourceId = "4107-R1", Quantity = -1 },
            null!);
        Assert.False(belowMinimum.Success);
        Assert.Equal(2, belowMinimum.NewQuantity);
    }

    [Fact]
    public async Task AdjustStockRejectsZeroWithoutChangingInventory()
    {
        var service = CreateService();

        var response = await service.AdjustStock(
            new AdjustRequest { ResourceId = "4107-R3", Quantity = 0 },
            null!);

        Assert.False(response.Success);
        Assert.Equal(4137, response.NewQuantity);
    }

    [Fact]
    public async Task ReleaseStockPreventsDuplicateRelease()
    {
        var service = CreateService();

        var first = await service.ReleaseStock(
            new ReleaseRequest
            {
                ResourceId = "4107-R2",
                Quantity = 20,
                TransactionId = "transaction-100"
            },
            null!);
        Assert.True(first.Success);
        Assert.Equal(4152, first.RemainingQuantity);

        var duplicate = await service.ReleaseStock(
            new ReleaseRequest
            {
                ResourceId = "4107-R2",
                Quantity = 20,
                TransactionId = "transaction-100"
            },
            null!);
        Assert.False(duplicate.Success);
        Assert.Equal(4152, duplicate.RemainingQuantity);
    }

    [Fact]
    public async Task ResetInventoryRestoresConfiguredInitialQuantities()
    {
        var service = CreateService();

        await service.ReserveStock(
            new ReserveRequest { ResourceId = "4107-R1", Quantity = 100 },
            null!);
        await service.AdjustStock(
            new AdjustRequest { ResourceId = "4107-R2", Quantity = -32 },
            null!);

        var reset = await service.ResetInventory(new ResetRequest(), null!);

        Assert.True(reset.Success);
        Assert.Equal(4127, (await service.GetStock(
            new StockRequest { ResourceId = "4107-R1" }, null!)).AvailableQuantity);
        Assert.Equal(4132, (await service.GetStock(
            new StockRequest { ResourceId = "4107-R2" }, null!)).AvailableQuantity);
        Assert.Equal(4137, (await service.GetStock(
            new StockRequest { ResourceId = "4107-R3" }, null!)).AvailableQuantity);
    }
}
