param([switch]$VerifyOnly,[switch]$LaunchApproved,[ValidateRange(35000,49000)][int]$Port=38484)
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
function Cmd([ValidatePattern('^(speed 0|step (?:30|120|240|300)|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $VerifyOnly -or !$dLabLease -or !$script:tcp){throw 'No authorized native child.'}
    $id="porter-citywait-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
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
    $m=Get-Content -LiteralPath (Join-Path $root 'LEBCityPorterDualCityWait052QA\meitou.json') -Raw|ConvertFrom-Json -AsHashtable
    if(($m.apiVersion -isnot [long] -and $m.apiVersion -isnot [int]) -or $m.apiVersion -ne 11 -or
        $m.gameVersion -cne '0.52.0' -or $m.entry -cne 'LebProducerDiscovery052.PorterCityWaitWitness' -or
        $m.id -cne 'leb-native-city-porter-dual-city-wait-052-qa' -or @($m.assemblies).Count -ne 1 -or
        $m.assemblies[0] -cne 'PorterDualCityWait052.dll'){throw 'Exact numeric API 11 manifest/entry required.'}
}
function Stage {
    $tag=Get-Date -Format 'yyyyMMdd-HHmmssfff'
    $run=Join-Path $lab "CityPorterDualCityWait052-Run-$tag"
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
    $cfg=Join-Path $run 'city-porter-local.mods.cfg'
    [IO.File]::WriteAllLines($cfg,[string[]]@('LEBCityPorterDual052QA.mod','LEBCityPorterDualStart052QA.mod','LEBCityPorterDualCityWait052QA.mod'),$utf)
    [pscustomobject]@{Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg}
}
function Start-Stage($stage){
    if(!$LaunchApproved -or $VerifyOnly -or !$dLabLease){throw 'No authorized CityPorterCityWait live launch.'}
    if(Test-Path -LiteralPath (Join-Path $stage.Profile 'save')){throw 'Fresh authored start only; no native save path allowed.'}
    Assert-LEB052DLabIdle $dLabLease
    if(@(Listen).Count){throw "D QA loopback port $Port already in use."}
    $script:current=$stage
    $env:KENSHI_PATH=$stage.Game;$env:MEITOU_DATA_DIR=$stage.Profile;$env:MEITOU_LOG_NAME='city-porter-dual-city-wait052.log'
    $env:LEB052_PORTERDUAL_CITYWAIT_OPT='EXACT-AUTHORED-DUAL-PORTER-CITY-WAIT-NODE-PLAN'
    # no other mode
    # no extra mode
    $script:out=Join-Path $stage.Run 'stdout.txt';$err=Join-Path $stage.Run 'stderr.txt'
    $script:responses=Join-Path $stage.Run 'control.jsonl'
    $argv=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $stage.Config),'--quit-after','1500','--new-game','"LEB QA City Porter Dual Scout"')
    $script:owned=Start-Process -FilePath $stage.Exe -WorkingDirectory $stage.Profile -ArgumentList $argv -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $script:owned.ProcessorAffinity=[IntPtr]$lim
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
       [long]$script:owned.ProcessorAffinity -ne $lim){throw 'CityPorterCityWait child process failed CPU limits.'}
    $until=[DateTime]::UtcNow.AddSeconds(360)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'CityPorterCityWait child native boot not reached.'}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    $ports=@(Listen)
    if(!(Log '3 enabled, 3 loaded, 0 problems') -or !(Log '1 code mod\(s\) enabled') -or
       !(Log 'mod\s+leb-native-city-porter-dual-city-wait-052-qa: loaded from LEBCityPorterDualCityWait052QA') -or
       !$ports.Count -or @($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){
        throw 'Unexpected D QA native mod count or loopback ownership.'
    }
    Connect-Control
}
function Distance3($a,$b){
    if($null -eq $a -or $null -eq $b){return [double]::PositiveInfinity}
    foreach($k in 'X','Y','Z'){
        if(!$a.Contains($k) -or !$b.Contains($k) -or $a[$k] -is [string] -or $b[$k] -is [string] -or
            ![double]::IsFinite([double]$a[$k]) -or ![double]::IsFinite([double]$b[$k])){return [double]::PositiveInfinity}
    }
    [Math]::Sqrt([Math]::Pow([double]$a.X-[double]$b.X,2)+[Math]::Pow([double]$a.Y-[double]$b.Y,2)+[Math]::Pow([double]$a.Z-[double]$b.Z,2))
}
function NodeDetail([string]$line,[string]$site,[string]$record,[int]$count){
    if($line -notmatch 'PORTERCITYWAIT052_NODE_DETAIL (\{.*\})$'){return $null}
    try{$d=$Matches[1]|ConvertFrom-Json -AsHashtable}catch{return $null}
    if($d.site -cne $site -or $d.record -cne $record -or !$d.readOnly -or @($d.candidates).Count -ne $count -or
       $null -eq $d.tick -or $null -eq $d.chosen -or $null -eq $d.originalIndex -or !($d.alternate -is [bool]) -or
       $d.chosen -lt 0 -or $d.chosen -ge $count -or $d.originalIndex -lt 0 -or $d.originalIndex -ge $count -or
       $d.alternate -ne ($d.chosen -ne $d.originalIndex) -or $null -eq $d.snap -or $d.snap -is [string] -or
       ![double]::IsFinite([double]$d.snap) -or $d.snap -lt 0 -or $d.snap -gt 8){return $null}
    if(@($d.candidates|Group-Object Index).Count -ne $count -or @($d.candidates|Group-Object Id).Count -ne $count){return $null}
    $chosen=@($d.candidates|Where-Object Index -eq $d.chosen)
    $original=@($d.candidates|Where-Object Index -eq $d.originalIndex)
    if($chosen.Count -ne 1 -or $original.Count -ne 1 -or (Distance3 $d.original $original[0].Raw) -ge .01){return $null}
    $n=$chosen[0];$snap=Distance3 $n.Raw $n.Floor
    if(!$n.RawExteriorLoaded -or !$n.RawWalkable -or !$n.RawOnSurface -or !$n.FloorExteriorLoaded -or !$n.FloorWalkable -or
       !$n.FloorOnSurface -or !$n.Stand -or !$n.DetachedNativeContact -or $null -eq $n.StandDelta -or
       $n.StandDelta -is [string] -or ![double]::IsFinite([double]$n.StandDelta) -or $n.StandDelta -lt 0 -or $n.StandDelta -gt 1 -or
       $snap -gt 8 -or [Math]::Abs($snap-[double]$d.snap) -gt .005 -or (Distance3 $n.Raw $n.NativeMarkerFromFloor) -ge .01){return $null}
    if(@($d.rejections).Count -ne $count){return $null}
    $r=@($d.rejections|Where-Object Index -eq $d.chosen)
    $distance=Distance3 $d.from $n.Floor
    if($r.Count -ne 1 -or $r[0].flags -ne 0 -or $null -eq $r[0].OriginDistance -or $r[0].OriginDistance -is [string] -or
       ![double]::IsFinite([double]$r[0].OriginDistance) -or $distance -lt 10 -or $distance -gt 1000 -or
       [Math]::Abs($distance-[double]$r[0].OriginDistance) -gt .005){return $null}
    return $d
}
function Dual-Status([bool]$armed,[string[]]$rows){
    if(!$armed -or $rows.Count -ne 15){return 'native-negative'}
    if($rows[0] -notmatch 'PORTERCITYWAIT052_VIRGIN tick=(\d+) stock=0 input=0$'){return 'native-negative'}
    $last=[long]$Matches[1]
    if($rows[1] -notmatch 'PORTERCITYWAIT052_MINER tick=(\d+) actor=(\d+\.\d+) nativeOperate=True$' -or [long]$Matches[1] -lt $last){return 'native-negative'}
    $last=[long]$Matches[1];$miner=$Matches[2]
    if($rows[2] -notmatch 'PORTERCITYWAIT052_STOCK tick=(\d+) miner=(\d+\.\d+) stock=[1-9]\d* existingNativeOutput=True$' -or $Matches[2] -cne $miner -or [long]$Matches[1] -lt $last){return 'native-negative'}
    $last=[long]$Matches[1]
    if($rows[3] -notmatch 'PORTERCITYWAIT052_OFFER tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) slot=\d+ sku=\S+ stock=[1-9]\d* expires=\d+$' -or
       $Matches[2] -ceq $miner -or [long]$Matches[1] -lt $last){return 'native-negative'}
    $last=[long]$Matches[1];$actor=$Matches[2];$nonce=$Matches[3]
    $patterns=@(
        'START tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) nativeCallback=True holdPending=True$'
        'HOLD tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) nativeHeld=True chooserAccepted=True$'
    )
    for($i=0;$i -lt 2;$i++){
        if($rows[$i+4] -notmatch ('PORTERCITYWAIT052_'+$patterns[$i]) -or $Matches[2] -cne $actor -or $Matches[3] -cne $nonce -or [long]$Matches[1] -lt $last){return 'native-negative'}
        $last=[long]$Matches[1]
    }
    $sites=@('44.11:18205503-LEBCityPorterDual052QA-INGAME','44.11:18205504-LEBCityPorterDual052QA-INGAME')
    $records=@('2073-gamedata.base','1863-gamedata.base')
    $detail=@((NodeDetail $rows[6] $sites[0] $records[0] 6),(NodeDetail $rows[7] $sites[1] $records[1] 8))
    if(!$detail[0] -or !$detail[1] -or $detail[0].tick -lt $last -or $detail[1].tick -ne $detail[0].tick){return 'native-negative'}
    $last=[long]$detail[0].tick
    for($i=0;$i -lt 2;$i++){
        $site=[regex]::Escape($sites[$i]);$d=$detail[$i]
        if($rows[$i+8] -notmatch ("PORTERCITYWAIT052_NODE tick=(\d+) actor=(\d+\.\d+) site=$site original=(\d+) chosen=(\d+) snap=([0-9.]+) alternate=(True|False) detachedNativeContact=True readOnly=True$") -or
           [long]$Matches[1] -ne $last -or $Matches[2] -cne $actor -or [int]$Matches[3] -ne $d.originalIndex -or [int]$Matches[4] -ne $d.chosen -or
           $Matches[6] -cne $d.alternate.ToString()){return 'native-negative'}
        $snap=0.0
        if(![double]::TryParse($Matches[5],[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$snap) -or
            [Math]::Abs($snap-[double]$d.snap) -gt .005){return 'native-negative'}
    }
    for($i=1;$i -le 2;$i++){
        if($rows[$i+9] -notmatch "PORTERCITYWAIT052_LEG tick=(\d+) actor=(\d+\.\d+) leg=$i complete=True exact=True walked=False$" -or
           [long]$Matches[1] -lt $last -or $Matches[2] -cne $actor){return 'native-negative'}
        $last=[long]$Matches[1]
    }
    $tails=@(
        'QUERY_COMPLETE tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) donorPlanOnly=True recipientPlanOnly=True walked=False cargo=False$'
        'NATIVE_END tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) reason=(Displaced|Order|Replanned|Taken|Gone)$'
        'END pass=True tick=(\d+) actor=(\d+\.\d+) nonce=(\d+) reason=native-authored-node-two-leg-plan-no-custody nativeProspectiveOnly=True walked=False custody=False stockMutation=False$'
    )
    for($i=0;$i -lt 3;$i++){
        if($rows[$i+12] -notmatch ('PORTERCITYWAIT052_'+$tails[$i]) -or [long]$Matches[1] -lt $last -or
            $Matches[2] -cne $actor -or $Matches[3] -cne $nonce){return 'native-negative'}
        $last=[long]$Matches[1]
    }
    'native-authored-node-two-leg-plan-only'
}
function City-Status([bool]$armed,[string[]]$rows){
    if(!$armed -or $rows.Count -ne 16){return 'native-negative'}
    if($rows[3] -notmatch 'PORTERCITYWAIT052_CITY_READY tick=(\d+) actor=(\d+\.\d+) nativeNodeGeometry=True cityCap=True noMovement=True$'){return 'native-negative'}
    $tick=[long]$Matches[1];$actor=$Matches[2]
    if($rows[4] -notmatch 'PORTERCITYWAIT052_OFFER tick=(\d+) actor=(\d+\.\d+) nonce=\d+ ' -or [long]$Matches[1] -ne $tick -or $Matches[2] -cne $actor){return 'native-negative'}
    Dual-Status $armed @($rows[0..2]+$rows[4..15])
}
function City-PathStatus([string[]]$rows,[string[]]$pathRows){
    if($rows.Count -ne 16 -or $pathRows.Count -ne 2){return $false}
    $sites=@('44.11:18205503-LEBCityPorterDual052QA-INGAME','44.11:18205504-LEBCityPorterDual052QA-INGAME')
    $records=@('2073-gamedata.base','1863-gamedata.base')
    $nodes=@((NodeDetail $rows[7] $sites[0] $records[0] 6),(NodeDetail $rows[8] $sites[1] $records[1] 8))
    if(!$nodes[0] -or !$nodes[1]){return $false}
    for($i=0;$i -lt 2;$i++){
        if($pathRows[$i] -notmatch 'PORTERCITYWAIT052_PATH_DETAIL (\{.*\})$'){return $false}
        try{$d=$Matches[1]|ConvertFrom-Json -AsHashtable}catch{return $false}
        $leg=$i+1
        if($rows[$i+11] -notmatch "PORTERCITYWAIT052_LEG tick=(\d+) actor=(\d+\.\d+) leg=$leg complete=True exact=True walked=False$" -or
           $d.tick -ne [long]$Matches[1] -or $d.actor -cne $Matches[2] -or $d.leg -ne $leg -or
           $d.request -ne $leg -or $d.age -lt 1 -or $d.age -gt 180 -or $d.tick-$d.sent -ne $d.age -or $d.wallMs -is [string] -or $null -eq $d.wallMs -or ![double]::IsFinite([double]$d.wallMs) -or $d.wallMs -lt 0 -or $d.wallMs -gt 8000 -or
           $d.found -ne $true -or $d.unreachable -ne $false -or $d.provisional -ne $false -or $d.deadEnd -ne $false -or
           $d.withinCity -ne $true -or $d.readOnly -ne $true -or $d.endpointMax -ne 1000 -or $d.routeMax -ne 1200 -or
           $d.town -cne '18205500-LEBCityPorterDual052QA-INGAME' -or $d.radius -is [string] -or $null -eq $d.radius -or
           ![double]::IsFinite([double]$d.radius) -or $d.radius -le 0 -or $d.length -is [string] -or $null -eq $d.length -or
           ![double]::IsFinite([double]$d.length) -or $d.length -lt 10 -or $d.length -gt 1200){return $false}
        $dest=@($nodes[$i].candidates|Where-Object Index -eq $nodes[$i].chosen)[0].Floor
        if((Distance3 $d.from $nodes[$i].from) -gt .005 -or (Distance3 $d.to $dest) -gt .005 -or (Distance3 $d.from $d.to) -gt 1000){return $false}
        if($i -eq 1){$donor=@($nodes[0].candidates|Where-Object Index -eq $nodes[0].chosen)[0].Floor;if((Distance3 $d.from $donor) -gt .005){return $false}}
        $points=@($d.points)
        if($points.Count -lt 2 -or $points.Count -gt 128 -or $d.exact -lt $points.Count -or
           (Distance3 $d.from $points[0]) -gt 2 -or (Distance3 $d.to $points[-1]) -gt 2){return $false}
        $length=0.0
        for($j=1;$j -lt $points.Count;$j++){$length+=Distance3 $points[$j-1] $points[$j]}
        if(![double]::IsFinite($length) -or $length -gt 1200.005 -or [Math]::Abs($length-[double]$d.length) -gt .03){return $false}
    }
    return $true
}
function Require-NoSave($stage){
    if(Test-Path -LiteralPath (Join-Path $stage.Profile save)){throw 'Unexpected native save path; preserve for inspection.'}
}
$packageHashes=@{
 'LEBCityPorterDual052QA\LEBCityPorterDual052QA.mod'='70F3224F44DF7D507F57C84C3959DADF03771A0CA9EE9A6418900560CC966D8B'
 'LEBCityPorterDual052QA\leveldata\leveldata.level'='ED2A7F1C236A733DFFD620E696A69633B33CE9E83106CA14E456E6690201B963'
 'LEBCityPorterDual052QA\leveldata\zone.44.11.zone'='F366A96D01F37509B3874A3B4A1D0F582B19FA6C2A54BF351F8BBCD7081BFB7E'
 'LEBCityPorterDualCityWait052QA\LEBCityPorterDualCityWait052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
 'LEBCityPorterDualCityWait052QA\meitou.json'='AF2659E4807138DC241A9A21F37225DF6CE159055EFEC6271F30FF201F5CFB4D'
 'LEBCityPorterDualCityWait052QA\PorterDualCityWait052.dll'='1D74D566D3A9E7FCA9B6960FB9736ED85948F5896A510DD5B7A83C0CFDDD7FAA'
 'LEBCityPorterDualStart052QA\LEBCityPorterDualStart052QA.mod'='6CDD87EA8D6F78980137F502F6363C6C46420ECCC0DD205C1653E688985F610D'
}
$package=LabPath (Join-Path $lab 'CityPorterDualCityWait052-Package-Api11\mods')
Validate-Package $package
$marker=LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')
$fp=Get-Content -LiteralPath $marker -Raw|ConvertFrom-Json
$null=LabPath $sourceGame;$null=LabPath $sourceClient;Tree $sourceClient
GameHash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
GameHash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
GameHash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
if($VerifyOnly){'VERIFIED exact CityPorterCityWait native start/observer, API 11, seven file pins, native binaries; no files written, lease or client.';return}
$old=@{};foreach($k in 'KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_PORTERDUAL_CITYWAIT_OPT'){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
$dLabLease=$null;$stage=$null;$clean=$false;$status='not-started';$terminal=$null
try{
    if(!$LaunchApproved){throw 'No explicit CityPorterCityWait live approval.'}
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
    $advanced=0;for($i=0;$i -le 810 -and $advanced -le 24240 -and $clock.Elapsed.TotalSeconds -lt 480;$i++){
        if(!$armed){$armed=[bool](Log 'PORTERCITYWAIT052_ARMED nativeChoiceOnly=True custody=False')}
        $terminal=Log 'PORTERCITYWAIT052_(?:END|REFUSED) '
        if($terminal){
            $volunteers=@(Select-String -LiteralPath $script:out -Pattern 'PORTERCITYWAIT052_(?:VIRGIN|MINER|STOCK|CITY_READY|OFFER|START|HOLD|NODE_DETAIL|NODE|LEG|QUERY_COMPLETE|NATIVE_END|END|WALK|DONOR_ARRIVAL|PICKUP|PUT) ')
            if($volunteers.Count -eq 16){$terminal=$volunteers[15]}
             $status=City-Status $armed @($volunteers | ForEach-Object Line)
             $pathRows=@(Select-String -LiteralPath $script:out -Pattern 'PORTERCITYWAIT052_PATH_DETAIL ' | ForEach-Object Line)
             if($status -ceq 'native-authored-node-two-leg-plan-only' -and !(City-PathStatus @($volunteers|ForEach-Object Line) $pathRows)){$status='native-negative'}
            break
        }
        if($advanced -ge 24240){break}
        if(!(Log 'PORTERCITYWAIT052_VIRGIN ')){Start-Sleep -Milliseconds 1500}
        $step=if((Log 'PORTERCITYWAIT052_STOCK ') -or 24240-$advanced -lt 240){30}else{240}
        if($advanced+$step -gt 24240){break}
        $null=Cmd "step $step";$advanced+=$step
        if((Log 'PORTERCITYWAIT052_SUBMIT ') -and !(Log 'PORTERCITYWAIT052_(?:END|QUERY_COMPLETE) ')){Start-Sleep -Milliseconds 100}
    }
    Clean-Exit
    $clean=$true
    Require-NoSave $stage
    Validate-Package (Join-Path $stage.Game mods)
    $unexpected=Log 'PORTERCITYWAIT052_(?:WALK|DONOR_ARRIVAL|PICKUP|PUT) '
    if($unexpected){$status='unexpected-prospective-movement-or-custody'}
    $previews=@(Select-String -LiteralPath $script:out -Pattern 'PORTERCITYWAIT052_PREVIEW \{');
    $last=Log 'PORTERCITYWAIT052_(?:VIRGIN|MINER|STOCK|PREVIEW|CITY_READY|OFFER|START|HOLD|NODE_DETAIL|NODE|LEG|QUERY_COMPLETE|NATIVE_END) '
    @{status=$status;terminal=if($terminal){$terminal.Line}else{$null};nativeTrace=@($volunteers|ForEach-Object Line);pathDetails=@($pathRows);pathPending=@(Select-String -LiteralPath $script:out -Pattern 'PORTERCITYWAIT052_PENDING '|ForEach-Object Line);previewCount=$previews.Count;lastPreview=if($previews.Count){$previews[-1].Line}else{$null};lastNative=if($last){$last.Line}else{$null};
      cleanNativeExit=$clean;archiveUsed=$false;noSave=$true;npcOrders=0;transfer=$false;donorWalked=if($unexpected){$null}else{$false};recipientWalked=$false;pickupAuthorized=$false;unexpectedMovementOrCustody=if($unexpected){$unexpected.Line}else{$null};readOnlyProspective=$true;nativeGoalIdleOnly=$true;nativeGoalMovementOnly=$false;playerMovement=$false;stockMutation=$false;filePins=$packageHashes}|
        ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $stage.Run RESULT.json) -Encoding utf8NoBOM
    "HOLYFARM $status clean=$clean $($stage.Run)"
}catch{
    if($stage){@{status=$status;error=$_.Exception.Message;cleanNativeExit=$clean;readOnlyProspective=$true;nativeGoalIdleOnly=$true;nativeGoalMovementOnly=$false;playerMovement=$false;stockMutation=$false}|
        ConvertTo-Json|Set-Content -LiteralPath (Join-Path $stage.Run RESULT.json) -Encoding utf8NoBOM}
    throw
}finally{
    try{if($script:tcp){$script:tcp.Dispose()};if($dLabLease -and $script:owned){Stop-LEB052OwnedDChild $dLabLease $script:owned $script:current.Exe}}finally{
        try{foreach($k in $old.Keys){[Environment]::SetEnvironmentVariable($k,$old[$k])}}finally{if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:owned}}
    }
}
