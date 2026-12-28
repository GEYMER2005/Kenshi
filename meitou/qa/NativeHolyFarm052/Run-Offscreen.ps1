[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedSourceGame,
    [Parameter(Mandatory)][string]$Dotnet,
    [ValidateRange(35000,49000)][int]$Port=38458,
    [string]$ParallelLabRoot,
    [switch]$RemoteFocus,
    [switch]$NativeFocusQueue,
    [switch]$WaitForNativeRain,
    [switch]$RetryKnownRoadStall,
    [switch]$DiagnoseKnownRoadStall,
    [switch]$PrewarmRoadSector,
    [switch]$PrimeNativeRoadCache,
    [switch]$SouthAuthoredRoad,
    [switch]$ObserveNativeArm,
    [switch]$WallPacedNativeStartup,
    [switch]$ObserveSouthNaturalResolution,
    [switch]$SouthPostCombatContinuation,
    [switch]$PrepareOnly,
    [switch]$LaunchApproved
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$utf=[Text.UTF8Encoding]::new($false)
if($PrepareOnly -eq $LaunchApproved){throw 'Use exactly one of -PrepareOnly or -LaunchApproved (exclusive idle QA slot).'}
$local=(Resolve-Path -LiteralPath $env:LOCALAPPDATA).Path
$homeQA=Join-Path $local 'Kenshi-LEB-052-QA'
$template=(Resolve-Path -LiteralPath $IsolatedSourceGame).Path
if($RemoteFocus -and (!$ParallelLabRoot -or $ParallelLabRoot.TrimEnd('\') -ine 'D:\Kenshi-LEB-Test' -or
   !$PSScriptRoot.StartsWith('D:\Kenshi-LEB-Test\',[StringComparison]::OrdinalIgnoreCase))){
    throw 'Remote focus requires the exact independent D lab.'
}
if($NativeFocusQueue -and !$RemoteFocus){throw 'Use -NativeFocusQueue only with -RemoteFocus.'}
if($WaitForNativeRain -and !$NativeFocusQueue){throw 'Use -WaitForNativeRain only with -RemoteFocus -NativeFocusQueue.'}
if($RetryKnownRoadStall -and !$RemoteFocus){throw 'Use -RetryKnownRoadStall only with -RemoteFocus.'}
if($DiagnoseKnownRoadStall -and (!$RemoteFocus -or $NativeFocusQueue -or $WaitForNativeRain -or $RetryKnownRoadStall)){
    throw 'The D native road query mode must be isolated from focus, rain and route retries.'
}
if($PrewarmRoadSector -and !$DiagnoseKnownRoadStall){throw 'Use -PrewarmRoadSector only with isolated -DiagnoseKnownRoadStall.'}
if($PrimeNativeRoadCache -and (!$DiagnoseKnownRoadStall -or $PrewarmRoadSector)){
    throw 'Use -PrimeNativeRoadCache only with the independent road planning lane, without camera prewarm.'
}
if($SouthAuthoredRoad -and (!$RemoteFocus -or $DiagnoseKnownRoadStall -or $RetryKnownRoadStall -or
   ($NativeFocusQueue -and !$WaitForNativeRain))){
    throw 'Use -SouthAuthoredRoad with -RemoteFocus, optionally the complete native-focus/rain pair, and no north-road variants.'
}
if($ObserveNativeArm -and !$SouthAuthoredRoad){throw 'Use -ObserveNativeArm only with isolated -SouthAuthoredRoad.'}
if($WallPacedNativeStartup -and !$ObserveNativeArm){throw 'Use -WallPacedNativeStartup only with -ObserveNativeArm -SouthAuthoredRoad.'}
if($ObserveSouthNaturalResolution -and !$WallPacedNativeStartup){
    throw 'Use -ObserveSouthNaturalResolution only with the opt-in wall-paced southern test.'
}
if($SouthPostCombatContinuation -and (!$ObserveSouthNaturalResolution -or $NativeFocusQueue -or $WaitForNativeRain)){
    throw 'Post-combat continuation requires the passive southern diagnostic and cannot mount remote focus or rain.'
}
$prefix=if($RemoteFocus){'HOLY_FARM052_REMOTE_'}else{'HOLY_FARM052_OFFSCREEN_'}
$stageName=if($RemoteFocus){'remote-focus'}else{'offscreen'}
$lab=$null
if($ParallelLabRoot){
    $lab=(Resolve-Path -LiteralPath $ParallelLabRoot).Path
    if((Split-Path -Leaf $lab) -cne 'Kenshi-LEB-Test' -or
       (Get-Item -LiteralPath $lab -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){
        throw 'Parallel mode only accepts the independently copied Kenshi-LEB-Test lab.'
    }
    $canonicalTemplate=(Resolve-Path -LiteralPath (Join-Path $lab 'game')).Path
    $state=Get-Content -LiteralPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json') -Raw | ConvertFrom-Json
    if((Get-FileHash -LiteralPath (Join-Path $canonicalTemplate 'kenshi_x64.exe')).Hash -cne $state.steamExecutable -or
       (Get-FileHash -LiteralPath (Join-Path $canonicalTemplate 'data\gamedata.base')).Hash -cne $state.steamGameData){
        throw 'Independent game copy verification failed.'
    }
    $local=Join-Path $lab 'runs'
    New-Item -ItemType Directory -Path $local -Force | Out-Null
    if((Get-Item -LiteralPath $local -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected lab runs.'}
}else{
    $canonicalTemplate=(Resolve-Path -LiteralPath (Join-Path $homeQA 'qa052\game')).Path
}
if($template -ine $canonicalTemplate -or
   ((Get-Item -LiteralPath $template).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
   !(Test-Path -LiteralPath (Join-Path $template 'data\gamedata.base') -PathType Leaf)){
    throw 'Select only the established independent qa052/game template.'
}
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
if((Split-Path -Leaf $client) -cne '0.52.0' -or
   !(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.exe') -PathType Leaf)){
    throw 'Select the installed Meitou 0.52.0 client directory.'
}
if($lab -and ($client -ine (Join-Path $lab 'client\0.52.0') -or
    (Get-FileHash -LiteralPath (Join-Path $client 'MeitouClient.exe')).Hash -cne $state.testClient)){
    throw 'Parallel mode requires the separately copied verified client.'
}
$dLabLease=$null
$script:proc=$null
if($lab -and $LaunchApproved){
    . (Join-Path (Split-Path -Parent $PSScriptRoot) 'Shared052\DLabSlot.ps1')
    $dLabLease=Enter-LEB052DLabSlot $lab
}
try {
    if($dLabLease){Assert-LEB052DLabIdle $dLabLease}
$run=Join-Path $local ('Kenshi-HolyFarm052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
if(Test-Path -LiteralPath $run){throw 'QA run must be new.'}
$game=Join-Path $run 'game'
$profile=Join-Path $run 'profile'
$isolatedClient=Join-Path $run 'client'
New-Item -ItemType Directory -Path $game,$profile,$isolatedClient,(Join-Path $game 'mods')|Out-Null
"QA root: $run"
foreach($folder in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $template $folder) -Force
    if(!$asset.PSIsContainer -or ($lab -and $asset.LinkType)){throw "Bad QA asset input: $folder"}
    $target=if($asset.LinkType){@($asset.Target)[0]}else{$asset.FullName}
    if(!$target -or ![IO.Path]::IsPathFullyQualified($target) -or !(Test-Path -LiteralPath $target -PathType Container)){
        throw "Unresolved read-only QA asset: $folder"
    }
    New-Item -ItemType Junction -Path (Join-Path $game $folder) -Target $target|Out-Null
}
Get-ChildItem -LiteralPath $template -File|Where-Object Name -Match '^(?:kenshi(?:_x64\.exe|\.cfg)|currentVersion\.txt|resources\.cfg|settings\.cfg|steam_appid\.txt|controls\.cfg)$'|
    Copy-Item -Destination $game
Get-ChildItem -LiteralPath $client|Where-Object {
    (!$_.LinkType -or $_.LinkType -eq 'HardLink') -and
    (($_.PSIsContainer -and $_.Name -in @('Assets','locale','licenses')) -or
     (!$_.PSIsContainer -and $_.Name -match '\.(?:dll|exe|so|json|dat|bin)$'))
}|Copy-Item -Destination $isolatedClient -Recurse
$exe=Join-Path $isolatedClient 'MeitouClient.exe'
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Missing isolated client copy.'}
$cache=Join-Path $homeQA 'qa052\profile\terrain'
if(!$WallPacedNativeStartup -and (Test-Path -LiteralPath $cache -PathType Container)){
    $dest=Join-Path $profile 'terrain'
    New-Item -ItemType Directory -Path $dest|Out-Null
    Get-ChildItem -LiteralPath $cache -File -Filter 'heightmap-repair-*.bin'|Copy-Item -Destination $dest
}
$pkg=Join-Path $game 'mods\LebHolyFarmQa052'
$bin=Join-Path $run 'observer-build'
if($RemoteFocus){
    $buildState=Join-Path $run 'dotnet-state'
    New-Item -ItemType Directory -Path $buildState | Out-Null
    $buildEnv=@{}
    $buildValues=@{DOTNET_CLI_HOME=$buildState;NUGET_PACKAGES=(Join-Path $buildState 'packages');
        TEMP=$buildState;TMP=$buildState;DOTNET_GENERATE_ASPNET_CERTIFICATE='false';DOTNET_CLI_TELEMETRY_OPTOUT='1'}
    try {
        foreach($k in $buildValues.Keys){
            $buildEnv[$k]=[Environment]::GetEnvironmentVariable($k)
            [Environment]::SetEnvironmentVariable($k,$buildValues[$k])
        }
        & $Dotnet build (Join-Path $PSScriptRoot 'NativeHolyFarm052.csproj') -c Release -o $bin "-p:MeitouClientDirectory=$isolatedClient"
    }finally{
        foreach($k in $buildEnv.Keys){[Environment]::SetEnvironmentVariable($k,$buildEnv[$k])}
    }
}else{
    & $Dotnet build (Join-Path $PSScriptRoot 'NativeHolyFarm052.csproj') -c Release -o $bin "-p:MeitouClientDirectory=$isolatedClient"
}
if($LASTEXITCODE){throw 'Pinned native farm observer build failed.'}
New-Item -ItemType Directory -Path $pkg|Out-Null
Copy-Item -LiteralPath (Join-Path $bin 'LebHolyFarmQa052.dll'),(Join-Path $PSScriptRoot 'meitou.json') -Destination $pkg
$marker='LebHolyFarmQa052.mod'
$writer=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $pkg $marker),[IO.FileMode]::CreateNew))
try {
    $writer.Write([int]16);$writer.Write([int]1)
    foreach($line in 'GEYMER2005','Isolated vanilla Holy Farm observer','',''){
        $bytes=$utf.GetBytes($line);$writer.Write([int]$bytes.Length);$writer.Write($bytes)
    }
    $writer.Write([int]1);$writer.Write([int]0)
} finally { $writer.Dispose() }
[IO.File]::WriteAllLines((Join-Path $run 'farm.mods.cfg'),[string[]]@($marker),$utf)
if($PrepareOnly){'PREPARED; neither QA client nor saves were launched.';return}

function PortListener { @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) }
function Stop-Owned {
    try{if($script:tcp){$script:tcp.Dispose();$script:tcp=$null}}finally{
        if($dLabLease){
            Stop-LEB052OwnedDChild $dLabLease $script:proc $exe
        }elseif($script:proc -and !$script:proc.HasExited){
            $live=Get-Process -Id $script:proc.Id -ErrorAction SilentlyContinue
            if($live -and $live.Path -ieq $exe){Stop-Process -Id $live.Id}
        }
        $script:proc=$null
    }
}
function Start-Stage([string]$stage){
    if(!$LaunchApproved -or $PrepareOnly){throw 'Native client launch requires LaunchApproved.'}
    $script:isPrime=($PrimeNativeRoadCache -and $stage -ceq 'nav-prime')
    $env:LEB052_HOLY_FARM_NAV_PRIME=if($script:isPrime){'1'}else{''}
    if($lab){
        Assert-LEB052DLabIdle $dLabLease
    }elseif(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){
        throw 'Game/QA client slot occupied. No user process will be stopped.'
    }
    if(@(PortListener).Count -ne 0){throw 'The QA control port is already in use.'}
    $cfg=Join-Path $run "farm.mods.cfg"
    $script:out=Join-Path $run "$stage.out.txt"
    $err=Join-Path $run "$stage.err.txt"
    $script:responses=Join-Path $run "$stage.control.jsonl"
    $env:MEITOU_LOG_NAME="farm-offscreen-$stage.log"
    $env:LEB052_HOLY_FARM_MODE=$stageName
    $env:LEB052_HOLY_FARM_POST_COMBAT=if($SouthPostCombatContinuation){'1'}else{''}
    $env:LEB052_HOLY_FARM_OBSERVE_ARM=if($ObserveNativeArm){'1'}else{''}
    $env:LEB052_HOLY_FARM_SOUTH_ROAD=if($SouthAuthoredRoad){'1'}else{''}
    $env:LEB052_HOLY_FARM_ROAD_PREWARM=if($PrewarmRoadSector){'1'}else{''}
    $env:LEB052_HOLY_FARM_NAV_DIAG=if($DiagnoseKnownRoadStall){'1'}else{''}
    $env:LEB052_HOLY_FARM_WAIT_RAIN=if($WaitForNativeRain){'1'}else{''}
    $env:LEB052_HOLY_FARM_NATIVE_FOCUS=if($NativeFocusQueue){'1'}else{''}
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $cfg),'--quit-after',$(if($lab){'1500'}else{'450'}))
    # The independent base copy uses English defaults, deliberately not the user's settings.
    $startName=if($lab){'Holy Nation Citizen'}else{'Гражданин Святой Нации'}
    if($ObserveNativeArm){$arg+=@('--seed','0')}
    $arg+=@('--new-game',('"{0}"' -f $startName))
    $script:proc=Start-Process -FilePath $exe -WorkingDirectory $profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    if($lab){
        try {
            $script:proc.PriorityClass='Idle'
            [long]$mask=$script:proc.ProcessorAffinity.ToInt64()
            [long]$two=0
            $used=0
            for($i=0;$i -lt 62 -and $used -lt 2;$i++){
                [long]$bit=[long]1 -shl $i
                if($mask -band $bit){$two=$two -bor $bit;$used++}
            }
            if($two -gt 0){$script:proc.ProcessorAffinity=[IntPtr]$two}
        }catch{throw 'Unable to enforce low-impact lab client limits.'}
    }else{try{$script:proc.PriorityClass='BelowNormal'}catch{}}
    $bootSeconds=if($lab){300}else{115}
    $deadline=[DateTime]::UtcNow.AddSeconds($bootSeconds)
    do{
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "$stage world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    if(!(Log '1 enabled, 1 loaded, 0 problems') -or
        !(Log 'mod\s+leb-holy-farm-052-qa: loaded from') -or !(Log '1 code mod\(s\) enabled')){
        throw "$stage used an unexpected mod set."
    }
    $owners=@(PortListener)
    if($owners.Count -eq 0 -or @($owners|Where-Object {$_.OwningProcess -ne $script:proc.Id}).Count -ne 0){
        throw 'Loopback listener is not owned by this exact QA process.'
    }
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $socket=$script:tcp.GetStream();$socket.ReadTimeout=if($lab){120000}else{30000}
    $script:writer=[IO.StreamWriter]::new($socket);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($socket)
    $null=Require 'speed 0'
}
function Ask([ValidatePattern('^(speed [01]|step (?:30|100|300|600)|quit|tp -36360 -30060|tp -33610\.28 -26713\.60|camera focus -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|order move -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|observe --radius 100|observe --radius 1800|leb-holy-farm-sector (?:farm|return)|leb-holy-road-focus (?:prewarm|return)|leb-holy-farm-post-combat begin)$')][string]$cmd){
    if(($cmd -ceq 'tp -33610.28 -26713.60' -and !$script:isPrime) -or
       ($cmd -ceq 'speed 1' -and !$script:isPrime -and !$script:southNativeWait -and !$script:startupNativeWait -and !$script:southPassiveWatch) -or
       ($cmd -ceq 'step 30' -and (!$WallPacedNativeStartup -or !$script:startupReadback)) -or
       ($cmd -ceq 'step 100' -and (!$SouthAuthoredRoad -or (!$script:southArrivalReadback -and !$script:southArmReadback))) -or
       ($cmd -ceq 'leb-holy-farm-post-combat begin' -and (!$SouthPostCombatContinuation -or !$script:southDeclareTicket))){
        throw 'Natural speed/prime placement command is only allowed in the separate nav prime or bounded southern readiness process.'
    }
    $id="farm-"+(++$script:seq)
    $script:writer.WriteLine("$id $cmd")
    do{
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No QA control reply: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$utf)
        $answer=$line|ConvertFrom-Json
    }until($answer.id -ceq $id)
    return $answer
}
function Require([string]$cmd){
    $r=Ask $cmd
    if(!$r.ok){throw "QA control rejected $cmd : $($r.error)"}
    return $r
}
function Log([string]$p){Select-String -LiteralPath $script:out -Pattern $p -Quiet}
function Advance([int]$n){$null=Require "step $n";Start-Sleep -Milliseconds 170}
function Close-Clean([string]$stage){
    try{$null=Require 'quit'}catch{if(!$script:proc.HasExited -and !$script:proc.WaitForExit(3000)){throw}}
    if(!$script:proc.WaitForExit(30000) -or $script:proc.ExitCode -ne 0){throw "$stage did not exit cleanly."}
    $script:tcp.Dispose();$script:tcp=$null;$script:proc=$null
}
$oldEnv=@{}
$envKeys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_HOLY_FARM_MODE','LEB052_HOLY_FARM_EXPECTED_WHEAT','LEB052_HOLY_FARM_LAB_ROOT','LEB052_HOLY_FARM_NATIVE_FOCUS','LEB052_HOLY_FARM_WAIT_RAIN','LEB052_HOLY_FARM_NAV_DIAG','LEB052_HOLY_FARM_ROAD_PREWARM','LEB052_HOLY_FARM_NAV_PRIME','LEB052_HOLY_FARM_SOUTH_ROAD','LEB052_HOLY_FARM_OBSERVE_ARM','LEB052_HOLY_FARM_POST_COMBAT'
foreach($key in $envKeys){$oldEnv[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:seq=0;$script:proc=$null;$script:tcp=$null;$script:isPrime=$false;$script:southNativeWait=$false;$script:startupNativeWait=$false;$script:startupReadback=$false;$script:southArrivalReadback=$false;$script:southPassiveWatch=$false;$script:southDeclareTicket=$false;$script:southArmReadback=$false
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeHolyFarmOffscreen052')
$locked=$false
try {
    $locked=if($dLabLease){(Get-LEB052MutexAttempt $gate).Acquired}else{$gate.WaitOne(0)}
    if(!$locked){throw 'Another Holy Farm offscreen runner holds the exclusive mutex.'}
    $env:KENSHI_PATH=$game
    $env:MEITOU_DATA_DIR=$profile
    $env:LEB052_HOLY_FARM_LAB_ROOT=if($lab){$lab}else{''}
    $primeWitness=$null
    if($PrimeNativeRoadCache){
        $navRoot=Join-Path $profile 'navmesh'
        $tile=Join-Path $navRoot 'zone.24.26.nav'
        if(Test-Path -LiteralPath $tile){throw 'Prime profile already contained exact native nav tile; no reuse from other profiles.'}
        $primeStart=[DateTime]::UtcNow
        Start-Stage 'nav-prime'
        # Explicit one-time QA placement before any measured traversal; no
        # camera re-focus or player crossing is claimed in this process.
        $null=Require 'tp -33610.28 -26713.60'
        $null=Require 'speed 1'
        $ready=$null
        $captured=$null
        $previousKey=$null
        $until=[DateTime]::UtcNow.AddSeconds(300)
        while([DateTime]::UtcNow -lt $until -and !$script:proc.HasExited){
            $available=Select-String -LiteralPath $script:out -Pattern ('HOLY_FARM052_ROAD_PRIME_READY (?<j>\{.+\})$') | Select-Object -Last 1
            if($available){
                $ready=$available.Matches[0].Groups['j'].Value|ConvertFrom-Json
                if($ready.zone -cne '24.26' -or !$ready.active -or !$ready.loaded -or !$ready.requested -or
                   $ready.pending -or !$ready.surface){throw 'Exact native nav-ready witness diverged.'}
            }
            if($ready -and (Test-Path -LiteralPath $tile -PathType Leaf)){
                $item=Get-Item -LiteralPath $tile -Force
                if((Get-Item -LiteralPath $navRoot -Force).LinkType -or $item.LinkType -or $item.Length -le 0 -or
                   $item.Length -gt 16777216 -or $item.LastWriteTimeUtc -lt $primeStart.AddSeconds(-1)){
                    throw 'Unexpected exact native cache provenance.'
                }
                $key="$($item.Length)/$($item.LastWriteTimeUtc.Ticks)"
                if($key -eq $previousKey){
                    $hash=(Get-FileHash -LiteralPath $tile -Algorithm SHA256).Hash
                    $after=Get-Item -LiteralPath $tile -Force
                    if($key -eq "$($after.Length)/$($after.LastWriteTimeUtc.Ticks)"){
                        $captured=[ordered]@{tile='zone.24.26.nav';bytes=$after.Length;sha256=$hash;
                            writeUtc=$after.LastWriteTimeUtc.ToString('o');observedNativeReady=$ready;sameProfile=$profile}
                        break
                    }
                }
                $previousKey=$key
            }
            Start-Sleep -Seconds 2
        }
        if($script:proc.HasExited){throw 'Prime process exited before native cache qualification.'}
        $null=Require 'speed 0'
        Close-Clean 'nav-prime'
        if((Test-Path -LiteralPath (Join-Path $profile 'save') -PathType Container) -and
           @(Get-ChildItem -LiteralPath (Join-Path $profile 'save') -Recurse -Filter 'quick.save' -File).Count){
            throw 'Unexpected QA save in prime profile.'
        }
        if(!$captured){
            $result=[ordered]@{scope='native-Holy-Farm-road-cache-prime';stage='native-road-cache-prime-not-qualified';
                observedNativeReady=$ready;tilePresent=(Test-Path -LiteralPath $tile -PathType Leaf);
                wallLimitSeconds=300;routeStarted=$false;saveWritten=$false}
            [IO.File]::WriteAllText((Join-Path $run 'OBSERVATION.json'),($result|ConvertTo-Json -Depth 6),$utf)
            $result|ConvertTo-Json -Depth 6
            return
        }
        if(!(Test-Path -LiteralPath $tile -PathType Leaf) -or
           (Get-FileHash -LiteralPath $tile -Algorithm SHA256).Hash -cne $captured.sha256){
            throw 'Native cache changed before the fresh planning restart.'
        }
        $primeWitness=$captured
        [IO.File]::WriteAllText((Join-Path $run 'NATIVE-ROAD-PRIME.json'),($primeWitness|ConvertTo-Json -Depth 7),$utf)
    }
    Start-Stage $stageName
    # This is explicit placement of the sole QA observer before measurement, not travel evidence.
    $null=Require 'tp -36360 -30060'
    $null=Require 'camera focus -36360 -30060'
    Advance 300; Advance 300
    $initial=(Require 'observe --radius 1800').data
    $at=$initial.origin
    if($initial.squad.Count -ne 1 -or !$initial.squad[0].selected -or $initial.squad[0].state -cne 'alive'){
        throw 'Initial sole selected QA observer was not verified.'
    }
    $initialPlayer=$initial.squad[0]
    if($at.Count -ne 3 -or [Math]::Abs([double]$at[0]+36360) -gt 300 -or [Math]::Abs([double]$at[2]+30060) -gt 300){throw 'Initial QA spectator placement not observed'}
    $startup=$null
    if($WallPacedNativeStartup){
        function FirstStartupReady {
            $pattern='HOLY_FARM052_REMOTE_ACTIVE_ARM_OBSERVATION (?<j>\{.+\})$'
            Select-String -LiteralPath $script:out -Pattern $pattern |
                ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json} |
                Where-Object {$_.field -ceq '24.25:2745-Newwworld-INGAME' -and
                    $_.active -eq $true -and $_.loaded -eq $true -and $_.requested -eq $true -and
                    $_.ready -eq $true -and $_.distance -le 300} | Select-Object -First 1
        }
        function StartupSnapshot {
            $snapshot=(Require 'observe --radius 100').data
            $actor=$snapshot.squad | Select-Object -First 1
            if($snapshot.squad.Count -ne 1 -or $actor.id -cne $initialPlayer.id -or
                !$actor.selected -or $actor.state -cne 'alive' -or $actor.inCombat -or
                $actor.position.Count -ne 3 -or $initialPlayer.position.Count -ne 3 -or
                @(($actor.position+$initialPlayer.position)|Where-Object {![double]::IsFinite([double]$_)}).Count -ne 0 -or
                [Math]::Abs([double]$actor.position[0]-[double]$initialPlayer.position[0]) -gt 3 -or
                [Math]::Abs([double]$actor.position[2]-[double]$initialPlayer.position[2]) -gt 3){
                throw 'Startup readiness requires the unchanged sole native player at the measured exterior anchor.'
            }
            return $snapshot
        }
        $start=StartupSnapshot
        $ready=FirstStartupReady
        $pausedWall=[Diagnostics.Stopwatch]::StartNew()
        if(!$ready){
            while($pausedWall.Elapsed.TotalSeconds -lt 45 -and !$script:proc.HasExited){
                Start-Sleep -Milliseconds 500
            }
        }
        $pausedWall.Stop()
        $still=StartupSnapshot
        if($still.tick -ne $start.tick){throw 'Native simulation clock advanced during the observational pause.'}
        $ready=FirstStartupReady
        $kind=if($ready){'already-ready-before-wall-pause'}else{'not-ready'}
        $readback=$still
        if(!$ready -and !(Log "${prefix}END ")){
            # Tick-system callbacks do not run while paused. Spend at most one cadence
            # to observe whether the wall time alone made the pending stream publishable.
            $script:startupReadback=$true
            try{Advance 30}finally{$script:startupReadback=$false}
            $readback=StartupSnapshot
            $ready=FirstStartupReady
            if($ready){$kind='ready-on-bounded-probe-after-clock-held-wall-wait'}
        }
        $normalWall=[Diagnostics.Stopwatch]::StartNew()
        if(!$ready -and !(Log "${prefix}END ")){
            $script:startupNativeWait=$true
            try{
                $null=Require 'speed 1'
                while($normalWall.Elapsed.TotalSeconds -lt 120 -and !$script:proc.HasExited){
                    $ready=FirstStartupReady
                    if($ready -or (Log "${prefix}END ")){break}
                    Start-Sleep -Milliseconds 500
                }
            }finally{
                $script:startupNativeWait=$false
                if(!$script:proc.HasExited){$null=Require 'speed 0'}
            }
            $ready=FirstStartupReady
            if($ready){$kind='ready-during-bounded-normal-speed-window'}
        }
        $normalWall.Stop()
        $after=StartupSnapshot
        $startup=[ordered]@{diagnosis=$kind;pausedWallSeconds=$pausedWall.Elapsed.TotalSeconds;
            setupTick=$start.tick;pausedEndTick=$still.tick;probeEndTick=$readback.tick;
            normalWallSeconds=$normalWall.Elapsed.TotalSeconds;normalEndTick=$after.tick;
            ready=$ready;continuedToHarvestObservation=($null -ne $ready);writes=$false}
    }
    $armStepTicks=if($SouthAuthoredRoad){100}else{600}
    $armStepCap=99600
    if(!$WallPacedNativeStartup -or $startup.continuedToHarvestObservation){
        # The exact southern path may publish its first native plan during the
        # same step as ARM. Retain the 150-tick join rather than accepting a
        # 600-tick-old plan or issuing another focus/order to force a new plan.
        if($SouthAuthoredRoad){$script:southArmReadback=$true}
        try{
            for($advanced=0;$advanced -lt $armStepCap -and !(Log "${prefix}(?:ARM|END) ");$advanced+=$armStepTicks){
                Advance $armStepTicks
            }
        }finally{$script:southArmReadback=$false}
    }
    $armed=Log "${prefix}ARM "
    $reached=0
    $southEnded=$false
    $southBlock=$null
    $southNaturalResolution=$null
    $southContinuationDeclaration=$null;$southContinuationConfirmed=$null;$southContinuationStarted=$false
    $southEdgeEvidence=[Collections.Generic.List[object]]::new()
    $routeRetried=$false
    $routeDiagnosticStopped=$false
    $routeFailed=$false
    $routeEvidence=[Collections.Generic.List[object]]::new()
    $allEnded="${prefix}(?:BASELINE|END) "
    if($armed -and !(Log $allEnded)){
        # Waypoints are bounded authored native roads, not a path guarantee. Each is
        # only credited after actual sole player coordinates. Never target NPC IDs.
        if($SouthAuthoredRoad){
            $fmt=[Globalization.CultureInfo]::InvariantCulture
            $wallLeft=480.0
            function SouthEvidence([string]$kind,[int]$index,[bool]$post=$southContinuationStarted){
                $pattern='HOLY_FARM052_SOUTH_'+$kind+' (?<j>\{.+\})$'
                $row=Select-String -LiteralPath $script:out -Pattern $pattern |
                    ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json} |
                    Where-Object {$index -lt 0 -or $_.index -eq $index} | Select-Object -Last 1
                return $row
            }
            function CanonicalSouthCharacter($raw,[bool]$typedConsole){
                if($raw -isnot [string]){return $null}
                $bare='(?<key>(?<slot>0|[1-9][0-9]{0,9})\.(?<gen>0|[1-9][0-9]{0,9}))'
                $shape=if($typedConsole){'\Ac:'+$bare+'\z'}else{'\A'+$bare+'\z'}
                $m=[regex]::Match($raw,$shape)
                [uint32]$slot=0; [uint32]$gen=0
                if(!$m.Success -or ![uint32]::TryParse($m.Groups['slot'].Value,[ref]$slot) -or
                   ![uint32]::TryParse($m.Groups['gen'].Value,[ref]$gen)){return $null}
                return $m.Groups['key'].Value
            }
            $southActorKey=CanonicalSouthCharacter $initialPlayer.id $true
            if($null -eq $southActorKey){throw 'Invalid typed console key for initial southern observer.'}
            function SameSouthPlayer($s){
                if($s.data.squad.Count -ne 1){return $false}
                $p=$s.data.squad[0]
                return (CanonicalSouthCharacter $p.id $true) -ceq $southActorKey -and
                    $p.selected -and $p.state -ceq 'alive' -and !$p.inCombat -and $p.position.Count -eq 3 -and
                    @($p.position|Where-Object {![double]::IsFinite([double]$_)}).Count -eq 0
            }
            function SouthJoinMismatches($plan,$snapshot,[int]$edge){
                $out=[Collections.Generic.List[string]]::new()
                $p=$snapshot.data.squad | Select-Object -First 1
                $consoleKey=CanonicalSouthCharacter $p.id $true
                $nativeKey=CanonicalSouthCharacter $plan.actor $false
                if(!(SameSouthPlayer $snapshot)){$out.Add('console-player-not-exact-selected-live')}
                if($null -eq $consoleKey -or $consoleKey -cne $southActorKey){$out.Add('console-character-id')}
                if($null -eq $nativeKey -or $nativeKey -cne $southActorKey){$out.Add('native-character-id')}
                if($plan.road -cne '399-Newwworld' -or $plan.index -ne $edge){$out.Add('authored-road-or-edge')}
                if(!$plan.active -or !$plan.loaded -or !$plan.requested){$out.Add('zone-readiness')}
                if(!$plan.readyPts -or !$plan.Found -or $plan.Unreachable -or $plan.IsProvisional){$out.Add('native-plan-completeness')}
                $age=[long]$snapshot.data.tick-[long]$plan.tick
                if(!$plan.tick -or !$snapshot.data.tick -or $age -lt 0 -or $age -gt 150){$out.Add('plan-snapshot-tick-window')}
                $target=@($plan.target.x,$plan.target.z)
                if($target.Where({$null -eq $_ -or ![double]::IsFinite([double]$_)}).Count -ne 0 -or
                   [double]$plan.target.x -lt -38000 -or [double]$plan.target.x -gt -32500 -or
                   [double]$plan.target.z -lt -42000 -or [double]$plan.target.z -gt -30000){$out.Add('authored-target-bounds')}
                $source=@($plan.player.x,$plan.player.y,$plan.player.z)
                if($p.position.Count -ne 3 -or $source.Where({$null -eq $_ -or ![double]::IsFinite([double]$_)}).Count -ne 0 -or
                   [Math]::Abs([double]$p.position[0]-[double]$plan.player.x) -gt 5 -or
                   [Math]::Abs([double]$p.position[1]-[double]$plan.player.y) -gt 5 -or
                   [Math]::Abs([double]$p.position[2]-[double]$plan.player.z) -gt 5){$out.Add('unchanged-player-position')}
                return $out.ToArray()
            }
            function SouthArrivalMismatches($plan,$arrival,$snapshot,[int]$edge,[long]$beforeOrderTick){
                $out=[Collections.Generic.List[string]]::new()
                $p=$snapshot.data.squad | Select-Object -First 1
                $arrivalKey=CanonicalSouthCharacter $arrival.actor $false
                if(!(SameSouthPlayer $snapshot)){$out.Add('console-player-not-exact-selected-live')}
                if($null -eq $arrivalKey -or $arrivalKey -cne $southActorKey){$out.Add('native-arrival-character-id')}
                if($arrival.road -cne '399-Newwworld' -or $arrival.index -ne $edge){
                    $out.Add('native-arrival-road-or-edge')
                }
                $age=[long]$snapshot.data.tick-[long]$arrival.tick
                if(!$arrival.tick -or !$snapshot.data.tick -or $age -lt 0 -or $age -gt 150){
                    $out.Add('arrival-snapshot-tick-window')
                }
                if(!$beforeOrderTick -or !$plan.tick -or $beforeOrderTick -lt [long]$plan.tick -or
                   [long]$arrival.tick -le $beforeOrderTick){
                    $out.Add('native-arrival-not-after-attested-order')
                }
                $at=@($p.position)
                $native=@($arrival.player.x,$arrival.player.y,$arrival.player.z)
                $actualGoal=@($arrival.target.x,$arrival.target.y,$arrival.target.z)
                $planGoal=@($plan.target.x,$plan.target.y,$plan.target.z)
                if($at.Count -ne 3 -or @(($at+$native+$actualGoal+$planGoal) | Where-Object {
                    $null -eq $_ -or ![double]::IsFinite([double]$_)
                }).Count){$out.Add('arrival-positions-not-finite');return $out.ToArray()}
                for($j=0;$j -lt 3;$j++){
                    if([Math]::Abs([double]$actualGoal[$j]-[double]$planGoal[$j]) -gt .01){
                        $out.Add('native-arrival-target-mismatch');break
                    }
                }
                $dx=[double]$at[0]-[double]$planGoal[0];$dz=[double]$at[2]-[double]$planGoal[2]
                if([Math]::Sqrt($dx*$dx+$dz*$dz) -gt 60){$out.Add('actual-arrival-distance')}
                for($j=0;$j -lt 3;$j++){
                    if([Math]::Abs([double]$at[$j]-[double]$native[$j]) -gt 5){
                        $out.Add('console-native-arrival-position-mismatch');break
                    }
                }
                return $out.ToArray()
            }
            function SouthPassiveSnapshotIssues($snapshot,[double]$minHp){
                $p=$snapshot.data.squad|Select-Object -First 1
                $issues=[Collections.Generic.List[string]]::new()
                if($snapshot.data.squad.Count -ne 1 -or !$p.selected -or $p.state -cne 'alive' -or
                   (CanonicalSouthCharacter $p.id $true) -cne $southActorKey){
                    $issues.Add('same-selected-living-player-not-observed')
                }
                if($p.position.Count -ne 3 -or @($p.position|Where-Object {$null -eq $_ -or ![double]::IsFinite([double]$_)}).Count -ne 0){
                    $issues.Add('position-unavailable')
                }else{
                    $dx=[double]$p.position[0]+37059.773;$dz=[double]$p.position[2]+33761.54
                    if([Math]::Sqrt($dx*$dx+$dz*$dz) -gt 60 -or [Math]::Abs([double]$p.position[1]-138.47256) -gt 18){
                        $issues.Add('player-left-exact-edge26-floor-neighborhood')
                    }
                }
                if($null -eq $p.hp -or ![double]::IsFinite([double]$p.hp) -or [double]$p.hp -lt $minHp -or
                   $p.needsAid -ne $false -or $null -eq $p.bleeding -or [double]$p.bleeding -ne 0){
                    $issues.Add('health-changed-or-aid-needed')
                }
                return $issues.ToArray()
            }
            function Observe-SouthPassiveResolution($terminal,$plan,[long]$beforeOrderTick){
                $result=[ordered]@{diagnosis='exact-edge26-encounter-not-bound';road='399-Newwworld';edge=26;
                    nativeTerminal=$terminal;routeRemainsTerminal=$true;nativeArrivalCredited=$false;newOrders=0;
                    writes=$false;observations=@()}
                if(!$terminal -or $terminal.road -cne '399-Newwworld' -or $terminal.index -ne 26 -or
                    $terminal.reason -cne 'sole selected player changed, ineligible or route budget expired' -or
                    [long]$terminal.tick -le $beforeOrderTick -or !$plan.readyPts -or
                    [Math]::Abs([double]$plan.floor.x+37059.773) -gt .01 -or
                    [Math]::Abs([double]$plan.floor.y-138.47256) -gt .02 -or
                    [Math]::Abs([double]$plan.floor.z+33761.54) -gt .01 -or
                    $plan.zone -cne '23.24' -or !$plan.active -or !$plan.loaded -or !$plan.requested){return $result}
                $initial=Require 'observe --radius 100'
                $p=$initial.data.squad|Select-Object -First 1
                $threats=@($initial.data.nearby.threats|Where-Object {$_})
                if(@(SouthPassiveSnapshotIssues $initial 700).Count -ne 0 -or
                   $initial.data.paused -ne $true -or [long]$initial.data.tick -lt [long]$terminal.tick -or
                   [long]$initial.data.tick-[long]$terminal.tick -gt 150 -or
                   $p.inCombat -ne $true -or $p.task -cne 'Attack' -or $p.order -cne 'Self preservation' -or
                   $threats.Count -ne 1 -or $threats[0].id -cne 'c:64.0' -or $threats[0].name -cne 'Bonedog' -or
                   $threats[0].faction -cne 'Wolves' -or $threats[0].state -cne 'alive' -or $threats[0].inCombat -ne $true){return $result}
                $result.diagnosis='natural-resolution-not-observed-within-budget'
                $result.initialSnapshot=[pscustomobject]@{actor=$p.id;position=$p.position;hp=$p.hp;task=$p.task;order=$p.order;threat=$threats[0]}
                $result.startTick=[long]$initial.data.tick
                $result.encounteredNativeThreat=$threats[0].id
                $samples=[Collections.Generic.List[object]]::new()
                $previousTick=[long]$initial.data.tick
                $previousCalm=$null
                $calm=0
                $watch=[Diagnostics.Stopwatch]::StartNew()
                $script:southPassiveWatch=$true
                try{
                    $null=Require 'speed 1'
                    while($watch.Elapsed.TotalSeconds -lt 45 -and !$script:proc.HasExited){
                        Start-Sleep -Seconds 1
                        $current=Require 'observe --radius 100'
                        $q=$current.data.squad|Select-Object -First 1
                        $tick=[long]$current.data.tick
                        if($tick -le $previousTick -or $tick-$previousTick -gt 150 -or $current.data.speed -ne 1){
                            $result.diagnosis='native-continuity-or-speed-not-maintained';break
                        }
                        $previousTick=$tick
                        $nearby=@($current.data.nearby.threats|Where-Object {$_})
                        $wolf=$nearby|Where-Object {$_.id -ceq 'c:64.0'}|Select-Object -First 1
                        $issues=@(SouthPassiveSnapshotIssues $current ([double]$p.hp))
                        if(@($nearby|Where-Object {$_.id -cne 'c:64.0' -or $_.name -cne 'Bonedog' -or $_.faction -cne 'Wolves'}).Count){
                            $issues+=@('a-different-threat-entered-the-watch')
                        }
                        $clean=$q.inCombat -eq $false -and $q.task -ceq 'Idle' -and $q.order -ceq 'Idle' -and
                            (!$wolf -or $wolf.inCombat -eq $false)
                        $samples.Add([pscustomobject]@{tick=$tick;position=$q.position;actor=$q.id;hp=$q.hp;combat=$q.inCombat;
                            task=$q.task;order=$q.order;expectedThreatSeen=($null -ne $wolf);expectedThreatCombat=$wolf.inCombat;
                            nearbyThreatCount=$nearby.Count;issues=$issues})
                        if($issues.Count){$result.diagnosis='exact-player-health-neighborhood-or-threat-continuity-lost';break}
                        if($clean){
                            $stable=$true
                            if($previousCalm){
                                for($j=0;$j -lt 3;$j++){
                                    if([Math]::Abs([double]$q.position[$j]-[double]$previousCalm[$j]) -gt 3){$stable=$false;break}
                                }
                            }
                            if($stable){$calm++}else{$calm=1;$previousCalm=$null}
                            if(!$previousCalm){$previousCalm=$q.position}
                        }else{$calm=0;$previousCalm=$null}
                        if($calm -ge 3){
                            $result.diagnosis='same-player-naturally-idle-and-stationary-observed'
                            break
                        }
                        if($tick-$result.startTick -ge 1350){break}
                    }
                }finally{
                    $script:southPassiveWatch=$false
                    if(!$script:proc.HasExited){$null=Require 'speed 0'}
                    $watch.Stop()
                }
                $result.observations=$samples.ToArray()
                $result.wallSeconds=$watch.Elapsed.TotalSeconds
                $result.lastSampleTick=$previousTick
                return $result
            }
            function Join-SouthPostCombatAbsence($declaration,$nativeAbsence,$edges){
                if(!$declaration -or !$nativeAbsence -or $declaration.priorEdge26DidNotAdvance -ne $true -or
                   $declaration.firstAuthorizedEdge -ne 27 -or $nativeAbsence.priorEdge26DidNotAdvance -ne $true -or
                   $nativeAbsence.unchangedPhysicalStock -ne $true -or $nativeAbsence.fullyUnloadedProduction -ne $false -or
                   $nativeAbsence.active -ne $false -or $nativeAbsence.loaded -ne $false -or $nativeAbsence.requested -ne $false -or
                   $nativeAbsence.actor -cne $declaration.actor -or !$declaration.tick -or !$nativeAbsence.firstAbsent -or
                   [long]$nativeAbsence.firstAbsent -le [long]$declaration.tick -or
                   [long]$nativeAbsence.tick-[long]$nativeAbsence.firstAbsent -lt 300){return}
                $last=[int]$nativeAbsence.confirmedThrough
                if($last -lt 27 -or $last -gt 40){return}
                $expected=@(15..25)+@(27..$last)
                if($edges.Count -ne $expected.Count){return}
                for($i=0;$i -lt $expected.Count;$i++){
                    $edge=$edges[$i]
                    if($edge.arrived.index -ne $expected[$i] -or $edge.arrived.actor -cne $declaration.actor -or
                       !$edge.orderResponseId -or !$edge.beforeOrderTick -or !$edge.consoleArrival.tick -or
                       [long]$edge.arrived.tick -le [long]$edge.beforeOrderTick -or
                       [long]$edge.consoleArrival.tick -lt [long]$edge.arrived.tick -or
                       [long]$edge.consoleArrival.tick-[long]$edge.arrived.tick -gt 150 -or
                       ($expected[$i] -ge 27 -and [long]$edge.beforeOrderTick -le [long]$declaration.tick)){return}
                }
                return $nativeAbsence
            }
            function SouthIsTerminal {
                if($southContinuationStarted){Log 'HOLY_FARM052_POST_COMBAT_(?:TERMINAL|ABSENCE_START|ABSENCE_PROVED|END) '}
                else{Log 'HOLY_FARM052_SOUTH_(?:END|ABSENT) '}
            }
            for($edge=15;$edge -le 40;$edge++){
                if((SouthIsTerminal) -or (Log "${prefix}END ")){break}
                $plan=SouthEvidence 'EDGE_READY' $edge
                if(!$plan -and $wallLeft -gt 0){
                    $began=Get-Date
                    $until=[DateTime]::UtcNow.AddSeconds([Math]::Min(105,$wallLeft))
                    $script:southNativeWait=$true
                    try{
                        $null=Require 'speed 1'
                        while([DateTime]::UtcNow -lt $until -and !(SouthIsTerminal) -and !(Log "${prefix}END ")){
                            $plan=SouthEvidence 'EDGE_READY' $edge
                            if($plan){break}
                            Start-Sleep -Seconds 1
                        }
                    }finally{
                        $script:southNativeWait=$false
                        $null=Require 'speed 0'
                    }
                    $wallLeft-=(Get-Date).Subtract($began).TotalSeconds
                }
                if((SouthIsTerminal) -or (Log "${prefix}END ")){break}
                if(!$plan){
                    $southBlock=[ordered]@{edge=$edge;reason='exact edge not natively ready within wall budget';
                        pending=(SouthEvidence 'PENDING' $edge);unattested=(SouthEvidence 'PATH_UNATTESTED' $edge);
                        wallRemaining=$wallLeft}
                    break
                }
                $snapshot=Require 'observe --radius 100'
                $actual=$snapshot.data.squad | Select-Object -First 1
                $at=$actual.position
                $mismatches=@(SouthJoinMismatches $plan $snapshot $edge)
                if($mismatches.Count){
                    $southBlock=[ordered]@{edge=$edge;reason='attested plan/actual unchanged player/scope mismatch';
                        mismatches=$mismatches;plan=$plan;consoleTick=$snapshot.data.tick;initialActor=$initialPlayer.id;
                        nativeActor=$plan.actor;consoleActor=$actual.id;consolePosition=$at;
                        tickAge=([long]$snapshot.data.tick-[long]$plan.tick)}
                    break
                }
                $x=([double]$plan.target.x).ToString('0.###',$fmt);$z=([double]$plan.target.z).ToString('0.###',$fmt)
                $beforeOrderTick=[long]$snapshot.data.tick
                $orderAck=Require "order move $x $z"
                $arrival=$null
                $arrivalConsole=$null
                $nativeArrival=$null
                $arrivalMismatch=$null
                # Same 6600-tick per-leg bound, same periodic follow-camera cadence.
                # A native ARRIVED inside a 300-step request used to be too old for
                # the independent 150-tick join before the runner could read it.
                for($walk=1;$walk -le 66 -and !(SouthIsTerminal) -and !(Log "${prefix}END ");$walk++){
                    $script:southArrivalReadback=$true
                    try{Advance 100}finally{$script:southArrivalReadback=$false}
                    $nativeArrival=SouthEvidence 'ARRIVED' $edge
                    if(!$nativeArrival -and $walk%3 -ne 0){continue}
                    $snapshot=Require 'observe --radius 100'
                    if(!(SameSouthPlayer $snapshot) -or ($southContinuationStarted -and (
                        $snapshot.data.squad[0].needsAid -ne $false -or [double]$snapshot.data.squad[0].hp -lt 700 -or
                        [double]$snapshot.data.squad[0].bleeding -ne 0))){
                        $arrivalMismatch=@('console-player-not-exact-selected-live');break
                    }
                    $at=$snapshot.data.squad[0].position
                    if($nativeArrival){
                        $arrivalMismatch=@(SouthArrivalMismatches $plan $nativeArrival $snapshot $edge $beforeOrderTick)
                        if(!$arrivalMismatch.Count){
                            $arrival=$nativeArrival
                            $arrivalConsole=[pscustomobject]@{tick=$snapshot.data.tick;actor=$snapshot.data.squad[0].id;
                                position=$at;order=$snapshot.data.squad[0].order;task=$snapshot.data.squad[0].task}
                        }else{break}
                    }
                    # Follow the real player, never a future path endpoint.
                    $px=([double]$at[0]).ToString('0.###',$fmt);$pz=([double]$at[2]).ToString('0.###',$fmt)
                    $null=Require "camera focus $px $pz"
                    if($arrival){break}
                }
                if(!$arrival){
                    $southBlock=[ordered]@{edge=$edge;reason='no confirmed native endpoint arrival on attested edge';
                        plan=$plan;lastPosition=$snapshot.data.squad[0].position;lastTask=$snapshot.data.squad[0].task;
                        lastOrder=$snapshot.data.squad[0].order;mismatches=$arrivalMismatch;consoleTick=$snapshot.data.tick;
                        consoleActor=$snapshot.data.squad[0].id; beforeOrderTick=$beforeOrderTick; nativeArrival=$nativeArrival}
                    if($ObserveSouthNaturalResolution -and $edge -eq 26 -and !$nativeArrival){
                        $southNaturalResolution=Observe-SouthPassiveResolution (SouthEvidence 'END' 26) $plan $beforeOrderTick
                        if($SouthPostCombatContinuation -and $reached -eq 11 -and
                            $southNaturalResolution.diagnosis -ceq 'same-player-naturally-idle-and-stationary-observed'){
                            $stop=SouthEvidence 'COMBAT_STOP' 26 $false
                            if($stop -and $stop.didNotAdvance -eq $true -and $stop.tick -eq $southNaturalResolution.nativeTerminal.tick -and
                               (CanonicalSouthCharacter $stop.actor $false) -ceq $southActorKey){
                                $script:southDeclareTicket=$true
                                try{$declare=Require 'leb-holy-farm-post-combat begin'}finally{$script:southDeclareTicket=$false}
                                if([string]$declare.data.text -match 'AACCEPTED: isolated one-shot continuation awaiting exact native readback.'){
                                    $script:startupReadback=$true
                                    try{Advance 30}finally{$script:startupReadback=$false}
                                    $southContinuationDeclaration=SouthEvidence 'DECLARED' -1 $true
                                    if($southContinuationDeclaration -and $southContinuationDeclaration.firstAuthorizedEdge -eq 27 -and
                                       $southContinuationDeclaration.priorEdge26DidNotAdvance -eq $true -and
                                       $southContinuationDeclaration.stopTick -eq $stop.tick -and
                                       (CanonicalSouthCharacter $southContinuationDeclaration.actor $false) -ceq $southActorKey){
                                        $southContinuationStarted=$true
                                        continue
                                    }
                                }
                            }
                        }
                    }
                    break
                }
                $reached++
                $southEdgeEvidence.Add([pscustomobject]@{plan=$plan;arrived=$arrival;consoleArrival=$arrivalConsole;
                    beforeOrderTick=$beforeOrderTick;orderResponseId=$orderAck.id})
            }
            if(!$southBlock -and !(SouthIsTerminal) -and !(Log "${prefix}END ")){Advance 300}
            if($southContinuationStarted -and (Log 'HOLY_FARM052_POST_COMBAT_ABSENCE_START ')){
                for($audit=0;$audit -lt 3 -and !(Log 'HOLY_FARM052_POST_COMBAT_(?:TERMINAL|ABSENCE_PROVED) ');$audit++){Advance 300}
                $nativeAbsence=SouthEvidence 'ABSENCE_PROVED' -1 $true
                $southContinuationConfirmed=Join-SouthPostCombatAbsence $southContinuationDeclaration $nativeAbsence $southEdgeEvidence.ToArray()
            }
            $southEnded=(Log 'HOLY_FARM052_SOUTH_ABSENT ') -and (Log "${prefix}BASELINE ")
        }else{
        $route='-34726 -30406','-34429 -29790','-34504 -29472','-34394 -29128','-33754 -27719','-33610 -26714','-33127 -25771','-32364 -23953','-32150 -22088','-32608 -21530','-32968 -20765','-33299 -20463'
        $fmt=[Globalization.CultureInfo]::InvariantCulture
        function Watch-Leg([string]$goal,[int]$limit,[string]$attempt) {
            $parts=$goal.Split(' ')
            $frames=[Collections.Generic.List[object]]::new()
            $arrived=$false
            $fault=$null
            $null=Require "order move $goal"
            for($i=0;$i -lt $limit -and !(Log $allEnded);$i++){
                Advance 300
                $reply=(Require 'observe --radius 100').data
                if($reply.squad.Count -ne 1 -or $reply.squad[0].position.Count -ne 3){
                    $fault='no exact sole player position';break
                }
                $npc=$reply.squad[0]
                $point=[double[]]$npc.position
                if(!$npc.selected -or $npc.state -cne 'alive' -or $npc.id -cne $routeActor -or
                   $point.Where({![double]::IsFinite($_)}).Count -ne 0){
                    $fault='sole selected live player identity or position changed';break
                }
                $dx=$point[0]-[double]$parts[0];$dz=$point[2]-[double]$parts[1]
                $residual=[Math]::Sqrt($dx*$dx+$dz*$dz)
                $frames.Add([pscustomobject]@{
                    tick=$reply.tick;actor=$npc.id;position=$point;task=$npc.task;order=$npc.order;
                    selected=$npc.selected;state=$npc.state;inCombat=$npc.inCombat;residual=$residual
                })
                if($npc.inCombat){$fault='observer entered combat';break}
                # Ordinary local camera follow only; never focus an unvisited road target.
                $x=$point[0].ToString('0.###',$fmt); $z=$point[2].ToString('0.###',$fmt)
                $null=Require "camera focus $x $z"
                if($residual -le 60){$arrived=$true;break}
            }
            return [pscustomobject]@{goal=$goal;attempt=$attempt;arrived=$arrived;fault=$fault;frames=$frames.ToArray()}
        }
        $routeActor=$initialPlayer.id
        $lastWaypoint=$null
        foreach($waypoint in $route){
            if(Log $allEnded){break}
            $leg=Watch-Leg $waypoint 22 'initial'
            if($leg.arrived){
                $reached++
                $lastWaypoint=$waypoint
                if($DiagnoseKnownRoadStall -and $waypoint -ceq '-33754 -27719'){
                    $routeDiagnosticStopped=$true
                    if(!$PrewarmRoadSector){
                        for($q=0;$q -lt 9 -and !(Log 'HOLY_FARM052_ROAD_NAV_END ');$q++){Advance 300}
                    }else{
                        for($q=0;$q -lt 9 -and !(Log 'HOLY_FARM052_ROAD_NAV_(?:PREWARM_READY|END) ');$q++){Advance 300}
                        if(Log 'HOLY_FARM052_ROAD_NAV_PREWARM_READY '){
                            $prewarmAck=Require 'leb-holy-road-focus prewarm'
                            if([string]$prewarmAck.data.text -notmatch 'ACCEPTED: isolated native road prewarm focus'){
                                throw 'Exact adjacent native focus refused; no generic fallback.'
                            }
                            for($q=0;$q -lt 24 -and !(Log 'HOLY_FARM052_ROAD_NAV_(?:RETURN_REQUIRED|PREWARM_RESULT|PREWARM_SKIPPED) ');$q++){Advance 300}
                            if(Log 'HOLY_FARM052_ROAD_NAV_PREWARM_QUEUED '){
                                $returnAck=Require 'leb-holy-road-focus return'
                                if([string]$returnAck.data.text -notmatch 'ACCEPTED: isolated native return focus'){
                                    throw 'Exact anchor return refused; no generic fallback.'
                                }
                                for($q=0;$q -lt 12 -and !(Log 'HOLY_FARM052_ROAD_NAV_PREWARM_RESULT ');$q++){Advance 300}
                            }elseif(Log 'HOLY_FARM052_ROAD_NAV_PREWARM_SKIPPED '){
                                for($q=0;$q -lt 6 -and !(Log 'HOLY_FARM052_ROAD_NAV_END ');$q++){Advance 300}
                            }
                        }
                    }
                    break
                }
                continue
            }
            if(Log $allEnded){break}
            $tail=@($leg.frames|Select-Object -Last 6)
            $stalled=$false
            if($tail.Count -eq 6 -and $null -eq $leg.fault){
                $origin=$tail[0].position
                $stalled=@($tail|Where-Object {
                    $_.actor -cne $routeActor -or $_.inCombat -or $_.task -cne 'GoTo' -or $_.order -cne 'GoTo' -or
                    $_.residual -le 60 -or [Math]::Abs($_.position[0]-$origin[0]) -gt 2 -or
                    [Math]::Abs($_.position[2]-$origin[2]) -gt 2 -or [Math]::Abs($_.position[1]-$origin[1]) -gt 3
                }).Count -eq 0
            }
            $last=if($tail.Count){$tail[-1]}else{$null}
            $fingerprint=$stalled -and $waypoint -ceq '-33610 -26714' -and $lastWaypoint -ceq '-33754 -27719' -and
                [Math]::Abs($last.position[0]+33743.7) -le 65 -and [Math]::Abs($last.position[2]+27647.1) -le 65
            $routeEvidence.Add([pscustomobject]@{
                attempted=$waypoint;previousConfirmed=$lastWaypoint;attempt='initial';fault=$leg.fault;
                samples=$leg.frames.Count;stationaryGoTo=$stalled;knownBottleneck=$fingerprint;tail=$tail
            })
            if($RetryKnownRoadStall -and !$routeRetried -and $fingerprint){
                $routeRetried=$true
                "ROUTE052_RETRY goal=$waypoint actor=$routeActor priorTick=$($last.tick) task=$($last.task) order=$($last.order)"
                $leg=Watch-Leg $waypoint 12 'known-stall-reissue'
                $routeEvidence.Add([pscustomobject]@{
                    attempted=$waypoint;attempt=$leg.attempt;arrived=$leg.arrived;fault=$leg.fault;
                    samples=$leg.frames.Count;tail=@($leg.frames|Select-Object -Last 6)
                })
                if($leg.arrived){$reached++;$lastWaypoint=$waypoint;continue}
                if(Log $allEnded){break}
            }
            $routeFailed=$true
            $blockedReason=if($leg.fault){$leg.fault}else{"bounded native move made no confirmed arrival"}
            "ROUTE052_BLOCKED goal=$waypoint attempt=$($leg.attempt) previous=$lastWaypoint reason=$blockedReason"
            break
        }
        }
        if((Log "${prefix}BASELINE ") -and !(Log "${prefix}END ") -and
           (!$SouthAuthoredRoad -or ($southEnded -and $WaitForNativeRain))){
            if(!$RemoteFocus){
                for($n=0;$n -lt 28 -and !(Log "${prefix}END ");$n++){Advance 600}
            }else{
                function Point($row){
                    if($row.data.squad.Count -ne 1 -or $row.data.squad[0].position.Count -ne 3){throw 'Exact lone player position missing.'}
                    return $row.data.squad[0].position
                }
                $old=Point (Require 'observe --radius 100')
                $still=0
                $fixed=$null
                for($n=0;$n -lt 12 -and $still -lt 2 -and !(Log "${prefix}END ");$n++){
                    Advance 300
                    $fixed=Point (Require 'observe --radius 100')
                    if([Math]::Abs([double]$fixed[0]-[double]$old[0]) -le 3 -and
                       [Math]::Abs([double]$fixed[2]-[double]$old[2]) -le 3){$still++}else{$still=0}
                    $old=$fixed
                }
                $canFocus=$still -ge 2 -and !(Log "${prefix}END ")
                if($canFocus -and $WaitForNativeRain){
                    function NativeWetReady {
                        $latest=Select-String -LiteralPath $script:out -Pattern "${prefix}WET_(?:READY|EXPIRED|TIMEOUT) " |
                            Select-Object -Last 1
                        return $null -ne $latest -and $latest.Line -match "${prefix}WET_READY "
                    }
                    for($n=0;$n -lt 121 -and !(Log "${prefix}END ") -and !(NativeWetReady);$n++){Advance 600}
                    $canFocus=(NativeWetReady) -and !(Log "${prefix}END ")
                }
                if($canFocus){
                    if($NativeFocusQueue){
                        $focusAck=Require 'leb-holy-farm-sector farm'
                        if([string]$focusAck.data.text -notmatch 'ACCEPTED: isolated native farm focus'){
                            throw 'Native farm focus request refused; no generic fallback.'
                        }
                    }else{$null=Require 'camera focus -36326 -29870'}
                    for($n=0;$n -lt 56 -and !(Log "${prefix}(?:RETURN_REQUIRED|END) ");$n++){Advance 600}
                    # Always release a requested focus back to the real seated observer.
                    $x=([double]$fixed[0]).ToString('0.###',$fmt); $z=([double]$fixed[2]).ToString('0.###',$fmt)
                    if($NativeFocusQueue){
                        if(Log "${prefix}NATIVE_FOCUS_QUEUED "){
                            $returnAck=Require 'leb-holy-farm-sector return'
                            if([string]$returnAck.data.text -notmatch 'ACCEPTED: isolated native return focus'){
                                throw 'Native return focus request refused; no generic fallback.'
                            }
                            Advance 300
                        }
                    }else{$null=Require "camera focus $x $z"}
                    for($n=0;$n -lt 17 -and !(Log "${prefix}END ");$n++){Advance 600}
                }
            }
        }
    }
    Close-Clean $stageName
    if(Test-Path -LiteralPath (Join-Path $profile 'save') -PathType Container){
        if(@(Get-ChildItem -LiteralPath (Join-Path $profile 'save') -Recurse -Filter 'quick.save' -File).Count){throw 'Unexpected QA save.'}
    }
    $ends=@(Select-String -LiteralPath $script:out -Pattern ("${prefix}END "+'(?<j>\{.+\})$')|ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json})
    $scope=if($RemoteFocus){'native-Holy-Farm-distant-active-focus-read-only'}else{'native-Holy-Farm-staffed-offscreen-read-only'}
    $remoteResults=if($RemoteFocus){@(Select-String -LiteralPath $script:out -Pattern ("${prefix}RESULT "+'(?<j>\{.+\})$')|ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json})}else{@()}
    $result=[ordered]@{scope=$scope;exactActiveHarvestArmed=$armed;
                       nativeWaypointsReached=$reached;fullAbsenceBaseline=[bool](Log "${prefix}BASELINE ");terminal=$ends;saveWritten=$false}
    if($WallPacedNativeStartup){$result.wallPacedStartup=$startup}
    if($ObserveNativeArm){
        $armWeatherBoot=Get-Content -LiteralPath $script:out -TotalCount 50 | Where-Object {$_ -match '^weather\s+scheduler, seed '}
        $armSample=Select-String -LiteralPath $script:out -Pattern ('HOLY_FARM052_REMOTE_ACTIVE_ARM_OBSERVATION (?<j>\{.+\})$') |
            Select-Object -Last 1 | ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json -AsHashtable}
        $counts=if($armSample){$armSample.counts}else{@{}}
        $diagnosis=if($armed){'genuine-strict-native-harvest'}
            elseif(!$armSample){'no-pre-arm-telemetry'}
            elseif($counts['wet-staffed-no-paired-harvest'] -or $counts['wet-physical-increase-without-shared-strict-worker']){'wet-staffed-without-qualified-harvest'}
            elseif($counts['wet-exact-awake-worker-machine-not-working']){'wet-awake-worker-but-machine-not-operating'}
            elseif($counts['wet-no-exact-awake-operator']){'wet-without-exact-awake-operator'}
            elseif($null -ne $armSample.highestReadyWetness){'ready-but-native-wetness-threshold-not-seen'}
            elseif($counts['ready-weather-unavailable']){'ready-but-native-weather-unavailable'}
            else{'exact-native-source-not-ready-near-observer'}
        $result.activeArmObservation=[ordered]@{diagnosis=$diagnosis;lastNativeSample=$armSample;
            runnerStepCapTicks=$armStepCap;runnerArmStepTicks=$armStepTicks;freshWorldSeedArgument=0;nativeWeatherScheduleBootLine=($armWeatherBoot | Select-Object -First 1);nativeWaypointsReached=$reached}
    }
    if($PrimeNativeRoadCache){
        $result.roadCachePrime=$primeWitness
        $result.nativeTileAtEnd=if(Test-Path -LiteralPath $tile -PathType Leaf){(Get-FileHash -LiteralPath $tile -Algorithm SHA256).Hash}else{$null}
        $result.nativeTileUnchangedAtEnd=$result.nativeTileAtEnd -ceq $primeWitness.sha256
    }
    if($SouthAuthoredRoad){
        $result.southRoad='399-Newwworld'
        $result.southAbsenceQualified=$southEnded
        $result.southEdgeEvidence=$southEdgeEvidence.ToArray()
        $result.southBlocked=$southBlock
        if($ObserveSouthNaturalResolution){$result.southNaturalResolution=$southNaturalResolution}
        if($SouthPostCombatContinuation){$result.postCombatContinuation=[ordered]@{
            declared=$southContinuationDeclaration;didNotAdvanceEdge26=[bool](Log 'HOLY_FARM052_SOUTH_COMBAT_STOP ');absence=$southContinuationConfirmed;
            branchTerminal=(Select-String -LiteralPath $script:out -Pattern ('HOLY_FARM052_POST_COMBAT_TERMINAL (?<j>\{.+\})$') | Select-Object -Last 1 | ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json})}}
        $result.southTerminal=Select-String -LiteralPath $script:out -Pattern ('HOLY_FARM052_SOUTH_(?:END|ABSENT) (?<j>\{.+\})$') |
            ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json} | Select-Object -Last 1
    }
    $result.routeRetryApproved=[bool]$RetryKnownRoadStall
    $result.routeRetried=$routeRetried
    $result.routeEvidence=$routeEvidence.ToArray()
    if($DiagnoseKnownRoadStall){
        $result.roadDiagnostic=@(Select-String -LiteralPath $script:out -Pattern ('HOLY_FARM052_ROAD_NAV_END (?<j>\{.+\})$')|ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json})
    }
    if($PrewarmRoadSector){
        $result.roadSectorPrewarm=@(Select-String -LiteralPath $script:out -Pattern ('HOLY_FARM052_ROAD_NAV_PREWARM_RESULT (?<j>\{.+\})$')|ForEach-Object {$_.Matches[0].Groups['j'].Value|ConvertFrom-Json})
    }
    $result.stage=if($routeDiagnosticStopped -and $PrewarmRoadSector){'adjacent-road-prewarm-planning-only'}
        elseif($routeDiagnosticStopped){'native-road-planning-only-before-bottleneck'}
        elseif($WallPacedNativeStartup -and !$startup.continuedToHarvestObservation){'startup-native-readiness-timeout-before-harvest'}elseif(!$armed){'active-arm-not-witnessed'}
        elseif($SouthPostCombatContinuation -and $southContinuationConfirmed){'post-combat-absence-with-unchanged-stock'}
        elseif($SouthAuthoredRoad -and !$southEnded){'south-road-blocked-before-native-absence'}
        elseif($routeFailed){'route-blocked-before-native-absence'}
        elseif(!$result.fullAbsenceBaseline){'native-absence-not-witnessed'}
        elseif($SouthAuthoredRoad -and $southEnded -and !$WaitForNativeRain){'south-native-absence-complete'}
        elseif($RemoteFocus -and (Log "${prefix}WET_TIMEOUT ")){'native-wetness-timeout-after-absence'}
        elseif($RemoteFocus -and (Log "${prefix}RESULT ")){'remote-active-and-release-evaluated'}
        elseif($RemoteFocus -and (Log "${prefix}FOCUS_REQUEST ")){'native-focus-evaluated'}
        elseif($RemoteFocus){'native-absence-witnessed-no-remote-focus'}
        else{'fully-unloaded-window-evaluated'}
    if($RemoteFocus){$result.remoteActiveAndRelease=$remoteResults;$result.fullyUnloadedProduction=$false;$result.nativeFocusQueue=[bool]$NativeFocusQueue;$result.nativeRainWait=[bool]$WaitForNativeRain;$result.wetReadyObserved=[bool](Log "${prefix}WET_READY ")}
    [IO.File]::WriteAllText((Join-Path $run 'OBSERVATION.json'),($result|ConvertTo-Json -Depth 6),$utf)
    $result|ConvertTo-Json -Depth 6
} finally {
    try{Stop-Owned}finally{
        try{
            foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$oldEnv[$key])}
        }finally{
            try{if($locked){$gate.ReleaseMutex()}}finally{$gate.Dispose()}
        }
    }
}
} finally {
    if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:proc}
}
