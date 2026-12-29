param([switch]$VerifyOnly,[switch]$LaunchApproved,[ValidateRange(35000,49000)][int]$Port=38473)
$ErrorActionPreference='Stop'
if($VerifyOnly -eq $LaunchApproved){throw 'Use exactly one of VerifyOnly or LaunchApproved.'}
$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$utf=[Text.UTF8Encoding]::new($false)
$script:owned=$null;$script:tcp=$null;$script:seq=0;$script:current=$null
function Plain([string]$path){
    $f=Get-Item -LiteralPath $path -Force
    if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse point not permitted: $path"}
    return $f
}
function LabPath([string]$path){
    $f=Plain $path
    if(!$f.FullName.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Not a D lab source: $path"}
    $current=$f.FullName
    while($current -ine $lab){$null=Plain $current;$current=Split-Path -Parent $current}
    return $f.FullName
}
function Tree([string]$root,[switch]$Hashes){
    $todo=[Collections.Generic.Queue[string]]::new();$todo.Enqueue($root)
    $rows=[Collections.Generic.List[string]]::new()
    while($todo.Count){
        $d=Plain ($todo.Dequeue())
        foreach($f in Get-ChildItem -LiteralPath $d.FullName -Force){
            $i=Plain $f.FullName
            if($i.PSIsContainer){$todo.Enqueue($i.FullName)}
            if($Hashes){
                $rel=[IO.Path]::GetRelativePath($root,$i.FullName)
                if($i.PSIsContainer){$rows.Add("D $rel");continue}
                $h=(Get-FileHash -LiteralPath $i.FullName -Algorithm SHA256).Hash
                $rows.Add("F $rel $($i.Length) $h")
                if($rows.Count -gt 3000){throw 'Unbounded native QA save tree.'}
            }
        }
    }
    if($Hashes){
        $line=$rows.ToArray();[Array]::Sort($line,[StringComparer]::Ordinal)
        [pscustomobject]@{List=[string]::Join("`n",$line);Quick=(Get-FileHash -LiteralPath (Plain (Join-Path $root 'quick.save')).FullName).Hash}
    }
}
function SharedDAsset([string]$folder,[string]$destination){
    if($folder -cnotin @('data','locale')){throw 'Not an approved immutable D lab asset folder.'}
    $canonical=(Plain (Join-Path $sourceGame $folder)).FullName
    if($canonical -ine (Join-Path $lab "game\$folder") -or !$canonical.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){
        throw "Shared asset path did not resolve to the audited physical D lab: $folder"
    }
    $link=New-Item -ItemType Junction -Path $destination -Target $canonical
    $direct=$link.ResolveLinkTarget($false)
    if($link.LinkType -cne 'Junction' -or !$direct -or (Plain $direct.FullName).FullName -ine $canonical){
        throw "Unexpected D lab junction target: $folder"
    }
}
function CopyTree([string]$source,[string]$destination){
    $null=New-Item -ItemType Directory -Path $destination -Force
    & robocopy.exe $source $destination /E /R:0 /W:0 /MT:1 /XJ /NFL /NDL /NJH /NJS /NP | Out-Null
    if($LASTEXITCODE -ge 8){throw "D-only physical copy failed: $source -> $destination"}
}
function GameHash([string]$path,[string]$expected){
    if($expected -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath (Plain $path).FullName).Hash -cne $expected){
        throw "D test-fingerprint mismatch: $path"
    }
}
function Listen{ @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) }
function Log([string]$p){Select-String -LiteralPath $script:out -Pattern $p|Select-Object -Last 1}
function Clean-Exit {
    try{$null=Cmd 'quit'}catch{if(!$script:owned.HasExited -and !$script:owned.WaitForExit(3000)){throw}}
    if(!$script:owned.WaitForExit(30000) -or $script:owned.ExitCode -ne 0){throw 'Exact isolated test did not exit cleanly.'}
    $script:tcp.Dispose();$script:tcp=$null;$script:owned=$null
}
function Connect-Control {
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($stream)
    $null=Cmd 'speed 0'
}
function Cmd([ValidatePattern('^(speed 0|step (?:120|240|300)|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $VerifyOnly -or !$dLabLease -or !$script:tcp){throw 'No authorized native child.'}
    $id="porter-approach-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    do{
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No response: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$utf)
        $item=$line|ConvertFrom-Json
    }until($item.id -ceq $id)
    if(!$item.ok){throw "Native D-lab command refused: $cmd"}
    return $item
}
function Validate-Package([string]$root){
    Tree $root
    if(@(Get-ChildItem -LiteralPath $root -Directory -Force).Count -ne 3 -or
       @(Get-ChildItem -LiteralPath $root -Recurse -File -Force).Count -ne 7){throw 'Unexpected package layout.'}
    foreach($part in $packageHashes.Keys){GameHash (Join-Path $root $part) $packageHashes[$part]}
    $m=Get-Content -LiteralPath (Join-Path $root 'LEBCityPorterDualApproach052QA\meitou.json') -Raw|ConvertFrom-Json -AsHashtable
    if(($m.apiVersion -isnot [long] -and $m.apiVersion -isnot [int]) -or $m.apiVersion -ne 11 -or
        $m.gameVersion -cne '0.52.0' -or $m.entry -cne 'LebProducerDiscovery052.PorterApproachWitness' -or
        $m.id -cne 'leb-native-city-porter-dual-approach-052-qa' -or @($m.assemblies).Count -ne 1 -or
        $m.assemblies[0] -cne 'PorterDualApproach052.dll'){throw 'Exact numeric API 11 manifest/entry required.'}
}
function Stage {
    $tag=Get-Date -Format 'yyyyMMdd-HHmmssfff'
    $run=Join-Path $lab "CityPorterDualApproach052-Run-$tag"
    if(Test-Path -LiteralPath $run){throw 'Nonvirgin CityPorter D shell.'}
    $game=Join-Path $run game;$profile=Join-Path $run profile;$client=Join-Path $run client
    $null=New-Item -ItemType Directory -Path $game,$profile,$client
    SharedDAsset data (Join-Path $game data);SharedDAsset locale (Join-Path $game locale)
    foreach($part in 'kenshi_x64.exe','currentVersion.txt','resources.cfg','steam_appid.txt'){
        Copy-Item -LiteralPath (Plain (Join-Path $sourceGame $part)).FullName -Destination $game
    }
    CopyTree $sourceClient $client
    $exe=Join-Path $client 'MeitouClient.exe'
    GameHash $exe $fp.testClient
    GameHash (Join-Path $game 'kenshi_x64.exe') $fp.steamExecutable
    $mods=Join-Path $game 'mods';CopyTree $package $mods;Validate-Package $mods
    $cfg=Join-Path $run 'city-porter-approach.mods.cfg'
    [IO.File]::WriteAllLines($cfg,[string[]]@('LEBCityPorterDual052QA.mod','LEBCityPorterDualStart052QA.mod','LEBCityPorterDualApproach052QA.mod'),$utf)
    [pscustomobject]@{Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg}
}
function Start-Stage($stage){
    if(!$LaunchApproved -or $VerifyOnly -or !$dLabLease){throw 'No authorized CityPorterApproach live launch.'}
    if(Test-Path -LiteralPath (Join-Path $stage.Profile 'save')){throw 'Fresh authored start only; no native save path allowed.'}
    Assert-LEB052DLabIdle $dLabLease
    if(@(Listen).Count){throw "D QA loopback port $Port already in use."}
    $script:current=$stage
    $env:KENSHI_PATH=$stage.Game;$env:MEITOU_DATA_DIR=$stage.Profile;$env:MEITOU_LOG_NAME='city-porter-dual-approach052.log'
    $env:LEB052_PORTERDUAL_APPROACH_OPT='EXACT-AUTHORED-DUAL-PORTER-EMPTY-APPROACH'
    # no extra mode
    $script:out=Join-Path $stage.Run 'stdout.txt';$err=Join-Path $stage.Run 'stderr.txt'
    $script:responses=Join-Path $stage.Run 'control.jsonl'
    $argv=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $stage.Config),'--quit-after','1500','--new-game','"LEB QA City Porter Dual Scout"')
    $script:owned=Start-Process -FilePath $stage.Exe -WorkingDirectory $stage.Profile -ArgumentList $argv -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $script:owned.ProcessorAffinity=[IntPtr]$lim
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
       [long]$script:owned.ProcessorAffinity -ne $lim){throw 'CityPorterApproach child process failed CPU limits.'}
    $until=[DateTime]::UtcNow.AddSeconds(360)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'CityPorterApproach child native boot not reached.'}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    $ports=@(Listen)
    if(!(Log '3 enabled, 3 loaded, 0 problems') -or !(Log '1 code mod\(s\) enabled') -or
       !(Log 'mod\s+leb-native-city-porter-dual-approach-052-qa: loaded from LEBCityPorterDualApproach052QA') -or
       !$ports.Count -or @($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){
        throw 'Unexpected D QA native mod count or loopback ownership.'
    }
    Connect-Control
}
function Dual-Status([bool]$armed,[string[]]$rows){
    if(!$armed -or $rows.Count -ne 14){return 'native-negative'}
    $donor='44\.11:18205503-LEBCityPorterDual052QA-INGAME'
    $recipient='44\.11:18205504-LEBCityPorterDual052QA-INGAME'
    if($rows[0] -notmatch 'PORTERAPPROACH052_VIRGIN tick=(\d+) stock=0 input=0$'){return 'native-negative'}
    $last=[long]$Matches[1]
    if($rows[1] -notmatch 'PORTERAPPROACH052_MINER tick=(\d+) actor=(\d+\.\d+) nativeOperate=True$' -or [long]$Matches[1] -lt $last){return 'native-negative'}
    $last=[long]$Matches[1];$miner=$Matches[2]
    if($rows[2] -notmatch 'PORTERAPPROACH052_STOCK tick=(\d+) miner=(\d+\.\d+) stock=[1-9]\d* existingNativeOutput=True$' -or $Matches[2] -cne $miner -or [long]$Matches[1] -lt $last){return 'native-negative'}
    $last=[long]$Matches[1]
    if($rows[3] -notmatch 'PORTERAPPROACH052_OFFER tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) slot=\d+ sku=\S+ stock=[1-9]\d* expires=\d+$' -or
       $Matches[2] -ceq $miner -or [long]$Matches[1] -lt $last){return 'native-negative'}
    $last=[long]$Matches[1];$actor=$Matches[2];$nonce=$Matches[3]
    $patterns=@(
        'START tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) nativeCallback=True holdPending=True$'
        'HOLD tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) nativeHeld=True chooserAccepted=True$'
        ("DONOR_REQUEST tick=(\d+) actor=(\d+\.\d+) site=$donor from=.+ to=.+$")
        ("DONOR_PATH tick=(\d+) actor=(\d+\.\d+) site=$donor complete=True exact=True$")
        ("WALK tick=(\d+) actor=(\d+\.\d+) site=$donor nativeGoal=True empty=True$")
        ("DONOR_ARRIVAL tick=(\d+) actor=(\d+\.\d+) site=$donor movedFrames=(\d+) from=.+ actual=.+ nativeContact=True empty=True$")
        ("RECIPIENT_PLAN tick=(\d+) actor=(\d+\.\d+) site=$recipient from=.+ to=.+ complete=True walked=False pickup=False$")
        'APPROACH_COMPLETE tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) donorWalked=True recipientPlanOnly=True cargo=False$'
        'NATIVE_END tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) reason=(Displaced|Order|Replanned|Taken|Gone)$'
        'END pass=True tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) reason=native-donor-walk-contact-recipient-plan-no-custody nativeOwnedApproach=True custody=False stockMutation=False$'
    )
    for($i=0;$i -lt $patterns.Count;$i++){
        if($rows[$i+4] -notmatch ('PORTERAPPROACH052_'+$patterns[$i]) -or $Matches[2] -cne $actor -or [long]$Matches[1] -lt $last){return 'native-negative'}
        if($i -in @(0,1,7,8,9) -and $Matches[3] -cne $nonce){return 'native-negative'}
        if($i -eq 5 -and [int]$Matches[3] -lt 2){return 'native-negative'}
        if($i -eq 5 -and [long]$Matches[1] -le $last){return 'native-negative'}
        $last=[long]$Matches[1]
    }
    'native-donor-walk-recipient-plan-no-custody'
}
function Require-NoSave($stage){
    if(Test-Path -LiteralPath (Join-Path $stage.Profile save)){throw 'Unexpected native save path; preserve for inspection.'}
}
$packageHashes=@{
 'LEBCityPorterDual052QA\LEBCityPorterDual052QA.mod'='70F3224F44DF7D507F57C84C3959DADF03771A0CA9EE9A6418900560CC966D8B'
 'LEBCityPorterDual052QA\leveldata\leveldata.level'='ED2A7F1C236A733DFFD620E696A69633B33CE9E83106CA14E456E6690201B963'
 'LEBCityPorterDual052QA\leveldata\zone.44.11.zone'='F366A96D01F37509B3874A3B4A1D0F582B19FA6C2A54BF351F8BBCD7081BFB7E'
 'LEBCityPorterDualApproach052QA\LEBCityPorterDualApproach052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
 'LEBCityPorterDualApproach052QA\meitou.json'='B6D6646E095BB33D38E2651C0FAACDB273DF1E178F45D01B78F75F006A796E0C'
 'LEBCityPorterDualApproach052QA\PorterDualApproach052.dll'='515AB1FC5DEE4D79110E1DD10C580927848618F7778A095B46EF2A1EBA094AE2'
 'LEBCityPorterDualStart052QA\LEBCityPorterDualStart052QA.mod'='6CDD87EA8D6F78980137F502F6363C6C46420ECCC0DD205C1653E688985F610D'
}
$package=LabPath (Join-Path $lab 'CityPorterDualApproach052-Package-Api11\mods')
Validate-Package $package
$marker=LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')
$fp=Get-Content -LiteralPath $marker -Raw|ConvertFrom-Json
$null=LabPath $sourceGame;$null=LabPath $sourceClient;Tree $sourceClient
GameHash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
GameHash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
GameHash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
if($VerifyOnly){'VERIFIED exact CityPorterApproach native start/observer, API 11, seven file pins, native binaries; no files written, lease or client.';return}
$old=@{};foreach($k in 'KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_PORTERDUAL_APPROACH_OPT'){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
$dLabLease=$null;$stage=$null;$clean=$false;$status='not-started';$terminal=$null
try{
    if(!$LaunchApproved){throw 'No explicit CityPorterApproach live approval.'}
    . (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'Shared052\DLabSlot.ps1')
    $dLabLease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $dLabLease
    $stage=Stage
    $lim=[long]0
    $allowed=[long][Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$lim) -lt 2;$i++){
        $b=[long]1 -shl $i;if($b -band $allowed){$lim=$lim -bor $b}
    }
    if(!$lim){throw 'No isolated CPU mask'}
    $status='boot-failed';Start-Stage $stage
    $status='bounded-no-terminal'
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $armed=$false;$volunteers=@()
    for($i=0;$i -le 101 -and $clock.Elapsed.TotalSeconds -lt 480;$i++){
        if(!$armed){$armed=[bool](Log 'PORTERAPPROACH052_ARMED nativeChoiceOnly=True custody=False')}
        $terminal=Log 'PORTERAPPROACH052_(?:END|REFUSED) '
        if($terminal){
            $volunteers=@(Select-String -LiteralPath $script:out -Pattern 'PORTERAPPROACH052_(?:VIRGIN|MINER|STOCK|OFFER|START|HOLD|DONOR_REQUEST|DONOR_PATH|WALK|DONOR_ARRIVAL|RECIPIENT_PLAN|APPROACH_COMPLETE|NATIVE_END|END) ')
            if($volunteers.Count -eq 14){$terminal=$volunteers[13]}
             $status=Dual-Status $armed @($volunteers | ForEach-Object Line)
            break
        }
        if($i -lt 101){
            if(!(Log 'PORTERAPPROACH052_VIRGIN ')){Start-Sleep -Milliseconds 1500}
            $null=Cmd 'step 240'
        }
    }
    Clean-Exit
    $clean=$true
    Require-NoSave $stage
    Validate-Package (Join-Path $stage.Game mods)
    $last=Log 'PORTERAPPROACH052_(?:VIRGIN|MINER|STOCK|OFFER|START|HOLD|DONOR_REQUEST|DONOR_PATH|WALK|DONOR_ARRIVAL|RECIPIENT_PLAN|APPROACH_COMPLETE|NATIVE_END) '
    @{status=$status;terminal=if($terminal){$terminal.Line}else{$null};nativeTrace=@($volunteers|ForEach-Object Line);lastNative=if($last){$last.Line}else{$null};
      cleanNativeExit=$clean;archiveUsed=$false;noSave=$true;npcOrders=0;transfer=$false;donorWalked=($status -ceq 'native-donor-walk-recipient-plan-no-custody');recipientWalked=$false;pickupAuthorized=$false;readOnly=$false;nativeGoalMovementOnly=$true;playerMovement=$false;stockMutation=$false;filePins=$packageHashes}|
        ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $stage.Run RESULT.json) -Encoding utf8NoBOM
    "HOLYFARM $status clean=$clean $($stage.Run)"
}catch{
    if($stage){@{status=$status;error=$_.Exception.Message;cleanNativeExit=$clean;readOnly=$false;nativeGoalMovementOnly=$true;playerMovement=$false;stockMutation=$false}|
        ConvertTo-Json|Set-Content -LiteralPath (Join-Path $stage.Run RESULT.json) -Encoding utf8NoBOM}
    throw
}finally{
    try{if($script:tcp){$script:tcp.Dispose()};if($dLabLease -and $script:owned){Stop-LEB052OwnedDChild $dLabLease $script:owned $script:current.Exe}}finally{
        try{foreach($k in $old.Keys){[Environment]::SetEnvironmentVariable($k,$old[$k])}}finally{if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:owned}}
    }
}
