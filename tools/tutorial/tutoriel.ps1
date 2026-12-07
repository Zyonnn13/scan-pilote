# Dessine le tutoriel illustré à envoyer avec l'app : tutoriel\etape-1.png … etape-8.png et tutoriel-complet.png,
# ainsi que les dessins affichés par l'app à sa première ouverture : assets\tuto\tuto-1.png … tuto-6.png
# (à relancer avant .\build.ps1 si on change un dessin).
# Usage :  .\tools\tutorial\tutoriel.ps1
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path ([IO.Path]::GetTempPath()) 'ScanPilotes-Tutoriel.exe'
& $csc /nologo /codepage:65001 /target:exe "/out:$exe" /reference:System.Drawing.dll (Join-Path $PSScriptRoot 'Tutoriel.cs')
if ($LASTEXITCODE -ne 0) { throw "Compilation du tutoriel impossible" }
& $exe (Join-Path $root 'tutoriel') (Join-Path $root 'assets\app.ico') (Join-Path $root 'assets\tuto')
# Version anglaise : tutoriel\en\… et assets\tuto\tuto-en-1.png … tuto-en-6.png
& $exe (Join-Path $root 'tutoriel\en') (Join-Path $root 'assets\app.ico') (Join-Path $root 'assets\tuto') en
Remove-Item $exe -ErrorAction SilentlyContinue
