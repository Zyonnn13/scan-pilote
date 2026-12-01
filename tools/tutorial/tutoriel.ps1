# Dessine le tutoriel illustré à envoyer avec l'app : tutoriel\etape-1.png … etape-8.png et tutoriel-complet.png
# Usage :  .\tools\tutorial\tutoriel.ps1
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path ([IO.Path]::GetTempPath()) 'ScanPilotes-Tutoriel.exe'
& $csc /nologo /codepage:65001 /target:exe "/out:$exe" /reference:System.Drawing.dll (Join-Path $PSScriptRoot 'Tutoriel.cs')
if ($LASTEXITCODE -ne 0) { throw "Compilation du tutoriel impossible" }
& $exe (Join-Path $root 'tutoriel') (Join-Path $root 'assets\app.ico')
Remove-Item $exe -ErrorAction SilentlyContinue
