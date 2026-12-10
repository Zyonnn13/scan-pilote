# Opens one screen of the app with fake data (nothing is scanned or installed).
# Usage:  .\tools\ui-preview\preview.ps1 [home|analyse|tuto1..tuto6|b|c|d|install|done|detail] [dark] [contraste] [texte150] [en]
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outDir = Join-Path $root 'dist\preview'
New-Item -ItemType Directory -Force $outDir | Out-Null
$exe = Join-Path $outDir 'Preview.exe'
# WPF (fourni avec Windows, dans .NET Framework 4.8)
$fw = Split-Path $csc
$wpf = @('WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll', 'System.Xaml.dll', 'WPF\UIAutomationProvider.dll', 'WPF\UIAutomationTypes.dll') |
    ForEach-Object { "/reference:$(Join-Path $fw $_)" }
$sources = @(Get-ChildItem (Join-Path $root 'src') -Recurse -Filter *.cs | ForEach-Object { $_.FullName }) + (Join-Path $PSScriptRoot 'Preview.cs')
$icon = Join-Path $root 'assets\app.ico'
$tuto = Get-ChildItem (Join-Path $root 'assets\tuto') -Filter *.png | ForEach-Object { "/resource:$($_.FullName),ScanPilotes.$($_.Name)" }

& $csc /nologo /target:winexe /codepage:65001 /main:Preview "/out:$exe" `
    "/win32manifest:$(Join-Path $root 'app.manifest')" "/resource:$icon,ScanPilotes.app.ico" $tuto `
    /reference:System.Management.dll /reference:Microsoft.CSharp.dll /reference:System.Xml.dll /reference:System.Web.Extensions.dll $wpf `
    $sources
if ($LASTEXITCODE -ne 0) { throw "Preview build failed" }
if ($args.Count -eq 0) { $args = @('b') }
Start-Process $exe -ArgumentList $args
