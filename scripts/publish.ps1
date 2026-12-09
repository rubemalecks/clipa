<#
.SYNOPSIS
  Gera os pacotes de distribuição do Clipa em artifacts\publish:
    Clipa-Setup.exe          instalador por usuário (sem administrador), com o Clipa.exe embutido
    Clipa-portable.zip       só o Clipa.exe, para usar sem instalar
    SHA256SUMS.txt           somas de verificação

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$pub = Join-Path $root 'artifacts\publish'
$bin = Join-Path $pub 'bin'
if (Test-Path $pub) { Remove-Item -Recurse -Force $pub }
New-Item -ItemType Directory -Force -Path $bin | Out-Null

# 1) Clipa.exe Release (com testes)
& (Join-Path $PSScriptRoot 'build.ps1') -Configuration Release -OutDir $bin
$app = Join-Path $bin 'Clipa.exe'
$version = (Get-Item $app).VersionInfo.ProductVersion
Write-Host "==> Versão: $version" -ForegroundColor Cyan

# 2) Instalador com o Clipa.exe embutido como recurso
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$versionFile = Join-Path $bin 'SetupVersion.g.cs'
$numeric = (Get-Item $app).VersionInfo.FileVersion
Set-Content -Path $versionFile -Encoding UTF8 -Value @(
    "[assembly: System.Reflection.AssemblyVersion(""$numeric"")]",
    "[assembly: System.Reflection.AssemblyFileVersion(""$numeric"")]",
    "[assembly: System.Reflection.AssemblyInformationalVersion(""$version"")]")
$setup = Join-Path $pub 'Clipa-Setup.exe'
& $csc /nologo /noconfig /codepage:65001 /utf8output /platform:x64 /warn:4 /warnaserror+ /optimize+ `
    /target:winexe "/out:$setup" `
    "/win32icon:$(Join-Path $root 'assets\clipa.ico')" "/win32manifest:$(Join-Path $root 'src\Clipa.App\app.manifest')" `
    "/resource:$app,Clipa.exe" `
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    (Join-Path $root 'src\Clipa.Setup\Setup.cs') $versionFile
if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o instalador (código $LASTEXITCODE)." }

# 3) Pacote portátil
$zip = Join-Path $pub 'Clipa-portable.zip'
Compress-Archive -Path $app -DestinationPath $zip

# 4) Somas SHA-256
$sums = foreach ($f in @($setup, $zip)) {
    "{0}  {1}" -f (Get-FileHash -Algorithm SHA256 $f).Hash.ToLowerInvariant(), (Split-Path -Leaf $f)
}
Set-Content -Path (Join-Path $pub 'SHA256SUMS.txt') -Value $sums -Encoding ASCII
$sums | ForEach-Object { Write-Host $_ }
Write-Host "==> OK: $setup" -ForegroundColor Green
