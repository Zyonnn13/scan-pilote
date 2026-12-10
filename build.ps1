# Builds dist\ScanPilotes.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# Nothing to install. Usage:  .\build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw "C# compiler not found (.NET Framework 4 missing?)" }

$icon = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $icon)) { & (Join-Path $root 'tools\make-icon.ps1') -Out $icon }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist 'ScanPilotes.exe'

# WPF (fourni avec Windows, dans .NET Framework 4.8)
$fw = Split-Path $csc
$wpf = @('WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll', 'System.Xaml.dll', 'WPF\UIAutomationProvider.dll', 'WPF\UIAutomationTypes.dll') |
    ForEach-Object { "/reference:$(Join-Path $fw $_)" }

$sources = Get-ChildItem (Join-Path $root 'src') -Recurse -Filter *.cs | ForEach-Object { $_.FullName }
# Dessins du tutoriel affiché à la première ouverture (créés par tools\tutorial\tutoriel.ps1)
$tuto = Get-ChildItem (Join-Path $root 'assets\tuto') -Filter *.png | ForEach-Object { "/resource:$($_.FullName),ScanPilotes.$($_.Name)" }

& $csc /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu `
    "/out:$out" "/win32manifest:$(Join-Path $root 'app.manifest')" "/win32icon:$icon" "/resource:$icon,ScanPilotes.app.ico" $tuto `
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:Microsoft.CSharp.dll `
    /reference:System.Xml.dll /reference:System.Web.Extensions.dll $wpf `
    $sources

if ($LASTEXITCODE -ne 0) { throw "Build failed" }
$size = [Math]::Round((Get-Item $out).Length / 1KB)
Write-Host "OK: $out ($size KB)"
