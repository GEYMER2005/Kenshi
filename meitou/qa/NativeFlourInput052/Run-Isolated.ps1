[CmdletBinding()]
param(
    [string]$InputPackage,
    [string]$AutonomyPackage,
    [switch]$PortalDiagnostic,[string]$PortalPackage,
    [Parameter(Mandatory)][string]$ObserverManifest,
    [Parameter(Mandatory)][string]$ObserverDll,
    [ValidateRange(35000,49000)][int]$Port=38458,
    [switch]$PrepareOnly,[switch]$LaunchApproved,[switch]$UseVerifiedSeed,[switch]$NearCohortSeed,[switch]$CohortOnly,[switch]$CohortNativeDay,[switch]$SecurityScreen,[switch]$PaidNativeDayControl,[switch]$PaidNativeDayActive,[ValidateRange(1,2)][int]$CohortReports=1
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$utf=[Text.UTF8Encoding]::new($false)
$inv=[Globalization.CultureInfo]::InvariantCulture
$lab='D:\Kenshi-LEB-Test'
$sourceGame=Join-Path $lab 'game'
$sourceClient=Join-Path $lab 'client\0.52.0'
if($PrepareOnly -eq $LaunchApproved){throw 'Use exactly one of PrepareOnly or LaunchApproved.'}
if($NearCohortSeed -and ($UseVerifiedSeed -or $CohortOnly)){throw "NearCohortSeed requires a fresh paired setup, not an archived seed or census."}
if($CohortNativeDay -and !$CohortOnly){throw "CohortNativeDay requires observer-only mode."}
if($PortalDiagnostic -and (!$PortalPackage -or $CohortOnly -or $CohortNativeDay -or $NearCohortSeed)){throw "PortalDiagnostic is the fixed paid disabled-control case, not a census or seed."}
if(!$PortalDiagnostic -and $PortalPackage){throw "PortalPackage requires PortalDiagnostic."}
if($SecurityScreen -and (!$CohortNativeDay -or !$CohortOnly)){throw "SecurityScreen requires the read-only native-day cohort."}
if($PaidNativeDayControl -and ($CohortOnly -or $NearCohortSeed -or $UseVerifiedSeed -or $PortalDiagnostic)){throw "PaidNativeDayControl takes only the exact established near seed; no other mode."}
if($PaidNativeDayActive -and ($PaidNativeDayControl -or $PortalDiagnostic -or $CohortOnly -or $NearCohortSeed -or $UseVerifiedSeed)){throw "PaidNativeDayActive is one exact separate active comparison."}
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
$null=Plain $lab
$manifest=LabPath $ObserverManifest
$dll=LabPath $ObserverDll
$ids=@{}
if($CohortOnly){
    if($InputPackage -or $AutonomyPackage){throw 'CohortOnly accepts no input or Autonomy package.'}
    $expectedObserver=if($SecurityScreen){'7DF81E8158B5105637DBA02B179F14077C5CFAC4A508380F9DB8731AF04C60EC'}elseif($CohortNativeDay){'DCD143776F18F3BE7D670DCAFB5F7CAFFFA9E5EB8841187C0B021EC1E110593C'}else{'C03414F36FEBCDCE497F5E2BDFBFBE1C9BF9207F841BC9225FF8F161E378B499'}
    GameHash $dll $expectedObserver
    GameHash $manifest '1FB143DA60FA1F7EA220BE8377E9B0189BC0D9F7B3CA191418C076A1675F929B'
}else{
    if(!$InputPackage -or !$AutonomyPackage){throw 'Paid scenarios require both InputPackage and AutonomyPackage.'}
    $inputRoot=LabPath $InputPackage
    $autonomy=LabPath $AutonomyPackage
    if((Split-Path -Leaf $inputRoot) -cne 'LEBFlourInput052QA' -or (Split-Path -Leaf $autonomy) -cne 'LivingEconomyBridge'){
        throw 'Exact input and Autonomy packages required.'
    }
    if($PaidNativeDayActive){
        GameHash $dll '3FC1E3C99DD48286401A15CBC0515BA7C33B908C39E16DAEA0349B394B332DBA'
        GameHash $manifest '1FB143DA60FA1F7EA220BE8377E9B0189BC0D9F7B3CA191418C076A1675F929B'
        GameHash (Join-Path $inputRoot 'LivingEconomyBridge.NativeFlourInput052.QA.dll') '9AEBAA94D7B7EA9A026CDF27B0D1E49E2E7421EC8EA0D6167B08B084545EB81B'
        GameHash (Join-Path $autonomy 'LivingEconomyBridge.Release052.dll') 'C3D43526C5B9656832632A4BB4D98409B5C63DB71A375F68A0FC491FD9B80461'
        $controlProof=LabPath (Join-Path $lab 'Flour052-Report-20261228-055724197\CONTROL-ONLY.json')
        $controlProofHash='D0DD5D8F475AF2790625CC9E5B352167D3529E1573750B8765092499E2EB8897'
        GameHash $controlProof $controlProofHash
    }
    if($PaidNativeDayControl){
        GameHash $dll 'BCE875A102B5D09D43D7655FDEFC3E1B8A7EC2032999055CA39DA72FE7D534BB'
        GameHash $manifest '1FB143DA60FA1F7EA220BE8377E9B0189BC0D9F7B3CA191418C076A1675F929B'
        GameHash (Join-Path $inputRoot 'LivingEconomyBridge.NativeFlourInput052.QA.dll') '9AEBAA94D7B7EA9A026CDF27B0D1E49E2E7421EC8EA0D6167B08B084545EB81B'
    }
    foreach($pair in @(@($inputRoot,'leb-flour-input-052-qa'),@($autonomy,'autonomy'))){
        $p=Join-Path $pair[0] 'meitou.json';$m=Get-Content -LiteralPath (Plain $p).FullName -Raw|ConvertFrom-Json
        if($m.gameVersion -cne '0.52.0' -or ($pair[1] -cne 'autonomy' -and $m.id -cne $pair[1])){throw "Wrong package version/ID: $p"}
        $ids[$pair[1]]=[string]$m.id
        Tree $pair[0]
    }
}
if((Split-Path -Leaf $manifest) -cne 'meitou.json' -or (Split-Path -Leaf $dll) -cne 'LebNativeFlourObserver052.dll'){
    throw 'Exact read-only observer package required.'
}
$om=Get-Content -LiteralPath $manifest -Raw|ConvertFrom-Json
if($om.id -cne 'leb-native-flour-observer-052-qa' -or $om.gameVersion -cne '0.52.0' -or
   @($om.assemblies).Count -ne 1 -or $om.assemblies[0] -cne (Split-Path -Leaf $dll)){throw 'Wrong read-only observer manifest.'}
$portalId='leb-native-civic-portal-052-qa'
if($PortalDiagnostic){
    $portal=LabPath $PortalPackage
    if((Split-Path -Leaf $portal) -cne 'LEBCivicPortal052QA'){throw 'Exact isolated portal package required.'}
    function ExactPackage([string]$dir,$expected){
        $files=@(Get-ChildItem -LiteralPath $dir -Force)
        if($files.Count -ne $expected.Count -or @($files|Where-Object {$_.PSIsContainer -or !$expected.ContainsKey($_.Name)}).Count){throw "Extra or missing package files: $dir"}
        foreach($file in $files){GameHash $file.FullName $expected[$file.Name]}
    }
    ExactPackage $portal @{
        'LebNativeCivicPortal052.dll'='ABA6A04F1FA76B6A479FFD4C2F0E0D05C0D1AE3145DE2FD71F6F349250A3A073'
        'meitou.json'='27CED22E04751B76BB0970C5CC634832A88D4BEF074348E02CD3CD63DE254A93'
        'LEBCivicPortal052QA.mod'='54D092B416D7291DA685E5C9E13431448A072A633EA43397C3B7EF993D738055'
    }
    ExactPackage $inputRoot @{
        'LEBFlourInput052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
        'LivingEconomyBridge.NativeFlourInput052.QA.dll'='9AEBAA94D7B7EA9A026CDF27B0D1E49E2E7421EC8EA0D6167B08B084545EB81B'
        'QA-PROBE-ONLY'='90A6F5F4F9395758E63C6A444E187C7089CA292D41CDC0B5284E148A1B3C59D7'
        'meitou.json'='BD769C0F313CDAD2C541866B64EB7B2CB33AE42F7F852B4DCB29C4DBD7FFE44A'
    }
    ExactPackage $autonomy @{
        'LivingEconomyBridge.mod'='8E70EE2DF53F3A40D7C09DB47FCA7DD658B628CF50681C2E86DBE32C41F0840A'
        'LivingEconomyBridge.Release052.dll'='2903A19FB7FE3C41B0C0A65314F790820E5895B3DFD80CD12F3A89EB340D1982'
        'meitou.json'='8DB7A9F32E42708F5C6D2D73F936D07EACAD54981309D3EF72D4B8C5BAD86A8E'
    }
    GameHash $dll 'C03414F36FEBCDCE497F5E2BDFBFBE1C9BF9207F841BC9225FF8F161E378B499'
    GameHash $manifest '1FB143DA60FA1F7EA220BE8377E9B0189BC0D9F7B3CA191418C076A1675F929B'
}
$checkpoint=LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')
$fp=Get-Content -LiteralPath $checkpoint -Raw|ConvertFrom-Json


$tag=Get-Date -Format 'yyyyMMdd-HHmmssfff'
$report=Join-Path $lab "Flour052-Report-$tag"
New-Item -ItemType Directory -Path $report|Out-Null
$state=@{}
$process=[Diagnostics.Process]::GetCurrentProcess()
$originalAffinity=$process.ProcessorAffinity
$originalPriority=$process.PriorityClass
$allowed=[long]$originalAffinity
$lim=[long]0
for($bit=0;$bit -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$lim) -lt 2;$bit++){
    $mask=([long]1 -shl $bit)
    if($allowed -band $mask){$lim=$lim -bor $mask}
}
if($lim -eq 0){throw 'Cannot determine a test-only affinity of at most two CPUs.'}

