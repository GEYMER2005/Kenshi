[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package,[switch]$PrepareOnly,[switch]$LaunchApproved,
      [ValidateRange(35000,49000)][int]$Port=38462,[ValidateRange(3,18)][int]$WallMinutes=12)
$ErrorActionPreference='Stop'
if($PrepareOnly -eq $LaunchApproved){throw 'Choose exactly one of PrepareOnly or LaunchApproved.'}
$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$fixture='LEBDryWorkshop052QA';$mod='LEBDryWorkshopStart052QA'
$baseline='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
$enc=[Text.UTF8Encoding]::new($false)
$script:owned=$null;$script:tcp=$null;$script:stdout=$null;$script:seq=0;$lease=$null;$stage=$null
function Plain([string]$p){$f=Get-Item -LiteralPath $p -Force;if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected QA input: $p"};$f}
function Confined([string]$p){
    $p=[IO.Path]::GetFullPath($p)
    if(!$p.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Only independent physical D lab inputs are permitted.'}
    $f=Plain $p; while($p -ine $lab){$null=Plain $p;$p=Split-Path -Parent $p};$null=Plain $lab;$f.FullName
}
function Hash([string]$path,[string]$want){
    if($want -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath (Plain $path).FullName).Hash -cne $want){throw "Exact D QA hash mismatch: $path"}
}
function Entries([string]$where,[string[]]$expected){
    $ls=@(Get-ChildItem -LiteralPath (Confined $where) -Force)
    if($ls.Count -ne $expected.Count -or @($ls|Where-Object {$_.Name -cnotin $expected -or $_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){
        throw "Unexpected QA package entries in $where"
    }
}
function Stage {
    $pkg=Confined $Package
    if((Split-Path -Parent $pkg) -ine $lab -or (Split-Path -Leaf $pkg) -cnotmatch '^DryWorkshop052-Observer-[0-9]{8}-[0-9]{9}$'){throw 'Exact isolated D two-mod package required.'}
    $dataAt=Join-Path $pkg $fixture;$codeAt=Join-Path $pkg $mod
    Entries $pkg @($fixture,$mod)
    Entries $dataAt @("$fixture.mod",'leveldata');Entries (Join-Path $dataAt 'leveldata') @('leveldata.level','zone.44.11.zone')
    Entries $codeAt @("$mod.mod",'meitou.json','LebDryWorkshopObserve052.dll')
    $pins=@{
        "$fixture\$fixture.mod"='163155B8748300BD0DEC7045B111EF82B7A947438E5E45644CD3D82A238C4342'
        "$fixture\leveldata\leveldata.level"='CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6'
        "$fixture\leveldata\zone.44.11.zone"='B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F'
        "$mod\$mod.mod"='488AF3791119C6649F8C712D3F3F625163562E48193F8C6BB2B2184415C09FF5'
        "$mod\meitou.json"='1E619510E4D352554EE951CD9882729D6F19FB2520C54DC2CCEEAE2D23F311DF'
        "$mod\LebDryWorkshopObserve052.dll"='DB91A833E9A962DC80FAED730153A0315F581F53748B1FCC65D9810B6D3C7904'
    }
    foreach($key in $pins.Keys){Hash (Confined (Join-Path $pkg $key)) $pins[$key]}
    $fp=Get-Content -LiteralPath (Confined (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
    $null=Confined $sourceGame;$null=Confined $sourceClient
    Hash (Confined (Join-Path $sourceGame 'data\gamedata.base')) $fp.steamGameData
    Hash (Confined (Join-Path $sourceGame 'kenshi_x64.exe')) $fp.steamExecutable
    Hash (Confined (Join-Path $sourceClient 'MeitouClient.exe')) $fp.testClient
    Hash (Confined (Join-Path $sourceClient 'Meitou.Simulation.dll')) $baseline
    $run=Join-Path $lab ('DryWorkshop052-Run-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
    if(Test-Path -LiteralPath $run){throw 'Nonvirgin D workshop observer run.'}
    $game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$client=Join-Path $run 'client'
    $mods=Join-Path $game 'mods'
    $null=New-Item -ItemType Directory -Path (Join-Path $mods "$fixture\leveldata"),(Join-Path $mods $mod),$profile,$client
    foreach($asset in 'data','locale'){
        $src=Confined (Join-Path $sourceGame $asset)
        $node=New-Item -ItemType Junction -Path (Join-Path $game $asset) -Target $src
        if($node.LinkType -cne 'Junction' -or (Plain $node.ResolveLinkTarget($false).FullName).FullName -ine $src){throw 'Unexpected shared D asset target.'}
    }
    foreach($name in 'kenshi_x64.exe','currentVersion.txt','resources.cfg','steam_appid.txt'){
        $src=Join-Path $sourceGame $name
        if(Test-Path -LiteralPath $src -PathType Leaf){Copy-Item -LiteralPath (Confined $src) -Destination $game}
    }
    & robocopy.exe $sourceClient $client /E /R:0 /W:0 /MT:1 /XJ /NFL /NDL /NJH /NJS /NP|Out-Null
    if($LASTEXITCODE -ge 8){throw 'Independent D-only client copy failed.'}
    $exe=Join-Path $client 'MeitouClient.exe'
    Hash $exe $fp.testClient;Hash (Join-Path $game 'kenshi_x64.exe') $fp.steamExecutable
    Hash (Join-Path $client 'Meitou.Simulation.dll') $baseline
    foreach($key in $pins.Keys){
        Copy-Item -LiteralPath (Join-Path $pkg $key) -Destination (Join-Path $mods $key)
        Hash (Confined (Join-Path $mods $key)) $pins[$key]
    }
    $cfg=Join-Path $run 'observer.mods.cfg';[IO.File]::WriteAllLines($cfg,[string[]]@("$fixture.mod","$mod.mod"),$enc)
    [pscustomobject]@{Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg}
}
$vars='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_DRY_WORKSHOP'
$old=@{};foreach($k in $vars){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
function Match([string]$pattern){
    if($script:stdout -and (Test-Path -LiteralPath $script:stdout -PathType Leaf)){
        Select-String -LiteralPath $script:stdout -Pattern $pattern|Select-Object -Last 1
    }
}
function Listen {@(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)}
function Start-Stage($item){
    if(!$LaunchApproved -or $PrepareOnly -or !$lease){throw 'Launch needs explicit permission and isolated D lease.'}
    Assert-LEB052DLabIdle $lease
    if(@(Listen).Count){throw "D-only port $Port already used."}
    $env:KENSHI_PATH=$item.Game;$env:MEITOU_DATA_DIR=$item.Profile;$env:MEITOU_LOG_NAME='dry-workshop-observe052.log'
    $env:LEB052_DRY_WORKSHOP='OBSERVE-QUARRY-ONLY'
    $script:stdout=Join-Path $item.Run 'stdout.txt';$err=Join-Path $item.Run 'stderr.txt'
    $script:responses=Join-Path $item.Run 'control.jsonl'
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",'--mods-cfg',('"{0}"' -f $item.Config),
          '--new-game','"LEB QA Dry Workshop Scout"','--quit-after','1250')
    $script:owned=Start-Process -FilePath $item.Exe -WorkingDirectory $item.Profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:stdout -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $allowed=[long]$script:owned.ProcessorAffinity;$mask=[long]0
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$mask) -lt 2;$i++){
        $bit=[long]1 -shl $i;if($bit -band $allowed){$mask=$mask -bor $bit}
    }
    if(!$mask){throw 'No CPU mask for test child.'};$script:owned.ProcessorAffinity=[IntPtr]$mask
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $mask){throw 'Test child limits readback failed.'}
    $until=[DateTime]::UtcNow.AddSeconds(360)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Exact isolated native child did not boot.'}
        Start-Sleep -Milliseconds 500;$ports=@(Listen)
    }until($ports.Count -and (Match '2 enabled, 2 loaded, 0 problems') -and (Match '1 code mod\(s\) enabled') -and
            (Match 'mod\s+leb-native-dry-workshop-052-qa: loaded from LEBDryWorkshopStart052QA'))
    if(@($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){throw 'Wrong loopback owner.'}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
}
function Ask([ValidatePattern('^(speed 0|step (?:150|300)|observe --radius 1800|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $PrepareOnly -or !$lease -or !$script:tcp){throw 'No authorized owned D read-only session.'}
    $id="workshop-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    do {
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No owned native reply: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$enc);$item=$line|ConvertFrom-Json
    }until($item.id -ceq $id)
    if(!$item.ok){throw "Owned native command refused: $cmd"}
    $item.data
}
function Observe-One {
    $o=Ask 'observe --radius 1800';$a=@($o.squad)
    if($o.squadCount -ne 1 -or $a.Count -ne 1 -or !$a[0].selected -or $a[0].id -cnotmatch '^c:[0-9]+\.[0-9]+$' -or
       @($a[0].position).Count -ne 3 -or $a[0].inCombat -or $o.score.alive -ne 1){throw 'Exact sole selected living QA player required.'}
    $p=@($a[0].position|% {[double]$_})
    if(@($p|? {![double]::IsFinite($_)}).Count){throw 'Nonfinite QA player position.'}
    [pscustomobject]@{Id=[string]$a[0].id;X=$p[0];Y=$p[1];Z=$p[2];Tick=[long]$o.tick}
}
try{
    if($LaunchApproved){
        . (Join-Path $PSScriptRoot '..\..\..\Shared052\DLabSlot.ps1')
        $lease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $lease
    }
    $stage=Stage
    if($PrepareOnly){"PREPARED two-mod D dry workshop observer; native SDK unchanged, no process or shared lease: $($stage.Run)";return}
    Start-Stage $stage
    $null=Ask 'speed 0';$null=Ask 'step 150'
    if(!(Match 'WORKSHOP052 ARMED .*"town":"18205330-LEBDryWorkshop052QA-INGAME".*"readOnly":true')){throw 'Exact workshop observer did not arm.'}
    $before=Observe-One
    if([Math]::Pow($before.X-56300,2)+[Math]::Pow($before.Z+94020,2) -gt 40000){throw 'Native spectator started too far from exact QA miniature; no correction.'}
    $wall=[DateTime]::UtcNow.AddMinutes($WallMinutes);$last=$before.Tick
    while([DateTime]::UtcNow -lt $wall -and $last-$before.Tick+300 -le 18000){
        if(Match 'WORKSHOP052 END '){break}
        $step=Ask 'step 300'
        if([long]$step.tick -le $last -or [long]$step.tick-$last -gt 300){throw 'Lost native tick continuity.'}
        $last=[long]$step.tick;$at=Observe-One
        if($at.Tick -ne $last -or $at.Id -cne $before.Id -or [Math]::Abs($at.X-$before.X) -gt 8 -or [Math]::Abs($at.Z-$before.Z) -gt 8){
            throw 'Observation actor moved unexpectedly; no steering correction.'
        }
    }
    $terminal=Match 'WORKSHOP052 END '
    $pass=$terminal -and $terminal.Line -match '"pass":true' -and
        (Match 'WORKSHOP052 EMPTY ') -and (Match 'WORKSHOP052 OPERATOR ') -and (Match 'WORKSHOP052 QUARRY ')
    $null=Ask 'quit'
    if(!$script:owned.WaitForExit(60000)){throw 'Owned isolated child did not quit after 60s.'}
    if($script:owned.ExitCode -ne 0){throw "Owned isolated child exit code $($script:owned.ExitCode)."}
    $save=Join-Path $stage.Profile 'save'
    if((Test-Path -LiteralPath $save) -and @(Get-ChildItem -LiteralPath $save -Force).Count){throw 'Unexpected native saves.'}
    @{mode='native-quarry-production-only';pass=[bool]$pass;start=$before;lastTick=$last;terminal=if($terminal){$terminal.Line}else{'bounded without production witness'};
      markers=@(Select-String -LiteralPath $script:stdout -Pattern 'WORKSHOP052 (?:EMPTY|OPERATOR|QUARRY|STATE) '|ForEach-Object Line);
      engineOverlay=$false;transfersIssued=0;npcOrdersIssued=0;saves=0}|ConvertTo-Json -Depth 6|
        Set-Content -LiteralPath (Join-Path $stage.Run 'WORKSHOP-OBSERVATION.json') -Encoding utf8NoBOM
    "WORKSHOP OBSERVATION ONLY: $($stage.Run) | Native quarry proof=$([bool]$pass)"
}finally{
    try{
        try{if($script:tcp){$script:tcp.Dispose()}}finally{if($lease){Stop-LEB052OwnedDChild $lease $script:owned $stage.Exe}}
    }finally{
        try{foreach($k in $old.Keys){if($null -eq $old[$k]){[Environment]::SetEnvironmentVariable($k,[NullString]::Value)}else{[Environment]::SetEnvironmentVariable($k,$old[$k])}}}finally{if($lease){Exit-LEB052DLabSlot $lease $script:owned}}
    }
}
