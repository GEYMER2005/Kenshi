[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$GamePath,
    [Parameter(Mandatory)][string]$PackagePath
)

$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath $GamePath).Path
$package = (Resolve-Path -LiteralPath $PackagePath).Path
if ((Split-Path -Leaf $game) -ne 'test-game' -or
    !(Test-Path -LiteralPath (Join-Path $game 'kenshi_x64.exe') -PathType Leaf)) {
    throw 'Select the separate test-game folder.'
}
$mods = Join-Path $game 'mods'
$profile = Join-Path (Split-Path -Parent $package) 'bridge-only.mods.cfg'
foreach ($directory in $game, (Split-Path -Parent $game), $mods, $package) {
    $item = Get-Item -LiteralPath $directory -Force
    if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected an ordinary directory: $directory"
    }
}

$files = 'LivingEconomyBridge.mod', 'LivingEconomyBridge.Meitou.dll', 'meitou.json'
foreach ($name in $files) {
    $file = Get-Item -LiteralPath (Join-Path $package $name) -Force
    if ($file.PSIsContainer -or !$file.Length -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Invalid package file: $name"
    }
}
$manifest = Get-Content -LiteralPath (Join-Path $package 'meitou.json') -Raw | ConvertFrom-Json
if ($manifest.id -ne 'living-economy-bridge' -or
    @($manifest.assemblies).Count -ne 1 -or $manifest.assemblies[0] -ne $files[1] -or
    @($manifest.PSObject.Properties.Name) -contains 'dependencies') {
    throw 'Expected an autonomous LivingEconomyBridge package.'
}

$destination = Join-Path $mods 'LivingEconomyBridge'
if (Test-Path -LiteralPath $destination) {
    throw "Existing mod preserved: $destination"
}
if (Test-Path -LiteralPath $profile) {
    throw "Existing profile preserved: $profile"
}
if (Get-Process MeitouClient, kenshi_x64 -ErrorAction SilentlyContinue) {
    throw 'Close MeitouClient and Kenshi before deployment.'
}
if (!$PSCmdlet.ShouldProcess($destination, 'Install Bridge and write an independent load list')) { return }

$stage = Join-Path $game ('.bridge-package-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($stage) | Out-Null
try {
    foreach ($name in $files) {
        [IO.File]::Copy((Join-Path $package $name), (Join-Path $stage $name))
    }
    $profileStream = [IO.File]::Open($profile, [IO.FileMode]::CreateNew)
    try {
        $bytes = [Text.Encoding]::ASCII.GetBytes("LivingEconomyBridge.mod`r`n")
        $profileStream.Write($bytes, 0, $bytes.Length)
    } finally {
        $profileStream.Dispose()
    }
    try {
        [IO.Directory]::Move($stage, $destination)
    } catch {
        [IO.File]::Delete($profile)
        throw
    }
} finally {
    if ([IO.Directory]::Exists($stage)) {
        foreach ($name in $files) { [IO.File]::Delete((Join-Path $stage $name)) }
        [IO.Directory]::Delete($stage)
    }
}
Write-Host "Bridge profile: $profile"
