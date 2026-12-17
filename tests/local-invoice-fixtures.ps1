# Gere novas notas antes de repetir os testes no Chrome na mesma base de homologação.
$ErrorActionPreference = 'Stop'
foreach ($name in 'TONNI_TEST_WORK','TONNI_BUILD_ARTIFACTS','TONNI_TEST_CONNECTIONS') {
    $value = [Environment]::GetEnvironmentVariable($name)
    if ([string]::IsNullOrWhiteSpace($value) -or !(Test-Path -LiteralPath $value)) {
        throw "Informe um caminho de testes existente em $name."
    }
}
$work = (Resolve-Path -LiteralPath $env:TONNI_TEST_WORK).Path
$build = (Resolve-Path -LiteralPath $env:TONNI_BUILD_ARTIFACTS).Path
$connections = Get-Content -Raw -LiteralPath $env:TONNI_TEST_CONNECTIONS | ConvertFrom-Json
foreach ($product in 'logistica','contabilidade') {
    foreach ($role in 'App','Worker') {
        $builder = [System.Data.Common.DbConnectionStringBuilder]::new()
        $builder.psbase.ConnectionString = $connections.$product.$role
        $hosts = @($builder.psbase.Keys | Where-Object { $_ -in 'server','host','data source','address','addr','network address' })
        if ($hosts.Count -ne 1 -or $builder[$hosts[0]] -notin '127.0.0.1','localhost') {
            throw "Use somente a base fictícia local de $product."
        }
    }
}

$previous = @{}
foreach ($file in 'logistica-nfe.xml','diario-nfe.xml') {
    $path = Join-Path $work $file
    $previous[$path] = if (Test-Path -LiteralPath $path) { (Get-FileHash -LiteralPath $path).Hash } else { '' }
}
$filter = 'FullyQualifiedName~ExpansionInvoiceAuthenticatesXmlKeepsBytesAndDoesNotDuplicateKey|' +
          'FullyQualifiedName~ExpansionFiscalJournalScopesSignedXmlAndRejectsDuplicatesAndTestFiles'
$old = $env:TONNI_TEST_INVOICE_FIXTURES
try {
    $env:TONNI_TEST_INVOICE_FIXTURES = '1'
    $project = Join-Path $PSScriptRoot 'Tonni.Tests/Tonni.Tests.csproj'
    dotnet test $project --no-build --no-restore --artifacts-path $build --results-directory $work --tl:off --filter $filter
    if ($LASTEXITCODE -ne 0) { throw 'Falha nos geradores de notas de teste.' }
    foreach ($path in $previous.Keys) {
        if (!(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path).Hash -eq $previous[$path]) {
            throw "Amostra ausente ou repetida em $path. Verifique a compilação dos testes."
        }
    }
    Write-Output 'NF-e de Logística e do Diário renovadas. Use as amostras em uma única rodada do Chrome.'
} finally {
    $env:TONNI_TEST_INVOICE_FIXTURES = $old
}
