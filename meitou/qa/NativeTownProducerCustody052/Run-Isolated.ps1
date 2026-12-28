[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package,[ValidateRange(35000,49000)][int]$Port=38462,
 [ValidateSet(18000,36000,81000)][int]$MaxTicks=36000,[ValidateRange(3,18)][int]$WallMinutes=12,
 [switch]$PrepareOnly,[switch]$LaunchApproved,[switch]$PlaceObserver)
$ErrorActionPreference='Stop'
$enc=[Text.UTF8Encoding]::new($false)
$lab='D:\Kenshi-LEB-Test';$sourceClient=Join-Path $lab 'client\0.52.0';$sourceGame=Join-Path $lab 'game'
$mod='LEBTownProducerCustody052QA'
$case=@{OPT='OBSERVE-NATIVE-92-93-ONLY';TOWN='158-rebirth-INGAME';OWNER='1084-gamedata.base';SOURCE='43.29:2175-Newwworld-INGAME';TARGET='43.29:2299-rebirth-INGAME'}
if($PrepareOnly -eq $LaunchApproved){throw 'Use exactly one of PrepareOnly or LaunchApproved.'}
if($PrepareOnly -and $PlaceObserver){throw 'PrepareOnly may not authorize placement; no client.'}
if($LaunchApproved -and !$PlaceObserver){throw 'Live census requires the single explicit player-only initial placement.'}
function Plain([string]$p){$f=Get-Item -LiteralPath $p -Force;if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected QA input: $p"};$f}
function Confined([string]$p){
    $p=[IO.Path]::GetFullPath($p)
    if(!$p.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Only independent physical D lab inputs are permitted.'}
    $f=Plain $p; while($p -ine $lab){$null=Plain $p;$p=Split-Path -Parent $p};$f.FullName
}
function Hash([string]$path,[string]$want){
    if($want -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath (Plain $path).FullName).Hash -cne $want){throw "Exact D QA hash mismatch: $path"}
}
function Stage {
    $null=Plain $lab; $pkg=Confined $Package
    if((Split-Path -Leaf $pkg) -cne $mod -or (Split-Path -Leaf (Split-Path -Parent $pkg)) -cnotmatch '^TownCustody052-Package-[0-9]{8}-[0-9]{9}$'){throw 'Exact isolated D package required.'}
    $expected=@{
        'LebNativeTownProducerCustody052.dll'='996867DE1E7B600CAED1C8CA05E80DF6D548824D1970696D0A6E92D50F4B18A8'
        'meitou.json'='9E399DADA7F303949A34108936C2CDB7E5EE432915E8BE6DEAB0CEF14880F365'
        'LEBTownProducerCustody052QA.mod'='1CCCE0BE555CDF92E6F890949D05BCA4D3D04AC2EE55C2A504DB1ABC456DB158'
    }
    $files=@(Get-ChildItem -LiteralPath $pkg -Force)
    if($files.Count -ne $expected.Count -or @($files|Where-Object {$_.PSIsContainer -or !$expected.ContainsKey($_.Name)}).Count){throw 'Unexpected package entries.'}
    foreach($f in $files){Hash $f.FullName $expected[$f.Name]}
    $fp=Get-Content -LiteralPath (Confined (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
    $null=Confined $sourceGame; $null=Confined $sourceClient
    Hash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
    Hash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
    Hash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
    $run=Join-Path $lab ('TownCustody052-Run-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
    if(Test-Path -LiteralPath $run){throw 'Nonvirgin D town-custody run.'}
    $game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$client=Join-Path $run 'client'
    $pkgAt=Join-Path $game "mods\$mod"
    $null=New-Item -ItemType Directory -Path $pkgAt,$profile,$client
    foreach($asset in 'data','locale'){
        $src=Confined (Join-Path $sourceGame $asset)
        $node=New-Item -ItemType Junction -Path (Join-Path $game $asset) -Target $src
        if($node.LinkType -cne 'Junction' -or (Plain $node.ResolveLinkTarget($false).FullName).FullName -ine $src){throw 'Unexpected shared D asset target.'}
    }
    foreach($name in 'kenshi_x64.exe','currentVersion.txt','resources.cfg','steam_appid.txt'){
        $src=Join-Path $sourceGame $name
        if(Test-Path -LiteralPath $src -PathType Leaf){Copy-Item -LiteralPath (Plain $src).FullName -Destination $game}
    }
    & robocopy.exe $sourceClient $client /E /R:0 /W:0 /MT:1 /XJ /NFL /NDL /NJH /NJS /NP|Out-Null
    if($LASTEXITCODE -ge 8){throw 'Independent D-only client copy failed.'}
    $exe=Join-Path $client 'MeitouClient.exe'
    Hash $exe $fp.testClient; Hash (Join-Path $game 'kenshi_x64.exe') $fp.steamExecutable
    foreach($f in $files){Copy-Item -LiteralPath $f.FullName -Destination $pkgAt;Hash (Join-Path $pkgAt $f.Name) $expected[$f.Name]}
    $cfg=Join-Path $run 'custody.mods.cfg';[IO.File]::WriteAllLines($cfg,[string[]]@("$mod.mod"),$enc)
    [pscustomobject]@{Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg}
}
$script:owned=$null;$script:tcp=$null;$script:seq=0;$script:placed=$false;$script:out=$null
$lease=$null;$stage=$null
$old=@{};foreach($k in @('KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME')+@($case.Keys|% {"LEB052_TOWN_CUSTODY_$_"})){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
function Match([string]$p){if($script:out -and (Test-Path -LiteralPath $script:out -PathType Leaf)){Select-String -LiteralPath $script:out -Pattern $p|Select-Object -Last 1}}
function Listen {@(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)}
function Start-Stage($item){
    if(!$LaunchApproved -or $PrepareOnly -or !$PlaceObserver){throw 'Native client launch forbidden without explicit live and placement approvals.'}
    Assert-LEB052DLabIdle $lease
    if(@(Listen).Count){throw "D-only port $Port already used."}
    $env:KENSHI_PATH=$item.Game;$env:MEITOU_DATA_DIR=$item.Profile;$env:MEITOU_LOG_NAME='town-custody052.log'
    foreach($k in $case.Keys){[Environment]::SetEnvironmentVariable("LEB052_TOWN_CUSTODY_$k",$case[$k])}
    $script:out=Join-Path $item.Run 'stdout.txt';$err=Join-Path $item.Run 'stderr.txt'
    $script:responses=Join-Path $item.Run 'control.jsonl'
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",'--mods-cfg',('"{0}"' -f $item.Config),'--new-game','"Empire Citizen"','--quit-after','1250')
    $script:owned=Start-Process -FilePath $item.Exe -WorkingDirectory $item.Profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $allowed=[long]$script:owned.ProcessorAffinity;$mask=[long]0
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$mask) -lt 2;$i++){
        $bit=[long]1 -shl $i;if($bit -band $allowed){$mask=$mask -bor $bit}
    }
    if(!$mask){throw 'No CPU mask for test child.'};$script:owned.ProcessorAffinity=[IntPtr]$mask
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $mask){throw 'Test child limits readback failed.'}
    $until=[DateTime]::UtcNow.AddSeconds(150)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Exact isolated child did not boot.'}
        if(Match 'no-gpu\s+world ready'){break};Start-Sleep -Milliseconds 250
    }while($true)
    $ports=@(Listen)
    if(!(Match '1 enabled, 1 loaded, 0 problems') -or !(Match '1 code mod\(s\) enabled') -or
       !(Match 'mod\s+leb-native-town-producer-custody-052-qa: loaded from LEBTownProducerCustody052QA') -or
       !$ports.Count -or @($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){throw 'Wrong live QA mod set or loopback ownership.'}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $s=$script:tcp.GetStream();$s.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($s);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($s)
}
function Ask([ValidatePattern('^(speed 0|step (?:150|300)|observe --radius 1800|tp 52075 -9675|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $PrepareOnly -or !$lease -or !$script:tcp){throw 'No approved owned live protocol.'}
    if($cmd.StartsWith('tp ')){
        if(!$PlaceObserver -or $script:placed){throw 'Only one explicitly authorized initial player placement.'}
        $script:placed=$true
    }
    $id="custody-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    do{
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No owned native reply: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$enc);$item=$line|ConvertFrom-Json
    }until($item.id -ceq $id)
    if(!$item.ok){throw "Owned native command refused: $cmd"};$item.data
}
function Observe-One {
    $o=Ask 'observe --radius 1800';$a=@($o.squad)
    if($o.squadCount -ne 1 -or $a.Count -ne 1 -or !$a[0].selected -or $a[0].id -cnotmatch '^c:[0-9]+\.[0-9]+$' -or
       @($a[0].position).Count -ne 3 -or $a[0].inCombat -or $o.score.alive -ne 1){throw 'Exact sole selected living QA player required.'}
    $pos=@($a[0].position|% {[double]$_})
    if(@($pos|? {![double]::IsFinite($_)}).Count){throw 'Nonfinite QA player position.'}
    [pscustomobject]@{Id=[string]$a[0].id;X=$pos[0];Y=$pos[1];Z=$pos[2];Tick=[long]$o.tick}
}
try{
    if($LaunchApproved -and !$PrepareOnly){
        . (Join-Path (Split-Path -Parent $PSScriptRoot) 'Shared052\DLabSlot.ps1')
        $lease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $lease
    }
    $stage=Stage
    if($PrepareOnly){"PREPARED virgin D Eyesocket observer; no process or shared lease: $($stage.Run)";return}
    Start-Stage $stage
    $null=Ask 'speed 0';$null=Ask 'step 150'
    if(!(Match 'TOWN_CUSTODY052 ARMED .*"readOnly":true')){throw 'Observer did not arm in exact fresh run.'}
    $before=Observe-One
    $bound=Match 'TOWN_CUSTODY052 VIEWER (?<json>\{.+\})$'
    if(!$bound -or ("c:"+($bound.Matches[0].Groups['json'].Value|ConvertFrom-Json).viewer) -cne $before.Id){throw 'Native exact selected starter not witnessed.'}
    $null=Ask 'tp 52075 -9675'
    $wall=[DateTime]::UtcNow.AddMinutes($WallMinutes);$landing=$null
    for($i=0;$i -lt 15;$i++){
        $null=Ask 'step 150';$check=Observe-One;$bind=Match 'TOWN_CUSTODY052 VIEWER (?<json>\{.+\})$'
        if($check.Id -cne $before.Id){throw 'Player actor changed during sole placement.'}
        if($bind){
            $view=$bind.Matches[0].Groups['json'].Value|ConvertFrom-Json
            if($view.Tick -ge $before.Tick -and $view.surface -eq $true -and $view.inCombat -eq $false -and
               ("c:"+$view.viewer) -ceq $check.Id -and [Math]::Abs($view.x-$check.X) -le 3 -and [Math]::Abs($view.z-$check.Z) -le 3 -and
               [Math]::Abs($check.X-52075) -le 4 -and [Math]::Abs($check.Z+9675) -le 4){$landing=$check;break}
        }
        if([DateTime]::UtcNow -ge $wall){break}
    }
    if(!$landing){throw 'Sole placement not confirmed on outdoor native terrain surface; no retry.'}
    $lastTick=$landing.Tick;$initial=$landing.Tick;$terminal=$null
    while(([DateTime]::UtcNow -lt $wall) -and ($lastTick-$initial+300 -le $MaxTicks)){
        $terminal=Match 'TOWN_CUSTODY052 (?:DELIVERED|STOP) '
        if($terminal){break}
        $step=Ask 'step 300'
        if([long]$step.tick -le $lastTick -or [long]$step.tick-$lastTick -gt 300){throw 'Native tick continuity lost.'}
        $lastTick=[long]$step.tick;$at=Observe-One
        if($at.Id -cne $landing.Id -or [Math]::Abs($at.X-$landing.X) -gt 8 -or [Math]::Abs($at.Z-$landing.Z) -gt 8){throw 'Observation actor moved unexpectedly; no steering correction.'}
    }
    $terminal=Match 'TOWN_CUSTODY052 (?:DELIVERED|STOP) '
    $census=@(Select-String -LiteralPath $script:out -Pattern 'TOWN_CUSTODY052 CENSUS '|ForEach-Object Line)
    @{scenario='native-92-to-93 Eyesocket read-only';onePlayerPlacement=$true;placementIsNotTransport=$true;
      landingTick=$initial;lastTick=$lastTick;census=$census;terminal=if($terminal){$terminal.Line}else{'bounded observation ended without custody proof'};
      nativeWindowBuy=$false;npcOrdersIssued=0;createdStock=$false}|
        ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $stage.Run 'OBSERVATION.json') -Encoding utf8NoBOM
    $null=Ask 'quit'
    if(!$script:owned.WaitForExit(30000) -or $script:owned.ExitCode -ne 0){throw 'Owned isolated child did not close normally.'}
    if((Test-Path -LiteralPath (Join-Path $stage.Profile 'save')) -and @(Get-ChildItem -LiteralPath (Join-Path $stage.Profile 'save') -Force).Count){throw 'Unexpected native saves appeared in fresh D observation.'}
    "OBSERVATION ONLY: $($stage.Run)"
}finally{
    try{
        try{if($script:tcp){$script:tcp.Dispose()}}finally{if($lease){Stop-LEB052OwnedDChild $lease $script:owned $stage.Exe}}
    }finally{
        try{foreach($k in $old.Keys){[Environment]::SetEnvironmentVariable($k,$old[$k])}}finally{if($lease){Exit-LEB052DLabSlot $lease $script:owned}}
    }
}
