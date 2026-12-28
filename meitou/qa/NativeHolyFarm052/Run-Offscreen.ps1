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
if(Test-Path -LiteralPath $cache -PathType Container){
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
    if($script:tcp){$script:tcp.Dispose();$script:tcp=$null}
    if($script:proc -and !$script:proc.HasExited){
        $live=Get-Process -Id $script:proc.Id -ErrorAction SilentlyContinue
        if($live -and $live.Path -ieq $exe){Stop-Process -Id $live.Id}
    }
    $script:proc=$null
}
function Start-Stage([string]$stage){
    if($lab){
        $another=@(Get-Process -Name MeitouClient,kenshi_x64 -ErrorAction SilentlyContinue |
                    Where-Object {$_.Path -and $_.Path.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)})
        if($another.Count){throw 'A lab client is already running; ordinary clients are not touched.'}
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
    $env:LEB052_HOLY_FARM_WAIT_RAIN=if($WaitForNativeRain){'1'}else{''}
    $env:LEB052_HOLY_FARM_NATIVE_FOCUS=if($NativeFocusQueue){'1'}else{''}
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $cfg),'--quit-after',$(if($lab){'1500'}else{'450'}))
    # The independent base copy uses English defaults, deliberately not the user's settings.
    $startName=if($lab){'Holy Nation Citizen'}else{'Гражданин Святой Нации'}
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
function Ask([ValidatePattern('^(speed 0|step (?:300|600)|quit|tp -36360 -30060|camera focus -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|order move -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|observe --radius 100|observe --radius 1800|leb-holy-farm-sector (?:farm|return))$')][string]$cmd){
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
$envKeys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_HOLY_FARM_MODE','LEB052_HOLY_FARM_EXPECTED_WHEAT','LEB052_HOLY_FARM_LAB_ROOT','LEB052_HOLY_FARM_NATIVE_FOCUS','LEB052_HOLY_FARM_WAIT_RAIN'
foreach($key in $envKeys){$oldEnv[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:seq=0;$script:proc=$null;$script:tcp=$null
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeHolyFarmOffscreen052')
$locked=$false
try {
    $locked=$gate.WaitOne(0)
    if(!$locked){throw 'Another Holy Farm offscreen runner holds the exclusive mutex.'}
    $env:KENSHI_PATH=$game
    $env:MEITOU_DATA_DIR=$profile
    $env:LEB052_HOLY_FARM_LAB_ROOT=if($lab){$lab}else{''}
    Start-Stage $stageName
    # This is explicit placement of the sole QA observer before measurement, not travel evidence.
    $null=Require 'tp -36360 -30060'
    $null=Require 'camera focus -36360 -30060'
    Advance 300; Advance 300
    $at=(Require 'observe --radius 1800').data.origin
    if($at.Count -ne 3 -or [Math]::Abs([double]$at[0]+36360) -gt 300 -or [Math]::Abs([double]$at[2]+30060) -gt 300){throw 'Initial QA spectator placement not observed'}
    for($n=0;$n -lt 166 -and !(Log "${prefix}(?:ARM|END) ");$n++){Advance 600}
    $armed=Log "${prefix}ARM "
    $reached=0
    $allEnded="${prefix}(?:BASELINE|END) "
    if($armed -and !(Log $allEnded)){
        # Waypoints are bounded authored native roads, not a path guarantee. Each is
        # only credited after actual sole player coordinates. Never target NPC IDs.
        $route='-34726 -30406','-34429 -29790','-34504 -29472','-34394 -29128','-33754 -27719','-33610 -26714','-33127 -25771','-32364 -23953','-32150 -22088','-32608 -21530','-32968 -20765','-33299 -20463'
        $fmt=[Globalization.CultureInfo]::InvariantCulture
        foreach($waypoint in $route){
            if(Log $allEnded){break}
            $goal=$waypoint.Split(' ')
            $null=Require "order move $waypoint"
            $arrived=$false
            for($try=0;$try -lt 22 -and !(Log $allEnded);$try++){
                Advance 300
                $at=(Require 'observe --radius 100').data.origin
                if($at.Count -ne 3){throw 'Cannot attest actual observer position.'}
                # Reflect ordinary follow-camera focus at the real player only, not at unvisited targets.
                $x=([double]$at[0]).ToString('0.###',$fmt); $z=([double]$at[2]).ToString('0.###',$fmt)
                $null=Require "camera focus $x $z"
                $dx=[double]$at[0]-[double]$goal[0];$dz=[double]$at[2]-[double]$goal[1]
                if([Math]::Sqrt($dx*$dx+$dz*$dz) -le 60){$arrived=$true;$reached++;break}
            }
            if(!$arrived){break}
        }
        if((Log "${prefix}BASELINE ") -and !(Log "${prefix}END ")){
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
    if($RemoteFocus){$result.remoteActiveAndRelease=$remoteResults;$result.fullyUnloadedProduction=$false;$result.nativeFocusQueue=[bool]$NativeFocusQueue;$result.nativeRainWait=[bool]$WaitForNativeRain;$result.wetReadyObserved=[bool](Log "${prefix}WET_READY ")}
    [IO.File]::WriteAllText((Join-Path $run 'OBSERVATION.json'),($result|ConvertTo-Json -Depth 6),$utf)
    $result|ConvertTo-Json -Depth 6
} finally {
    Stop-Owned
    foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$oldEnv[$key])}
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
}