function MinimalMod([string]$dir,[string]$name){
    $w=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $dir "$name.mod"),[IO.FileMode]::CreateNew))
    try{
        $w.Write([int]16);$w.Write([int]1)
        foreach($a in 'GEYMER2005','D-only read-only flour QA observer','',''){
            $b=$utf.GetBytes($a);$w.Write([int]$b.Length);$w.Write($b)
        }
        $w.Write([int]1);$w.Write([int]0)
    }finally{$w.Dispose()}
}
function Stage([string]$name){
    $run=Join-Path $lab "Flour052-Run-$tag-$name"
    if(Test-Path -LiteralPath $run){throw "Non-virgin D run: $run"}
    $game=Join-Path $run 'game';$profile=Join-Path $run 'profile';$client=Join-Path $run 'client'
    New-Item -ItemType Directory -Path (Join-Path $game 'mods'),(Join-Path $profile 'save'),$client|Out-Null
    SharedDAsset 'data' (Join-Path $game 'data')
    SharedDAsset 'locale' (Join-Path $game 'locale')
    Get-ChildItem -LiteralPath $sourceGame -File|Where-Object Name -Match '^(?:kenshi(?:_x64\.exe|\.cfg)|currentVersion\.txt|resources\.cfg|settings\.cfg|steam_appid\.txt|controls\.cfg)$'|
        ForEach-Object {Copy-Item -LiteralPath (Plain $_.FullName).FullName -Destination $game}
    CopyTree $sourceClient $client
    GameHash (Join-Path $game 'kenshi_x64.exe') $fp.steamExecutable
    GameHash (Join-Path $game 'data\gamedata.base') $fp.steamGameData
    $exe=Join-Path $client 'MeitouClient.exe';GameHash $exe $fp.testClient
    $modRoot=Join-Path $game 'mods'
    if(!$CohortOnly){CopyTree $inputRoot (Join-Path $modRoot 'LEBFlourInput052QA')}
    if(!$CohortOnly){CopyTree $autonomy (Join-Path $modRoot 'LivingEconomyBridge')}
    $obs=Join-Path $modRoot 'LEBNativeFlourObserver052QA'
    New-Item -ItemType Directory -Path $obs|Out-Null
    Copy-Item -LiteralPath $manifest,$dll -Destination $obs
    MinimalMod $obs 'LEBNativeFlourObserver052QA'
    $cfg=Join-Path $run 'flour.mods.cfg'
    $mods=if($CohortOnly){@('LEBNativeFlourObserver052QA.mod')}else{@('LEBFlourInput052QA.mod','LEBNativeFlourObserver052QA.mod','LivingEconomyBridge.mod')}
    if($PortalDiagnostic){
        if($name -cne "control"){throw "Portal diagnostic won't stage an active or fresh-seed case."}
        CopyTree $portal (Join-Path $modRoot "LEBCivicPortal052QA")
        $mods+=@("LEBCivicPortal052QA.mod")
    }
    [IO.File]::WriteAllLines($cfg,[string[]]@($mods),$utf)
    $civic=Join-Path $modRoot 'LivingEconomyBridge\civic-production052.json'
    if(Test-Path -LiteralPath $civic){throw 'Use an unconfigured actual Autonomy package; do not inherit another scope.'}
    [pscustomobject]@{Name=$name;Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg;Civic=$civic;
        Slot=(Join-Path $profile 'save\Bridge-QA-FlourInput052')}
}
$script:owned=$null;$script:tcp=$null;$script:seq=0
function Listen{ @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) }
function Log([string]$p){Select-String -LiteralPath $script:out -Pattern $p|Select-Object -Last 1}
function Cmd([ValidatePattern('^(speed 0|step (?:120|240|300)|quit|observe --radius 1800|order move -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|quicksave Bridge-QA-FlourInput052)$')][string]$cmd){
    if($CohortOnly -and $cmd -notmatch '^(speed 0|step (?:120|240|300)|quit)$'){throw 'CohortOnly refuses movement, save or gameplay commands.'}
    if($cmd.StartsWith('quicksave') -and $script:current.Name -cne 'seed'){throw 'Only the virgin geometric seed may be saved.'}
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
function Advance([int]$n){$null=Cmd "step $n";Start-Sleep -Milliseconds 140}
function Start-Stage($stage){
    if(!$LaunchApproved -or $PrepareOnly){throw "Native client launch forbidden without explicit LaunchApproved and PrepareOnly off."}
    Assert-LEB052DLabIdle $dLabLease
    if(@(Listen).Count){throw "D QA loopback port $Port already in use; no other processes are touched."}
    $script:current=$stage
    $env:KENSHI_PATH=$stage.Game;$env:MEITOU_DATA_DIR=$stage.Profile;$env:MEITOU_LOG_NAME="flour-$($stage.Name).log"
    $env:LEB052_FLOUR_CENSUS_ONLY=if($SecurityScreen){"exact-security-day"}elseif($CohortNativeDay){"exact-native-day"}elseif($CohortOnly){"exact-cold-cohort"}else{$null}
    $env:LEB052_FLOUR_INPUT_NEAR_COHORT=if($NearCohortSeed -and $stage.Name -ceq "seed"){"exact-sho-outdoor-54021"}else{$null}
    $env:LEB052_FLOUR_PAID_DAY=if($PaidNativeDayActive){"exact-near-active"}elseif($PaidNativeDayControl){"exact-near-disabled"}else{$null}
    $env:LEB052_FLOUR_INPUT_OPT='QA-FLOUR-PAID-WHEAT10'
    $env:LEB052_FLOUR_INPUT_PHASE=if($stage.Name -ceq 'seed'){'seed'}else{'warm'}
    $env:LEB052_FLOUR_OBSERVE=if($stage.Name -ceq 'seed'){$null}else{$stage.Name}
    $env:LEB052_CIVIC_LAB_ROOT=$lab
    $env:LEB052_FLOUR_INPUT_BUY_PLAN=if($stage.Name -ceq 'seed'){$null}else{'5x2'}
    if($CohortOnly){
        $env:LEB052_FLOUR_INPUT_OPT=$null;$env:LEB052_FLOUR_INPUT_PHASE=$null
        $env:LEB052_FLOUR_INPUT_BUY_PLAN=$null;$env:LEB052_CIVIC_LAB_ROOT=$null
        $env:LEB052_FLOUR_INPUT_SEED_SHA256=$null;$env:LEB052_FLOUR_OBSERVE='control'
    }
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
}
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
    if($bad=Log '(?:FLOUR_INPUT052_(?:SEED_)?END|FLOUR_OBS052_END) pass=False|FLOUR_OBS052_REFUSED|civic production not armed'){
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
# A completed exact native sale may stop the buyer before the path's arbitrary
# approach centre. This is a real contact witness, not waypoint arrival or an exit shortcut.
function Paid-VendorContact($p,[string]$who,[int]$trip,[long]$start,[double]$X,[double]$Z,[double]$Y){
    if(!$PortalDiagnostic -or $trip -notin 1..5 -or $p.Id -cne $who -or
       (Gap $p $X $Z) -gt 32 -or [Math]::Abs($p.Y-$Y) -gt 12){return $null}
    $paid=Log ("FLOUR_INPUT052_PAID actor=1533661-rebirth\.mod vendor=43\.11:12-Newwworld-INGAME sku=1913-gamedata\.base trip=$trip/5 paid=(\d+) totalPaid=\d+ sellerStock=(\d+)->(\d+) carrier=0->2 packs=2 fed="+[regex]::Escape($fed)+" .*oneNativeSale=True")
    $settle=Log 'FLOUR_INPUT052_BUY_SETTLE \{'
    if(!$paid -or !$settle){return $null}
    $receipt=$settle.Line.Substring($settle.Line.IndexOf('FLOUR_INPUT052_BUY_SETTLE ')+('FLOUR_INPUT052_BUY_SETTLE ').Length)|ConvertFrom-Json
    $quoted=[int]$paid.Matches[0].Groups[1].Value
    if($receipt.receiptKind -cne 'WindowBuy' -or $receipt.receiptTick -lt $start -or $receipt.receiptTick -gt $receipt.tick -or
       $receipt.Units -ne 2 -or $receipt.Price -ne $quoted -or $receipt.quotedTotal -ne $quoted -or $quoted -notin 2..80 -or
       $receipt.receipts -ne 1 -or $receipt.rawCallbacks -ne 1 -or $receipt.buyerPackQty -ne 2 -or $receipt.buyerPackStacks -ne 2 -or
       $receipt.shelfBefore -ne [int]$paid.Matches[0].Groups[2].Value -or $receipt.shelfAfter -ne [int]$paid.Matches[0].Groups[3].Value -or
       $receipt.shelfBefore-$receipt.shelfAfter -ne 2 -or
       $receipt.exactReceipt -ne $true -or $receipt.exactBuyer -ne $true -or $receipt.exactSeller -ne $true -or
       $receipt.exactStock -ne $true -or $receipt.exactPack -ne $true -or $receipt.exactVariant -ne $true -or
       $receipt.unchangedOtherPack -ne $true -or $receipt.noRetry -ne $true){return $null}
    $transit=Log 'FLOUR_INPUT052_TRANSIT \{'
    if(!$transit){return $null}
    $j=$transit.Line.Substring($transit.Line.IndexOf('FLOUR_INPUT052_TRANSIT ')+('FLOUR_INPUT052_TRANSIT ').Length)|ConvertFrom-Json
    $v=$j.facts
    if($j.trip -ne $trip -or $j.stage -ne 2 -or $j.stageTick -ne $receipt.tick -or $j.stageTick -lt $start -or $j.tick -lt $j.stageTick -or
       $p.Tick -lt $j.tick -or $p.Tick-$j.tick -gt 360 -or $v.site -cne $fed -or "c:$($v.actor)" -cne $who -or
       $v.actorInterior -cne '43.11:12-Newwworld-INGAME' -or $v.actorOutdoor -ne $false -or
       $v.onSurface -ne $true -or $v.stand -ne $true -or $v.orderQueue -ne 0 -or
       [Math]::Abs([double]$v.x-$p.X) -gt 3 -or [Math]::Abs([double]$v.y-$p.Y) -gt 3 -or [Math]::Abs([double]$v.z-$p.Z) -gt 3){
        return $null
    }
    return $j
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
$keys=@('KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_FLOUR_INPUT_NEAR_COHORT','LEB052_FLOUR_CENSUS_ONLY','LEB052_FLOUR_PAID_DAY','LEB052_CIVIC_LAB_ROOT','LEB052_FLOUR_OBSERVE','LEB052_FLOUR_INPUT_PHASE',
   'LEB052_CIVIC_PORTAL_OPT','LEB052_CIVIC_PORTAL_PRODUCER','LEB052_CIVIC_PORTAL_ACTOR','LEB052_CIVIC_PORTAL_SEED_SHA256',
   'LEB052_FLOUR_INPUT_OPT','LEB052_FLOUR_INPUT_FED','LEB052_FLOUR_INPUT_EMPTY','LEB052_FLOUR_INPUT_SEED_SHA256','LEB052_FLOUR_INPUT_BUY_PLAN')
$old=@{};foreach($k in $keys){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
$lock=[Threading.Mutex]::new($false,'Local\KenshiLEBDFlour052Exclusive')
$held=$false;$dLabLease=$null;$seedBase=$null;$cases=@()
try{
    if(!$PrepareOnly){
        . (Join-Path (Split-Path -Parent $PSScriptRoot) 'Shared052\DLabSlot.ps1')
        $dLabLease=Enter-LEB052DLabSlot $lab
        Assert-LEB052DLabIdle $dLabLease
        $status=Get-LEB052MutexAttempt $lock
        $held=$status.Acquired
        if(!$held){throw 'Another D flour QA runner owns this test lock.'}
        $process.ProcessorAffinity=[IntPtr]$lim
        $process.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    }
    GameHash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
    GameHash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
    GameHash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
    Tree (Join-Path $sourceGame 'data');Tree (Join-Path $sourceGame 'locale');Tree $sourceClient
    if($PaidNativeDayActive -or $PaidNativeDayControl -or $CohortOnly -or $PortalDiagnostic -or ($UseVerifiedSeed -and !$PrepareOnly)){
        $archive=if($CohortNativeDay -or $PortalDiagnostic -or $PaidNativeDayControl -or $PaidNativeDayActive){'Flour052-Run-20261228-051230656-seed'}else{'Flour052-Run-20261228-041244409-seed'}
        $run=Join-Path $lab $archive
        $seed=[pscustomobject]@{Slot=(Join-Path $run 'profile\save\Bridge-QA-FlourInput052')}
        $null=LabPath $seed.Slot
        $log=(LabPath (Join-Path $run 'stdout.txt'))
        if($PortalDiagnostic){
            GameHash $log "FBB0B3D2E3BCBFB95C7491B4DE16ADFF57D934D3ECB43AC14D10F66A21794DC2"
            $history=LabPath (Join-Path $lab "Flour052-Run-20261228-051230656-control\stdout.txt")
            GameHash $history "51764ACA2669D5CF1FBD1556A155BD99233D0F6FB39D20949F314B2CCBC77EF9"
            $actorMarker=Select-String -LiteralPath $history -Pattern 'FLOUR_OBS052_CANDIDATE tick=9765 id=(108\.0)(?= ) record=54021-rebirth\.mod squad=19 checkpoint=first-ten row=StayInHome .* interior=43\.11:10-Newwworld-INGAME reasons=Height, Interior writes=False'
            if(@($actorMarker).Count -ne 1 -or $actorMarker.Matches[0].Groups[1].Value -cne "108.0"){throw "Missing exact native authorized control candidate evidence."}
            $portalActor=$actorMarker.Matches[0].Groups[1].Value
        }
        $pm=Select-String -LiteralPath $log -Pattern ('FLOUR_INPUT052_SEED_END pass=True town=155-rebirth-INGAME owner=\d+ fed=([A-Za-z0-9.:-]+) empty=([A-Za-z0-9.:-]+) fedX=([-+0-9.Ee]+) fedY=([-+0-9.Ee]+) fedZ=([-+0-9.Ee]+) .* input=0/0 output=0/0 jobs=0/0 debugEmptyGeometryOnly=True noEnergy=True') |Select-Object -Last 1
        if(!$pm){throw 'Exact known virgin seed placement witness absent.'}
        $native=Tree $seed.Slot -Hashes
        $expectedQuick=if($CohortNativeDay -or $PortalDiagnostic -or $PaidNativeDayControl -or $PaidNativeDayActive){'2DB8202482059E4C2CD780F0B25AB11007869F3BA9108A9078BD40E79C99FB91'}else{'80CCE460FE3034BDDB0AD454051E72FA2CA94F0061F0551E5EB21CF6585B7ACF'}
        if($native.Quick -cne $expectedQuick){
            throw 'The verified geometric seed quick.save differs.'
        }
        $tree=[string[]]@(Get-ChildItem -LiteralPath $seed.Slot -Recurse -File -Force|ForEach-Object {
            $item=Plain $_.FullName
            $rel=[IO.Path]::GetRelativePath($seed.Slot,$item.FullName).Replace([IO.Path]::DirectorySeparatorChar,'/')
            "$rel|$($item.Length.ToString($inv))|$((Get-FileHash -LiteralPath $item.FullName).Hash)"
        })
        [Array]::Sort($tree,[StringComparer]::Ordinal)
        $aggregate=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($utf.GetBytes([string]::Join([string][char]10,$tree))))
        $expectedTree=if($CohortNativeDay -or $PortalDiagnostic -or $PaidNativeDayControl -or $PaidNativeDayActive){'FE2A2909418413DA1902729C5763A2BB17C58219E5A2609097C10FA09F8F7C3C'}else{'C29CAC03F774F655F322A36A5D86378CD2494DC30AF4DBDC20C68746F3468645'}
        if($aggregate -cne $expectedTree){throw 'Verified whole native geometric seed files differ.'}
        $seedBase=$native
    }else{
        $seed=Stage seed
        "D seed: $($seed.Run)"
        if($PrepareOnly){'PREPARED isolated D seed shell with audited lab-only asset junctions; no executable launched.';return}
        Start-Stage $seed
        $null=Pos
        $pm=Wait-Mark ('FLOUR_INPUT052_SEED_END pass=True town=155-rebirth-INGAME owner=\d+ fed=([A-Za-z0-9.:-]+) empty=([A-Za-z0-9.:-]+) fedX=([-+0-9.Ee]+) fedY=([-+0-9.Ee]+) fedZ=([-+0-9.Ee]+) .* input=0/0 output=0/0 jobs=0/0 debugEmptyGeometryOnly=True noEnergy=True') 44
        if($NearCohortSeed -and !(Log 'FLOUR_INPUT052_NEAR_COHORT .*record=54021-rebirth.mod .*noWorkerAssignment=True')){
            throw 'No exact living civilian/native route witness for fresh QA silo seed.'
        }
        if(Test-Path -LiteralPath $seed.Slot){throw 'Seed already exists.'}
        $null=Cmd 'quicksave Bridge-QA-FlourInput052'
        $until=[DateTime]::UtcNow.AddSeconds(50)
        while(!(Log 'save\s+.*Bridge-QA-FlourInput052: captured .* written in')){
            if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'No completed virgin native seed Save As.'}
            Start-Sleep -Milliseconds 250
        }
        Clean-Exit
        $seedBase=Tree $seed.Slot -Hashes
    }
    $g=$pm.Matches[0].Groups;$fed=$g[1].Value;$empty=$g[2].Value
    $siteX=[double]::Parse($g[3].Value,$inv);$siteY=[double]::Parse($g[4].Value,$inv);$siteZ=[double]::Parse($g[5].Value,$inv)
    if($fed -ceq $empty -or @($siteX,$siteY,$siteZ|Where-Object {![double]::IsFinite($_)}).Count){throw 'Invalid paired site evidence.'}
    $env:LEB052_FLOUR_INPUT_FED=$fed;$env:LEB052_FLOUR_INPUT_EMPTY=$empty
    $env:LEB052_FLOUR_INPUT_SEED_SHA256=$seedBase.Quick

    if($CohortOnly){
        $case=Stage cohort;$cases+=@($case)
        CopyTree $seed.Slot $case.Slot
        if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw 'Observer-only cold copy differs from exact archived seed.'}
        if($PrepareOnly){"PREPARED observer-only D cohort copy; no executable launched: $($case.Run)";return}
        Start-Stage $case
        $escaped=[regex]::Escape($fed)
        if($CohortNativeDay){
            $day=Wait-Mark 'FLOUR_OBS052_DAY_END observed=True .*elapsedHours=24\.[0-9]+ sampledCadenceWindows=\d+ writes=False' 320 300
            Clean-Exit
            if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw 'Read-only day census copy changed.'}
            (Select-String -LiteralPath $script:out -Pattern 'FLOUR_OBS052_WINDOW_(START|END|60|300) ').Line
            $day.Line
            "DAY CENSUS ONLY: $($case.Run); no payment/input/assignment/output evidence"
            return
        }
        $pattern="FLOUR_OBS052_COHORT tick=\d+(?: gameHours=[0-9.]+)? station=$escaped .*censusOnly=True .*writes=False"
        for($step=0;$step -le 15;$step++){
            $census=@(Select-String -LiteralPath $script:out -Pattern $pattern)
            if($census.Count -ge $CohortReports){break}
            if($step -eq 15){throw 'Timed out waiting for bounded native civilian cohort census.'}
            Advance 300
        }
        Clean-Exit
        if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw 'Read-only cohort copy changed.'}
        (Select-String -LiteralPath $script:out -Pattern 'FLOUR_OBS052_(COHORT|CANDIDATE) ').Line
        "CENSUS ONLY: $($case.Run); no payment/input/assignment/output evidence"
        return
    }

    if($PortalDiagnostic){
        if($fed -cne '1-zone43.11-INGAME' -or $empty -cne '2-zone43.11-INGAME' -or $portalActor -cne '108.0'){
            throw 'Different exact paid-control geometry or candidate.'
        }
        $env:LEB052_CIVIC_PORTAL_OPT='OBSERVE-OWNED-OPEN-PORTAL'
        $env:LEB052_CIVIC_PORTAL_PRODUCER=$fed
        $env:LEB052_CIVIC_PORTAL_ACTOR=$portalActor
        $env:LEB052_CIVIC_PORTAL_SEED_SHA256=$seedBase.Quick
    }else{
        $env:LEB052_CIVIC_PORTAL_OPT=$null
    }
    $stageNames=if($PaidNativeDayActive){@('active')}elseif($PortalDiagnostic -or $PaidNativeDayControl){@('control')}else{@('control','active')}
    foreach($name in $stageNames){
        $case=Stage $name;$cases+=@($case)
        CopyTree $seed.Slot $case.Slot
        if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw 'Full native control/active seed copies differ.'}
        $data=if($name -ceq 'active'){@{Enabled=$true;SaveFolder=$case.Slot;Towns=@('155-rebirth-INGAME');Sites=@($fed)}}else{@{Enabled=$false;SaveFolder=$case.Slot;Towns=@('155-rebirth-INGAME');Sites=@($fed)}}
        if($PaidNativeDayActive){
            if($name -cne 'active' -or $fed -cne '1-zone43.11-INGAME' -or $empty -cne '2-zone43.11-INGAME'){
                throw 'Paid active comparison scope differs from exact disabled control.'
            }
            $data.PaidFlourActiveQa=$true
            $dest=Join-Path (Split-Path -Parent $case.Civic) 'flour-control-proof.json'
            if(Test-Path -LiteralPath $dest){throw 'Required fresh control witness destination exists.'}
            Copy-Item -LiteralPath $controlProof -Destination $dest
            GameHash $dest $controlProofHash
        }
        [IO.File]::WriteAllText($case.Civic,($data|ConvertTo-Json -Compress),$utf)
        if($PrepareOnly){
            if($PaidNativeDayActive){"PREPARED exact active QA; no receipt/launch: $($case.Run)";return}
            if($PaidNativeDayControl){"PREPARED paid-day disabled copy; no executable launched: $($case.Run)";return}
            if(!$PortalDiagnostic){throw "Unexpected prepare-only paid branch; no client started."}
            "PREPARED exact virgin disabled portal control with four mods: $($case.Run)"
            return
        }
        Start-Stage $case
        if($PortalDiagnostic){$null=Wait-Mark 'CIVIC_PORTAL052 ARMED .*"readOnly":true' 1}
        $escaped=[regex]::Escape($fed);$twin=[regex]::Escape($empty)
        $null=Wait-Mark "FLOUR_INPUT052_READY town=155-rebirth-INGAME .*fed=$escaped empty=$twin input=0/0 output=0/0 jobs=0/0" 25
        $null=Wait-Mark "FLOUR_OBS052_EMPTY .*fed=$escaped empty=$twin raw=0/0 output=0/0 claims=0/0" 25
        if($name -ceq 'active'){$null=Wait-Mark 'LEB052 civic production QA: exact scope armed' 3}
        elseif(Log 'LEB052 civic production QA: exact scope armed'){throw 'Disabled Civic control was armed.'}
        $who=(Pos).Id
        $tripPrices=[Collections.Generic.List[int]]::new()
        for($trip=1;$trip -le 5;$trip++){
            Reach "trip $trip bridge exterior" 53483.7 -94754.414 29 10 $who 1006.8246 18
            Reach "trip $trip vendor exterior" 53084.754 -95074.84 25 10 $who 990.858 18
            Reach "trip $trip vendor interior" 53158.934 -95270.13 24 10 $who 1007.79956 12 -PaidContactTrip $trip
            $paid=Wait-Mark "FLOUR_INPUT052_PAID actor=1533661-rebirth\.mod vendor=43\.11:12-Newwworld-INGAME sku=1913-gamedata\.base trip=$trip/5 paid=(\d+) totalPaid=(\d+) sellerStock=\d+->\d+ carrier=0->2 packs=2 fed=$escaped .*oneNativeSale=True" 15
            $q=[int]$paid.Matches[0].Groups[1].Value
            $nativeTotal=[int]$paid.Matches[0].Groups[2].Value
            if($q -lt 2 -or $q -gt 80 -or ($q % 2) -or ($trip -gt 1 -and $q -ne $tripPrices[0]) -or $nativeTotal -ne $q*$trip){
                throw 'Trip quote or cumulative actual paid price differs.'
            }
            $tripPrices.Add($q)
            Reach "trip $trip vendor exit" 53084.754 -95074.84 27 10 $who 990.858 18
            Reach "trip $trip bridge return" 53483.7 -94754.414 30 10 $who 1006.8246 18
            Reach "trip $trip exact silo approach" ($siteX+26) $siteZ 15 11 $who $siteY 10
            $cumulative=2*$trip
            try{
                $null=Wait-Mark "FLOUR_INPUT052_TRIP_END trip=$trip/5 exactPaid=2 carrier=2->0 siloInput=$cumulative twinInput=0 totalPaid=$nativeTotal noRetry=True" 18
            }catch{
                $diag=Select-String -LiteralPath $script:out -Pattern ('FLOUR_INPUT052_TRANSIT .*"trip":'+$trip+',|FLOUR_INPUT052_PUT_BEGIN trip='+$trip+'/5 ')|Select-Object -Last 3
                foreach($d in $diag){Write-Warning $d.Line}
                throw
            }
        }
        $price=[int]($tripPrices|Measure-Object -Sum).Sum
        if($name -ceq 'control'){$controlPrice=$price}
        elseif($PaidNativeDayActive){if($price -ne 400 -or @($tripPrices|Where-Object {$_ -ne 80}).Count){throw "Fresh paid prices differ from exact screened control."}}
        elseif($price -ne $controlPrice){throw 'Actual paid totals differ between paired same-seed branches.'}
        $inputHit=Wait-Mark "FLOUR_INPUT052_END pass=True town=155-rebirth-INGAME actor=1533661-rebirth\.mod fed=$escaped empty=$twin sku=1913-gamedata\.base paid=$price carrier=10->0 siloInput=0->10 twinInput=0 claimsBefore=0 outputBefore=0 nativePuts=10 trips=5 guardsIntact=True noDebugSupply=True noWorkerAssignment=True" 18
        $inputObserved=Wait-Mark 'FLOUR_OBS052_INPUT tick=(\d+) raw=10/0 claims=0/0' 3
        if($PaidNativeDayActive){
            if(Log 'FLOUR_OBS052_ASSIGN|FLOUR_OBS052_OUTPUT|civic production QA: native job assigned|paid flour receipt accepted'){
                throw 'Active assignment or receipt preceded independently verified paid ten.'
            }
            $tk=[long]$inputObserved.Matches[0].Groups[1].Value
            if($tk -lt 1 -or $tk -gt 20000){throw 'Observer input frame outside paid comparison bound.'}
            $ack=Join-Path (Split-Path -Parent $case.Civic) 'flour-active-paid.ack'
            if((Test-Path -LiteralPath $ack) -or (Test-Path -LiteralPath "$ack.new")){throw 'The one paid release marker already exists.'}
            [IO.File]::WriteAllLines("$ack.new",[string[]]@('LEB052-QA-FLOUR-PAID-V1',$seedBase.Quick,$controlProofHash,$fed,$empty,'400',$tk.ToString($inv)),$utf)
            [IO.File]::Move("$ack.new",$ack)
            $receiptGate=Wait-Mark "paid flour receipt accepted; fed=$escaped; cost=400; input=10; observerTick=$tk; tick=\d+" 4 120
        }
        if($PortalDiagnostic){
            $safeActor=[regex]::Escape($portalActor)
            $same=Log "FLOUR_OBS052_CANDIDATE tick=\d+ id=$safeActor record=54021-rebirth.mod squad=19 checkpoint=first-ten row=StayInHome .* interior=43.11:10-Newwworld-INGAME reasons=Height, Interior writes=False"
            if(!$same){throw 'Exact previously observed native actor/home/work blockers not reproduced at fully paid TEN; no replacement worker or scope override.'}
            $portalTerminal=Wait-Mark 'CIVIC_PORTAL052 (?:STOP|NATURAL_ARRIVAL) ' 55 300
            if(Log 'FLOUR_OBS052_ASSIGN|FLOUR_OBS052_OUTPUT|LEB052 civic production QA: exact scope armed'){throw 'Unexpected active Civic work during portal control.'}
            @(Select-String -LiteralPath $script:out -Pattern 'CIVIC_PORTAL052 (?:REQUEST|PATH|WAIT|EXIT|STOP|NATURAL_ARRIVAL) ' | ForEach-Object Line) |
                Set-Content -LiteralPath (Join-Path $report 'portal.log') -Encoding utf8NoBOM
            @{phase='disabled paid portal diagnostic';seedSha256=$seedBase.Quick;fed=$fed;empty=$empty;witnessedCandidate=$same.Line;
                actualPaidTotal=$price;ten=$inputHit.Line;portalTerminal=$portalTerminal.Line;assignment=$false;procurement=$false} |
                ConvertTo-Json | Set-Content -LiteralPath (Join-Path $report 'PORTAL.json') -Encoding utf8NoBOM
            Clean-Exit
            if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw 'Portal diagnostic changed its exact copied seed.'}
            "PORTAL DIAGNOSTIC ONLY: $report";$portalTerminal.Line
            return
        }
        $holdSteps=if($PaidNativeDayActive){420}elseif($PaidNativeDayControl){300}else{170}
        $terminal=Wait-Mark "FLOUR_OBS052_END pass=True mode=$name .*fed=$escaped empty=$twin" $holdSteps 300
        if($PaidNativeDayControl){
            $day=Log 'FLOUR_OBS052_DAY_END observed=True .*elapsedHours=24\.[0-9]+ sampledCadenceWindows=[1-9][0-9]* writes=False'
            $windows=@(Select-String -LiteralPath $script:out -Pattern 'FLOUR_OBS052_WINDOW_300 tick=\d+ startTick=\d+ gameHours=[0-9.]+ actor=[0-9.]+ samplesOnly=True writes=False')
            if(!$day -or !$windows.Count -or (Log 'FLOUR_OBS052_ASSIGN|FLOUR_OBS052_OUTPUT|civic production QA: exact scope armed|civic production QA: native job assigned')){
                throw 'No exact paid disabled native day, or assignment/output/arming detected.'
            }
            Clean-Exit
            if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw 'Paid disabled copy altered its loaded slot.'}
            @{phase='disabled-paid-day';virginSha=$seedBase.Quick;fed=$fed;empty=$empty;sku='1913-gamedata.base';count=10;
                actualPaidTotal=$price;tripPrices=@($tripPrices);nativeHandoff=$inputHit.Line;observerInput=$inputObserved.Line;
                day=$day.Line;windows=@($windows.Line);terminal=$terminal.Line;assignments=0;output=0;activeProof=$false;coldReuse=$false;
                controlLog=$script:out;commandPulseSha256=(Get-FileHash -LiteralPath $script:responses -Algorithm SHA256).Hash}|
                ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $report 'CONTROL-ONLY.json') -Encoding utf8NoBOM
            "PAID DISABLED CONTROL ONLY: $report";return
        }
        $jobs=@(Select-String -LiteralPath $script:out -Pattern "LEB052 civic production QA: native job assigned in town=155-rebirth-INGAME; station=$escaped; worker=([0-9.]+); tick=([0-9]+)")
        if($name -ceq 'active'){
            $claim=Log "FLOUR_OBS052_ASSIGN .*fed=$escaped actor=([0-9.]+)"
            if($jobs.Count -ne 1 -or !$claim -or $jobs[0].Matches[0].Groups[1].Value -cne $claim.Matches[0].Groups[1].Value -or
               !(Log "FLOUR_OBS052_OUTPUT .*fed=$escaped .* flour=1 sku=1932-gamedata\.base controlFlour=0")){
                throw 'No exact one-time assignment by the real active engine matched to actual native flour.'
            }
            if($PaidNativeDayActive){
                $worker=[regex]::Escape($claim.Matches[0].Groups[1].Value)
                $screened=Log "screened paid civilian; station=$escaped; worker=$worker; class=Civilian; tick=\d+; gameHours=[0-9.]+"
                if(!$screened){throw 'No matching authored, screened actual native civilian claim.'}
                Clean-Exit
                if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw 'Paid active copy altered its loaded slot.'}
                @{phase='active-paid-day';controlProofSha256=$controlProofHash;virginSha=$seedBase.Quick;fed=$fed;empty=$empty;
                    qaPaid=$price;tripPrices=@($tripPrices);handoff=$inputHit.Line;input=$inputObserved.Line;receiptGate=$receiptGate.Line;
                    actualNativeClaim=$jobs[0].Line;screenedWorker=$screened.Line;observerClaim=$claim.Line;terminal=$terminal.Line;
                    actualFlour=1;twinFlour=0;coldReuse=$false;autonomousProcurement=$false;controlLog=$script:out}|
                    ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $report 'ACTIVE-PAID-DAY.json') -Encoding utf8NoBOM
                "VERIFIED WARM PAID FLOUR COMPARISON: $report";return
            }
        }elseif($jobs.Count -or (Log 'FLOUR_OBS052_ASSIGN|FLOUR_OBS052_OUTPUT')){
            throw 'Unexpected work or output in the disabled control.'
        }
        @{phase=$name;seedSha256=$seedBase.Quick;lastPaid=$paid.Line;tripPrices=@($tripPrices);actualPaidTotal=$price;handoff=$inputHit.Line;observerInput=$inputObserved.Line;terminal=$terminal.Line}|
            ConvertTo-Json|Set-Content -LiteralPath (Join-Path $report "$name.json") -Encoding utf8NoBOM
        Clean-Exit
        if(!(Same $seedBase (Tree $case.Slot -Hashes))){throw "$name unexpectedly changed its exact loaded seed."}
    }
    if(!(Same $seedBase (Tree $seed.Slot -Hashes))){throw 'Original D QA seed changed.'}
    @{fed=$fed;empty=$empty;seedSha256=$seedBase.Quick;control=$true;actualCivicFlour=$true;noAutonomousProcurementClaim=$true;coldOutputUnproved=$true}|
        ConvertTo-Json|Set-Content -LiteralPath (Join-Path $report 'PASS.json') -Encoding utf8NoBOM
    "PASS same native paid seed disabled/control and active flour: $report"
}finally{
    try{
        try{if($script:tcp){$script:tcp.Dispose()}}finally{
            if($dLabLease){Stop-LEB052OwnedDChild $dLabLease $script:owned $script:current.Exe}
        }
        if($seedBase -and !(Same $seedBase (Tree $seed.Slot -Hashes))){throw 'Original native D test seed changed.'}
        foreach($case in $cases){
            if($seedBase -and (Test-Path -LiteralPath (Join-Path $case.Slot 'quick.save')) -and !(Same $seedBase (Tree $case.Slot -Hashes))){
                throw "A warm control copy unexpectedly changed: $($case.Name)"
            }
        }
    }finally{
        try{
            foreach($k in $old.Keys){[Environment]::SetEnvironmentVariable($k,$old[$k])}
            if($held){$process.ProcessorAffinity=$originalAffinity;$process.PriorityClass=$originalPriority}
        }finally{
            try{if($held){$lock.ReleaseMutex()}}finally{
                $lock.Dispose()
                if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:owned}
            }
        }
    }
}
