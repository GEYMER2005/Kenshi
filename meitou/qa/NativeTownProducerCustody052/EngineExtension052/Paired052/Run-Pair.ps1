[CmdletBinding()]
param([Parameter(Mandatory)][string]$Packet,
      [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$ReviewedPacketPins,
      [switch]$VerifyOnly,[switch]$LaunchApproved,[switch]$DiagnoseOnly,[switch]$TwoLot,[switch]$SpectatorReceipt,[switch]$SpectatorStartup)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if($VerifyOnly -eq $LaunchApproved){throw 'Select one of VerifyOnly or LaunchApproved.'}
if($SpectatorStartup -and !$SpectatorReceipt){throw 'Startup receipt requires explicit spectator mode.'}
if($SpectatorReceipt -and !$TwoLot){throw 'Native spectator receipt is only a separate TwoLot mode.'}
if($TwoLot -and $DiagnoseOnly){throw 'TwoLot is a separate paired evidence mode.'}
$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$fixture='LEBDryWorkshop052QA';$start='LEBDryWorkshopStart052QA';$hostMod='LEBDryWorkshopHost052QA'
$baseline='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4';$port=38463
$enc=[Text.UTF8Encoding]::new($false)
. (Join-Path $PSScriptRoot 'Evidence.ps1')
if($TwoLot){
    . (Join-Path $PSScriptRoot 'TwoLotEvidence.ps1')
    if($SpectatorReceipt){. (Join-Path $PSScriptRoot 'SpectatorContinuity.ps1')}
    . (Join-Path $PSScriptRoot 'TwoLotArmLoop.ps1')
    foreach($required in 'Confirm-DryTwo052Evidence','Invoke-DryTwo052ArmLoop'){
        if(!(Get-Command -Name $required -CommandType Function -ErrorAction SilentlyContinue)){
            throw "Missing two-lot runner dependency: $required"
        }
    }
}
function Plain([string]$p){$f=Get-Item -LiteralPath $p -Force;if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected QA input: $p"};$f}
function LabPath([string]$p){
    $p=[IO.Path]::GetFullPath($p)
    if(!$p.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Only independent physical D lab inputs are permitted.'}
    $f=Plain $p; while($p -ine $lab){$null=Plain $p;$p=Split-Path -Parent $p};$null=Plain $lab;$f.FullName
}
function Hash([string]$path,[string]$want){
    $path=LabPath $path
    if($want -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath $path).Hash -cne $want){throw "Exact D QA hash mismatch: $path"}
}
function Entries([string]$where,[string[]]$expected){
    $ls=@(Get-ChildItem -LiteralPath (LabPath $where) -Force)
    if($ls.Count -ne $expected.Count -or @($ls|Where-Object {$_.Name -cnotin $expected -or $_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){
        throw "Unexpected QA packet entries in $where"
    }
}
function Validate-DryTwo052Seal($seal,[string]$nativeBaseline,[string]$expectedProtocol='DRY2_052/1'){
    $keys=@('host','observer','simulation','protocol','nativeTickCap','controlHorizonTick','wallSeconds')
    if($seal.Count -ne $keys.Count -or @($seal.Keys|Where-Object {$_ -cnotin $keys}).Count -or
       $seal.protocol -cne $expectedProtocol -or
       $seal.nativeTickCap -isnot [long] -or $seal.nativeTickCap -lt 18001 -or $seal.nativeTickCap -gt 36001 -or
       $seal.controlHorizonTick -isnot [long] -or $seal.controlHorizonTick -ne ($seal.nativeTickCap-1) -or
       $seal.wallSeconds -isnot [long] -or $seal.wallSeconds -lt 1080 -or $seal.wallSeconds -gt 1440 -or
       $seal.simulation -ceq $nativeBaseline){
        throw 'Missing reviewed exact two-lot protocol, matched native horizon or bounded wall cap.'
    }
}
$packet=LabPath $Packet
$packetPattern=if($TwoLot){'^DryWorkshop052-TwoLotPacket-[0-9]{8}-[0-9]{9}$'}else{'^DryWorkshop052-PairPacket-[0-9]{8}-[0-9]{9}$'}
if((Split-Path -Parent $packet) -ine $lab -or (Split-Path -Leaf $packet) -cnotmatch $packetPattern){throw 'Exact isolated D pair packet required.'}
$pr=Join-Path $packet 'mods'
Entries $packet @('mods','Meitou.Simulation.QA-REVIEW-ONLY.dll','PINS.json')
Entries $pr @($fixture,$start,$hostMod)
Entries (Join-Path $pr $fixture) @("$fixture.mod",'leveldata')
Entries (Join-Path $pr "$fixture\leveldata") @('leveldata.level','zone.44.11.zone')
Entries (Join-Path $pr $start) @("$start.mod",'meitou.json','LebDryWorkshopObserve052.dll')
Entries (Join-Path $pr $hostMod) @("$hostMod.mod",'meitou.json','LebDryWorkshopHost052.dll')
Hash (Join-Path $packet 'PINS.json') $ReviewedPacketPins
$pin=(Get-Content -LiteralPath (LabPath (Join-Path $packet 'PINS.json')) -Raw|ConvertFrom-Json -AsHashtable)
$exact=@{
 "$fixture\$fixture.mod"='0B15A611A2D72FFBD8C8184939E61E629190C40E10886A6DD961B4D3CCB42790'
 "$fixture\leveldata\leveldata.level"='CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6'
 "$fixture\leveldata\zone.44.11.zone"='B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F'
 "$start\$start.mod"='488AF3791119C6649F8C712D3F3F625163562E48193F8C6BB2B2184415C09FF5'
 "$start\meitou.json"='1E619510E4D352554EE951CD9882729D6F19FB2520C54DC2CCEEAE2D23F311DF'
 "$hostMod\$hostMod.mod"='4022B5309AAD6606017768701031D46B025CD88EE20A67B49A5CAC313C2C3252'
 "$hostMod\meitou.json"='68DE691803B9FD8528ACA313278EA59E903919ED77E2665CBCE0B2CEADFCEC07'
 "$hostMod\LebDryWorkshopHost052.dll"=$pin.host
 "$start\LebDryWorkshopObserve052.dll"=$pin.observer
}
if($TwoLot){Validate-DryTwo052Seal $pin $baseline $(if($SpectatorStartup){'DRY2_052/3'}elseif($SpectatorReceipt){'DRY2_052/2'}else{'DRY2_052/1'})}
elseif(@($pin.Keys|Where-Object {$_ -cnotin @('host','observer','simulation')}).Count -or $pin.Count -ne 3 -or $pin.simulation -ceq $baseline){
    throw 'Wrong explicit pair pins.'
}
foreach($key in $exact.Keys){Hash (Join-Path $pr $key) $exact[$key]}
if($SpectatorReceipt){
    . (Join-Path $PSScriptRoot 'ObserverReceiptMetadata.ps1')
    Assert-DrySpectatorObserverMetadata -Path (LabPath (Join-Path $pr "$start\LebDryWorkshopObserve052.dll")) -Startup:$SpectatorStartup
}
$overlay=Join-Path $packet 'Meitou.Simulation.QA-REVIEW-ONLY.dll'
Hash $overlay $pin.simulation
if([Reflection.AssemblyName]::GetAssemblyName($overlay).FullName -cne 'Meitou.Simulation, Version=0.52.0.0, Culture=neutral, PublicKeyToken=null'){
    throw 'Engine identity must match native .52.'
}
$fp=Get-Content -LiteralPath (LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
Hash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
Hash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
Hash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
Hash (Join-Path $sourceClient 'Meitou.Simulation.dll') $baseline
if($VerifyOnly){"VERIFIED exact pair packet; no stage, lease or client: $packet";return}
if($pin.simulation -ceq '7DAC9F92721C974863A9267E430BFF2E72B9336F6DA1A04C7887139191FBC106'){
    throw 'The archived smoke build does not carry the late control / walk markers and may never be launched.'
}
. (Join-Path $PSScriptRoot '..\..\..\Shared052\DLabSlot.ps1')
function Stage([string]$arm){
    $validArms=if($TwoLot){@('control-two','active-two')}else{@('control','active','diagnose')}
    if($arm -cnotin $validArms){throw 'Wrong phase.'}
    $run=Join-Path $lab ('DryWorkshop052-Paired-'+(Get-Date -Format yyyyMMdd-HHmmssfff)+'-'+$arm)
    if(Test-Path -LiteralPath $run){throw 'Nonvirgin paired run.'}
    $game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$client=Join-Path $run 'client'
    $mods=Join-Path $game 'mods'
    $null=New-Item -ItemType Directory -Path (Join-Path $mods "$fixture\leveldata"),(Join-Path $mods $start),(Join-Path $mods $hostMod),$profile,$client
    $null=LabPath $game;$null=LabPath $profile;$null=LabPath $client
    foreach($asset in 'data','locale'){
        $src=LabPath (Join-Path $sourceGame $asset)
        $node=New-Item -ItemType Junction -Path (Join-Path $game $asset) -Target $src
        if($node.LinkType -cne 'Junction' -or (Plain $node.ResolveLinkTarget($false).FullName).FullName -ine $src){throw 'Unexpected shared D asset target.'}
    }
    foreach($name in 'kenshi_x64.exe','currentVersion.txt','resources.cfg','steam_appid.txt'){
        $src=Join-Path $sourceGame $name
        if(Test-Path -LiteralPath $src -PathType Leaf){Copy-Item -LiteralPath (LabPath $src) -Destination $game}
    }
    & robocopy.exe $sourceClient $client /E /R:0 /W:0 /MT:1 /XJ /NFL /NDL /NJH /NJS /NP|Out-Null
    if($LASTEXITCODE -ge 8){throw 'Independent D-only client copy failed.'}
    $exe=Join-Path $client 'MeitouClient.exe';$dll=Join-Path $client 'Meitou.Simulation.dll'
    Hash $exe $fp.testClient;Hash (Join-Path $game 'kenshi_x64.exe') $fp.steamExecutable;Hash $dll $baseline
    Hash $overlay $pin.simulation
    Copy-Item -LiteralPath $overlay -Destination (LabPath $dll) -Force
    Hash $dll $pin.simulation
    foreach($key in $exact.Keys){$src=Join-Path $pr $key;Hash $src $exact[$key];Copy-Item -LiteralPath $src -Destination (Join-Path $mods $key);Hash (Join-Path $mods $key) $exact[$key]}
    $cfg=Join-Path $run 'paired.mods.cfg';[IO.File]::WriteAllLines($cfg,[string[]]@("$fixture.mod","$start.mod","$hostMod.mod"),$enc)
    [pscustomobject]@{Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg;Mode=$arm}
}
function Listen {@(Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)}
function Ask([ValidatePattern('^(speed 0|step 1|step 150|observe --radius 1800|quit)$')][string]$cmd){
    $id="paired-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    for($i=0;$i -lt 256;$i++){
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No owned native reply: $cmd"}
        $script:journal.WriteLine($line);$item=$line|ConvertFrom-Json -AsHashtable
        if($item.Contains('event') -and !$item.Contains('id') -and $item.event -is [string] -and $item.seq -is [long]){continue}
        if(!$item.Contains('id') -or $item.id -cne $id){throw 'Unexpected native reply id.'}
        if(!$item.Contains('ok') -or $item.ok -isnot [bool] -or !$item.ok -or !$item.Contains('data')){throw "Owned native command refused: $cmd"}
        return $item.data
    }
    throw "Too many native events without matching reply: $cmd"
}
function Has([string]$p){[bool](Select-String -LiteralPath $script:log -Pattern $p -Quiet)}
function Start-Arm($arm){
    Assert-LEB052DLabIdle $lease
    if(@(Listen).Count){throw "D-only port $port already used."}
    $env:KENSHI_PATH=$arm.Game;$env:MEITOU_DATA_DIR=$arm.Profile;$env:MEITOU_LOG_NAME='dry-workshop-paired052.log'
    if($SpectatorReceipt){$env:LEB052_DRY2_SPECTATOR_RECEIPT='1'}else{$env:LEB052_DRY2_SPECTATOR_RECEIPT=''}
    if($TwoLot){$env:LEB052_DRY_TWO_HORIZON=[string]$pin.controlHorizonTick}
    $env:LEB052_DRY_MODE=$arm.Mode;$env:LEB052_DRY_WORKSHOP='OBSERVE-PAIRED-DRY-CARRY'
    $script:log=Join-Path $arm.Run 'stdout.txt';$err=Join-Path $arm.Run 'stderr.txt'
    $childQuit=if($TwoLot){'2100'}else{'1800'}
    $arg=@('--no-gpu','--action-log','off','--control-port',"$port",'--mods-cfg',('"{0}"' -f $arm.Config),
          '--new-game','"LEB QA Dry Workshop Scout"','--quit-after',$childQuit)
    $script:owned=Start-Process -FilePath $arm.Exe -WorkingDirectory $arm.Profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:log -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $allowed=[long]$script:owned.ProcessorAffinity;$mask=[long]0
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$mask) -lt 2;$i++){
        $bit=[long]1 -shl $i;if($bit -band $allowed){$mask=$mask -bor $bit}
    }
    if(!$mask){throw 'No CPU mask for test child.'};$script:owned.ProcessorAffinity=[IntPtr]$mask
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $mask){throw 'Test child limits readback failed.'}
    $armMarker=if($TwoLot){'DRY2_052'}else{'DRY_CARRY052'}
    $until=[DateTime]::UtcNow.AddSeconds(480)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Exact paired native child did not boot.'}
        Start-Sleep -Milliseconds 500;$ports=@(Listen)
    }until($ports.Count -and (Has '3 enabled, 3 loaded, 0 problems') -and (Has '2 code mod\(s\) enabled') -and
             (Has 'WORKSHOP052 ARMED ') -and (Has ($armMarker+' ARMED .*"mode":"'+$arm.Mode+'"')))
    if(@($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){throw 'Wrong loopback owner.'}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
    $script:journal=[IO.StreamWriter]::new((Join-Path $arm.Run 'control.jsonl'),$false,$enc)
    $script:journal.AutoFlush=$true
}
function Run-Arm([string]$mode){
    $script:owned=$null;$script:tcp=$null;$script:journal=$null;$script:seq=0;$a=$null
    try {
        $a=Stage $mode;Start-Arm $a;$null=Ask 'speed 0'
        $pre=Ask 'observe --radius 1800';$spectators=@($pre.squad)
        if($spectators.Count -ne 1 -or $pre.squadCount -ne 1 -or !$spectators[0].selected -or $pre.score.alive -ne 1){throw 'Unexpected QA spectator.'}
        $pos=$spectators[0].position
        if(@($pos).Count -ne 3 -or ([Math]::Pow($pos[0]-56300,2)+[Math]::Pow($pos[2]+94020,2)) -gt 40000){throw 'Non-native spectator placement.'}
        if($TwoLot){
            if($pre.tick -isnot [long] -or $pre.paused -ne $true -or $spectators[0].state -cne 'alive' -or
               $spectators[0].inCombat -or $spectators[0].id -cnotmatch '\Ac:[0-9]+\.[0-9]+\z'){
                throw 'Exact two-lot spectator not paused, healthy and typed.'
            }
            $loop=Invoke-DryTwo052ArmLoop -LogPath $script:log -Arm $mode -InitialTick $pre.tick `
                -AbsoluteTickCap $pin.nativeTickCap -ControlHorizonTick $pin.controlHorizonTick `
                -WallSeconds $pin.wallSeconds -Ask {param($cmd) Ask $cmd} -PaceNativeStartup:$SpectatorStartup
            $final=$loop.final
            $finalActor=@($final.squad)
            if($finalActor.Count -ne 1 -or $final.squadCount -ne 1 -or $final.score.alive -ne 1 -or
               $finalActor[0].state -cne 'alive' -or !$finalActor[0].selected -or $finalActor[0].inCombat -or
               $finalActor[0].id -cne $spectators[0].id -or @($finalActor[0].position).Count -ne 3){
                throw 'Original exact selected native spectator not retained.'
            }
            if(!$SpectatorReceipt){for($i=0;$i -lt 3;$i++){
                if(![double]::IsFinite([double]$pos[$i]) -or ![double]::IsFinite([double]$finalActor[0].position[$i]) -or
                   [Math]::Abs([double]$finalActor[0].position[$i]-[double]$pos[$i]) -gt 5){
                    throw 'Native spectator left its isolated anchor.'
                }
            }
            }
            $null=Ask 'quit'
            if(!$script:owned.WaitForExit(60000) -or $script:owned.ExitCode -ne 0){throw 'Owned client did not quit cleanly.'}
            $save=Join-Path $a.Profile 'save'
            if((Test-Path -LiteralPath $save) -and @(Get-ChildItem -LiteralPath $save -Force).Count){throw 'Unexpected two-lot save.'}
            if(!$loop.pass){throw "Native $mode explicitly stopped without success at tick $($loop.terminal.Data.Tick)."}
            $all=Get-Content -LiteralPath $script:log
            $receipt=$null
            if($SpectatorReceipt){
                $frames=@(Read-DryTwo052SpectatorFrames $all)
                $receipt=Confirm-DryTwo052SpectatorContinuity -Frames $frames -ConsoleActor $spectators[0].id `
                    -InitialTick $pre.tick -FinalTick $final.tick -InitialPosition $pos -FinalPosition $finalActor[0].position -RunnerCommandScopeVerified -AllowExactBootstrap:$SpectatorStartup
            }
            $proof=Confirm-DryTwo052Evidence -Lines $all -Arm $mode `
                -NativeFinalTick $final.tick -ControlHorizonTick $pin.controlHorizonTick -CleanExit -NoSaves
            if($SpectatorReceipt){$proof|Add-Member -NotePropertyName spectatorReceipt -NotePropertyValue $receipt}
            $proof|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $a.Run 'PAIR-TWO-ARM.json') -Encoding utf8NoBOM
            return [pscustomobject]@{Run=$a.Run;Proof=$proof}
        }
        $tick=[long]$pre.tick;$stopAt=$tick+18000;$wall=[DateTime]::UtcNow.AddMinutes(18)
        $done=$false
        while($tick -lt $stopAt -and [DateTime]::UtcNow -lt $wall){
            if($mode -ceq 'diagnose' -and (Has 'DRY_CARRY052 DIAGNOSTIC ')){$done=$true;break}
            if($mode -ceq 'active' -and (Has 'DRY_CARRY052 END ')){$done=$true;break}
            if($mode -ceq 'control' -and (Has 'WORKSHOP052 END ')){
                $record=Select-String -LiteralPath $script:log -Pattern 'WORKSHOP052 END (\{.*\})'|Select-Object -Last 1
                $z=$record.Matches[0].Groups[1].Value|ConvertFrom-Json
                if(!$z.pass -or (Has 'DRY_CARRY052 CONTROL ') -or $tick -ge ([long]$z.Tick+1500)){$done=$true;break}
            }
            $count=if($mode -ceq 'active'){1}else{150}
            $step=Ask "step $count";$next=[long]$step.tick
            if($next -le $tick -or $next-$tick -gt $count){break}
            $tick=$next
        }
        $final=Ask 'observe --radius 1800'
        $null=Ask 'quit'
        if(!$script:owned.WaitForExit(60000) -or $script:owned.ExitCode -ne 0){throw 'Owned client did not quit cleanly.'}
        $save=Join-Path $a.Profile 'save'
        $noSaves=!(Test-Path -LiteralPath $save) -or !@(Get-ChildItem -LiteralPath $save -Force).Count
        if(!$done -or $final.tick -ne $tick){throw 'Run did not reach a verified terminal boundary; no success.'}
        $lines=Get-Content -LiteralPath $script:log
        $proof=if($mode -ceq 'diagnose'){Confirm-Dry052Diagnosis $lines $tick $true $noSaves}
               else{Confirm-Dry052Evidence $lines $mode $tick $true $noSaves}
        $proof|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $a.Run 'PAIR-ARM.json') -Encoding utf8NoBOM
        [pscustomobject]@{Run=$a.Run;Proof=$proof}
    } catch {
        if($TwoLot -and $a -and $script:tcp -and $script:owned -and !$script:owned.HasExited){
            try{
                $script:tcp.GetStream().ReadTimeout=3000
                $null=Ask 'quit'
                $null=$script:owned.WaitForExit(5000)
            }catch{}
        }
        if($a){@{arm=$mode;pass=$false;error=$_.Exception.Message}|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $a.Run 'PAIR-ARM.json') -Encoding utf8NoBOM}
        throw
    } finally {
        if($script:journal){$script:journal.Dispose()}
        if($script:tcp){$script:tcp.Dispose()}
        if($a){Stop-LEB052OwnedDChild $lease $script:owned $a.Exe}
    }
}
$lease=$null;$script:owned=$null
$keys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_DRY_MODE','LEB052_DRY_WORKSHOP','LEB052_DRY_TWO_HORIZON','LEB052_DRY2_SPECTATOR_RECEIPT'
$prev=@{};foreach($k in $keys){$prev[$k]=[Environment]::GetEnvironmentVariable($k)}
try{
    $lease=Enter-LEB052DLabSlot $lab
    if($DiagnoseOnly){
        $diagnosis=Run-Arm diagnose
        [pscustomobject]@{diagnosis=$diagnosis;mount='D-QA-only';readOnly=$true;transferProof=$false}|ConvertTo-Json -Depth 6
        return
    }
    if($TwoLot){
        $control=Run-Arm control-two
        Assert-LEB052DLabIdle $lease
        $active=Run-Arm active-two
        if($active.Proof.finalTick -gt $control.Proof.finalTick){throw 'Disabled arm did not cover the active native horizon.'}
        [pscustomobject]@{passed=$true;protocol=$pin.protocol;control=$control;active=$active;
            mount='D-QA-only';refineryOutput=$active.Proof.output}|ConvertTo-Json -Depth 6
        return
    }
    $control=Run-Arm control
    Assert-LEB052DLabIdle $lease
    $active=Run-Arm active
    [pscustomobject]@{passed=$true;control=$control;active=$active;mount='D-QA-only';refineryOutput=0}|ConvertTo-Json -Depth 6
} finally {
    try{foreach($k in $keys){[Environment]::SetEnvironmentVariable($k,$prev[$k])}}finally{if($lease){Exit-LEB052DLabSlot $lease $script:owned}}
}
