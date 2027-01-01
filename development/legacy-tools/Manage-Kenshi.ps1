param([Parameter(Mandatory)][ValidateSet('Update','Install','Backup','Launch')][string]$Action)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$game = Join-Path $root 'test-game'
$exe = Join-Path $game 'kenshi_x64.exe'
$modNames = 'LivingEconomyBridge', 'LivingEconomyBridge_Priority'

function Save-Backup {
    $backup = Join-Path $root ('local-backups\' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))
    foreach ($relative in @('development\LivingEconomyBridge', 'development\LivingEconomyBridge_Priority',
        'test-game\mods\LivingEconomyBridge', 'test-game\mods\LivingEconomyBridge_Priority',
        'test-game\data\mods.cfg', 'test-game\data\__mods.list', 'config')) {
        $path = Join-Path $root $relative
        if (Test-Path -LiteralPath $path) {
            $destination = Join-Path $backup $relative
            New-Item -ItemType Directory -Force (Split-Path -Parent $destination) | Out-Null
            Copy-Item -LiteralPath $path -Destination $destination -Recurse
        }
    }
    Write-Host "Backup: $backup"
}

try {
    switch ($Action) {
        Update {
            Set-Location -LiteralPath $root
            $changes = git status --porcelain
            if ($LASTEXITCODE) { throw 'git status failed.' }
            if ($changes) { throw 'Commit or stash local changes before updating.' }
            git pull --ff-only
            if ($LASTEXITCODE) { throw 'git pull failed.' }
        }
        Backup { Save-Backup }
        Install {
            if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Missing test game: $exe" }
            if (Get-Process kenshi_x64 -ErrorAction SilentlyContinue) { throw 'Close Kenshi before installing.' }
            foreach ($name in $modNames) {
                $source = Join-Path $root "development\$name"
                if (!(Test-Path -LiteralPath (Join-Path $source "$name.mod") -PathType Leaf)) {
                    throw "Missing mod in $source"
                }
            }
            Save-Backup
            foreach ($name in $modNames) {
                $source = Join-Path $root "development\$name"
                $target = Join-Path $game "mods\$name"
                New-Item -ItemType Directory -Force $target | Out-Null
                Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination $target -Recurse -Force
            }
        }
        Launch {
            if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Missing test game: $exe" }
            Start-Process -FilePath $exe -WorkingDirectory $game -WindowStyle Normal
        }
    }
} catch {
    [Console]::Error.WriteLine($_)
    exit 1
}
