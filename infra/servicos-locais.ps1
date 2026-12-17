# PowerShell 7, com os binários portáteis verificados no diretório da tarefa.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Trabalho,
    [ValidateSet('Iniciar', 'Parar', 'PrepararS3')][string]$Acao = 'Iniciar'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Trabalho).ProviderPath
if ($root.StartsWith('\\')) { throw 'Use um diretório de trabalho local.' }
$services = Join-Path $root 'servicos'
$runtime = Join-Path $root 'auxiliares'
$state = Join-Path $runtime 'processos.json'

function Stop-LocalAuxiliaries($processes) {
    foreach ($item in $processes) {
        if (!$item.Path.StartsWith($services + [IO.Path]::DirectorySeparatorChar,
                [StringComparison]::OrdinalIgnoreCase) -or
            [IO.Path]::GetFileName($item.Path) -notin 'weed.exe','mailpit.exe','clamd.exe','livekit-server.exe') {
            throw 'O registro aponta para um executável fora do diretório de serviços.'
        }
        $process = Get-Process -Id $item.Id -ErrorAction SilentlyContinue
        if (!$process) { continue }
        if ($process.Path -ne $item.Path -or $process.StartTime.ToFileTimeUtc() -ne $item.Started) {
            throw "O PID $($item.Id) pertence a outro processo."
        }
        Stop-Process -InputObject $process -ErrorAction SilentlyContinue
        if (!$process.WaitForExit(10000)) { throw "O auxiliar $($item.Name) ainda está em execução." }
    }
}

if ($Acao -eq 'Parar') {
    if (Test-Path -LiteralPath $state) {
        Stop-LocalAuxiliaries @(Get-Content -LiteralPath $state -Raw | ConvertFrom-Json)
        Remove-Item -LiteralPath $state
    }
    return
}

function Find-LocalBinary([string]$folder, [string]$name) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $services $folder) -Recurse -File -Filter $name)
    if ($files.Count -ne 1) { throw "Prepare uma única cópia verificada de $name." }
    $files[0].FullName
}

function Wait-LocalListener([int]$port, $owner) {
    $deadline = (Get-Date).AddSeconds(180)
    do {
        $owner.Refresh()
        if ($owner.HasExited) { throw "O auxiliar da porta $port encerrou. Confira o log em $runtime." }
        $listeners = @(Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)
        if ($listeners.Count) {
            if (@($listeners | Where-Object { $_.LocalAddress -ne '127.0.0.1' -or $_.OwningProcess -ne $owner.Id }).Count) {
                throw "A porta $port tem uma escuta fora da instância local."
            }
            return
        }
        Start-Sleep -Milliseconds 350
    } while ((Get-Date) -lt $deadline)
    throw "O auxiliar da porta $port não iniciou no prazo."
}

$s3Config = Join-Path $PSScriptRoot 's3.dev.json'
function Invoke-LocalBucket([string]$slug, [string[]]$credentials, [string[]]$method, [switch]$Versioning) {
    $url = "http://127.0.0.1:58333/tonni-$slug"
    if ($Versioning) { $url += '?versioning' }
    $code = $credentials | curl.exe --config - --silent --show-error --noproxy '*' `
        --connect-timeout 3 --max-time 10 --retry 3 --retry-connrefused --retry-max-time 15 `
        @method --output NUL --write-out '%{http_code}' $url
    if ($LASTEXITCODE) { throw "Falha de transporte preparando o bucket de $slug." }
    [int]$code
}

