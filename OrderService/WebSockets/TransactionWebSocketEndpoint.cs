using System.Net.WebSockets;
using Microsoft.AspNetCore.Authorization;

namespace SCM_4107.OrderService.WebSockets;

public static class TransactionWebSocketEndpoint
{
    public static IEndpointRouteBuilder MapTransactionWebSocket(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.Map("/ws/transactions", HandleAsync)
            .RequireAuthorization();

        return endpoints;
    }

    private static async Task HandleAsync(HttpContext context, WebSocketHub hub)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
        await hub.HandleConnectionAsync(socket, context.RequestAborted);
    }
}
