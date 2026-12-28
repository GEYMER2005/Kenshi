[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedSourceGame,
    [Parameter(Mandatory)][string]$DataPackage,
    [Parameter(Mandatory)][string]$CargoPackage,
    [ValidateRange(35000,49000)][int]$Port=38457,
    [switch]$PrepareOnly,[switch]$LaunchApproved
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$utf=[Text.UTF8Encoding]::new($false)
$inv=[Globalization.CultureInfo]::InvariantCulture
if($PrepareOnly -eq $LaunchApproved){throw 'Use exactly one of -PrepareOnly or -LaunchApproved (exclusive QA slot).'}
$local=(Resolve-Path -LiteralPath $env:LOCALAPPDATA).Path
$canonicalTemplate=(Resolve-Path -LiteralPath (Join-Path $local 'Kenshi-LEB-052-QA\qa052\game')).Path
$template=(Resolve-Path -LiteralPath $IsolatedSourceGame).Path
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
if($template -ine $canonicalTemplate -or $client -ine (Join-Path $local 'Meitou\versions\0.52.0') -or
   !(Test-Path -LiteralPath (Join-Path $template 'data\gamedata.base') -PathType Leaf)){
    throw 'Only the established independent qa052 game template with exact local Meitou 0.52.0 is allowed.'
}

function Plain([string]$Path) {
    $item=Get-Item -LiteralPath $Path -Force
    if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected QA path: $Path"}
    $item
}
function Footprint([string]$Root) {
    $pending=[Collections.Generic.Queue[string]]::new()
    $pending.Enqueue($Root);$rows=[Collections.Generic.List[string]]::new()
    $dirs=[Collections.Generic.List[string]]::new()
    while($pending.Count){
        $d=Plain ($pending.Dequeue())
        if(!$d.PSIsContainer){throw "Expected ordinary directory: $d"}
        foreach($item in Get-ChildItem -LiteralPath $d.FullName -Force){
            $f=Plain $item.FullName
            $rel=[IO.Path]::GetRelativePath($Root,$f.FullName).Replace([IO.Path]::DirectorySeparatorChar,'/')
            if($rel.Contains('|') -or $rel.Contains("`n")){throw 'Unsafe native QA slot file name.'}
            if($f.PSIsContainer){$pending.Enqueue($f.FullName);$dirs.Add($rel);continue}
            if($rows.Count -ge 256){throw 'Unbounded QA slot tree.'}
            $h=(Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
            $rows.Add("$rel|$($f.Length.ToString($inv))|$h")
        }
    }
    $lines=$rows.ToArray();[Array]::Sort($lines,[StringComparer]::Ordinal)
    $dlines=$dirs.ToArray();[Array]::Sort($dlines,[StringComparer]::Ordinal)
    $blob=[string]::Join("`n",$lines)
    [pscustomobject]@{
        manifest=$blob;dirs=[string]::Join("`n",$dlines);files=$lines.Count
        digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($utf.GetBytes($blob)))
        quick=(Get-FileHash -LiteralPath (Plain (Join-Path $Root 'quick.save')).FullName -Algorithm SHA256).Hash
    }
}
function Same-Tree($A,$B){
    $A.digest -ceq $B.digest -and $A.manifest -ceq $B.manifest -and $A.dirs -ceq $B.dirs -and $A.quick -ceq $B.quick
}
$donor=$local
foreach($part in 'Kenshi-DepotAnnex052-Run-20261228-034331741','profile','save','Bridge-QA-DepotAnnex052'){
    $donor=Join-Path $donor $part
    if(!(Plain $donor).PSIsContainer){throw 'Exact annex donor path is invalid.'}
}
$baseline=Footprint $donor
if($baseline.files -ne 41 -or $baseline.quick -cne '7D3241739AB1B5B9D897F79ACC62AEF02D892FCEDB4CFEAA62C874C195C5A304' -or
   $baseline.digest -cne 'D76BDC1C7F85A8763347B9442F5E256F9FABA601B7CFCADFBAC6760AA9267C2B'){
    throw 'Donor bytes differ from the actual V3 empty/contact acceptance.'
}
$run=Join-Path $local ('Kenshi-DepotAnnexCargo052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
if(Test-Path -LiteralPath $run){throw 'QA run must be new.'}
$game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$runClient=Join-Path $run 'client'
$warmSlot=Join-Path $profile 'save\Bridge-QA-AnnexCargo052-Warm'
$coldSlot=Join-Path $profile 'save\Bridge-QA-AnnexCargo052-Cold'
New-Item -ItemType Directory -Path (Join-Path $game 'mods'),(Join-Path $profile 'save'),$runClient|Out-Null
"QA root: $run"
Copy-Item -LiteralPath $donor -Destination $warmSlot -Recurse -Force
if(!(Same-Tree $baseline (Footprint $warmSlot))){throw 'Full native donor copy does not match.'}

foreach($folder in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $template $folder) -Force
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
}|Copy-Item -Destination $runClient -Recurse
$exe=Join-Path $runClient 'MeitouClient.exe'
$null=Plain $exe

function Stage([string]$Path,[string]$Name,[string]$PackagePrefix,[string[]]$Expected) {
    $p=(Resolve-Path -LiteralPath $Path).Path
    $parent=Split-Path -Parent $p
    if((Split-Path -Leaf $p) -cne $Name -or (Split-Path -Parent $parent) -ine $local -or
       (Split-Path -Leaf $parent) -cnotlike "$PackagePrefix*"){throw "Wrong package: $Name"}
    $null=Plain $parent
    $queue=[Collections.Generic.Queue[string]]::new();$queue.Enqueue($p)
    $files=@()
    while($queue.Count){
        $d=Plain ($queue.Dequeue())
        foreach($item in Get-ChildItem -LiteralPath $d.FullName -Force){
            $i=Plain $item.FullName
            if($i.PSIsContainer){$queue.Enqueue($i.FullName);continue}
            $files+=[IO.Path]::GetRelativePath($p,$i.FullName).Replace([IO.Path]::DirectorySeparatorChar,'/')
        }
    }
    if($files.Count -ne $Expected.Count -or @($files|Where-Object {$_ -cnotin $Expected}).Count){
        throw "Unexpected file layout of $Name"
    }
    Copy-Item -LiteralPath $p -Destination (Join-Path $game 'mods') -Recurse
}
$dataName='LEBAuthoredDepot052QA';$codeName='LEBDepotAnnexCargo052QA'
Stage $DataPackage $dataName 'Kenshi-AuthoredDepot052-Package-' @(
    "$dataName.mod",'leveldata/interiors.level','leveldata/zone.44.11.zone','leveldata/leveldata.level')
Stage $CargoPackage $codeName 'Kenshi-DepotAnnexCargo052-Package-' @(
    "$codeName.mod",'QA-PROBE-ONLY','meitou.json','LivingEconomyBridge.NativeDepotAnnexCargo052.QA.dll')
$config=Join-Path $run 'annex-cargo.mods.cfg'
[IO.File]::WriteAllLines($config,[string[]]@("$dataName.mod","$codeName.mod"),$utf)
if($PrepareOnly){
    if(!(Same-Tree $baseline (Footprint $donor))){throw 'Donor changed during staging.'}
    'PREPARED; never launched a game, moved actors or wrote a native save.'
    return
}

function PortListener { @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) }
function Log([string]$pattern){Select-String -LiteralPath $script:out -Pattern $pattern|Select-Object -Last 1}
function Ask([ValidatePattern('^(speed 0|step (?:60|120|240)|quit|observe --radius 1800|order move -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|quicksave Bridge-QA-AnnexCargo052-Cold)$')][string]$cmd){
    if($script:stage -ceq 'cold' -and $cmd -cnotmatch '^(speed 0|step (?:60|120|240)|quit|observe --radius 1800)$'){throw 'Cold commands must remain read-only.'}
    $id="annex-cargo-"+(++$script:seq)
    $script:writer.WriteLine("$id $cmd")
    do{
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No QA control reply: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$utf)
        $answer=$line|ConvertFrom-Json
    }until($answer.id -ceq $id)
    if(!$answer.ok){throw "Native QA control refused $cmd"}
    return $answer
}
function Advance([int]$n){$null=Ask "step $n";Start-Sleep -Milliseconds 160}
function Start-Stage([string]$stage,[string]$slot){
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){
        throw 'Game/QA client slot occupied; no user process will be stopped.'
    }
    if(@(PortListener).Count -ne 0){throw 'QA control port is already in use.'}
    $script:stage=$stage
    $env:LEB052_ANNEX_CARGO_PHASE=$stage
    $env:MEITOU_LOG_NAME="annex-cargo-$stage.log"
    $script:out=Join-Path $run "$stage.out.txt";$err=Join-Path $run "$stage.err.txt"
    $script:responses=Join-Path $run "$stage.control.jsonl"
    $args=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $config),'--quit-after','240','--load',('"{0}"' -f $slot))
    $script:proc=Start-Process -FilePath $exe -WorkingDirectory $profile -ArgumentList $args -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    try{$script:proc.PriorityClass='BelowNormal'}catch{}
    $deadline=[DateTime]::UtcNow.AddSeconds(115)
    do{
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "$stage world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    if(!(Log '2 enabled, 2 loaded, 0 problems') -or !(Log 'mod\s+leb-depot-annex-cargo-052-qa: loaded from') -or
       !(Log '1 code mod\(s\) enabled')){throw "$stage used an unexpected mod set."}
    $owners=@(PortListener)
    if($owners.Count -eq 0 -or @($owners|Where-Object {$_.OwningProcess -ne $script:proc.Id}).Count){
        throw 'Control listener is not owned by the exact copied QA client.'
    }
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=20000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($stream)
    $null=Ask 'speed 0'
}
function Close-Clean {
    try{$null=Ask 'quit'}catch{if(!$script:proc.HasExited -and !$script:proc.WaitForExit(3000)){throw}}
    if(!$script:proc.WaitForExit(30000) -or $script:proc.ExitCode -ne 0){throw "$script:stage did not exit cleanly."}
    $script:tcp.Dispose();$script:tcp=$null;$script:proc=$null
}
function Pos {
    $o=(Ask 'observe --radius 1800').data
    $rows=@($o.squad)
    if($o.squadCount -ne 1 -or $rows.Count -ne 1 -or !$rows[0].selected -or
       $rows[0].id -cnotmatch '^c:[0-9]+\.[0-9]+$' -or @($rows[0].position).Count -ne 3){throw 'Expected one selected native QA actor.'}
    $v=@($rows[0].position|ForEach-Object {[double]$_})
    if(@($v|Where-Object {![double]::IsFinite($_)}).Count){throw 'Invalid native position.'}
    [pscustomobject]@{Id=[string]$rows[0].id;X=$v[0];Y=$v[1];Z=$v[2];Tick=[long]$o.tick}
}
function Gap($pos,[double]$X,[double]$Z){
    [Math]::Sqrt([Math]::Pow($pos.X-$X,2)+[Math]::Pow($pos.Z-$Z,2))
}
function Reach([string]$label,[double]$x,[double]$z,[double]$radius,[int]$steps,[string]$expectedId,[double]$expectedY=0,[double]$heightSpread=0) {
    $before=Pos
    if($before.Id -cne $expectedId){throw 'Native QA observer changed before authorized player movement.'}
    $cmd="order move $($x.ToString('0.###',$inv)) $($z.ToString('0.###',$inv))"
    if((Gap $before $x $z) -gt $radius -or ($heightSpread -gt 0 -and [Math]::Abs($before.Y-$expectedY) -gt $heightSpread)){
        $ack=Ask $cmd
        if($ack.data.text -cnotmatch 'move issued to 1'){throw "Unverified selection for $label"}
    }
    $last=$before
    for($i=0;$i -lt $steps;$i++){
        if($bad=Log 'ANNEX_CARGO052_END phase=warm pass=False'){throw $bad.Line}
        Advance 240
        $last=Pos
        if($last.Id -cne $expectedId){throw "Native QA observer changed during $label."}
        if((Gap $last $x $z) -le $radius -and ($heightSpread -eq 0 -or [Math]::Abs($last.Y-$expectedY) -le $heightSpread)){
            @{segment=$label;from=@($before.X,$before.Y,$before.Z);goal=@($x,$z);actual=@($last.X,$last.Y,$last.Z);tick=$last.Tick;movement='ordinary selected player order'}|
                ConvertTo-Json -Compress|Add-Content -LiteralPath (Join-Path $run 'arrivals.jsonl') -Encoding utf8NoBOM
            return
        }
        $noPath=Log 'dropped its move at tick (\d+): no path found'
        if($noPath -and [long]$noPath.Matches[0].Groups[1].Value -ge $before.Tick){
            throw "Ordinary route rejected at segment $label; actual XYZ $($last.X),$($last.Y),$($last.Z); $($noPath.Line)"
        }
    }
    throw "No bounded ordinary arrival: segment $label, goal XZ $x,$z, actual XYZ $($last.X),$($last.Y),$($last.Z)."
}
function Await([string]$pattern,[int]$steps) {
    for($i=0;$i -le $steps;$i++){
        if($bad=Log "ANNEX_CARGO052_END phase=$script:stage pass=False"){throw $bad.Line}
        if($marker=Log $pattern){return $marker}
        if($i -lt $steps){Advance 120}
    }
    throw "No bounded native marker in $script:stage : $pattern"
}