function Initialize-LocalBuckets {
    $auth = (Get-Content -LiteralPath $s3Config -Raw | ConvertFrom-Json).identities[0].credentials[0]
    if ($auth.accessKey -notmatch '^[a-zA-Z0-9_-]+$' -or $auth.secretKey -notmatch '^[a-zA-Z0-9_-]+$') {
        throw 'A identidade S3 de desenvolvimento é inválida.'
    }
    $credentials = @('aws-sigv4 = "aws:amz:us-east-1:s3"', "user = `"$($auth.accessKey):$($auth.secretKey)`"")
    Push-Location (Split-Path -Parent $PSScriptRoot)
    try {
        $products = @(node --input-type=module -e 'import { originalProducts, expansionProducts } from "./infra/products.mjs"; for (const slug of [...originalProducts, ...expansionProducts]) console.log(slug);')
        if ($LASTEXITCODE -or $products.Count -eq 0 -or @($products | Where-Object { $_ -notmatch '^[a-z0-9-]+$' }).Count) {
            throw 'O catálogo de produtos não pôde ser lido.'
        }
    } finally { Pop-Location }
    foreach ($slug in $products) {
        $status = Invoke-LocalBucket $slug $credentials @('--head')
        if ($status -eq 404) {
            $created = Invoke-LocalBucket $slug $credentials @('--request', 'PUT')
            if ($created -notin 200, 204, 409) { throw "Falha criando o bucket de $slug. HTTP $created." }
            $status = Invoke-LocalBucket $slug $credentials @('--head')
        }
        if ($status -ne 200) { throw "Bucket local de $slug indisponível. HTTP $status." }
        $versioning = Invoke-LocalBucket $slug $credentials @('--request', 'GET') -Versioning
        if ($versioning -ne 200) { throw "O S3 não conseguiu ler os metadados de $slug. HTTP $versioning." }
    }
    "S3 local com $($products.Count) buckets verificados."
}

if ($Acao -eq 'PrepararS3') {
    $record = @(Get-Content -LiteralPath $state -Raw | ConvertFrom-Json | Where-Object Name -eq 's3')
    if ($record.Count -ne 1 -or $record[0].Path -ne (Find-LocalBinary 'seaweedfs' 'weed.exe')) {
        throw 'A instância local de S3 não está registrada.'
    }
    $owner = Get-Process -Id $record[0].Id
    if ($owner.Path -ne $record[0].Path -or $owner.StartTime.ToFileTimeUtc() -ne $record[0].Started) {
        throw 'O registro do S3 aponta para outro processo.'
    }
    Wait-LocalListener 58333 $owner
    Initialize-LocalBuckets
    return
}

if (Test-Path -LiteralPath $state) { throw 'Confira a instância registrada antes de iniciar outra.' }

function Quote-LocalPath([string]$value) { '"' + $value + '"' }

$ports = @(3310, 18080, 18888, 19333, 28080, 28888, 29333, 51025, 53600, 53601, 58125, 58333, 59333)
if ((Get-NetTCPConnection -State Listen -LocalPort $ports -ErrorAction SilentlyContinue) -or
    (Get-NetUDPEndpoint -LocalPort 53602 -ErrorAction SilentlyContinue)) {
    throw 'Uma porta dos serviços locais já está ocupada.'
}

$weed = Find-LocalBinary 'seaweedfs' 'weed.exe'
$mailpit = Find-LocalBinary 'mailpit' 'mailpit.exe'
$scanner = Find-LocalBinary 'clamav' 'clamd.exe'
$livekit = Find-LocalBinary 'livekit' 'livekit-server.exe'
$volume = Join-Path $runtime 's3'
$signatures = Join-Path $services 'clamav-signatures'
$liveKeyFile = Join-Path (Split-Path -Parent $livekit) 'fixture-key.txt'
$liveSecret = (Get-Content -LiteralPath $liveKeyFile -Raw).Trim()
$liveConfig = Join-Path $runtime 'livekit-local.yaml'
if (!(Get-ChildItem -LiteralPath $signatures -File | Where-Object Extension -in '.cvd','.cld')) {
    throw 'Prepare as assinaturas do ClamAV com o FreshClam.'
}
if ($liveSecret -notmatch '^[A-Za-z0-9_-]{32,128}$') { throw 'Prepare um segredo local válido do LiveKit.' }
New-Item -ItemType Directory -Path $runtime, $volume -Force | Out-Null
$env:TEMP = $env:TMP = $runtime
@(
    'port: 53600'
    "bind_addresses: ['127.0.0.1']"
    'rtc:'
    '  node_ip: 127.0.0.1'
    '  tcp_port: 0'
    '  udp_port: 53602'
    '  use_external_ip: false'
    '  enable_loopback_candidate: true'
    '  ips:'
    "    includes: ['127.0.0.1/32']"
    'keys:'
    "  tonni-local: '$liveSecret'"
) | Set-Content -LiteralPath $liveConfig -Encoding ascii
$scannerConfig = Join-Path $runtime 'clamd.conf'
@(
    'TCPAddr 127.0.0.1'
    'TCPSocket 3310'
    ('DatabaseDirectory ' + $signatures)
    'StreamMaxLength 32M'
) | Set-Content -LiteralPath $scannerConfig -Encoding ascii

$processes = [Collections.Generic.List[object]]::new()
function Start-LocalAuxiliary([string]$name, [string]$exe, [string[]]$arguments, [hashtable]$environment = @{}) {
    $owner = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru `
        -WorkingDirectory $runtime -Environment $environment `
        -RedirectStandardOutput (Join-Path $runtime "$name.log") `
        -RedirectStandardError (Join-Path $runtime "$name-erros.log")
    $processes.Add([pscustomobject]@{
        Name = $name
        Id = $owner.Id
        Path = $exe
        Started = $owner.StartTime.ToFileTimeUtc()
    })
    $owner
}

try {
    $storage = Start-LocalAuxiliary 's3' $weed @('server', '-ip=127.0.0.1', '-ip.bind=127.0.0.1',
        "-dir=$(Quote-LocalPath $volume)", '-master.port=19333', '-volume.port=18080', '-filer.port=18888',
        '-master.volumeSizeLimitMB=256', '-volume.max=128',
        '-s3', '-s3.port=58333', '-s3.port.grpc=59333', "-s3.config=$(Quote-LocalPath $s3Config)")
    $mail = Start-LocalAuxiliary 'mailpit' $mailpit @('--smtp', '127.0.0.1:51025', '--listen', '127.0.0.1:58125',
        '--disable-version-check', '--database', (Quote-LocalPath (Join-Path $runtime 'mailpit.db'))) @{
        MP_SMTP_RELAY_CONFIG = $null
        MP_SMTP_RELAY_ALL = $null
        MP_SMTP_RELAY_MATCHING = $null
        MP_SMTP_FORWARD_CONFIG = $null
    }
    $av = Start-LocalAuxiliary 'clamav' $scanner @("--config-file=$(Quote-LocalPath $scannerConfig)")
    $video = Start-LocalAuxiliary 'livekit' $livekit @('--config', (Quote-LocalPath $liveConfig))
    Wait-LocalListener 58333 $storage
    Wait-LocalListener 51025 $mail
    Wait-LocalListener 58125 $mail
    Wait-LocalListener 3310 $av
    Wait-LocalListener 53600 $video
    $media = @(Get-NetUDPEndpoint -OwningProcess $video.Id -ErrorAction SilentlyContinue)
    if (53602 -notin $media.LocalPort -or
        @($media | Where-Object LocalAddress -ne '127.0.0.1').Count -or
        (Get-NetTCPConnection -State Listen -OwningProcess $video.Id -LocalPort 53601 -ErrorAction SilentlyContinue)) {
        throw 'O tráfego de mídia deve ficar em UDP no loopback.'
    }
    Initialize-LocalBuckets
    ConvertTo-Json -InputObject $processes.ToArray() | Set-Content -LiteralPath $state -Encoding utf8
    'SeaweedFS, Mailpit, ClamAV e LiveKit em execução local.'
} catch {
    Stop-LocalAuxiliaries $processes
    throw
}
