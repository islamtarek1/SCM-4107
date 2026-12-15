using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SCM_4107.OrderService.Models;
using SCM_4107.OrderService.Services;

namespace OrderService.Tests;

public class WebSocketNotificationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public WebSocketNotificationTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("Jwt__SigningKey", JwtTestConstants.SigningKey);
        Environment.SetEnvironmentVariable("Jwt__Issuer", JwtTestConstants.Issuer);
        Environment.SetEnvironmentVariable("Jwt__Audience", JwtTestConstants.Audience);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IInventoryClient>();
                services.AddSingleton<IInventoryClient, FakeInventoryClient>();
            });
        });
    }

    [Fact]
    public async Task SubscribersReceiveCreateUpdateAndCancellationEvents()
    {
        using var firstSocket = await ConnectAndSubscribeAsync("4107-R2");
        using var secondSocket = await ConnectAndSubscribeAsync("4107-R2");
        using var client = CreateAuthenticatedClient();

        var create = await client.PostAsJsonAsync(
            "/api/transactions",
            new CreateTransactionRequest { ResourceId = "4107-R2", Quantity = 3 });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var transaction = await create.Content.ReadFromJsonAsync<Transaction>();

        await AssertNotificationAsync(firstSocket, transaction!.Id, "4107-R2", "created", 4129);
        await AssertNotificationAsync(secondSocket, transaction.Id, "4107-R2", "created", 4129);

        var update = await client.PutAsJsonAsync(
            $"/api/transactions/{transaction.Id}",
            new UpdateTransactionRequest { Quantity = 5 });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        await AssertNotificationAsync(firstSocket, transaction.Id, "4107-R2", "updated", 4127);
        await AssertNotificationAsync(secondSocket, transaction.Id, "4107-R2", "updated", 4127);

        var delete = await client.DeleteAsync($"/api/transactions/{transaction.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        await AssertNotificationAsync(firstSocket, transaction.Id, "4107-R2", "cancelled", 4132);
        await AssertNotificationAsync(secondSocket, transaction.Id, "4107-R2", "cancelled", 4132);
    }

    [Fact]
    public async Task InvalidSubscriptionReturnsValidationErrorAndConnectionStaysOpen()
    {
        using var socket = await ConnectAsync();

        await SendTextAsync(socket, """{"type":"subscribe","resourceId":"invalid"}""");
        using JsonDocument error = await ReceiveJsonAsync(socket);
        Assert.Equal("error", error.RootElement.GetProperty("type").GetString());
        Assert.Equal("Invalid resource ID.", error.RootElement.GetProperty("message").GetString());
        Assert.Equal(WebSocketState.Open, socket.State);

        await SendTextAsync(socket, """{"type":"subscribe","resourceId":"4107-R1"}""");
        using JsonDocument acknowledgement = await ReceiveJsonAsync(socket);
        Assert.Equal("subscribed", acknowledgement.RootElement.GetProperty("type").GetString());
        Assert.Equal("4107-R1", acknowledgement.RootElement.GetProperty("resourceId").GetString());
    }

    [Fact]
    public async Task WebSocketHandshakeRequiresJwt()
    {
        var webSocketClient = _factory.Server.CreateWebSocketClient();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            webSocketClient.ConnectAsync(
                new Uri("ws://localhost/ws/transactions"),
                CancellationToken.None));
        Assert.Contains("401", exception.Message, StringComparison.Ordinal);
    }

    private HttpClient CreateAuthenticatedClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            JwtTestTokenFactory.CreateAdministratorToken());
        return client;
    }

    private async Task<WebSocket> ConnectAndSubscribeAsync(string resourceId)
    {
        var socket = await ConnectAsync();
        await SendTextAsync(socket, JsonSerializer.Serialize(new
        {
            type = "subscribe",
            resourceId
        }));

        using JsonDocument acknowledgement = await ReceiveJsonAsync(socket);
        Assert.Equal("subscribed", acknowledgement.RootElement.GetProperty("type").GetString());
        return socket;
    }

    private async Task<WebSocket> ConnectAsync()
    {
        var webSocketClient = _factory.Server.CreateWebSocketClient();
        webSocketClient.ConfigureRequest = request =>
        {
            request.Headers["Authorization"] =
                $"Bearer {JwtTestTokenFactory.CreateAdministratorToken()}";
        };
        return await webSocketClient.ConnectAsync(
            new Uri("ws://localhost/ws/transactions"),
            CancellationToken.None);
    }

    private static async Task SendTextAsync(WebSocket socket, string message)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(message);
        await socket.SendAsync(
            new ArraySegment<byte>(bytes),
            WebSocketMessageType.Text,
            endOfMessage: true,
            CancellationToken.None);
    }

    private static async Task<JsonDocument> ReceiveJsonAsync(WebSocket socket)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[2048];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        while (true)
        {
            WebSocketReceiveResult result = await socket.ReceiveAsync(
                new ArraySegment<byte>(chunk),
                timeout.Token);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            buffer.Write(chunk, 0, result.Count);
            if (result.EndOfMessage)
                return JsonDocument.Parse(buffer.ToArray());
        }
    }

    private static async Task AssertNotificationAsync(
        WebSocket socket,
        string transactionId,
        string resourceId,
        string eventType,
        int remainingCapacity)
    {
        using JsonDocument notification = await ReceiveJsonAsync(socket);
        JsonElement root = notification.RootElement;
        Assert.Equal(transactionId, root.GetProperty("transactionId").GetString());
        Assert.Equal(resourceId, root.GetProperty("resourceId").GetString());
        Assert.Equal(eventType, root.GetProperty("eventType").GetString());
        Assert.Equal(remainingCapacity, root.GetProperty("remainingCapacity").GetInt32());
    }
}
