using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net.Http.Headers;
using SCM_4107.OrderService.Models;
using SCM_4107.OrderService.Services;

namespace OrderService.Tests;

public class TransactionApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public TransactionApiTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("Jwt__SigningKey", JwtTestConstants.SigningKey);
        Environment.SetEnvironmentVariable("Jwt__Issuer", JwtTestConstants.Issuer);
        Environment.SetEnvironmentVariable("Jwt__Audience", JwtTestConstants.Audience);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = JwtTestConstants.SigningKey,
                    ["Jwt:Issuer"] = JwtTestConstants.Issuer,
                    ["Jwt:Audience"] = JwtTestConstants.Audience
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IInventoryClient>();
                services.AddSingleton<IInventoryClient, FakeInventoryClient>();
            });
        });
    }

    [Fact]
    public async Task CreateReadUpdateAndDeleteTransaction()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateAdministratorToken());

        var createResponse = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R2", Quantity = 10 });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var created = await createResponse.Content.ReadFromJsonAsync<Transaction>();
        Assert.NotNull(created);

        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/transactions/{created.Id}")).StatusCode);

        var updateResponse = await client.PutAsJsonAsync(
            $"/api/transactions/{created.Id}",
            new UpdateTransactionRequest { Quantity = 15 });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var updated = await updateResponse.Content.ReadFromJsonAsync<Transaction>();
        Assert.Equal(15, updated!.Quantity);

        Assert.Equal(HttpStatusCode.NoContent,
            (await client.DeleteAsync($"/api/transactions/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/transactions/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task InvalidResourceAndQuantityAreRejected()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateUserToken());

        var invalidResource = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "missing", Quantity = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, invalidResource.StatusCode);

        var invalidQuantity = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R2", Quantity = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, invalidQuantity.StatusCode);
    }

    [Fact]
    public async Task R1BoundaryAndInsufficientCapacityDoNotCreateTransaction()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateAdministratorToken());

        var boundary = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R1", Quantity = 4125 });
        Assert.Equal(HttpStatusCode.Created, boundary.StatusCode);

        var transaction = await boundary.Content.ReadFromJsonAsync<Transaction>();
        var beyondBoundary = await client.PutAsJsonAsync(
            $"/api/transactions/{transaction!.Id}",
            new UpdateTransactionRequest { Quantity = 4126 });
        Assert.Equal(HttpStatusCode.Conflict, beyondBoundary.StatusCode);

        var insufficient = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R1", Quantity = 4127 });
        Assert.Equal(HttpStatusCode.Conflict, insufficient.StatusCode);
    }

    [Fact]
    public async Task FailedDeleteLeavesTransactionPresent()
    {
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = JwtTestConstants.SigningKey,
                    ["Jwt:Issuer"] = JwtTestConstants.Issuer,
                    ["Jwt:Audience"] = JwtTestConstants.Audience
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IInventoryClient>();
                services.AddSingleton<IInventoryClient, FailingReleaseInventoryClient>();
            });
        });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateAdministratorToken());
        var createResponse = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R3", Quantity = 5 });
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<Transaction>();

        Assert.Equal(HttpStatusCode.BadGateway,
            (await client.DeleteAsync($"/api/transactions/{created!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await client.GetAsync($"/api/transactions/{created.Id}")).StatusCode);
    }
}

public sealed class FakeInventoryClient : IInventoryClient
{
    private readonly Dictionary<string, int> _stock = new()
    {
        ["4107-R1"] = 4127,
        ["4107-R2"] = 4132,
        ["4107-R3"] = 4137
    };
    private readonly HashSet<string> _releaseIds = new(StringComparer.Ordinal);

    public Task<InventoryOperationResult> GetStockAsync(string resourceId, CancellationToken cancellationToken) =>
        Task.FromResult(_stock.TryGetValue(resourceId, out int quantity)
            ? new InventoryOperationResult(true, quantity, "Stock retrieved")
            : new InventoryOperationResult(false, 0, "Resource not found"));

    public Task<InventoryOperationResult> ReserveAsync(
        string resourceId,
        int quantity,
        CancellationToken cancellationToken)
    {
        if (!_stock.TryGetValue(resourceId, out int available))
            return Task.FromResult(new InventoryOperationResult(false, 0, "Resource not found"));

        int minimum = resourceId == "4107-R1" ? 2 : 0;
        int remaining = available - quantity;
        if (quantity <= 0 || remaining < minimum)
            return Task.FromResult(new InventoryOperationResult(false, available, "Insufficient stock"));

        _stock[resourceId] = remaining;
        return Task.FromResult(new InventoryOperationResult(true, remaining, "Stock reserved"));
    }

    public Task<InventoryOperationResult> AdjustAsync(
        string resourceId,
        int delta,
        CancellationToken cancellationToken)
    {
        if (!_stock.TryGetValue(resourceId, out int available))
            return Task.FromResult(new InventoryOperationResult(false, 0, "Resource not found"));
        if (delta == 0)
            return Task.FromResult(new InventoryOperationResult(false, available, "Invalid quantity"));

        int minimum = resourceId == "4107-R1" ? 2 : 0;
        int remaining;
        try
        {
            remaining = checked(available + delta);
        }
        catch (OverflowException)
        {
            return Task.FromResult(new InventoryOperationResult(false, available, "Invalid quantity"));
        }

        if (remaining < minimum)
            return Task.FromResult(new InventoryOperationResult(false, available, "Insufficient stock"));

        _stock[resourceId] = remaining;
        return Task.FromResult(new InventoryOperationResult(true, remaining, "Stock adjusted"));
    }

    public Task<InventoryOperationResult> ReleaseAsync(
        string resourceId,
        int quantity,
        string transactionId,
        CancellationToken cancellationToken)
    {
        if (_releaseIds.Contains(transactionId))
            return Task.FromResult(new InventoryOperationResult(false, _stock[resourceId], "Duplicate release"));
        if (!_stock.TryGetValue(resourceId, out int available) || quantity <= 0)
            return Task.FromResult(new InventoryOperationResult(false, 0, "Release failed"));

        int remaining = checked(available + quantity);
        _stock[resourceId] = remaining;
        _releaseIds.Add(transactionId);
        return Task.FromResult(new InventoryOperationResult(true, remaining, "Stock released"));
    }
}

public sealed class FailingReleaseInventoryClient : IInventoryClient
{
    public Task<InventoryOperationResult> GetStockAsync(string resourceId, CancellationToken cancellationToken) =>
        Task.FromResult(new InventoryOperationResult(true, 4137, "Stock retrieved"));

    public Task<InventoryOperationResult> ReserveAsync(
        string resourceId,
        int quantity,
        CancellationToken cancellationToken) =>
        Task.FromResult(new InventoryOperationResult(true, 4132, "Stock reserved"));

    public Task<InventoryOperationResult> AdjustAsync(
        string resourceId,
        int delta,
        CancellationToken cancellationToken) =>
        Task.FromResult(new InventoryOperationResult(true, 4132, "Stock adjusted"));

    public Task<InventoryOperationResult> ReleaseAsync(
        string resourceId,
        int quantity,
        string transactionId,
        CancellationToken cancellationToken) =>
        Task.FromResult(new InventoryOperationResult(false, 4137, "Inventory service unavailable"));
}
