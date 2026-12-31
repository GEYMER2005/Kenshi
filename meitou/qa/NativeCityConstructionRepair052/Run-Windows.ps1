[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RunRoot,
    [Parameter(Mandatory)][string]$Dotnet,
    [string]$MeitouSdk='D:\Kenshi-LEB-Test\client\0.52.0'
)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$lab='D:\Kenshi-LEB-Test'
function Require-LabPath([string]$Path,[switch]$Fresh){
    $full=[IO.Path]::GetFullPath($Path)
    if(!$full.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Outside isolated lab: $full"}
    if($Fresh -and (Test-Path -LiteralPath $full)){throw "Run root exists: $full"}
    $cursor=if($Fresh){Split-Path -Parent $full}else{$full}
    while($cursor.StartsWith($lab,[StringComparison]::OrdinalIgnoreCase)){
        if(!(Test-Path -LiteralPath $cursor)){throw "Missing path: $cursor"}
        if((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse refused: $cursor"}
        if($cursor -ieq $lab){break}
        $cursor=Split-Path -Parent $cursor
    }
    return $full
}
$RunRoot=Require-LabPath $RunRoot -Fresh
$MeitouSdk=Require-LabPath $MeitouSdk
$Dotnet=(Resolve-Path -LiteralPath $Dotnet).Path
$hashes=@{
    'Meitou.Core.dll'='226F90AC3D74529BA88273C6CB3659F141534FFACA21A29D40BDCA6884BB5EAF'
    'Meitou.Data.dll'='48720B3967CB5A3543DBC04CCE9D39757998067787D46FBD1774A863BE96C194'
    'Meitou.Simulation.dll'='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
    'CoreMathSharp.dll'='B189661A17C1C35C09800170E784066DADFF778A4156C01E4B05A086BEC3C03D'
}
foreach($file in $hashes.Keys){
    $path=Require-LabPath (Join-Path $MeitouSdk $file)
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $hashes[$file]){throw "Not exact stock Windows 0.52: $file"}
}
New-Item -ItemType Directory -Path $RunRoot|Out-Null
$env:DOTNET_CLI_HOME=Join-Path $RunRoot 'dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:MSBUILDDISABLENODEREUSE='1'
$proj=Join-Path $PSScriptRoot 'Canary.csproj'
$cfg=Join-Path $PSScriptRoot 'NuGet.Config'
& $Dotnet restore $proj --configfile $cfg "-p:MeitouSdk=$MeitouSdk" *> "$RunRoot\restore.log"
if($LASTEXITCODE -ne 0){throw 'Restore failed'}
& $Dotnet build $proj -c Release --no-restore --disable-build-servers -p:UseSharedCompilation=false "-p:MeitouSdk=$MeitouSdk" -o "$RunRoot\build" *> "$RunRoot\build.log"
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$dll=Join-Path $RunRoot 'build\Canary.dll'
& $Dotnet $dll "$RunRoot\warm.mod" *> "$RunRoot\warm.log"
if($LASTEXITCODE -ne 0){throw 'Warm canary failed'}
& $Dotnet $dll "$RunRoot\cold.mod" "$RunRoot\cold-save" *> "$RunRoot\cold.log"
if($LASTEXITCODE -ne 0){throw 'Cold canary failed'}
if(!(Select-String -LiteralPath "$RunRoot\warm.log" -Pattern '^PASS 42 detached native construction/repair checks$' -Quiet) -or !(Select-String -LiteralPath "$RunRoot\cold.log" -Pattern '^PASS 7 detached native construction/repair checks$' -Quiet)){throw 'Missing exact assertion counts'}
if(!(Select-String -LiteralPath "$RunRoot\warm.log" -Pattern '^NATIVE_CITY_RESULT mode=positive .*pickup=1 motion=330 .*material=1 progress=1 target=1 complete=True nativeMachine=False$' -Quiet)){throw 'Missing actual positive construction trace'}
if(!(Select-String -LiteralPath "$RunRoot\warm.log" -Pattern '^NATIVE_CITY_RESULT mode=repair .*pickup=0 motion=330 .*material=0 progress=1 target=1 complete=True nativeMachine=False$' -Quiet)){throw 'Missing actual repair trace'}
if(!(Select-String -LiteralPath "$RunRoot\cold.log" -Pattern '^NATIVE_CITY_COLD_FINISH .*progress=1 starts=1 newMaterials=0 sha=[0-9A-F]{64}$' -Quiet)){throw 'Missing cold continuation trace'}
$prefix=Select-String -LiteralPath "$RunRoot\cold.log" -Pattern '^NATIVE_CITY_COLD_PREFIX .*save=([0-9A-F]{64})$'
$finish=Select-String -LiteralPath "$RunRoot\cold.log" -Pattern '^NATIVE_CITY_COLD_FINISH .*sha=([0-9A-F]{64})$'
if(!$prefix -or !$finish -or ($prefix.Matches.Groups[1].Value -cne $finish.Matches.Groups[1].Value)){throw 'Cold save tree seal mismatch'}
@(
    'PASS stock Windows SDK SHA-256 pin, detached native canary build'
    'PASS 42 warm assertions / all 8 arms, exact native construction and warm repair'
    'PASS 7 native cold assertions / stable actor, exact site/material/progress, no double material'
    'PASS sealed native cold archive unchanged before/after resume'
    'LIMIT Not a live game, real map, installed mod or full release; NPC runtime goods machine not present in stock build'
) | Tee-Object "$RunRoot\RESULT.txt"
