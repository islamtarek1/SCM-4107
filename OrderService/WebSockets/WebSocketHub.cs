using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace SCM_4107.OrderService.WebSockets;

public sealed class WebSocketHub
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<Guid, Subscriber> _subscribers = new();
    private readonly IReadOnlySet<string> _validResourceIds;
    private readonly ILogger<WebSocketHub> _logger;

    public WebSocketHub(
        IReadOnlySet<string> validResourceIds,
        ILogger<WebSocketHub> logger)
    {
        _validResourceIds = validResourceIds;
        _logger = logger;
    }

    public async Task HandleConnectionAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        var subscriber = new Subscriber(socket);
        _subscribers.TryAdd(subscriber.Id, subscriber);

        try
        {
            while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                string? message = await ReceiveMessageAsync(socket, cancellationToken);
                if (message is null)
                    break;

                SubscriptionMessage? subscription;
                try
                {
                    subscription = JsonSerializer.Deserialize<SubscriptionMessage>(message, JsonOptions);
                }
                catch (JsonException)
                {
                    await subscriber.SendAsync(
                        new SubscriptionResponse("error", Message: "Invalid JSON subscription message."),
                        cancellationToken);
                    continue;
                }

                if (!string.Equals(subscription?.Type, "subscribe", StringComparison.OrdinalIgnoreCase))
                {
                    await subscriber.SendAsync(
                        new SubscriptionResponse("error", Message: "Message type must be 'subscribe'."),
                        cancellationToken);
                    continue;
                }

                string? resourceId = subscription?.ResourceId;
                if (string.IsNullOrWhiteSpace(resourceId)
                    || !_validResourceIds.Contains(resourceId))
                {
                    await subscriber.SendAsync(
                        new SubscriptionResponse("error", Message: "Invalid resource ID."),
                        cancellationToken);
                    continue;
                }

                subscriber.Subscribe(resourceId);
                await subscriber.SendAsync(
                    new SubscriptionResponse("subscribed", resourceId),
                    cancellationToken);
            }
        }
        catch (WebSocketException exception)
        {
            _logger.LogDebug(exception, "WebSocket subscriber disconnected.");
        }
        catch (IOException exception)
        {
            _logger.LogDebug(exception, "WebSocket peer disconnected before the connection closed cleanly.");
        }
        catch (ObjectDisposedException exception)
        {
            _logger.LogDebug(exception, "WebSocket was disposed before the connection closed cleanly.");
        }
        catch (OperationCanceledException)
        {
            // Normal cancellation when the host or request is shutting down.
        }
        finally
        {
            _subscribers.TryRemove(subscriber.Id, out _);
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await socket.CloseAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "Connection closed",
                        CancellationToken.None);
                }
                catch (WebSocketException exception)
                {
                    _logger.LogDebug(exception, "WebSocket close handshake failed.");
                }
                catch (IOException exception)
                {
                    _logger.LogDebug(exception, "WebSocket peer disconnected before the close handshake completed.");
                }
                catch (ObjectDisposedException exception)
                {
                    _logger.LogDebug(exception, "WebSocket was disposed before the close handshake completed.");
                }
            }
        }
    }

    public async Task PublishAsync(
        TransactionNotification notification,
        CancellationToken cancellationToken)
    {
        foreach (Subscriber subscriber in _subscribers.Values)
        {
            if (!string.Equals(subscriber.ResourceId, notification.ResourceId, StringComparison.Ordinal))
                continue;

            try
            {
                await subscriber.SendAsync(notification, cancellationToken);
            }
            catch (WebSocketException exception)
            {
                _logger.LogDebug(exception, "Removing disconnected WebSocket subscriber.");
                _subscribers.TryRemove(subscriber.Id, out _);
            }
            catch (ObjectDisposedException exception)
            {
                _logger.LogDebug(exception, "Removing disposed WebSocket subscriber.");
                _subscribers.TryRemove(subscriber.Id, out _);
            }
        }
    }

    private static async Task<string?> ReceiveMessageAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        const int maxMessageBytes = 4096;
        var buffer = new byte[1024];
        using var message = new MemoryStream();

        while (true)
        {
            WebSocketReceiveResult result = await socket.ReceiveAsync(
                new ArraySegment<byte>(buffer),
                cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close)
                return null;

            if (result.MessageType != WebSocketMessageType.Text)
                throw new WebSocketException("Only text WebSocket messages are supported.");

            if (message.Length + result.Count > maxMessageBytes)
                throw new WebSocketException("Subscription message exceeds the allowed size.");

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
                return Encoding.UTF8.GetString(message.ToArray());
        }
    }

    private sealed class Subscriber
    {
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private string? _resourceId;

        public Subscriber(WebSocket socket)
        {
            Socket = socket;
            Id = Guid.NewGuid();
        }

        public Guid Id { get; }
        public WebSocket Socket { get; }
        public string? ResourceId => Volatile.Read(ref _resourceId);

        public void Subscribe(string resourceId)
        {
            Volatile.Write(ref _resourceId, resourceId);
        }

        public async Task SendAsync<T>(T message, CancellationToken cancellationToken)
        {
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
            await _sendLock.WaitAsync(cancellationToken);
            try
            {
                if (Socket.State != WebSocketState.Open)
                    return;

                await Socket.SendAsync(
                    new ArraySegment<byte>(payload),
                    WebSocketMessageType.Text,
                    endOfMessage: true,
                    cancellationToken);
            }
            finally
            {
                _sendLock.Release();
            }
        }
    }
}
