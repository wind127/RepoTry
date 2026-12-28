[CmdletBinding()]
param([string]$OutDir = (Join-Path $PSScriptRoot '../artifacts'), [switch]$WithTests)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$base = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $base 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'Install .NET Framework 4.8 on 64-bit Windows.' }
$out = [System.IO.Directory]::CreateDirectory($OutDir).FullName
$refs = @('WPF/WindowsBase.dll','WPF/PresentationFramework.dll','WPF/PresentationCore.dll',
    'System.Xaml.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Drawing.dll')
$common = @('/nologo','/utf8output','/codepage:65001','/optimize+','/platform:x64','/debug-','/warnaserror+')
foreach ($ref in $refs) { $common += '/reference:' + (Join-Path $base $ref) }
$common += '/resource:' + (Join-Path $root 'src/Main.xaml') + ',Main.xaml'
$sources = (Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | Sort-Object Name).FullName
$exe = Join-Path $out 'RepoTry.exe'
& $csc @common '/target:winexe' '/main:RepoTry.Program' ('/out:' + $exe) ('/win32icon:' + (Join-Path $root 'assets/repotry.ico')) @sources
if ($LASTEXITCODE -ne 0) { throw 'Windows build failed.' }
Get-FileHash -LiteralPath $exe -Algorithm SHA256 | Select-Object Hash,Path
if ($WithTests) {
    & $csc @common '/target:exe' '/main:RepoTry.Smoke' ('/out:' + (Join-Path $out 'RepoTry.Tests.exe')) @sources (Join-Path $root 'tests/Smoke.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
}
