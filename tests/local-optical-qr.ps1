param(
    [Parameter(Mandatory=$true)][string]$Folder,
    [switch]$IncluirPix
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Folder).Path
$assembly=Get-Item -LiteralPath "$root\build\bin\Tonni.Web\debug\zxing.dll"
[void][Reflection.Assembly]::LoadFrom($assembly.FullName)
function Test-TonniOpticalCode([string]$file) {
    $bytes=[IO.File]::ReadAllBytes("$root\$file.gray")
    if($bytes.Length -ne 480*480){throw "Quantidade de pixels diferente da esperada."}
    $reader=[ZXing.BarcodeReaderGeneric]::new()
    $reader.Options.TryHarder=$true
    $result=$reader.Decode($bytes,480,480,[ZXing.RGBLuminanceSource+BitmapFormat]::Gray8)
    if(!$result -or $result.BarcodeFormat -ne [ZXing.BarcodeFormat]::QR_CODE){throw 'O QR exibido na ficha não pôde ser lido.'}
    $expected=(Get-Content -LiteralPath "$root\$file.sha256" -Raw).Trim()
    $actual=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($result.Text)))
    if($actual -ne $expected){throw "Os dados decodificados não correspondem ao conteúdo exibido."}
}
Test-TonniOpticalCode 'oticas-qr'
"QR de Óticas · 480 x 480 px decodificados e iguais ao link individual."
if ($IncluirPix) {
    Test-TonniOpticalCode 'pix-qr'
    "QR Pix · 480 x 480 px decodificados e iguais ao código Copia e Cola."
}
