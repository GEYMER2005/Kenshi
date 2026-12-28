[CmdletBinding()]
param([switch]$PrepareOnly,[switch]$LaunchApproved,[ValidateRange(35000,49000)][int]$Port=38458)
$ErrorActionPreference='Stop'
if($PrepareOnly -eq $LaunchApproved){throw 'Use either PrepareOnly or LaunchApproved.'}
. "$PSScriptRoot/PaidCargoCutGuards.ps1"
$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$utf=[Text.UTF8Encoding]::new($false);$inv=[Globalization.CultureInfo]::InvariantCulture
$report=$null;$PortalDiagnostic=$false
$script:owned=$null;$script:tcp=$null;$script:seq=0;$script:saved=$false;$script:cut=$null;$script:current=$null
$cutSlot='Bridge-QA-PaidCargo052-Cold'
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
function Same($a,$b){$a.Quick -ceq $b.Quick -and $a.List -ceq $b.List}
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
function Advance([int]$n){$null=Cmd "step $n";Start-Sleep -Milliseconds 140}
function Pos {
    $o=(Cmd 'observe --radius 1800').data;$a=@($o.squad)
    if($o.squadCount -ne 1 -or $a.Count -ne 1 -or !$a[0].selected -or
       $a[0].id -cnotmatch '^c:[0-9]+\.[0-9]+$' -or @($a[0].position).Count -ne 3){throw 'Exactly one selected QA player required.'}
    $v=@($a[0].position|% {[double]$_})
    if(@($v|Where-Object {![double]::IsFinite($_)}).Count){throw 'Invalid native player XYZ.'}
    [pscustomobject]@{Id=[string]$a[0].id;X=$v[0];Y=$v[1];Z=$v[2];Tick=[long]$o.tick}
}
function Gap($p,[double]$x,[double]$z){[Math]::Sqrt([Math]::Pow($p.X-$x,2)+[Math]::Pow($p.Z-$z,2))}
function Guard {
    if($PortalDiagnostic -and ($refused=Log "CIVIC_PORTAL052 REFUSED ")){throw $refused.Line}
    if($bad=Log '(?:FLOUR_INPUT052_(?:SEED_)?END|FLOUR_OBS052_END) pass=False|FLOUR_INPUT052_CARGO_(?:DISK|COLD) pass=False|FLOUR_OBS052_REFUSED|civic production not armed'){
        throw $bad.Line
    }
}
function Wait-Mark([string]$re,[int]$steps,[int]$n=240){
    for($i=0;$i -le $steps;$i++){
        Guard
        if($hit=Log $re){return $hit}
        if($i -lt $steps){Advance $n}
    }
    throw "No bounded native marker: $re."
}
function Reach([string]$name,[double]$x,[double]$z,[double]$radius,[int]$steps,[string]$who,[double]$Y=0,[double]$Dy=0,[int]$PaidContactTrip=0){
    $p=Pos
    if($p.Id -cne $who){throw 'QA selection changed.'}
    $start=$p.Tick
    if((Gap $p $x $z) -gt $radius -or ($Dy -gt 0 -and [Math]::Abs($p.Y-$Y) -gt $Dy)){
        $r=Cmd "order move $($x.ToString('0.###',$inv)) $($z.ToString('0.###',$inv))"
        if($r.data.text -cnotmatch 'move issued to 1'){throw "No verified native actor order for $name"}
    }
    for($i=0;$i -le $steps;$i++){
        Guard
        $p=Pos
        if($p.Id -cne $who){throw "QA actor changed before $name"}
        if((Gap $p $x $z) -le $radius -and ($Dy -eq 0 -or [Math]::Abs($p.Y-$Y) -le $Dy)){
            @{stage=$script:current.Name;leg=$name;actual=@($p.X,$p.Y,$p.Z);tick=$p.Tick}|ConvertTo-Json -Compress|
               Add-Content -LiteralPath (Join-Path $report 'arrivals.jsonl') -Encoding utf8NoBOM
            return
        }
        if($PaidContactTrip -gt 0){
            $contact=Paid-VendorContact $p $who $PaidContactTrip $start $x $z $Y
            if($contact){
                @{stage=$script:current.Name;leg=$name;actual=@($p.X,$p.Y,$p.Z);tick=$p.Tick;
                  kind='exact-native-paid-vendor-contact-not-waypoint';trip=$PaidContactTrip;nativePaidTick=$contact.stageTick}|
                    ConvertTo-Json -Compress|Add-Content -LiteralPath (Join-Path $report 'arrivals.jsonl') -Encoding utf8NoBOM
                return
            }
        }
        $dead=Log 'dropped its move at tick (\d+): no path found'
        if($dead -and [long]$dead.Matches[0].Groups[1].Value -ge $start){throw "Actual ordinary $name path refused: $($dead.Line)"}
        if($i -lt $steps){Advance 240}
    }
    throw "No native arrival to $name, actual XYZ $($p.X),$($p.Y),$($p.Z)"
}
function Clean-Exit {
    try{$null=Cmd 'quit'}catch{if(!$script:owned.HasExited -and !$script:owned.WaitForExit(3000)){throw}}
    if(!$script:owned.WaitForExit(30000) -or $script:owned.ExitCode -ne 0){throw 'Exact isolated test did not exit cleanly.'}
    $script:tcp.Dispose();$script:tcp=$null;$script:owned=$null
}
function Start-Stage($stage){
    if(!$LaunchApproved -or $PrepareOnly){throw "Native client launch forbidden without explicit LaunchApproved and PrepareOnly off."}
    Assert-LEB052DLabIdle $dLabLease
    if(@(Listen).Count){throw "D QA loopback port $Port already in use; no other processes are touched."}
    $script:current=$stage
    $env:KENSHI_PATH=$stage.Game;$env:MEITOU_DATA_DIR=$stage.Profile;$env:MEITOU_LOG_NAME="flour-$($stage.Name).log"
    $env:LEB052_FLOUR_INPUT_OPT='QA-FLOUR-PAID-WHEAT10'
    $env:LEB052_FLOUR_INPUT_PHASE=if($stage.Name -ceq 'cargo-warm'){'warm'}else{'cargo-cold'}
    $env:LEB052_FLOUR_INPUT_CARGO_CUT='PAID-TRIP1-EXTERIOR-NEVER-PUT'
    $env:LEB052_CIVIC_LAB_ROOT=$lab
    $env:LEB052_FLOUR_INPUT_BUY_PLAN='5x2'
    $script:out=Join-Path $stage.Run 'stdout.txt';$err=Join-Path $stage.Run 'stderr.txt'
    $script:responses=Join-Path $stage.Run 'control.jsonl'
    $args=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $stage.Config),'--quit-after','1800')
    if($stage.Name -ceq 'seed'){$args+=@('--new-game','"Empire Citizen"')}
    else{$args+=@('--load',('"{0}"' -f $stage.Slot))}
    $script:owned=Start-Process -FilePath $stage.Exe -WorkingDirectory $stage.Profile -ArgumentList $args -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $script:owned.ProcessorAffinity=[IntPtr]$lim
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $lim){
        throw 'D QA process failed Idle/two-CPU restrictions.'
    }
    $until=[DateTime]::UtcNow.AddSeconds(210)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw "$($stage.Name) world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    if(!(Log '1 enabled, 1 loaded, 0 problems') -or !(Log '1 code mod\(s\) enabled') -or
       !(Log 'mod\s+leb-flour-input-052-qa: loaded from') -or !(@(Listen).Count) -or
       @((Listen)|Where-Object {function Start-Stage($stage){
    if(!$LaunchApproved -or $PrepareOnly){throw "Native client launch forbidden without explicit LaunchApproved and PrepareOnly off."}
    Assert-LEB052DLabIdle $dLabLease
    if(@(Listen).Count){throw "D QA loopback port $Port already in use; no other processes are touched."}
    $script:current=$stage
    $env:KENSHI_PATH=$stage.Game;$env:MEITOU_DATA_DIR=$stage.Profile;$env:MEITOU_LOG_NAME="flour-$($stage.Name).log"
    $env:LEB052_FLOUR_INPUT_OPT='QA-FLOUR-PAID-WHEAT10'
    $env:LEB052_FLOUR_INPUT_PHASE=if($stage.Name -ceq 'cargo-warm'){'warm'}else{'cargo-cold'}
    $env:LEB052_FLOUR_INPUT_CARGO_CUT='PAID-TRIP1-EXTERIOR-NEVER-PUT'
    $env:LEB052_CIVIC_LAB_ROOT=$lab
    $env:LEB052_FLOUR_INPUT_BUY_PLAN='5x2'
    $script:out=Join-Path $stage.Run 'stdout.txt';$err=Join-Path $stage.Run 'stderr.txt'
    $script:responses=Join-Path $stage.Run 'control.jsonl'
    $args=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $stage.Config),'--quit-after','1800')
    if($stage.Name -ceq 'seed'){$args+=@('--new-game','"Empire Citizen"')}
    else{$args+=@('--load',('"{0}"' -f $stage.Slot))}
    $script:owned=Start-Process -FilePath $stage.Exe -WorkingDirectory $stage.Profile -ArgumentList $args -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $script:owned.ProcessorAffinity=[IntPtr]$lim
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne $lim){
        throw 'D QA process failed Idle/two-CPU restrictions.'
    }
    $until=[DateTime]::UtcNow.AddSeconds(210)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw "$($stage.Name) world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    $count=if($CohortOnly){1}elseif($PortalDiagnostic){4}else{3}
    if(!(Log "$count enabled, $count loaded, 0 problems") -or !(Log "$count code mod\(s\) enabled") -or
       !(@(Listen).Count) -or @((Listen)|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){
        throw 'Unexpected D QA mod count or loopback process identity.'
    }
    $loadedIds=if($CohortOnly){@($om.id)}else{@($ids['leb-flour-input-052-qa'],$ids['autonomy'],$om.id)}
    foreach($id in $loadedIds){
        if(!(Log ('mod\s+'+[regex]::Escape($id)+': loaded from'))){throw "Expected exact loaded module missing: $id"}
    }
    if($PortalDiagnostic -and !(Log ('mod\s+'+$portalId+': loaded from'))){throw "Exact portal observer not loaded."}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($stream)
    $null=Cmd 'speed 0'
}.OwningProcess -ne $script:owned.Id}).Count){throw 'Unexpected mod count or loopback identity.'}
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($stream)
    $null=Cmd 'speed 0'
}
function Cmd([ValidatePattern('^(speed 0|step (?:120|240|300)|quit|observe --radius 1800|order move -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|quicksave Bridge-QA-PaidCargo052-Cold)$')][string]$cmd){
    if(!$LaunchApproved -or $PrepareOnly -or !$dLabLease -or !$script:tcp){throw 'No authorized native child.'}
    if($script:current.Name -ceq 'cargo-cold' -and $cmd -notmatch '^(speed 0|step (?:120|240|300)|quit)$'){throw 'Cold commands are read-only.'}
    if($script:cut -and $cmd.StartsWith('order move')){throw 'Movement forbidden after cargo cut.'}
    if($cmd.StartsWith('quicksave')){
        if($script:current.Name -cne 'cargo-warm' -or !$script:cut -or $script:saved -or
           (Test-Path -LiteralPath (Join-Path $script:current.Profile "save\$cutSlot"))){throw 'No virgin witnessed cargo Save As.'}
        $script:saved=$true
    }
    $id="flour-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
    do{
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No response: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$utf)
        $item=$line|ConvertFrom-Json
    }until($item.id -ceq $id)
    if(!$item.ok){throw "Native D-lab command refused: $cmd"}
    return $item
}
function Stage([string]$name,[string]$slot){
    $run=Join-Path $lab "Flour052-Run-$tag-$name"
    if(Test-Path -LiteralPath $run){throw "Existing run $run"}
    $game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$client=Join-Path $run 'client'
    $null=New-Item -ItemType Directory -Path (Join-Path $game 'mods'),(Join-Path $profile 'save'),$client
    SharedDAsset data (Join-Path $game data);SharedDAsset locale (Join-Path $game locale)
    foreach($part in 'kenshi_x64.exe','currentVersion.txt','resources.cfg','steam_appid.txt'){
        Copy-Item -LiteralPath (Plain (Join-Path $sourceGame $part)).FullName -Destination $game
    }
    CopyTree $sourceClient $client
    $exe=Join-Path $client 'MeitouClient.exe'
    GameHash $exe $fp.testClient
    $mp=Join-Path $game 'mods\LEBFlourInput052QA';CopyTree $package $mp
    foreach($file in $packageHashes.Keys){GameHash (Join-Path $mp $file) $packageHashes[$file]}
    $cfg=Join-Path $run 'paid-cargo.mods.cfg'
    [IO.File]::WriteAllText($cfg,"LEBFlourInput052QA.mod"+[Environment]::NewLine,$utf)
    [pscustomobject]@{Run=$run;Name=$name;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg;Slot=(Join-Path $profile "save\$slot")}
}
function MarkJson([string]$marker){
    $rows=@(Select-String -LiteralPath $script:out -Pattern (" "+$marker+' (\{.*\})$'))
    if($rows.Count -ne 1){throw "Expected exactly one $marker"}
    $rows[0].Matches[0].Groups[1].Value|ConvertFrom-Json
}
$tag=Get-Date -Format 'yyyyMMdd-HHmmssfff'
$report=Join-Path $lab "PaidCargoCut052-Report-$tag"
$package=LabPath (Join-Path $lab 'PaidCargoCut052-Package\LEBFlourInput052QA')
$packageHashes=@{
 'LEBFlourInput052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
 'LivingEconomyBridge.NativeFlourInput052.QA.dll'='38D252301F43ED9639E94E37AB6677662DEAAC390DCD4D8C8C273FE6E2B508DD'
 'meitou.json'='BD769C0F313CDAD2C541866B64EB7B2CB33AE42F7F852B4DCB29C4DBD7FFE44A'
 'QA-PROBE-ONLY'='90A6F5F4F9395758E63C6A444E187C7089CA292D41CDC0B5284E148A1B3C59D7'
}
$all=@(Get-ChildItem -LiteralPath $package -Force)
if($all.Count -ne $packageHashes.Count -or @($all|Where-Object {$_.PSIsContainer -or !$packageHashes.ContainsKey($_.Name)}).Count){throw 'Unexpected QA package files'}
foreach($f in $all){GameHash $f.FullName $packageHashes[$f.Name]}
$fp=Get-Content -LiteralPath (LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
$null=LabPath $sourceGame;$null=LabPath $sourceClient;Tree $sourceClient
GameHash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
GameHash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
GameHash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
$archive=LabPath (Join-Path $lab 'Flour052-Run-20261228-051230656-seed\profile\save\Bridge-QA-FlourInput052')
$seed=Tree $archive -Hashes
$tree=[string[]]@(Get-ChildItem -LiteralPath $archive -Recurse -File -Force|ForEach-Object {
    $item=Plain $_.FullName
    $rel=[IO.Path]::GetRelativePath($archive,$item.FullName).Replace([IO.Path]::DirectorySeparatorChar,'/')
    "$rel|$($item.Length.ToString($inv))|$((Get-FileHash -LiteralPath $item.FullName).Hash)"
})
[Array]::Sort($tree,[StringComparer]::Ordinal)
if($seed.Quick -cne '2DB8202482059E4C2CD780F0B25AB11007869F3BA9108A9078BD40E79C99FB91' -or
   [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($utf.GetBytes([string]::Join([string][char]10,$tree)))) -cne
   'FE2A2909418413DA1902729C5763A2BB17C58219E5A2609097C10FA09F8F7C3C'){throw 'Exact geometric archive changed'}
$fed='1-zone43.11-INGAME'
$keys='PHASE','OPT','CARGO_CUT','BUY_PLAN','FED','EMPTY','SEED_SHA256','COLD_SHA256','CARGO_SHA256','OTHER_SHA256','DISK_CARGO_SHA256','COLD_PURSE'|% {"LEB052_FLOUR_INPUT_$_"}
$old=@{};foreach($k in @($keys)+@('KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_CIVIC_LAB_ROOT')){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
$dLabLease=$null
try{
    if($LaunchApproved){
        . (Join-Path (Split-Path -Parent $PSScriptRoot) 'Shared052\DLabSlot.ps1')
        $dLabLease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $dLabLease
    }
    $warm=Stage 'cargo-warm' 'Bridge-QA-FlourInput052'
    $cold=Stage 'cargo-cold' $cutSlot
    CopyTree $archive $warm.Slot
    if(!(Same $seed (Tree $warm.Slot -Hashes)) -or (Test-Path -LiteralPath $cold.Slot)){throw 'Invalid independent staging'}
    if($PrepareOnly){"PREPARED two isolated paid cargo cases; no child or shared lease: $($warm.Run), $($cold.Run)";return}
    $null=New-Item -ItemType Directory -Path $report
    $lim=[long]0
    $allowed=[long][Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$lim) -lt 2;$i++){
        $b=[long]1 -shl $i;if($b -band $allowed){$lim=$lim -bor $b}
    }
    if(!$lim){throw 'No isolated CPU mask'}
    $env:LEB052_FLOUR_INPUT_FED=$fed;$env:LEB052_FLOUR_INPUT_EMPTY='2-zone43.11-INGAME'
    $env:LEB052_FLOUR_INPUT_SEED_SHA256=$seed.Quick
    Start-Stage $warm
    $null=Advance 120
    $who=(Pos).Id
    Reach 'bridge exterior' 53483.7 -94754.414 29 10 $who 1006.8246 18
    Reach 'vendor exterior' 53084.754 -95074.84 25 10 $who 990.858 18
    Reach 'vendor interior' 53158.934 -95270.13 32 10 $who 1007.79956 12
    $paid='FLOUR_INPUT052_PAID actor=1533661-rebirth\.mod vendor=43\.11:12-Newwworld-INGAME sku=1913-gamedata\.base trip=1/5 paid=\d+ totalPaid=\d+ sellerStock=\d+->\d+ carrier=0->2 packs=2 fed=1-zone43\.11-INGAME .*oneNativeSale=True'
    $null=Wait-Mark $paid 15
    Reach 'vendor exit' 53084.754 -95074.84 27 10 $who 990.858 18
    $null=Wait-Mark 'FLOUR_INPUT052_CARGO_CUT \{' 12 120
    $null=Cmd 'speed 0'
    $cut=MarkJson 'FLOUR_INPUT052_CARGO_CUT';$settle=MarkJson 'FLOUR_INPUT052_BUY_SETTLE'
    Assert-PaidCargoCut $settle $cut @(Select-String -LiteralPath $script:out -Pattern 'FLOUR_INPUT052_PUT_BEGIN ').Count @(Select-String -LiteralPath $script:out -Pattern $paid).Count
    $at=Pos
    if($at.Id -cne $who -or "c:$($cut.actor)" -cne $who -or $cut.tick -gt $at.Tick -or $at.Tick-$cut.tick -gt 300 -or
       (Gap $at $cut.x $cut.z) -gt 3 -or [Math]::Abs($at.Y-$cut.y) -gt 3){throw 'Warm actor no longer at observed cut'}
    $script:cut=$cut
    $savedPath=Join-Path $warm.Profile "save\$cutSlot"
    $savedReply=Cmd "quicksave $cutSlot"
    if($savedReply.data.text -cne "save queued: $savedPath"){throw 'Native Save As did not acknowledge the exact owned path'}
    $until=[DateTime]::UtcNow.AddSeconds(25)
    while(!(Test-Path -LiteralPath (Join-Path $savedPath 'quick.save') -PathType Leaf)){
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Native Save As did not persist its named slot'}
        Start-Sleep -Milliseconds 250
    }
    Clean-Exit
    $written=Tree $savedPath -Hashes
    if(Test-Path -LiteralPath $cold.Slot){throw 'Cold path ceased to be virgin'}
    CopyTree $savedPath $cold.Slot
    $clone=Tree $cold.Slot -Hashes
    Assert-CargoSlot $cold.Slot (Join-Path $cold.Profile "save\$cutSlot") $clone.Quick $written.Quick
    if(!(Same $clone $written)){throw 'Cold bytes differ from Save As'}
    $env:LEB052_FLOUR_INPUT_COLD_SHA256=$written.Quick
    $env:LEB052_FLOUR_INPUT_CARGO_SHA256=$cut.cargo;$env:LEB052_FLOUR_INPUT_DISK_CARGO_SHA256=$cut.disk
    $env:LEB052_FLOUR_INPUT_OTHER_SHA256=$cut.other;$env:LEB052_FLOUR_INPUT_COLD_PURSE=[string]$cut.purse
    Start-Stage $cold
    $null=Wait-Mark 'FLOUR_INPUT052_CARGO_DISK pass=True' 10 120
    $null=Wait-Mark 'FLOUR_INPUT052_CARGO_COLD pass=True .*units=2 .*readOnly=True' 24 120
    Clean-Exit
    if(!(Same $seed (Tree $archive -Hashes)) -or !(Same $seed (Tree $warm.Slot -Hashes)) -or
       !(Same $written (Tree $savedPath -Hashes)) -or !(Same $written (Tree $cold.Slot -Hashes))){throw 'Native archive or copied slot changed'}
    @{warm=$warm.Run;cold=$cold.Run;quick=$written.Quick;paid=$cut.paid;units=2;oneSaveAs=$true;autonomousNpc=$false;unload=$false}|ConvertTo-Json|
        Set-Content -LiteralPath (Join-Path $report 'PASS.json') -Encoding utf8NoBOM
}finally{
    try{if($script:tcp){$script:tcp.Dispose()};if($dLabLease -and $script:owned){Stop-LEB052OwnedDChild $dLabLease $script:owned $script:current.Exe}}finally{
        try{foreach($k in $old.Keys){[Environment]::SetEnvironmentVariable($k,$old[$k])}}finally{if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:owned}}
    }
}
