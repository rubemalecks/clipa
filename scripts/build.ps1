<#
.SYNOPSIS
  Compila o Clipa e executa os testes do núcleo usando apenas o compilador C# que acompanha
  o .NET Framework 4.x (csc.exe do Windows). Não requer SDK, NuGet nem Visual Studio.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\build.ps1
  powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -Configuration Debug -SkipTests
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$SkipTests,
    # Pasta de saída alternativa (usada pelo publish.ps1).
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "Compilador não encontrado: $csc (.NET Framework 4.x x64 é necessário)." }

$out = Join-Path $root "artifacts\bin\$Configuration"
if ($OutDir) { $out = $OutDir }
New-Item -ItemType Directory -Force -Path $out | Out-Null

function Get-Sources([string]$relative) {
    @(Get-ChildItem -Path (Join-Path $root $relative) -Recurse -Filter *.cs | ForEach-Object { $_.FullName })
}

# /noconfig: nenhuma referência implícita. Isso garante, no build dos testes, que o Clipa.Core
# não depende de WinForms, System.Drawing nem Win32.
$common = @('/nologo', '/noconfig', '/nostdlib-', '/codepage:65001', '/utf8output', '/platform:x64',
            '/warn:4', '/warnaserror+', '/reference:System.dll', '/reference:System.Core.dll')
if ($Configuration -eq 'Release') { $common += @('/optimize+', '/debug:pdbonly') }
else { $common += @('/optimize-', '/debug:full', '/define:DEBUG;TRACE') }

$core = Get-Sources 'src\Clipa.Core'
$windows = Get-Sources 'src\Clipa.Windows'
$app = Get-Sources 'src\Clipa.App'
$tests = Get-Sources 'tests\Clipa.Core.Tests'

Write-Host "==> Compilando testes do núcleo ($Configuration)" -ForegroundColor Cyan
$testExe = Join-Path $out 'Clipa.Core.Tests.exe'
& $csc @common /target:exe "/out:$testExe" @core @tests
if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar os testes (código $LASTEXITCODE)." }

if (-not $SkipTests) {
    Write-Host "==> Executando testes" -ForegroundColor Cyan
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Testes falharam (código $LASTEXITCODE)." }
}

Write-Host "==> Compilando Clipa.exe ($Configuration)" -ForegroundColor Cyan
$appExe = Join-Path $out 'Clipa.exe'
$manifest = Join-Path $root 'src\Clipa.App\app.manifest'
$iconFile = Join-Path $root 'assets\clipa.ico'
$iconArg = @()
if (Test-Path $iconFile) { $iconArg = @("/win32icon:$iconFile") }
# OCR do Windows (WinRT): metadados do sistema + pontes do .NET Framework, nada a instalar.
$fw = Split-Path -Parent $csc
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'
$winrt = @("/reference:$(Join-Path $fw 'System.Runtime.dll')", "/reference:$(Join-Path $fw 'System.Runtime.WindowsRuntime.dll')") +
         @('Foundation', 'Globalization', 'Graphics', 'Media', 'Security', 'Storage') | ForEach-Object { if ($_ -like '/reference:*') { $_ } else { "/reference:$(Join-Path $winmd "Windows.$_.winmd")" } }
& $csc @common /target:winexe /unsafe+ "/win32manifest:$manifest" @iconArg `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Runtime.Serialization.dll /reference:System.Xml.dll `
    @winrt "/resource:$(Join-Path $root 'src\Clipa.Windows\Ocr\Data\en-words.txt.gz'),Clipa.Ocr.en-words.txt.gz" `
    "/out:$appExe" @core @windows @app
if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o aplicativo (código $LASTEXITCODE)." }

$size = [math]::Round((Get-Item $appExe).Length / 1KB, 1)
Write-Host "==> OK: $appExe ($size KB)" -ForegroundColor Green
