# Preparação manual no host Windows x64 com Python 3.13. Nenhum dado de processo é usado na instalação.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Diretorio,[Parameter(Mandatory)][string]$Trabalho,[switch]$Verificar)
$ErrorActionPreference='Stop'
if(![IO.Path]::IsPathFullyQualified($Diretorio) -or ![IO.Path]::IsPathFullyQualified($Trabalho)){throw 'Use diretórios locais absolutos.'}
$ai=[IO.Path]::GetFullPath($Diretorio)
$p=[IO.Path]::GetFullPath($Trabalho)
if($p.StartsWith('\\') -or $ai.StartsWith('\\')){throw 'Use armazenamento local.'}
if(!(Test-Path $p)){[void](New-Item -ItemType Directory -Path $p)}
$env:TEMP=$p
$env:TMP=$p
$env:PIP_DISABLE_PIP_VERSION_CHECK='1'
$models=Join-Path $ai 'models'
$python=Join-Path $ai 'venv\Scripts\python.exe'
foreach($folder in $ai,$models,"$models\voz"){if(!(Test-Path $folder)){if($Verificar){throw "Pasta ausente $folder"};[void](New-Item -ItemType Directory -Path $folder)}}
function Get-TonniModelFile([string]$url,[string]$file,[long]$length,[string]$hash){
 if(!(Test-Path -LiteralPath $file)){
    if($Verificar){throw "Modelo ausente $file"}
    curl.exe --silent --show-error --fail --location --proto "=https" --proto-redir "=https" --max-time 720 --retry 2 --retry-delay 4 --output $file $url
    if($LASTEXITCODE){throw "Falha ao obter $(Split-Path $file -Leaf)"}
 }
 if((Get-Item $file).Length -ne $length -or ($hash -and (Get-FileHash $file).Hash -ne $hash)){throw "Verificar integridade de $file"}
 "$(Split-Path $file -Leaf) $length bytes · $((Get-FileHash $file).Hash)"
}
$voz='https://huggingface.co/Systran/faster-whisper-tiny/resolve/d90ca5fe260221311c53c58e660288d3deb8d356'
Get-TonniModelFile "$voz/config.json" "$models\voz\config.json" 2249 'A73A28CDFE1C43CCC7202FA333D1F89C202477271407AE9A7F19AFA52039CAC8'
Get-TonniModelFile "$voz/tokenizer.json" "$models\voz\tokenizer.json" 2203239 'FB7B63191E9BB045082C79FD742A3106A12C99513AB30DF4A0D47FA6CB6FD0AB'
Get-TonniModelFile "$voz/vocabulary.txt" "$models\voz\vocabulary.txt" 459861 '34CE3FE1C5041027B3F8D42912270993F986DBC4BB34CF27F951E34A1E453913'
Get-TonniModelFile "$voz/model.bin" "$models\voz\model.bin" 75538270 'dcb76c6586fc06cbdac6dd21f14cfd129cc4cdd9dce19bf4ffa62e59cbe6e6d1'
Get-TonniModelFile 'https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/91cad51170dc346986eccefdc2dd33a9da36ead9/qwen2.5-1.5b-instruct-q4_k_m.gguf' "$models\texto.gguf" 1117320736 '6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e'
if($Verificar){
    if(!(Test-Path -LiteralPath $python)){throw 'Ambiente local ausente.'}
    & $python -I -B -m pip check
    if($LASTEXITCODE){throw 'Pacotes locais incompletos.'}
    & $python -I -B -c "import llama_cpp,rapidocr,onnxruntime,pypdfium2,av,faster_whisper"
    if($LASTEXITCODE){throw 'Não foi possível carregar os componentes locais.'}
    return
}
if(!(Test-Path -LiteralPath $python)){python -I -B -m venv "$ai\venv";if($LASTEXITCODE){exit $LASTEXITCODE}}
& $python -I -B -m pip install --only-binary=:all: --disable-pip-version-check --no-compile --cache-dir "$p\pip-cache" 'https://github.com/abetlen/llama-cpp-python/releases/download/v0.3.19/llama_cpp_python-0.3.19-cp313-cp313-win_amd64.whl#sha256=a7ff33fd7f76f4d747f13e032c66747c3c8b05b4ea185609c6b133032ec7249a' -r (Join-Path $PSScriptRoot "../climatizacao-leitura/requirements.txt") 2>&1| ForEach-Object { Write-Output $_ }
if($LASTEXITCODE){exit $LASTEXITCODE}
& $python -I -B -m pip check;exit $LASTEXITCODE
