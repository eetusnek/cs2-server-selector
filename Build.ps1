[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$Screenshots,
    [switch]$Inspect,
    [string]$OutDir = (Join-Path $PSScriptRoot 'build')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Install .NET Framework 4.8 on 64-bit Windows to build this application.'
}
$out = [IO.Directory]::CreateDirectory($OutDir).FullName
$iconTool = Join-Path $out 'IconTool.exe'
$icon = Join-Path $out 'Selector.ico'
$runner = Join-Path $out 'Tests.exe'
$app = Join-Path $out 'CS2ServerSelector.exe'
$source = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
$tests = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'tests') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
$baseArgs = @(
    '/nologo', '/codepage:65001', '/optimize+', '/warnaserror+', '/platform:x64',
    "/r:$framework\WPF\PresentationFramework.dll", "/r:$framework\WPF\PresentationCore.dll",
    "/r:$framework\WPF\WindowsBase.dll", '/r:System.Xaml.dll', '/r:System.Web.Extensions.dll',
    '/r:Microsoft.CSharp.dll', '/r:System.Runtime.Serialization.dll'
)
$assets = @(
    "/resource:$PSScriptRoot\assets\mascot.png,mascot.png",
    "/resource:$PSScriptRoot\data\relays.json,relays.json",
    "/resource:$PSScriptRoot\src\View.xaml,View.xaml"
)
& $compiler @baseArgs /target:exe "/out:$iconTool" "$PSScriptRoot\tools\Icon.cs"
if ($LASTEXITCODE -ne 0) { throw 'Icon compiler failed.' }
& $iconTool "$PSScriptRoot\assets\mascot.png" $icon
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
& $compiler @baseArgs @assets /target:winexe "/out:$app" "/win32icon:$icon" "/win32manifest:$PSScriptRoot\src\app.manifest" @source
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
if ($Test -or $Inspect -or $Screenshots) {
    & $compiler @baseArgs @assets /target:exe /main:Selector.Runner "/out:$runner" @source @tests
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    if ($Test) {
        & $runner
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
    if ($Inspect) {
        & $runner --inspect
        if ($LASTEXITCODE -ne 0) { throw 'Read-only inspection failed.' }
    }
    if ($Screenshots) {
        & $runner --screens "$PSScriptRoot\docs"
        if ($LASTEXITCODE -ne 0) { throw 'Preview rendering failed.' }
    }
}
$hash = (Get-FileHash -LiteralPath $app -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$app.sha256", "$hash  CS2ServerSelector.exe" + [Environment]::NewLine, [Text.Encoding]::ASCII)
Write-Output "Built $app"
Write-Output "SHA256 $hash"
