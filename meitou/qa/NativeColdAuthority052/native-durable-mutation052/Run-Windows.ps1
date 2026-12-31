[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RunRoot,
    [Parameter(Mandatory)][string]$Dotnet,
    [string]$MeitouSdk = 'D:\Kenshi-LEB-Test\client\0.52.0'
)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$lab='D:\Kenshi-LEB-Test'
function Require-LabPath([string]$path,[switch]$Fresh){
    $full=[IO.Path]::GetFullPath($path)
    if(!$full.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Outside isolated lab: $full"}
    if($Fresh -and (Test-Path -LiteralPath $full)){throw "Run root exists: $full"}
    $cursor=if($Fresh){Split-Path -Parent $full}else{$full}
    while($cursor.StartsWith($lab,[StringComparison]::OrdinalIgnoreCase)){
        if(!(Test-Path -LiteralPath $cursor)){throw "Missing path: $cursor"}
        if((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse path refused: $cursor"}
        if($cursor -ieq $lab){break}
        $cursor=Split-Path -Parent $cursor
    }
    return $full
}
$RunRoot=Require-LabPath $RunRoot -Fresh
$MeitouSdk=Require-LabPath $MeitouSdk
$Dotnet=(Resolve-Path -LiteralPath $Dotnet).Path
if((Get-Volume -DriveLetter D).FileSystem -ne 'NTFS'){throw 'Local Windows NTFS volume required'}
New-Item -ItemType Directory -Path $RunRoot | Out-Null
$env:DOTNET_CLI_HOME=Join-Path $RunRoot 'dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:MSBUILDDISABLENODEREUSE='1'
$src=$PSScriptRoot
$csproj=Join-Path $src 'Journal.csproj'
$cfg=Join-Path $src 'NuGet.Config'
& $Dotnet restore $csproj --configfile $cfg "-p:MeitouSdk=$MeitouSdk" *> "$RunRoot\restore.log"
if($LASTEXITCODE -ne 0){throw 'Restore failed'}
& $Dotnet build $csproj -c Release --no-restore --disable-build-servers -p:UseSharedCompilation=false "-p:MeitouSdk=$MeitouSdk" *> "$RunRoot\build.log"
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$dll=Join-Path $src 'bin\Release\net11.0\Journal.dll'
function Invoke-Case([string]$name,[int]$expectedExit,[string[]]$caseArgs) {
    & $Dotnet $dll @caseArgs *> "$RunRoot\$name.log"
    if($LASTEXITCODE -ne $expectedExit){throw "$name exit=$LASTEXITCODE (expected $expectedExit)"}
}
function Require-Text([string]$name,[string]$pattern){
    if(!(Select-String -LiteralPath "$RunRoot\$name.log" -Pattern $pattern -Quiet)){throw "$($name): expected result absent"}
}
$fixture=Join-Path $RunRoot 'main.mod'
$archive="$fixture.native-save"
Invoke-Case 'generate' 0 @($fixture)
Require-Text 'generate' '^BOOTSTRAP_NATIVE_EPOCH1_ONLY$'
# Actual two OS sibling processes. Both receive immutable equal predecessor.
$common=@($dll,$fixture,$archive,'mutate') | ForEach-Object {'"'+$_+'"'}
$a=Start-Process -FilePath $Dotnet -ArgumentList $common -WindowStyle Hidden -RedirectStandardOutput "$RunRoot\contender-a.log" -RedirectStandardError "$RunRoot\contender-a.err" -PassThru
$b=Start-Process -FilePath $Dotnet -ArgumentList $common -WindowStyle Hidden -RedirectStandardOutput "$RunRoot\contender-b.log" -RedirectStandardError "$RunRoot\contender-b.err" -PassThru
$a.WaitForExit();$b.WaitForExit()
if($a.ExitCode -ne 0 -or $b.ExitCode -ne 0){throw 'Contender process exit'}
$winners=@('contender-a','contender-b'|Where-Object {Select-String -LiteralPath "$RunRoot\$_.log" -Pattern '^MUTATION_COMMITTED [0-9A-F]{64}$' -Quiet})
$losers=@('contender-a','contender-b'|Where-Object {Select-String -LiteralPath "$RunRoot\$_.log" -Pattern '^MUTATION_DENIED_(HELD|AUTHORITY|NOT_LATEST)' -Quiet})
if($winners.Count -ne 1 -or $losers.Count -ne 1 -or $winners[0] -eq $losers[0]){throw 'Exactly one durable claimant required'}
Require-Text $winners[0] '^COLD_NEW_NATIVE_PAID .+buyer=9940->9880 seller=10060->10120'
Require-Text $winners[0] '^PASS JOURNAL exact durable mutation grant cannot commit again$'
Invoke-Case 'replay' 0 @($fixture,$archive,'mutate')
Require-Text 'replay' '^MUTATION_DENIED_NOT_LATEST$'
Invoke-Case 'latest-cold' 0 @($fixture,"$archive-epoch2",'allow')
Require-Text 'latest-cold' '^FRESH_LATEST_OK epoch=2 paid=120$'
Invoke-Case 'old-cold' 0 @($fixture,$archive,'deny')
Require-Text 'old-cold' '^FRESH_DENIED before native activation: not latest authority$'
$crashFixture=Join-Path $RunRoot 'crash.mod'
$crashArchive="$crashFixture.native-save"
$authority="$crashFixture.external-authority"
Invoke-Case 'crash-bootstrap' 0 @($crashFixture)
function CrashManifest {
    Get-ChildItem -LiteralPath $crashArchive -File -Recurse | Sort-Object FullName | ForEach-Object {
        "$($_.FullName.Substring($crashArchive.Length)): $((Get-FileHash -LiteralPath $_.FullName).Hash)"
    }
    "HEAD: $((Get-FileHash -LiteralPath "$authority\latest.json").Hash)"
    "SIGNED: $((Get-FileHash -LiteralPath "$crashArchive.signed-head.json").Hash)"
}
$before=@(CrashManifest); $before | Set-Content -LiteralPath "$RunRoot\crash-before.txt" -Encoding UTF8
Invoke-Case 'crash' 73 @($crashFixture,$crashArchive,'crash')
Require-Text 'crash' '^EXPLICIT_CRASH_BEFORE_NATIVE_EVENT$'
$heldHead=(Get-FileHash -LiteralPath "$authority\latest.json").Hash; $holdPath=Join-Path $authority "mutation-held-$heldHead.json"; $hold=(Get-FileHash -LiteralPath $holdPath).Hash
Invoke-Case 'crash-mutate-denied' 0 @($crashFixture,$crashArchive,'mutate')
Require-Text 'crash-mutate-denied' '^MUTATION_DENIED_AUTHORITY unresolved mutation hold$'
Invoke-Case 'crash-cold-denied' 0 @($crashFixture,$crashArchive,'deny')
Require-Text 'crash-cold-denied' '^FRESH_DENIED before native activation: unresolved mutation hold$'
$after=@(CrashManifest); $after | Set-Content -LiteralPath "$RunRoot\crash-after.txt" -Encoding UTF8
if((Compare-Object $before $after)-or $hold -ne (Get-FileHash -LiteralPath $holdPath).Hash -or (Test-Path -LiteralPath "$crashArchive-epoch2")){throw 'Crash state changed'}
@(
    "PASS contenders A=$($a.Id)/exit=$($a.ExitCode), B=$($b.Id)/exit=$($b.ExitCode), winner=$($winners[0])"
    'PASS second actual native paid chain plus once-only CAS'
    'PASS stale mutation and stale cold read refused'
    'PASS latest actual cold restored all seven actors, physical state and paid=120'
    'PASS crash exit73, native archive/tree/head/hold unchanged, no epoch2'
    'PASS crash mutation + read-only denied before native activation'
) | Tee-Object "$RunRoot\RESULT.txt"