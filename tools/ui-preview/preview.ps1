# Opens one screen of the app with fake data (nothing is scanned or installed).
# Usage:  .\tools\ui-preview\preview.ps1 [home|b|c|d|install|done|detail] [dark] [contraste] [texte150]
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outDir = Join-Path $root 'dist\preview'
New-Item -ItemType Directory -Force $outDir | Out-Null
$exe = Join-Path $outDir 'Preview.exe'
$sources = @(Get-ChildItem (Join-Path $root 'src') -Recurse -Filter *.cs | ForEach-Object { $_.FullName }) + (Join-Path $PSScriptRoot 'Preview.cs')
$icon = Join-Path $root 'assets\app.ico'

& $csc /nologo /target:winexe /codepage:65001 /main:Preview "/out:$exe" `
    "/win32manifest:$(Join-Path $root 'app.manifest')" "/resource:$icon,ScanPilotes.app.ico" `
    /reference:System.Management.dll /reference:Microsoft.CSharp.dll /reference:System.Xml.dll /reference:System.Web.Extensions.dll `
    $sources
if ($LASTEXITCODE -ne 0) { throw "Preview build failed" }
if ($args.Count -eq 0) { $args = @('b') }
Start-Process $exe -ArgumentList $args
