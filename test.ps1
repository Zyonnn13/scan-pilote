# Compiles and runs the automated tests (tests\Tests.cs). Nothing is installed, no window opens.
# Usage:  .\test.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

$outDir = Join-Path $root 'dist\tests'
New-Item -ItemType Directory -Force $outDir | Out-Null
$exe = Join-Path $outDir 'Tests.exe'
# WPF (fourni avec Windows, dans .NET Framework 4.8)
$fw = Split-Path $csc
$wpf = @('WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll', 'System.Xaml.dll', 'WPF\UIAutomationProvider.dll', 'WPF\UIAutomationTypes.dll') |
    ForEach-Object { "/reference:$(Join-Path $fw $_)" }
$sources = @(Get-ChildItem (Join-Path $root 'src') -Recurse -Filter *.cs | ForEach-Object { $_.FullName }) + (Join-Path $root 'tests\Tests.cs')

& $csc /nologo /target:exe /codepage:65001 /main:Tests "/out:$exe" `
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:Microsoft.CSharp.dll `
    /reference:System.Xml.dll /reference:System.Web.Extensions.dll $wpf `
    $sources
if ($LASTEXITCODE -ne 0) { throw "Test build failed" }

[Console]::OutputEncoding = [Text.Encoding]::UTF8
& $exe
if ($LASTEXITCODE -ne 0) { throw "Some tests failed" }
