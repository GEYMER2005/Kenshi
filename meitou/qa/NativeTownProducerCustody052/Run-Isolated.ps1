[CmdletBinding()]
param([Parameter(Mandatory)][string]$Package,[ValidateRange(35000,49000)][int]$Port=38462,
 [ValidateSet(18000,36000,81000)][int]$MaxTicks=36000,[ValidateRange(3,18)][int]$WallMinutes=12,
 [switch]$PrepareOnly,[switch]$LaunchApproved,[switch]$PlaceObserver,[switch]$CameraOnly,[switch]$NativeStart,[switch]$ObserveDemand,[switch]$HolyPrequalify,[switch]$HolyContactAnchors,[switch]$HolyExactCustody,[switch]$HolyWaterState,[switch]$DryStonePrequalify)
$ErrorActionPreference='Stop'
$enc=[Text.UTF8Encoding]::new($false)
$lab='D:\Kenshi-LEB-Test';$sourceClient=Join-Path $lab 'client\0.52.0';$sourceGame=Join-Path $lab 'game'
$mod='LEBTownProducerCustody052QA'
$case=@{OPT='OBSERVE-NATIVE-92-93-ONLY';TOWN='158-rebirth-INGAME';OWNER='1084-gamedata.base';SOURCE='43.29:2175-Newwworld-INGAME';TARGET='43.29:2299-rebirth-INGAME'}
if($DryStonePrequalify){
    if($HolyPrequalify -or $HolyContactAnchors -or $HolyExactCustody -or $HolyWaterState -or $NativeStart -or
       $PlaceObserver -or $CameraOnly -or $ObserveDemand){throw 'DryStonePrequalify is an exclusive authored native diagnostic.'}
    if(!$PSBoundParameters.ContainsKey('MaxTicks')){$MaxTicks=18000}
    if($MaxTicks -ne 18000){throw 'DryStonePrequalify is bounded to 18000 ticks.'}
    $NativeStart=$true
    $case.TOWN='187-rebirth-INGAME';$case.OWNER='1084-gamedata.base'
    $case.SOURCE=$null;$case.TARGET=$null
}
$case.DRY_MATERIAL=if($DryStonePrequalify){'1'}else{$null}
if($HolyWaterState){
    if(!$HolyExactCustody){throw 'HolyWaterState requires HolyExactCustody.'}
    if($MaxTicks -gt 36000){throw 'HolyWaterState is a bounded diagnostic; no dry window for the 81000-tick cap is verified.'}
}
if($HolyExactCustody){
    if($HolyPrequalify -or $HolyContactAnchors -or $NativeStart -or $PlaceObserver -or $CameraOnly -or $ObserveDemand){
        throw 'HolyExactCustody is an exclusive exact native observation.'
    }
    $NativeStart=$true
    $case.TOWN='7-Newwworld-INGAME';$case.OWNER='1083-gamedata.base'
    $case.SOURCE='24.25:2948-Newwworld-INGAME';$case.TARGET='24.25:2748-Newwworld-INGAME'
}
$case.HOLY_EXACT=if($HolyExactCustody){'1'}else{$null}
if($HolyContactAnchors -and !$HolyPrequalify){throw 'HolyContactAnchors requires HolyPrequalify.'}
if($HolyPrequalify){
    if($NativeStart -or $PlaceObserver -or $CameraOnly -or $ObserveDemand){throw 'HolyPrequalify is an exclusive authored native start.'}
    $NativeStart=$true
    $case.TOWN='7-Newwworld-INGAME';$case.OWNER='1083-gamedata.base'
    $case.SOURCE=$null;$case.TARGET=$null
}
$case.PREQUALIFY=if($HolyPrequalify -or $DryStonePrequalify){'1'}else{$null}
if($PrepareOnly -eq $LaunchApproved){throw 'Use exactly one of PrepareOnly or LaunchApproved.'}
if($PrepareOnly -and $PlaceObserver){throw 'PrepareOnly may not authorize placement; no client.'}
if($CameraOnly -and $PlaceObserver){throw "CameraOnly forbids player placement."}
if($NativeStart -and ($PlaceObserver -or $CameraOnly)){throw "NativeStart forbids placement and camera overrides."}
if($ObserveDemand -and !$NativeStart){throw 'ObserveDemand requires NativeStart.'}
$startupCount=[int]$PlaceObserver.IsPresent+[int]$CameraOnly.IsPresent+[int][bool]$NativeStart
$startName=if($DryStonePrequalify){'"LEB QA Stone Camp Scout"'}elseif($HolyPrequalify -or $HolyExactCustody){'"LEB QA Holy Farm Scout"'}elseif($NativeStart){'"LEB QA Eyesocket Start"'}else{'"Empire Citizen"'}
if($LaunchApproved -and ($startupCount -ne 1)){throw "Select exactly one live startup: CameraOnly or the single explicit player-only initial placement."}
$case.CAMERA_ONLY=if($CameraOnly){"1"}else{"0"}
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
        'LebNativeTownProducerCustody052.dll'=if($DryStonePrequalify){'83031B7DE578612F587555F71099C9DB1001727DA4F694BC547617E53DD2E3F2'}elseif($HolyWaterState){'E93AD00C88C824781928CC6FB672106CBA8E40256BA9237EA49EEED456821DBD'}elseif($HolyExactCustody){'679F3A4E588C7710F5DC8BD6EF25952842B3A34CD10A6DA257E5A8073D11ABBF'}elseif($HolyContactAnchors){ '1B5DE7A0AA815238681DEDE0593B9C0DD6C4C0ABF8EBA8CFDDF2DB4A5538A865' }elseif($HolyPrequalify){'470A66D54BD3C4A2DC458281837910AB5CAD2EA09EF6BB958422F55CB1E385C2'}elseif($ObserveDemand){'63006A22E41111F1AA5E9870D02E250AB502D28DEDC22751823FD1CD7C69A8CE'}else{'9F7F94E65BA11D71C9AAC774152E1AC8C6AB9F1BCF3E2596F4DE5619565A3726'}
        'meitou.json'='9E399DADA7F303949A34108936C2CDB7E5EE432915E8BE6DEAB0CEF14880F365'
        'LEBTownProducerCustody052QA.mod'=if($DryStonePrequalify){'0CCC95F1376A016EDF2ABB1D2F93E27DA7BC30783F0D4BAD4763AC12466CF1F1'}elseif($HolyPrequalify -or $HolyExactCustody){'F1362A320A309EBD0D9DCB7F9B2E4B10AF35C7F81ED781F491638E06F2DFF1CC'}elseif($NativeStart){'36DF4F4850A7C0D493DF1F53CE7C7DE4D9C0F4D5C141B65F84F0187FB481D93B'}else{'1CCCE0BE555CDF92E6F890949D05BCA4D3D04AC2EE55C2A504DB1ABC456DB158'}
    }
    $files=@(Get-ChildItem -LiteralPath $pkg -Force)
    if($files.Count -ne $expected.Count -or @($files|Where-Object {$_.PSIsContainer -or !$expected.ContainsKey($_.Name)}).Count){throw 'Unexpected package entries.'}
    foreach($f in $files){Hash $f.FullName $expected[$f.Name]}
    $fp=Get-Content -LiteralPath (Confined (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
    $null=Confined $sourceGame; $null=Confined $sourceClient
    Hash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
    Hash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
    Hash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
    if($HolyExactCustody){
        $qualified=Confined (Join-Path $lab 'TownCustody052-Run-20261229-004635353\stdout.txt')
        Hash $qualified '12830274CDBD8BD30698829607156CE987319C97B8C144294990E9881A26F5CE'
    }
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
$script:owned=$null;$script:tcp=$null;$script:seq=0;$script:placed=$false;$script:focused=$false;$script:out=$null
$lease=$null;$stage=$null
$old=@{};foreach($k in @('KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME')+@($case.Keys|% {"LEB052_TOWN_CUSTODY_$_"})){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
function Match([string]$p){if($script:out -and (Test-Path -LiteralPath $script:out -PathType Leaf)){Select-String -LiteralPath $script:out -Pattern $p|Select-Object -Last 1}}
function Listen {@(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)}
function Start-Stage($item){
    if(!$LaunchApproved -or $PrepareOnly -or ($startupCount -ne 1)){throw "Native client launch forbidden without exact explicit live/startup flags."}
    Assert-LEB052DLabIdle $lease
    if(@(Listen).Count){throw "D-only port $Port already used."}
    $env:KENSHI_PATH=$item.Game;$env:MEITOU_DATA_DIR=$item.Profile;$env:MEITOU_LOG_NAME='town-custody052.log'
    foreach($k in $case.Keys){if($null -eq $case[$k]){[Environment]::SetEnvironmentVariable("LEB052_TOWN_CUSTODY_$k",[NullString]::Value)}else{[Environment]::SetEnvironmentVariable("LEB052_TOWN_CUSTODY_$k",$case[$k])}}
    $script:out=Join-Path $item.Run 'stdout.txt';$err=Join-Path $item.Run 'stderr.txt'
    $script:responses=Join-Path $item.Run 'control.jsonl'
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",'--mods-cfg',('"{0}"' -f $item.Config),'--new-game',$startName,'--quit-after','1250')
    $script:owned=Start-Process -FilePath $item.Exe -WorkingDirectory $item.Profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $allowed=[long]$script:owned.ProcessorAffinity;$mask=[long]0
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$mask) -lt 2;$i++){
        $bit=[long]1 -shl $i;if($bit -band $allowed){$mask=$mask -bor $bit}
    }
    if(!$mask){throw 'No CPU mask for test child.'};$script:owned.ProcessorAffinity=[IntPtr]$mask
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $mask){throw 'Test child limits readback failed.'}
    $until=[DateTime]::UtcNow.AddSeconds($(if($HolyExactCustody -or $DryStonePrequalify){360}else{150}))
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
function Ask([ValidatePattern('^(speed [01]|step (?:150|300)|observe --radius 1800|tp 52075 -9675|camera focus 52075 -9675|navnear 52075 -9675 200|town Eyesocket|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $PrepareOnly -or !$lease -or !$script:tcp){throw 'No approved owned live protocol.'}
    if($DryStonePrequalify -and $cmd -cnotmatch '^(speed 0|step (?:150|300)|observe --radius 1800|quit)$'){
        throw 'Dry native prequalification only allows bounded read-only observation.'
    }
    if($NativeStart -and $cmd -match '^(tp|camera) '){throw 'NativeStart forbids post-start relocation.'}
    if($cmd -match "^(camera|navnear|town|speed 1)" -and !$CameraOnly){throw "Camera diagnostic command outside dedicated read-only mode."}
    if($CameraOnly -and $cmd -like "camera focus *"){
        if($script:focused){throw "Only one camera focus allowed."}
        $script:focused=$true
    }
    if($cmd.StartsWith('tp ')){
        if($CameraOnly){throw "CameraOnly forbids player placement."}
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
    if($PrepareOnly){"PREPARED virgin D native observer; no process or shared lease: $($stage.Run)";return}
    Start-Stage $stage
    $null=Ask 'speed 0';$null=Ask 'step 150'
    if(!(Match 'TOWN_CUSTODY052 ARMED .*"readOnly":true')){throw 'Observer did not arm in exact fresh run.'}
    if($DryStonePrequalify){
        if(!(Match 'TOWN_CUSTODY052 DRY_ARMED .*"townKey":"187-rebirth-INGAME".*"ownerKey":"1084-gamedata.base".*"readOnly":true')){
            throw 'Exact dry native observer did not arm.'
        }
        $first=Observe-One
        if([Math]::Pow($first.X-46783.832,2)+[Math]::Pow($first.Z+85386.336,2) -gt 640000){
            throw 'Exact authored Stone Camp native spawn not witnessed; no relocation.'
        }
        $wall=[DateTime]::UtcNow.AddMinutes($WallMinutes);$last=$first.Tick;$repeated=$null
        while([DateTime]::UtcNow -lt $wall -and $last-$first.Tick+300 -le $MaxTicks){
            $step=Ask 'step 300'
            if([long]$step.tick -le $last -or [long]$step.tick-$last -gt 300){throw 'Dry native tick continuity lost.'}
            $last=[long]$step.tick;$now=Observe-One
            if($now.Id -cne $first.Id -or $now.Tick -ne $last -or [Math]::Abs($now.X-$first.X) -gt 8 -or [Math]::Abs($now.Z-$first.Z) -gt 8){
                throw 'Dry native observer moved or lost continuity; no correction.'
            }
            $repeated=Match 'TOWN_CUSTODY052 DRY_REPEAT .*"repeated":\[\{'
            if($repeated){break}
        }
        $census=@(Select-String -LiteralPath $script:out -Pattern 'TOWN_CUSTODY052 DRY_PREQUALIFY .*"town":"187-rebirth-INGAME".*"owner":"1084-gamedata.base".*"readOnly":true'|ForEach-Object Line)
        $null=Ask 'quit'
        if(!$script:owned.WaitForExit(60000)){throw 'Owned dry client did not quit after 60s.'}
        if($script:owned.ExitCode -ne 0){throw "Owned dry client exit code $($script:owned.ExitCode)."}
        $save=Join-Path $stage.Profile 'save'
        if((Test-Path -LiteralPath $save) -and @(Get-ChildItem -LiteralPath $save -Force).Count){throw 'Unexpected native saves in dry prequalification.'}
        $classification=if($repeated){'repeatable-dry-candidate-only'}elseif($census.Count){'bounded-no-repeatable-dry-candidate'}else{'no-loaded-exact-town-census'}
        @{mode='dry-native-prequalification-only';classification=$classification;start=$first;lastTick=$last;census=$census;
          repeated=if($repeated){$repeated.Line}else{$null};authority=$false;pickup=$false;arrival=$false;delivery=$false;
          saves=0;npcOrdersIssued=0;createdStock=$false}|ConvertTo-Json -Depth 6|
            Set-Content -LiteralPath (Join-Path $stage.Run 'DRY-OBSERVATION.json') -Encoding utf8NoBOM
        "DRY OBSERVATION ONLY: $($stage.Run) | $classification"
        return
    }
    if($CameraOnly){
        $before=Observe-One
        $null=Ask 'camera focus 52075 -9675'
        $cameraUntil=[DateTime]::UtcNow.AddSeconds(90)
        $readback=$null;$nav=$null;$loadedFace=$false;$exactTown=$null
        try{
            $null=Ask 'speed 1'
            do{
                Start-Sleep -Milliseconds 1500
                $now=Observe-One
                if($now.Id -cne $before.Id -or [Math]::Abs($now.X-$before.X) -gt 3 -or [Math]::Abs($now.Y-$before.Y) -gt 3 -or
                   [Math]::Abs($now.Z-$before.Z) -gt 3){throw 'Camera-only run observed player motion; no correction or placement authorized.'}
                $m=Match 'TOWN_CUSTODY052 STREAM (?<json>\{.+\})$'
                if($m){$readback=$m.Matches[0].Groups['json'].Value|ConvertFrom-Json}
                if($readback -and $readback.comparable -eq $true -and $readback.zone -ceq '43.29'){
                    $nav=Ask 'navnear 52075 -9675 200'
                    if($nav.text -and !$nav.zones){$nav=$nav.text|ConvertFrom-Json}
                    $loadedFace=@($nav.zones|Where-Object {$_.x -eq 43 -and $_.z -eq 29 -and $_.loaded -eq $true}).Count -eq 1 -and
                                @($nav.faces|Where-Object {$_.walkable -eq $true -and $_.zone -ceq '43,29'}).Count -gt 0 -and
                                $nav.snap.via -ceq '3d'
                    if($loadedFace){
                        $exactTown=Ask 'town Eyesocket'
                        if($exactTown.text -and !$exactTown.instance){$exactTown=$exactTown.text|ConvertFrom-Json}
                        break
                    }
                }
            }while([DateTime]::UtcNow -lt $cameraUntil)
        }finally{$null=Ask 'speed 0'}
        if(!$nav){$nav=Ask 'navnear 52075 -9675 200';if($nav.text -and !$nav.zones){$nav=$nav.text|ConvertFrom-Json}}
        $end=Observe-One
        if($end.Id -cne $before.Id -or [Math]::Abs($end.X-$before.X) -gt 3 -or [Math]::Abs($end.Z-$before.Z) -gt 3){throw 'Camera-only final player position changed.'}
        $exactLayout=$readback.exactTown -eq $true -and $readback.exactSiteOwners -eq $true -and
             $readback.donorRecord -ceq '1924-gamedata.base' -and $readback.targetRecord -ceq '40546-small_changes_otto.mod' -and
             $exactTown.instance -ceq '158-rebirth-INGAME' -and $exactTown.playerOwned -eq $false
        $classification=if(!$loadedFace){'native-stream-not-witnessed; no unwalkability conclusion'}
                        elseif(!$exactLayout){'loaded geometry; exact authored owner/layout not independently bound'}
                        elseif(!$readback.strictSurface){'loaded geometry and authored layout; exact strict outdoor surface not attested'}
                        else{'native strict outdoor geometry and exact authored layout observed by camera only'}
        @{mode='camera-only';classification=$classification;nativeStream=$readback;navmeshLoadedFace=$loadedFace;
            exactLayout=$exactLayout;townInstance=$exactTown.instance;nativeNavZones=@($nav.zones);nativeSnapVia=$nav.snap.via;start=$before;end=$end;
            playerPlacement=$false;npcOrdersIssued=0;nativeCustody=$false}|
            ConvertTo-Json -Depth 7|Set-Content -LiteralPath (Join-Path $stage.Run 'STREAM.json') -Encoding utf8NoBOM
        $null=Ask 'quit'
        if(!$script:owned.WaitForExit(30000) -or $script:owned.ExitCode -ne 0){throw 'Exact isolated camera child did not quit normally.'}
        if((Test-Path -LiteralPath (Join-Path $stage.Profile 'save')) -and @(Get-ChildItem -LiteralPath (Join-Path $stage.Profile 'save') -Force).Count){throw 'Unexpected native saves in fresh camera probe.'}
        "STREAM ONLY: $($stage.Run) | $classification"
        return
    }
    $before=Observe-One
    $bound=Match 'TOWN_CUSTODY052 VIEWER (?<json>\{.+\})$'
    if(!$bound -or ("c:"+($bound.Matches[0].Groups['json'].Value|ConvertFrom-Json).viewer) -cne $before.Id){throw 'Native exact selected starter not witnessed.'}
    if(!$NativeStart){$null=Ask 'tp 52075 -9675'}
    $wall=[DateTime]::UtcNow.AddMinutes($WallMinutes);$landing=$null
    for($i=0;$i -lt 15;$i++){
        $null=Ask 'step 150';$check=Observe-One;$bind=Match 'TOWN_CUSTODY052 VIEWER (?<json>\{.+\})$'
        if($check.Id -cne $before.Id){throw 'Player actor changed during sole placement.'}
        $locationOk=if($HolyPrequalify -or $HolyExactCustody){
            [Math]::Pow($check.X+36360,2)+[Math]::Pow($check.Z+30060,2) -le 14400
        }elseif($NativeStart){
            [Math]::Pow($check.X-51537.953,2)+[Math]::Pow($check.Z+10402.466,2) -le 640000
        }else{[Math]::Abs($check.X-52075) -le 4 -and [Math]::Abs($check.Z+9675) -le 4}
        if($bind){
            $view=$bind.Matches[0].Groups['json'].Value|ConvertFrom-Json
            if($view.Tick -ge $before.Tick -and $view.surface -eq $true -and $view.inCombat -eq $false -and
               ("c:"+$view.viewer) -ceq $check.Id -and [Math]::Abs($view.x-$check.X) -le 3 -and [Math]::Abs($view.z-$check.Z) -le 3 -and
               $locationOk){$landing=$check;break}
        }
        if([DateTime]::UtcNow -ge $wall){break}
    }
    if(!$landing){throw 'Selected startup not confirmed on outdoor native terrain surface near exact startup site; no retry.'}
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
    $null=Ask 'quit'
    $wait=if($HolyExactCustody){60000}else{30000}
    if(!$script:owned.WaitForExit($wait)){throw "Owned isolated child did not exit within $wait ms after quit."}
    if($script:owned.ExitCode -ne 0){throw "Owned isolated child exit code $($script:owned.ExitCode)."}
    if((Test-Path -LiteralPath (Join-Path $stage.Profile 'save')) -and @(Get-ChildItem -LiteralPath (Join-Path $stage.Profile 'save') -Force).Count){throw 'Unexpected native saves appeared in fresh D observation.'}
    @{scenario=if($HolyExactCustody){'Holy Farm exact native 92-to-93 custody; qualification is not delivery'}elseif($HolyPrequalify){ 'Holy Farm loaded native candidate inventory only' }else{'native-92-to-93 Eyesocket read-only'};onePlayerPlacement=(!$NativeStart);authoredNativeStart=[bool]$NativeStart;placementIsNotTransport=$true;
      landingTick=$initial;lastTick=$lastTick;census=$census;observeDemand=[bool]$ObserveDemand;demand=@(Select-String -LiteralPath $script:out -Pattern 'TOWN_CUSTODY052 DEMAND '|ForEach-Object Line);waterState=@(Select-String -LiteralPath $script:out -Pattern 'TOWN_CUSTODY052 WATER_STATE '|ForEach-Object Line);prequalify=@(Select-String -LiteralPath $script:out -Pattern 'TOWN_CUSTODY052 PREQUALIFY '|ForEach-Object Line);terminal=if($terminal){$terminal.Line}else{'bounded observation ended without custody proof'};
      nativeWindowBuy=$false;npcOrdersIssued=0;createdStock=$false}|
        ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $stage.Run 'OBSERVATION.json') -Encoding utf8NoBOM
    "OBSERVATION ONLY: $($stage.Run)"
}finally{
    try{
        try{if($script:tcp){$script:tcp.Dispose()}}finally{if($lease){Stop-LEB052OwnedDChild $lease $script:owned $stage.Exe}}
    }finally{
        try{foreach($k in $old.Keys){if($null -eq $old[$k]){[Environment]::SetEnvironmentVariable($k,[NullString]::Value)}else{[Environment]::SetEnvironmentVariable($k,$old[$k])}}}finally{if($lease){Exit-LEB052DLabSlot $lease $script:owned}}
    }
}