$old=@{}; foreach($key in 'KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_ANNEX_CARGO_PERMIT',
    'LEB052_ANNEX_CARGO_PHASE','LEB052_ANNEX_CARGO_ACTOR','LEB052_ANNEX_CARGO_SKU','LEB052_ANNEX_CARGO_VENDOR',
    'LEB052_ANNEX_CARGO_ROW_SHA256','LEB052_ANNEX_CARGO_BUYER_CATS'){$old[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:tcp=$null;$script:proc=$null;$script:seq=0;$coldBefore=$null
try{
    $env:KENSHI_PATH=$game;$env:MEITOU_DATA_DIR=$profile
    $env:LEB052_ANNEX_CARGO_PERMIT='QA-ANNEX-18205206-WHEAT-ONE'
    $env:LEB052_ANNEX_CARGO_ACTOR='1533661-rebirth.mod'
    $env:LEB052_ANNEX_CARGO_SKU='1913-gamedata.base'
    $env:LEB052_ANNEX_CARGO_VENDOR='43.11:12-Newwworld-INGAME'
    $env:LEB052_ANNEX_CARGO_ROW_SHA256=$null;$env:LEB052_ANNEX_CARGO_BUYER_CATS=$null
    Start-Stage warm $warmSlot
    $null=Await 'ANNEX_CARGO052_BOOT .*emptyNative=True exactDonor=True permit=QA-ANNEX-18205206-WHEAT-ONE' 24
    $p=Pos
    if((Gap $p 55400 -94710) -gt 30 -or [Math]::Abs($p.Y-993.46674) -gt 12){throw 'Exact exterior QA actor anchor was not preserved.'}
    # Intervening east-field coordinates are hypotheses, not claimed native paths.
    # Only bounded actual ordinary arrivals receive an arrival record.
    Reach 'annex-exterior-to-east-field' 55000 -94700 34 8 $p.Id
    Reach 'east-field-to-inner-road' 54150 -94740 35 15 $p.Id
    Reach 'inner-road-to-attested-bridge' 53483.7 -94754.414 30 12 $p.Id 1006.8246 18
    Reach 'bridge-to-vendor-exterior' 53084.754 -95074.84 25 9 $p.Id 990.858 18
    Reach 'vendor-exterior-to-interior-contact' 53158.934 -95270.13 24 9 $p.Id 1007.79956 12
    $buy=Await 'ANNEX_CARGO052_BUY actor=1533661-rebirth\.mod sku=1913-gamedata\.base vendor=43\.11:12-Newwworld-INGAME paid=(?:[1-9]|[1-3][0-9]|40) .*carrier=0->1 .*playerQaOnly=True' 12
    $null=Await 'ANNEX_CARGO052_ROUTE fixture=44\.11:18205201-LEBAuthoredDepot052QA-INGAME/0 ' 2
    Reach 'vendor-contact-to-exterior' 53084.754 -95074.84 27 9 $p.Id 990.858 18
    Reach 'vendor-exterior-to-bridge' 53483.7 -94754.414 30 9 $p.Id 1006.8246 18
    Reach 'bridge-to-inner-road' 54150 -94740 35 12 $p.Id
    Reach 'inner-road-to-east-field' 55000 -94700 34 15 $p.Id
    Reach 'east-field-to-annex-exterior' 55383.7 -94834.414 23 8 $p.Id 988.8585 14
    Reach 'annex-exterior-to-interior-contact' 55381.297 -94973.37 19 9 $p.Id 993.56323 10
    $warm=Await ('ANNEX_CARGO052_END phase=warm pass=True actor=1533661-rebirth\.mod sku=1913-gamedata\.base fixture=44\.11:18205201-LEBAuthoredDepot052QA-INGAME/0 carrier=1->0 depot=0->1 buyerCats=(\d+) sellerCats=\d+ rowSha256=([A-F0-9]{64}) noMoneyOnDeposit=True oneNativePut=True playerQaOnly=True routeUnproved=True\s*$') 12
    if(Test-Path -LiteralPath $coldSlot){throw 'Exact cold output slot already exists.'}
    $env:LEB052_ANNEX_CARGO_BUYER_CATS=$warm.Matches[0].Groups[1].Value
    $env:LEB052_ANNEX_CARGO_ROW_SHA256=$warm.Matches[0].Groups[2].Value
    $null=Ask 'quicksave Bridge-QA-AnnexCargo052-Cold'
    $deadline=[DateTime]::UtcNow.AddSeconds(36)
    while(!(Log 'save\s+.*Bridge-QA-AnnexCargo052-Cold: captured .* written in')){
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'No completed native Save As.'}
        Start-Sleep -Milliseconds 250
    }
    Close-Clean
    $coldBefore=Footprint $coldSlot
    Start-Stage cold $coldSlot
    $cold=Await ('ANNEX_CARGO052_END phase=cold pass=True actor=1533661-rebirth\.mod sku=1913-gamedata\.base fixture=44\.11:18205201-LEBAuthoredDepot052QA-INGAME/0 disk=1 live=1 carrier=0 rowSha256='+$env:LEB052_ANNEX_CARGO_ROW_SHA256+' buyerCats='+$env:LEB052_ANNEX_CARGO_BUYER_CATS+' noReplay=True readOnly=True\s*$') 24
    Close-Clean
}finally{
    try{
        if($script:tcp){$script:tcp.Dispose()}
        if($script:proc -and !$script:proc.HasExited){
            $live=Get-Process -Id $script:proc.Id -ErrorAction SilentlyContinue
            if($live -and $live.Path -ieq $exe){Stop-Process -Id $live.Id;$null=$script:proc.WaitForExit(5000)}
        }
    }finally{
        foreach($key in $old.Keys){[Environment]::SetEnvironmentVariable($key,$old[$key])}
        if(!(Same-Tree $baseline (Footprint $donor)) -or !(Same-Tree $baseline (Footprint $warmSlot))){
            throw 'The verified donor or cloned warm slot changed unexpectedly.'
        }
        if($coldBefore -and !(Same-Tree $coldBefore (Footprint $coldSlot))){throw 'Cold validation changed the exact native slot.'}
    }
}
@{warm=$warm.Line;cold=$cold.Line;purchase=$buy.Line;coldSaveSha256=$coldBefore.quick;
  donorSha256=$baseline.quick;nativeCustody=$true;ordinaryPlayerOrdersOnly=$true;autonomousRoute=$false}|
    ConvertTo-Json|Set-Content -LiteralPath (Join-Path $run 'PASS.json') -Encoding utf8NoBOM
"PASS one paid native wheat depot custody across cold load (player QA only): $run"
