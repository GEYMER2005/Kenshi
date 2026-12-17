[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GamePath,
    [Parameter(Mandatory)][string]$ClientPath,
    [Parameter(Mandatory)][string]$ModList,
    [Parameter(Mandatory)][string]$ProfileDirectory,
    [Parameter(Mandatory)][ValidatePattern('^Bridge-QA-[a-zA-Z0-9._-]+$')][string]$SaveName,
    [Parameter(Mandatory)][string]$Commands,
    [Parameter(Mandatory)][string]$RunDirectory,
    [hashtable]$ExpectedErrors = @{}
)

$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath $GamePath).Path
$client = (Resolve-Path -LiteralPath $ClientPath).Path
$list = (Resolve-Path -LiteralPath $ModList).Path
$profile = (Resolve-Path -LiteralPath $ProfileDirectory).Path
$save = Join-Path $profile "save/$SaveName"
if ((Split-Path -Leaf $game) -ne 'test-game' -or
    !(Test-Path -LiteralPath (Join-Path $game 'kenshi_x64.exe') -PathType Leaf) -or
    (Split-Path -Leaf $client) -ne 'MeitouClient.exe' -or
    !(Test-Path -LiteralPath (Join-Path $save 'quick.save') -PathType Leaf)) {
    throw 'Select the separate test game, Meitou executable and an existing Bridge QA save in the test profile.'
}
if (@(Get-Content -LiteralPath $list | ForEach-Object { $_.Trim() } | Where-Object { $_ }) -join ',' -ne 'LivingEconomyBridge.mod') {
    throw 'Select a load list containing only LivingEconomyBridge.mod.'
}
$manifest = Get-Content -LiteralPath (Join-Path $game 'mods/LivingEconomyBridge/meitou.json') -Raw | ConvertFrom-Json
if ($manifest.id -ne 'living-economy-bridge' -or !$manifest.version) {
    throw 'The test game must have a versioned LivingEconomyBridge manifest.'
}
$requests = @(Get-Content -LiteralPath $Commands -Encoding UTF8 | Where-Object { $_.Trim() })
if (!$requests.Count -or $requests[-1] -notmatch '^\S+ quit$' -or
    @($requests | Where-Object { $_ -notmatch '^\S+ \S' }).Count -ne 0) {
    throw 'Each request must start with an ID and the final request must be quit.'
}
$ids = @($requests | ForEach-Object { ($_ -split ' ', 2)[0] })
if (@($ids | Sort-Object -Unique).Count -ne $ids.Count) {
    throw 'Use a distinct ID for each request.'
}
foreach ($entry in $ExpectedErrors.GetEnumerator()) {
    if ($entry.Key -notin $ids -or $entry.Value -isnot [string] -or !$entry.Value.Trim()) {
        throw 'Expected errors require a request ID and a nonempty error message fragment.'
    }
}
$pendingSaves = foreach ($request in $requests) {
    if ($request -notmatch '^\S+ quicksave(?: |$)') { continue }
    if ($request -notmatch '^\S+ quicksave (Bridge-QA-[a-zA-Z0-9._-]+)$') {
        throw 'Give quicksave a new Bridge-QA name.'
    }
    Join-Path $profile "save/$($Matches[1])"
}
foreach ($directory in $pendingSaves) {
    if (Test-Path -LiteralPath $directory) { throw "QA save already exists: $directory" }
}

$mutex = [Threading.Mutex]::new($false, 'Local\KenshiLivingEconomyBridgeCheck')
$locked = $false
try {
    try { $locked = $mutex.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $locked = $true }
    if (!$locked -or (Get-Process MeitouClient, kenshi_x64 -ErrorAction SilentlyContinue)) {
        throw 'A Meitou or Kenshi run is already starting or open.'
    }

    $run = (New-Item -ItemType Directory -Path $RunDirectory).FullName
    $stdout = Join-Path $run 'client.log'
    $stderr = Join-Path $run 'errors.log'
    $queue = Join-Path $run 'cmd'
    $initialRequests = if ($pendingSaves) { $requests[0..($requests.Count - 2)] } else { $requests }
    [IO.File]::WriteAllLines($queue, $initialRequests)
    [IO.File]::WriteAllLines((Join-Path $run 'requests.txt'), $requests)
    $start = @{
        FilePath = $client
        WorkingDirectory = Split-Path -Parent $client
        ArgumentList = '--no-gpu --low-end --no-audio --no-steam-online --action-log off --mods-cfg "{0}" --load "{1}" --control-dir "{2}"' -f $list, $save, $run
        Environment = @{ KENSHI_PATH = $game; MEITOU_DATA_DIR = $profile }
        RedirectStandardOutput = $stdout
        RedirectStandardError = $stderr
        WindowStyle = 'Hidden'
        PassThru = $true
    }
    $process = Start-Process @start
    try {
        Write-Host "Meitou PID $($process.Id). Evidence: $run"
        $missingSaves = @()
        if ($pendingSaves) {
            $clock = [Diagnostics.Stopwatch]::StartNew()
            do {
                $missingSaves = @($pendingSaves | Where-Object {
                    !(Test-Path -LiteralPath (Join-Path $_ 'quick.save') -PathType Leaf)
                })
                if (!$missingSaves.Count -or $process.HasExited) { break }
                Start-Sleep -Milliseconds 250
            } while ($clock.Elapsed.TotalSeconds -lt 180)
            if (!$process.HasExited) {
                [IO.File]::AppendAllText($queue, $requests[-1] + [Environment]::NewLine)
            }
        }
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "Meitou exit code $($process.ExitCode): $stderr" }
        if ($missingSaves.Count) { throw "Meitou did not write the requested QA save: $($missingSaves -join ', ')" }
    } finally { $process.Dispose() }

    $marker = "living-economy-bridge: READY $($manifest.version);"
    if (@(Select-String -LiteralPath $stdout -SimpleMatch $marker).Count -ne 1) {
        throw "Expected one READY entry for the installed version: $stdout"
    }
    $responses = @(Get-Content -LiteralPath (Join-Path $run 'out') | ForEach-Object { ConvertFrom-Json $_ } |
        Where-Object { $_.id -in $ids })
    foreach ($id in $ids) {
        $matches = @($responses | Where-Object id -eq $id)
        if ($matches.Count -ne 1) { throw "Expected one response for ${id}: $run" }
        $reply = $matches[0]
        if ($ExpectedErrors.ContainsKey($id)) {
            if ($reply.ok -ne $false -or !([string]$reply.error).Contains($ExpectedErrors[$id])) {
                throw "Expected error '$($ExpectedErrors[$id])' for ${id}: $run"
            }
        } elseif ($reply.ok -ne $true) {
            throw "Request ${id} failed: $($reply.error). Evidence: $run"
        }
    }
    $responses
} finally {
    if ($locked) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}
