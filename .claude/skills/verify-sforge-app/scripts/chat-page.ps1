# Evaluates a JavaScript expression in a chat page of a running sforge-app and prints its value (UTF-8).
# -Page panel (default) is the chat panel on the right; -Page page is the conversation in the middle of the Chat page.
# The panel's page exists only after the panel was expanded once (ChatPanelToggle).
# The app must run with WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=<port>.
# An object or array is printed as JSON. Exit code 1: no page, or the expression threw (the reason is on stderr).
#
#   powershell -NoProfile -File chat-page.ps1 -Port 9333 -Expr "document.querySelector('[data-id=title]').textContent"
param([Parameter(Mandatory)][int]$Port, [Parameter(Mandatory)][string]$Expr, [ValidateSet('panel', 'page')][string]$Page = 'panel')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false

try {
    $target = (Invoke-RestMethod "http://127.0.0.1:$Port/json") |
        Where-Object { $_.type -eq 'page' -and $_.url -like 'https://sforge-ui.invalid/*' -and (($_.url -like '*?in=page*') -eq ($Page -eq 'page')) } |
        Select-Object -First 1
    if (-not $target) { throw "No chat $Page on port $Port." }

    $ws = New-Object System.Net.WebSockets.ClientWebSocket
    $ct = (New-Object System.Threading.CancellationTokenSource 10000).Token
    $ws.ConnectAsync([Uri]$target.webSocketDebuggerUrl, $ct).Wait()
    $request = @{ id = 1; method = 'Runtime.evaluate'; params = @{ expression = $Expr; returnByValue = $true; awaitPromise = $true } }
    $bytes = [Text.Encoding]::UTF8.GetBytes(($request | ConvertTo-Json -Depth 5 -Compress))
    $ws.SendAsync([ArraySegment[byte]]::new($bytes), 'Text', $true, $ct).Wait()

    # Decoded once complete: a chunk can end inside a character.
    $buffer = New-Object byte[] 65536
    $answer = New-Object System.IO.MemoryStream
    do {
        $part = $ws.ReceiveAsync([ArraySegment[byte]]::new($buffer), $ct).Result
        $answer.Write($buffer, 0, $part.Count)
    } until ($part.EndOfMessage)
    $ws.Dispose()

    $reply = [Text.Encoding]::UTF8.GetString($answer.ToArray()) | ConvertFrom-Json
    if ($reply.error) { throw $reply.error.message }
    if ($reply.result.exceptionDetails) {
        $thrown = $reply.result.exceptionDetails
        throw $(if ($thrown.exception.description) { $thrown.exception.description } else { $thrown.text })
    }

    $value = $reply.result.result.value
    if ($value -is [string]) { [Console]::Out.WriteLine($value) }
    elseif ($null -ne $value) { [Console]::Out.WriteLine((ConvertTo-Json -InputObject $value -Depth 20 -Compress)) }
    else { [Console]::Out.WriteLine($(if ($reply.result.result.subtype) { $reply.result.result.subtype } else { $reply.result.result.type })) }
}
catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
