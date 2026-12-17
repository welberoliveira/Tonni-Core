# Windows PowerShell, voz local pt-BR e o ambiente criado por infra/advocacia-assistente/preparar.ps1
[CmdletBinding()]
param(
    [string]$Trabalho = $env:TONNI_TEST_WORK,
    [string]$Diretorio = $env:Tonni__Advocacia__AssistenteLocal__Diretorio
)
$ErrorActionPreference = 'Stop'
if (!$Trabalho -or !$Diretorio) { throw 'Informe -Trabalho e -Diretorio para montar os exemplos.' }
$p = (Resolve-Path -LiteralPath $Trabalho).ProviderPath
$python = Join-Path $Diretorio 'venv\Scripts\python.exe'
if (!(Test-Path -LiteralPath $python -PathType Leaf)) { throw 'Prepare o ambiente do assistente antes dos exemplos.' }
$env:TEMP = $env:TMP = $p

Add-Type -AssemblyName System.Speech
$voice=New-Object System.Speech.Synthesis.SpeechSynthesizer
try{
 $voice.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::Female,[System.Speech.Synthesis.VoiceAge]::Adult,0,[cultureinfo]'pt-BR')
 $voice.Rate=-1
 $voice.SetOutputToWaveFile("$p\frase-qa.wav")
 $voice.Speak("A reuni$([char]0xe3)o foi marcada para segunda-feira, na sala de n$([char]0xfa)mero sete.")
}finally{$voice.Dispose()}
$demo=@"
import sys,zipfile
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
p=Path(sys.argv[1])
f=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',48)
photo=Image.new('RGB',(980,160),'white')
ImageDraw.Draw(photo).text((45,40),'REUNIAO NA SALA SETE',font=f,fill='black')
photo.save(p/'imagem-qa.png')
photo.save(p/'documento-qa.pdf','PDF',resolution=96)
(p/'leitura-qa.txt').write_text('Reuni\u00e3o confirmada na sala sete.',encoding='utf-8')
with zipfile.ZipFile(p/'documento-qa.docx','w') as z:
    z.writestr('[Content_Types].xml','<Types/>')
    z.writestr('word/document.xml','<document xmlns="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><p><r><t>Reuni\u00e3o na sala sete.</t></r></p></document>')
"@
$demo | & $python -I -B - "$p"
if ($LASTEXITCODE) { throw "Erro ao gerar exemplos do assistente ($LASTEXITCODE)." }
