# Fabrique assets\app.ico (16 à 256 px) et assets\logo.png (512 px, pour GitHub)
# avec le dessin du logo de l'app (Icons.AppIcon dans src\Ui\Theme.cs) : « l'écran validé ».
# À relancer après un changement du logo ; build.ps1 l'appelle si l'icône manque.
param([string]$Out = (Join-Path $PSScriptRoot '..\assets\app.ico'),
      [string]$Png = (Join-Path $PSScriptRoot '..\assets\logo.png'))

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$tool = Join-Path ([IO.Path]::GetTempPath()) 'ScanPilotes-MakeIcon.exe'
& $csc /nologo /target:exe /codepage:65001 "/out:$tool" `
    /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    (Join-Path $PSScriptRoot 'icon\MakeIcon.cs') (Join-Path $root 'src\Ui\Theme.cs')
if ($LASTEXITCODE -ne 0) { throw "Compilation de l'outil d'icône impossible" }

New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
& $tool $Out $Png
if ($LASTEXITCODE -ne 0) { throw "Fabrication de l'icône impossible" }
Remove-Item $tool -ErrorAction SilentlyContinue
