[CmdletBinding()]
param(
    [string]$Project = (Split-Path $PSScriptRoot -Parent),
    [switch]$UseMSBuild,
    [switch]$Motion
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath $Project).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ("PetitBuy-Tests-" + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try {
    $font = Join-Path $project 'assets\fonts\PetitBuyUI.ttf'
    if ($UseMSBuild) {
        $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
        $msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if (!$msbuild) { throw 'Compatibility builds require MSBuild and the .NET Framework 4.8 targeting pack.' }
        & $msbuild "$project\PetitBuy.csproj" /nologo /v:minimal /t:Rebuild /p:Configuration=Release "/p:OutputPath=$work"
        if ($LASTEXITCODE) { throw 'Compatibility build failed.' }
    } else {
        & "$project\build.ps1" -OutputDirectory $work
    }
    # Keep the production DPI manifest, but never request elevation in the test process.
    $manifest = [IO.File]::ReadAllText("$project\PetitBuy.manifest")
    $manifest = $manifest.Replace('level="requireAdministrator"', 'level="asInvoker"')
    if (-not $manifest.Contains('level="asInvoker"')) { throw 'Expected a non-elevated test manifest.' }
    [IO.File]::WriteAllText("$work\Check.manifest", $manifest)

    # The real desktop adapter and startup entry point are never linked into Check.exe.
    $sources = @(Get-ChildItem -LiteralPath "$project\src" -Recurse -File -Filter '*.cs' |
        Where-Object { $_.Name -notin 'WindowsDesktop.cs','Program.cs' -and $_.FullName -notmatch '[\\/](obj|bin)[\\/]' } |
        Sort-Object FullName | ForEach-Object { $_.FullName })
    $entry = 'PetitBuy.PetitBuyTests'
    $sources += "$PSScriptRoot\Regression.cs"
    if ($Motion) {
        $entry = 'PetitBuy.MotionTests'
        $sources += "$PSScriptRoot\Motion.cs"
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $optimization = if ($Motion) { '/optimize+' } else { '/optimize-' }
    & $compiler /nologo /platform:x64 /codepage:65001 /debug+ $optimization /target:exe "/main:$entry" "/out:$work\Check.exe" "/win32manifest:$work\Check.manifest" "/win32icon:$project\PetitBuy.ico" "/resource:$font,PetitBuy.PetitBuyUI.ttf,private" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & "$work\Check.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
} finally {
    foreach ($file in 'Check.manifest','Check.exe','Check.pdb','PetitBuy.exe','PetitBuy.exe.config','PetitBuy.pdb','config.ini','hotkeys.ini','timing.ini','theme.ini') {
        $path = Join-Path $work $file
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path }
    }
    [IO.Directory]::Delete($work, $false)
}
