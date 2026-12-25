# Evaluates a JS expression inside Cat cursor Lite's overlay page through the DevTools protocol.
# Used by the audio diagnostics: the app must be started with
#   CC_TEST_WEBVIEW_ARGS="--remote-debugging-port=9333"
# Usage: .\cdp-eval.ps1 -Expr "1+1" [-Port 9333]
param(
    [Parameter(Mandatory = $true)][string]$Expr,
    [int]$Port = 9333
)
$ErrorActionPreference = 'Stop'
$targets = Invoke-RestMethod "http://127.0.0.1:$Port/json"
$t = $targets | Where-Object { $_.type -eq 'page' -and $_.url -like '*overlay.html*' } | Select-Object -First 1
if (-not $t) { throw "no overlay.html page target on port $Port" }

$ws = New-Object System.Net.WebSockets.ClientWebSocket
$ct = [Threading.CancellationToken]::None
$ws.ConnectAsync([Uri]$t.webSocketDebuggerUrl, $ct).Wait(5000) | Out-Null

$msg = @{ id = 1; method = 'Runtime.evaluate'; params = @{ expression = $Expr; awaitPromise = $true; returnByValue = $true } } | ConvertTo-Json -Depth 6 -Compress
$bytes = [Text.Encoding]::UTF8.GetBytes($msg)
$ws.SendAsync([ArraySegment[byte]]::new($bytes), [System.Net.WebSockets.WebSocketMessageType]::Text, $true, $ct).Wait(5000) | Out-Null

$buf = New-Object byte[] 262144
$reply = $null
for ($i = 0; $i -lt 200 -and -not $reply; $i++) {
    $sb = New-Object System.Text.StringBuilder
    do {
        $res = $ws.ReceiveAsync([ArraySegment[byte]]::new($buf), $ct).Result
        if ($res.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Close) { break }
        [void]$sb.Append([Text.Encoding]::UTF8.GetString($buf, 0, $res.Count))
    } while (-not $res.EndOfMessage)
    $text = $sb.ToString()
    if (-not $text) { break }
    $json = $text | ConvertFrom-Json
    if ($json.id -eq 1) { $reply = $json }
}
try { $ws.CloseAsync([System.Net.WebSockets.WebSocketCloseStatus]::NormalClosure, '', $ct).Wait(1000) | Out-Null } catch { }
if (-not $reply) { throw "no reply" }
if ($reply.result.exceptionDetails) { "EXCEPTION: " + $reply.result.exceptionDetails.text + " " + $reply.result.exceptionDetails.exception.description }
else { $v = $reply.result.result.value; if ($null -eq $v) { "(undefined)" } else { "$v" } }