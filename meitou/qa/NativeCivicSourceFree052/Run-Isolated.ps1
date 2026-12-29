[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package,[switch]$VerifyOnly,[switch]$LaunchApproved,
      [ValidateRange(35000,49000)][int]$Port=38474,[ValidateRange(3,18)][int]$WallMinutes=12)
$ErrorActionPreference='Stop'
if($VerifyOnly -eq $LaunchApproved){throw 'Choose exactly one of VerifyOnly or LaunchApproved.'}

$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$fixture='LEBCivicSourceFree052QA';$mod='LEBCivicSourceFreeObserve052QA'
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
    if((Split-Path -Parent $pkg) -ine $lab -or (Split-Path -Leaf $pkg) -cnotmatch '^CivicSourceFree052-Observer-[0-9]{8}-[0-9]{9}$'){throw 'Exact isolated D two-mod package required.'}
    $dataAt=Join-Path $pkg $fixture;$codeAt=Join-Path $pkg $mod
    Entries $pkg @($fixture,$mod,"OBSERVER-PINS.json")
    Entries $dataAt @("$fixture.mod",'leveldata');Entries (Join-Path $dataAt 'leveldata') @('leveldata.level','zone.44.11.zone')
    Entries $codeAt @("$mod.mod",'meitou.json','LebCivicSourceFreeObserve052.dll')
    $pins=@{
        "$fixture\$fixture.mod"='451F6A74A4EE3DE954BB68FA8F9149BA19AE49A8BA65EB19C53D6CCC9FB69658'
        "$fixture\leveldata\leveldata.level"='CB5A18148E39676B1EEDFED550C183C1562CECED1DF7011CBB91F02CE494F194'
        "$fixture\leveldata\zone.44.11.zone"='2B9E2EF4B220B1BC7A9F7DE68A022A15D6CC3D854D23DC0A137EDE580A983D55'
        "$mod\$mod.mod"='F3D14269867552830E96F6B7AED7A4C1BBE4CA9C398DA0579006FE3A97CF332D'
        "$mod\meitou.json"='57BDCE60C73613A5064B98AC10EBC48F3F2894680EE56B11C22EB318979D6668'
        "$mod\LebCivicSourceFreeObserve052.dll"='323D7BB7582F7F1CDFD23821D039840977393CC823BB1DD7C2BA2BF0B0439E22'
    }
    foreach($key in $pins.Keys){Hash (Confined (Join-Path $pkg $key)) $pins[$key]}
    Hash (Confined (Join-Path $pkg "OBSERVER-PINS.json")) "91EE88C37080DFED6D518E652B01B495553CA4DAA1D31CF3AEE269B05AF6EF6F"
    $fp=Get-Content -LiteralPath (Confined (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
    $null=Confined $sourceGame;$null=Confined $sourceClient
    Hash (Confined (Join-Path $sourceGame 'data\gamedata.base')) $fp.steamGameData
    Hash (Confined (Join-Path $sourceGame 'kenshi_x64.exe')) $fp.steamExecutable
    Hash (Confined (Join-Path $sourceClient 'MeitouClient.exe')) $fp.testClient
    Hash (Confined (Join-Path $sourceClient 'Meitou.Simulation.dll')) $baseline
    if($VerifyOnly){return [pscustomobject]@{Verified=$pkg;NoProcess=$true}}
    $run=Join-Path $lab ("CivicSourceFree052-Run-"+(Get-Date -Format yyyyMMdd-HHmmssfff))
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
$vars='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_CIVIC_SOURCEFREE'
$old=@{};foreach($k in $vars){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
function Match([string]$pattern){
    if($script:stdout -and (Test-Path -LiteralPath $script:stdout -PathType Leaf)){
        Select-String -LiteralPath $script:stdout -Pattern $pattern|Select-Object -Last 1
    }
}
function Listen {@(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)}
function Start-Stage($item){
    if(!$LaunchApproved -or $VerifyOnly -or !$lease){throw 'Launch needs explicit permission and isolated D lease.'}
    Assert-LEB052DLabIdle $lease
    if(@(Listen).Count){throw "D-only port $Port already used."}
    $env:KENSHI_PATH=$item.Game;$env:MEITOU_DATA_DIR=$item.Profile;$env:MEITOU_LOG_NAME='civic-sourcefree-observe052.log'
    $env:LEB052_CIVIC_SOURCEFREE='READONLY-EMPTY'
    $script:stdout=Join-Path $item.Run 'stdout.txt';$err=Join-Path $item.Run 'stderr.txt'
    $script:responses=Join-Path $item.Run 'control.jsonl'
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",'--mods-cfg',('"{0}"' -f $item.Config),
          '--new-game','"LEB QA Source-Free Flour Scout"','--quit-after','1250')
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
            (Match 'mod\s+leb-native-civic-sourcefree-052-qa: loaded from LEBCivicSourceFreeObserve052QA'))
    if(@($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){throw 'Wrong loopback owner.'}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true;$script:reader=[IO.StreamReader]::new($stream)
}
function Ask([ValidatePattern('^(speed 0|step (?:15|150)|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $VerifyOnly -or !$lease -or !$script:tcp){throw 'No authorized owned D read-only session.'}
    $id="civicfree-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    do {
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No owned native reply: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$enc);$item=$line|ConvertFrom-Json
    }until($item.id -ceq $id)
    if(!$item.ok){throw "Owned native command refused: $cmd"}
    $item.data
}
function Markers([string]$name){
    @(Select-String -LiteralPath $script:stdout -Pattern ("CIVICFREE052 "+$name+" ")|ForEach-Object {$_.Line.Substring($_.Line.IndexOf("CIVICFREE052 "+$name+" ")+("CIVICFREE052 "+$name+" ").Length)|ConvertFrom-Json})
}
try{
    if($LaunchApproved){. (Join-Path $PSScriptRoot '..\Shared052\DLabSlot.ps1');$lease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $lease}
    $stage=Stage
    if($VerifyOnly){"VERIFIED exact separate source-free civic two-mod package without staging/lease/process: $($stage.Verified)";return}
    Start-Stage $stage
    $null=Ask 'speed 0';$step=Ask 'step 15'
    if(!(Match 'CIVICFREE052 ARMED .*"town":"18205700-LEBCivicSourceFree052QA-INGAME"')){throw 'Exact source-free observer did not arm'}
    $last=[long]$step.tick;$wall=[DateTime]::UtcNow.AddMinutes($WallMinutes)
    while([DateTime]::UtcNow -lt $wall -and $last -lt 18600){if(Match 'CIVICFREE052 END '){break};$step=Ask 'step 150';if([long]$step.tick -le $last -or [long]$step.tick-$last -gt 150){throw 'Lost native tick continuity'};$last=[long]$step.tick}
    $arm=@(Markers 'ARMED');$census=@(Markers 'CENSUS');$grid=@(Markers 'GRID');$entrance=@(Markers 'ENTRANCE');$terminal=@(Markers 'END')
    if($arm.Count -ne 1 -or $terminal.Count -ne 1 -or !$terminal[0].readOnly -or $terminal[0].orders -ne 0 -or $terminal[0].transfers -ne 0 -or $terminal[0].registrations -ne 0 -or $terminal[0].production){throw 'Missing exact read-only terminal'}
    $match=@($census|Where-Object {$_.sourceFree -eq $true -and $_.actualContact -eq $true -and $_.site -ceq '44.11:18205703-LEBCivicSourceFree052QA-INGAME' -and $_.owner -ceq '18205702-LEBCivicSourceFree052QA.mod' -and $_.units -eq 0 -and $_.output -eq 0 -and $_.orders -eq 0 -and $_.jobs -eq 0 -and $_.Tick -eq $terminal[0].Tick})
    $contact=$terminal[0].exactContact -eq $true -and $terminal[0].emptyNativeSeen -eq $true -and $match.Count -eq 1
    $null=Ask 'quit';if(!$script:owned.WaitForExit(60000)){throw 'Owned isolated child did not quit after 60s.'};if($script:owned.ExitCode -ne 0){throw "Owned isolated child exit code $($script:owned.ExitCode)."}
    $save=Join-Path $stage.Profile 'save';if((Test-Path -LiteralPath $save) -and @(Get-ChildItem -LiteralPath $save -Force).Count){throw 'Unexpected native saves.'}
    @{mode='sourcefree-empty-authoritative-observation-only';pass=[bool]$contact;lastTick=$last;arm=$arm[0];census=$census;grid=$grid;entrance=$entrance;terminal=$terminal[0];engineOverlay=$false;transfersIssued=0;npcOrdersIssued=0;saves=0;productionProved=$false}|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $stage.Run 'CIVIC-SOURCEFREE-OBSERVATION.json') -Encoding utf8NoBOM
    "CIVIC SOURCE-FREE EMPTY OBSERVATION ONLY: $($stage.Run) | qualified native stationary contact=$contact; production=false"
}finally{
    try{try{if($script:tcp){$script:tcp.Dispose()}}finally{if($lease){Stop-LEB052OwnedDChild $lease $script:owned $stage.Exe}}}
    finally{try{foreach($k in $old.Keys){if($null -eq $old[$k]){[Environment]::SetEnvironmentVariable($k,[NullString]::Value)}else{[Environment]::SetEnvironmentVariable($k,$old[$k])}}}finally{if($lease){Exit-LEB052DLabSlot $lease $script:owned}}}
}
