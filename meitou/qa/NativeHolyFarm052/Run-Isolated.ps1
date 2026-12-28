[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedSourceGame,
    [Parameter(Mandatory)][string]$Dotnet,
    [ValidateRange(35000,49000)][int]$Port=38450,
    [switch]$PrepareOnly,
    [switch]$ColdVerify,
    [switch]$LaunchApproved
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$utf=[Text.UTF8Encoding]::new($false)
if($PrepareOnly -eq $LaunchApproved){throw 'Use exactly one of -PrepareOnly or -LaunchApproved (exclusive idle QA slot).'}
$local=(Resolve-Path -LiteralPath $env:LOCALAPPDATA).Path
$homeQA=Join-Path $local 'Kenshi-LEB-052-QA'
$template=(Resolve-Path -LiteralPath $IsolatedSourceGame).Path
$canonicalTemplate=(Resolve-Path -LiteralPath (Join-Path $homeQA 'qa052\game')).Path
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
$run=Join-Path $local ('Kenshi-HolyFarm052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
if(Test-Path -LiteralPath $run){throw 'QA run must be new.'}
$game=Join-Path $run 'game'
$profile=Join-Path $run 'profile'
$isolatedClient=Join-Path $run 'client'
New-Item -ItemType Directory -Path $game,$profile,$isolatedClient,(Join-Path $game 'mods')|Out-Null
"QA root: $run"
foreach($folder in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $template $folder) -Force
    if(!$asset.PSIsContainer){throw "Bad QA asset input: $folder"}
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
& $Dotnet build (Join-Path $PSScriptRoot 'NativeHolyFarm052.csproj') -c Release -o $bin "-p:MeitouClientDirectory=$isolatedClient"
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
function Start-Stage([string]$stage,[string]$slotToLoad){
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){
        throw 'Game/QA client slot occupied. No user process will be stopped.'
    }
    if(@(PortListener).Count -ne 0){throw 'The QA control port is already in use.'}
    $cfg=Join-Path $run "farm.mods.cfg"
    $script:out=Join-Path $run "$stage.out.txt"
    $err=Join-Path $run "$stage.err.txt"
    $script:responses=Join-Path $run "$stage.control.jsonl"
    $env:MEITOU_LOG_NAME="farm-$stage.log"
    $env:LEB052_HOLY_FARM_MODE=if($slotToLoad){'cold-archive'}else{'fresh'}
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $cfg),'--quit-after','450')
    if($slotToLoad){$arg+=@('--load',('"{0}"' -f $slotToLoad))}else{$arg+=@('--new-game','"Гражданин Святой Нации"')}
    $script:proc=Start-Process -FilePath $exe -WorkingDirectory $profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    try{$script:proc.PriorityClass='BelowNormal'}catch{}
    $deadline=[DateTime]::UtcNow.AddSeconds(115)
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
    $socket=$script:tcp.GetStream();$socket.ReadTimeout=30000
    $script:writer=[IO.StreamWriter]::new($socket);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($socket)
    $null=Require 'speed 0'
}
function Ask([ValidatePattern('^(speed 0|step (?:[1-9][0-9]{0,2})|quit|tp -36360 -30060|camera focus -36360 -30060|observe --radius 1800|quicksave Bridge-QA-HolyFarm052)$')][string]$cmd){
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
$envKeys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_HOLY_FARM_MODE','LEB052_HOLY_FARM_EXPECTED_WHEAT'
foreach($key in $envKeys){$oldEnv[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:seq=0;$script:proc=$null;$script:tcp=$null
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeHolyFarm052')
$locked=$false
try {
    $locked=$gate.WaitOne(0)
    if(!$locked){throw 'Another Holy Farm runner holds the exclusive mutex.'}
    $env:KENSHI_PATH=$game
    $env:MEITOU_DATA_DIR=$profile
    Start-Stage 'observe'
    $null=Require 'tp -36360 -30060'
    $null=Require 'camera focus -36360 -30060'
    Advance 300; Advance 300
    $at=(Require 'observe --radius 1800').data.origin
    if($at.Count -ne 3 -or [Math]::Abs([double]$at[0]+36360) -gt 300 -or [Math]::Abs([double]$at[2]+30060) -gt 300){
        throw 'Fresh observer did not reach the exact Holy Farm area.'
    }
    # For the native save lane, align the end of each later batch to the known read-only
    # sample phase. The observer runs at End of an exact world tick, so stop just after it.
    function LatestField([string]$key){
        $escaped=[regex]::Escape($key)
        $samples=Select-String -LiteralPath $script:out -Pattern ('LEB_HOLY_FARM052 field (?<json>\{.*"key":"'+$escaped+'".*\})$')|Select-Object -Last 1
        if($samples){$samples.Matches[0].Groups['json'].Value|ConvertFrom-Json}
    }
    $targetField='24.25:2745-Newwworld-INGAME'
    $lastTick=$null
    if($ColdVerify){
        $step=Require 'step 300'
        $lastTick=[long]$step.data.tick
        $phase=LatestField $targetField
        if($phase){
            $delta=(([long]$phase.tick+1-$lastTick)%300+300)%300
            if($delta -gt 0){$lastTick=[long](Require "step $delta").data.tick}
        }
    }
    for($n=0;$n -lt 153 -and !(Log 'LEB_HOLY_FARM052 HARVEST_WITNESS ');$n++){
        $lastTick=[long](Require 'step 600').data.tick
        Start-Sleep -Milliseconds 170
    }
    $w=@((Select-String -LiteralPath $script:out -Pattern 'LEB_HOLY_FARM052 HARVEST_WITNESS (?<json>\{.+\})$') | ForEach-Object {$_.Matches[0].Groups['json'].Value|ConvertFrom-Json})
    $f=@((Select-String -LiteralPath $script:out -SimpleMatch 'LEB_HOLY_FARM052 field ').Line)
    $source=@((Select-String -LiteralPath $script:out -SimpleMatch 'LEB_HOLY_FARM052 sources ').Line)
    $coldProved=$false
    $coldRead=$null
    $saveWent=$false
    if($ColdVerify -and $w.Count -gt 0){
        $field=@((Select-String -LiteralPath $script:out -Pattern 'LEB_HOLY_FARM052 field (?<json>\{.+\})$')|ForEach-Object {$_.Matches[0].Groups['json'].Value|ConvertFrom-Json}|
            Where-Object {$_.key -ceq '24.25:2745-Newwworld-INGAME' -and $_.machine -ceq 'townwork:24.25:2745-Newwworld-INGAME'}|Select-Object -Last 1)
        $slot=Join-Path $profile 'save\Bridge-QA-HolyFarm052'
        $at=(Require 'observe --radius 1800').data.origin
        if($at.Count -ne 3 -or [Math]::Abs([double]$at[0]+36360) -gt 300 -or [Math]::Abs([double]$at[2]+30060) -gt 300 -or
           $field.Count -ne 1 -or $field[0].tick -lt $w[-1].tick1 -or $null -eq $lastTick -or $lastTick-$field[0].tick -notin @(0,1) -or !$field[0].fieldActive -or !$field[0].fieldLoaded -or
           $field[0].outputRecord -cne '1913-gamedata.base' -or [int]$field[0].units -lt 1 -or (Test-Path -LiteralPath $slot)){
            Close-Clean 'observe'; throw 'Latest exact physical wheat baseline not proven; no Save As.'
        }
        $saveWent=$true
        $expected=([int]$field[0].units).ToString([Globalization.CultureInfo]::InvariantCulture)
        $env:LEB052_HOLY_FARM_EXPECTED_WHEAT=$expected
        $null=Require 'quicksave Bridge-QA-HolyFarm052'
        $until=[DateTime]::UtcNow.AddSeconds(40)
        while(!(Test-Path -LiteralPath (Join-Path $slot 'quick.save') -PathType Leaf)){
            if($script:proc.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Exact isolated native harvest Save As not written.'}
            Start-Sleep -Milliseconds 250
        }
        Close-Clean 'observe'
        function Fingerprint {
            $queue=[Collections.Generic.Queue[string]]::new()
            $queue.Enqueue($slot)
            $files=@()
            while($queue.Count){
                $dir=Get-Item -LiteralPath ($queue.Dequeue()) -Force
                if(!$dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid native slot folder.'}
                foreach($x in Get-ChildItem -LiteralPath $dir.FullName -Force){
                    if($x.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected native slot item.'}
                    if($x.PSIsContainer){$queue.Enqueue($x.FullName)}else{$files+=$x}
                }
            }
            $files|Sort-Object FullName|ForEach-Object { "$($_.Name) $((Get-FileHash -LiteralPath $_.FullName).Hash)" }
        }
        $hashes=@(Fingerprint)
        Start-Stage 'cold' $slot
        for($n=0;$n -lt 25 -and !(Log 'HOLY_FARM052_COLD_END ');$n++){Advance 300}
        Close-Clean 'cold'
        if(@(Compare-Object -ReferenceObject $hashes -DifferenceObject @(Fingerprint) -CaseSensitive).Count -ne 0){throw 'Read-only wheat slot changed.'}
        $coldRead=@((Select-String -LiteralPath $script:out -SimpleMatch 'HOLY_FARM052_COLD_END ').Line)
        $coldProved=$coldRead.Count -eq 1 -and $coldRead[0] -cmatch 'HOLY_FARM052_COLD_END pass=True\b'
    } else {
        Close-Clean 'observe'
    }
    if(!$saveWent -and (Test-Path -LiteralPath (Join-Path $profile 'save') -PathType Container)){
        if(@(Get-ChildItem -LiteralPath (Join-Path $profile 'save') -Recurse -Filter 'quick.save' -File).Count){throw 'Unexpected QA save.'}
    }
    $result=[ordered]@{scope='native-Holy-Farm-read-only';exactFieldSamples=$f.Count;sourceSamples=$source.Count;
                       nativeWheatHarvestProved=($w.Count -gt 0);harvest=$w;offscreenProved=$false;coldProved=$coldProved;coldObservation=$coldRead}
    [IO.File]::WriteAllText((Join-Path $run 'OBSERVATION.json'),($result|ConvertTo-Json -Depth 6),$utf)
    $result|ConvertTo-Json -Depth 6
} finally {
    Stop-Owned
    foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$oldEnv[$key])}
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
}