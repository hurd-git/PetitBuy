[CmdletBinding()]
param([string]$OutputDirectory = $PSScriptRoot)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The x64 .NET Framework C# compiler is required.'
}

$font = Join-Path $PSScriptRoot 'assets\fonts\PetitBuyUI.ttf'
if (-not (Test-Path -LiteralPath $font -PathType Leaf)) {
    throw 'Missing required font: assets\fonts\PetitBuyUI.ttf'
}
$output = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$sources = @(Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File -Recurse |
    Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' } |
    Sort-Object FullName | ForEach-Object { $_.FullName })

$options = @(
    '/nologo', '/platform:x64', '/codepage:65001', '/target:winexe', '/optimize+', '/warnaserror+'
    "/out:$output\PetitBuy.exe"
    "/win32manifest:$PSScriptRoot\PetitBuy.manifest"
    "/win32icon:$PSScriptRoot\PetitBuy.ico"
    "/resource:$font,PetitBuy.PetitBuyUI.ttf,private"
)
& $compiler @options @sources
if ($LASTEXITCODE -ne 0) { throw 'Production build failed.' }
