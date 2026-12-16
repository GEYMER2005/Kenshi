[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$GamePath,
    [Parameter(Mandatory)][string]$PackagePath, [string]$PreviousPackagePath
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
$previous = $null
if (Test-Path -LiteralPath $destination) {
    if (!$PreviousPackagePath) { throw "Existing mod preserved: $destination" }
    $previous = (Resolve-Path -LiteralPath $PreviousPackagePath).Path
    if ($previous -eq $destination) { throw 'Use an independent copy of the previous package.' }

    foreach ($folder in $destination, $previous) {
        $item = Get-Item -LiteralPath $folder -Force
        if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Expected an ordinary directory: $folder"
        }
        foreach ($entry in Get-ChildItem -LiteralPath $folder -Force) {
            if ($entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $entry.Name -notin $files) {
                throw "Existing local data preserved: $($entry.FullName)"
            }
        }
    }
    foreach ($name in $files) {
        $installedHash = (Get-FileHash -LiteralPath (Join-Path $destination $name)).Hash
        $expectedHash = (Get-FileHash -LiteralPath (Join-Path $previous $name)).Hash
        if ($installedHash -ne $expectedHash) { throw "Locally modified file preserved: $name" }
    }
} elseif ($PreviousPackagePath) {
    throw 'No installed Bridge exists to replace.'
}
$profileExists = Test-Path -LiteralPath $profile
if ($profileExists) {
    $profileItem = Get-Item -LiteralPath $profile -Force
    if ($profileItem.PSIsContainer -or ($profileItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        (Get-Content -LiteralPath $profile -Raw).Trim() -ne 'LivingEconomyBridge.mod') {
        throw "Existing profile preserved: $profile"
    }
}
if (Get-Process MeitouClient, kenshi_x64 -ErrorAction SilentlyContinue) {
    throw 'Close MeitouClient and Kenshi before deployment.'
}
if (!$PSCmdlet.ShouldProcess($destination, 'Install Bridge and write an independent load list')) { return }

$token = [guid]::NewGuid().ToString('N')
$stage = Join-Path $game ('.bridge-package-' + $token)
$backup = Join-Path $game ('.bridge-reserve-' + $token)
$createdProfile = $false
[IO.Directory]::CreateDirectory($stage) | Out-Null
try {
    foreach ($name in $files) {
        [IO.File]::Copy((Join-Path $package $name), (Join-Path $stage $name))
    }
    if (!$profileExists) {
        $stream = [IO.File]::Open($profile, [IO.FileMode]::CreateNew)
        $createdProfile = $true
        try {
            $bytes = [Text.Encoding]::ASCII.GetBytes("LivingEconomyBridge.mod`r`n")
            $stream.Write($bytes, 0, $bytes.Length)
        } finally {
            $stream.Dispose()
        }
    }
    if ($previous) { [IO.Directory]::Move($destination, $backup) }
    try {
        [IO.Directory]::Move($stage, $destination)
    } catch {
        if ($previous -and ![IO.Directory]::Exists($destination)) {
            [IO.Directory]::Move($backup, $destination)
        }
        throw
    }
} catch {
    if ($createdProfile) { [IO.File]::Delete($profile) }
    throw
} finally {
    if ([IO.Directory]::Exists($stage)) {
        foreach ($name in $files) { [IO.File]::Delete((Join-Path $stage $name)) }
        [IO.Directory]::Delete($stage)
    }
}
if ($previous) { Write-Host "Previous Bridge preserved: $backup" }
Write-Host "Bridge profile: $profile"
