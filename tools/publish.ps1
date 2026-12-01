# Prépare une nouvelle version à publier sur GitHub : compile, puis signe l'exe.
# Résultat : dist\ScanPilotes.exe et dist\ScanPilotes.exe.sig, à joindre tous les deux à la release.
# La clé privée reste sur ce PC (dans %APPDATA%\ScanPilotes-signature) : garde-en une copie de secours,
# sans elle les versions suivantes ne pourront plus s'installer automatiquement chez ton ami.
# Usage :  .\tools\publish.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$keyDir = Join-Path $env:APPDATA 'ScanPilotes-signature'
$private = Join-Path $keyDir 'cle-privee.xml'
$keyCode = Join-Path $root 'src\Services\ReleaseKey.cs'

$tool = Join-Path ([IO.Path]::GetTempPath()) 'ScanPilotes-Sign.exe'
& $csc /nologo /target:exe "/out:$tool" (Join-Path $PSScriptRoot 'release\Sign.cs')
if ($LASTEXITCODE -ne 0) { throw "Compilation de l'outil de signature impossible" }

if (-not (Test-Path $private)) {
    if ((Test-Path $keyCode) -and (Select-String -Path $keyCode -Pattern '<Modulus>' -Quiet)) {
        throw "La clé privée est introuvable ($private), alors que l'app contient déjà une clé publique. Remets ta copie de secours de la clé à cet endroit."
    }
    & $tool keygen $private $keyCode
    if ($LASTEXITCODE -ne 0) { throw "Création des clés impossible" }
    Write-Host "Nouvelle clé créée : $private  (fais-en une copie de secours)"
}

& (Join-Path $root 'build.ps1')
$exe = Join-Path $root 'dist\ScanPilotes.exe'
& $tool sign $private $exe "$exe.sig"
if ($LASTEXITCODE -ne 0) { throw "Signature impossible" }
Remove-Item $tool -ErrorAction SilentlyContinue

$version = (Get-Item $exe).VersionInfo.FileVersion
Write-Host ""
Write-Host "Prêt : sur GitHub, crée une release « v$($version -replace '\.0$','') » avec ces 2 fichiers :"
Write-Host "  $exe"
Write-Host "  $exe.sig"
