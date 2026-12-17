# Cliente OCPP para o conector fictício provisionado pela varredura HTTP.
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$origin = $env:TONNI_BROWSER_ORIGIN
if ($origin -notmatch '^http://127\.0\.0\.1:\d+$' -or $env:TONNI_TEST_CHARGING_TAG -notmatch '^[0-9A-F]{20}$' -or
    $env:Tonni__Ocpp__Stations__qa__Secret.Length -lt 16) { throw 'Configure o dispositivo fictício de loopback.' }
$socket = [Net.WebSockets.ClientWebSocket]::new()
$timeout = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(40))
$socket.Options.AddSubProtocol('ocpp1.6')
$header = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('qa:' + $env:Tonni__Ocpp__Stations__qa__Secret))
$socket.Options.SetRequestHeader('Authorization','Basic ' + $header)
function Send-ChargingFrame([string]$Operation, [hashtable]$Data) {
    $request = [Guid]::NewGuid().ToString('N')
    $frame = ConvertTo-Json -InputObject @(2,$request,$Operation,$Data) -Depth 8 -Compress
    $packet = [ArraySegment[byte]]::new([Text.Encoding]::UTF8.GetBytes($frame))
    $socket.SendAsync($packet,[Net.WebSockets.WebSocketMessageType]::Text,$true,$timeout.Token).GetAwaiter().GetResult() | Out-Null
    $buffer = [byte[]]::new(8192)
    $length = 0
    do {
        if ($length -ge $buffer.Length) { throw 'Resposta excedeu o limite do teste.' }
        $part = $socket.ReceiveAsync([ArraySegment[byte]]::new($buffer,$length,$buffer.Length-$length),$timeout.Token).GetAwaiter().GetResult()
        if ($part.MessageType -ne 'Text') { throw 'Mensagem OCPP inesperada.' }
        $length += $part.Count
    } until ($part.EndOfMessage)
    $reply = [Text.Encoding]::UTF8.GetString($buffer,0,$length) | ConvertFrom-Json -DateKind String
    if ($reply[0] -ne 3 -or $reply[1] -ne $request) { throw "Falha na resposta de $Operation." }
    return $reply[2]
}
try {
    $url = $origin.Replace('http://','ws://') + '/recarga/ocpp/qa'
    $socket.ConnectAsync([uri]$url,$timeout.Token).GetAwaiter().GetResult() | Out-Null
    if ($socket.SubProtocol -ne 'ocpp1.6') { throw 'Subprotocolo não negociado.' }
    $tag = $env:TONNI_TEST_CHARGING_TAG
    $now = [DateTimeOffset]::UtcNow
    if ((Send-ChargingFrame 'Authorize' @{idTag=$tag}).idTagInfo.status -ne 'Accepted') { throw 'Solicitação recusada.' }
    $start = Send-ChargingFrame 'StartTransaction' @{idTag=$tag;connectorId=1;meterStart=1000;timestamp=$now.AddMinutes(-10).ToString('O')}
    if ($start.transactionId -le 0) { throw 'A sessão não iniciou.' }
    $sample = @{transactionId=$start.transactionId;connectorId=1;meterValue=@(@{timestamp=$now.AddMinutes(-5).ToString('O');sampledValue=@(@{value='4';unit='kWh'})})}
    Send-ChargingFrame 'MeterValues' $sample | Out-Null
    $stop = @{transactionId=$start.transactionId;meterStop=6000;timestamp=$now.ToString('O')}
    foreach ($attempt in 1..2) {
        if ((Send-ChargingFrame 'StopTransaction' $stop).idTagInfo.status -ne 'Accepted') { throw 'Falha ao encerrar a sessão.' }
    }
    $socket.CloseAsync([Net.WebSockets.WebSocketCloseStatus]::NormalClosure,'OK',$timeout.Token).GetAwaiter().GetResult() | Out-Null
    'OCPP 1.6 em loopback · autorização, início, amostra em kWh, término em Wh e reenvio confirmados.'
} finally {
    $timeout.Dispose()
    $socket.Dispose()
}
