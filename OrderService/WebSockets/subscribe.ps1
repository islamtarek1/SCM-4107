param(
    [string]$Endpoint = "ws://localhost:5149/ws/transactions",
    [Parameter(Mandatory = $true)]
    [string]$Token,
    [string]$ResourceId = "4107-R1"
)

$socket = [System.Net.WebSockets.ClientWebSocket]::new()
$socket.Options.SetRequestHeader("Authorization", "Bearer $Token")
$socket.ConnectAsync([Uri]$Endpoint, [Threading.CancellationToken]::None).GetAwaiter().GetResult()

$subscription = @{
    type = "subscribe"
    resourceId = $ResourceId
} | ConvertTo-Json -Compress
$payload = [Text.Encoding]::UTF8.GetBytes($subscription)
$segment = [ArraySegment[byte]]::new($payload)
$socket.SendAsync(
    $segment,
    [System.Net.WebSockets.WebSocketMessageType]::Text,
    $true,
    [Threading.CancellationToken]::None
).GetAwaiter().GetResult()

Write-Host "Connected and subscribed. Press Ctrl+C to exit."
$buffer = [byte[]]::new(4096)
while ($socket.State -eq [System.Net.WebSockets.WebSocketState]::Open) {
    $message = [System.IO.MemoryStream]::new()
    do {
        $result = $socket.ReceiveAsync(
            [ArraySegment[byte]]::new($buffer),
            [Threading.CancellationToken]::None
        ).GetAwaiter().GetResult()
        if ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Close) {
            break
        }
        $message.Write($buffer, 0, $result.Count)
    } while (-not $result.EndOfMessage)

    if ($message.Length -gt 0) {
        Write-Host ([Text.Encoding]::UTF8.GetString($message.ToArray()))
    }
    $message.Dispose()
}

$socket.Dispose()
