param([switch]$PrepareOnly,[switch]$LaunchApproved,[ValidateRange(35000,49000)][int]$Port=38460)
$ErrorActionPreference='Stop'
if($PrepareOnly -eq $LaunchApproved){throw 'Use either PrepareOnly or LaunchApproved.'}
$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$utf=[Text.UTF8Encoding]::new($false)
$script:owned=$null;$script:tcp=$null;$script:seq=0;$script:saved=$false;$script:cut=$null;$script:current=$null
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
function Clean-Exit {
    try{$null=Cmd 'quit'}catch{if(!$script:owned.HasExited -and !$script:owned.WaitForExit(3000)){throw}}
    if(!$script:owned.WaitForExit(30000) -or $script:owned.ExitCode -ne 0){throw 'Exact isolated test did not exit cleanly.'}
    $script:tcp.Dispose();$script:tcp=$null;$script:owned=$null
}
function Start-Stage($stage){
    if(!$LaunchApproved -or $PrepareOnly -or !$dLabLease){throw 'Native client launch forbidden without exact D lease and explicit live approval.'}
    if($stage.Name -cne 'annex' -or !(Test-Path -LiteralPath (Join-Path $stage.Slot 'quick.save') -PathType Leaf)){
        throw 'Exact native load-only stage required.'
    }
    Assert-LEB052DLabIdle $dLabLease
    if(@(Listen).Count){throw "D QA loopback port $Port already in use."}
    $script:current=$stage
    $env:KENSHI_PATH=$stage.Game;$env:MEITOU_DATA_DIR=$stage.Profile;$env:MEITOU_LOG_NAME="npc-freight-$($stage.Name).log"
    $env:LEB052_NPC_COLD_OPT='EXACT-QA-NPC-RUM-TWO-READ-ONLY'
    $env:LEB052_NPC_COLD_PHASE=$stage.Name
    $script:out=Join-Path $stage.Run 'stdout.txt';$err=Join-Path $stage.Run 'stderr.txt'
    $script:responses=Join-Path $stage.Run 'control.jsonl'
    $args=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $stage.Config),'--quit-after','1800','--load',('"{0}"' -f $stage.Slot))
    $script:owned=Start-Process -FilePath $stage.Exe -WorkingDirectory $stage.Profile -ArgumentList $args -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $script:owned.ProcessorAffinity=[IntPtr]$lim
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
       [long]$script:owned.ProcessorAffinity -ne $lim){throw 'D QA process failed Idle/two-CPU restrictions.'}
    $until=[DateTime]::UtcNow.AddSeconds(360)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw "$($stage.Name) world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    $ports=@(Listen)
    if(!(Log '2 enabled, 2 loaded, 0 problems') -or !(Log '1 code mod\(s\) enabled') -or
       !(Log 'mod\s+leb-native-npc-freight-cold-052-qa: loaded from LEBNpcFreightCold052QA') -or
       !$ports.Count -or @($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){
        throw 'Unexpected D QA mod count or loopback process identity.'
    }
    Connect-Control
}
function Connect-Control {
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $stream=$script:tcp.GetStream();$stream.ReadTimeout=45000
    $script:writer=[IO.StreamWriter]::new($stream);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($stream)
    $null=Cmd 'speed 0'
}
function Cmd([ValidatePattern('^(speed 0|step (?:120|240|300)|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $PrepareOnly -or !$dLabLease -or !$script:tcp){throw 'No authorized native child.'}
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
    $run=Join-Path $lab "NpcFreightCold052-Run-$tag-$name"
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
    $mp=Join-Path $game 'mods'
    CopyTree $package $mp
    Pin-Package $mp
    $cfg=Join-Path $run 'annex.mods.cfg'
    [IO.File]::WriteAllLines($cfg,[string[]]@('LEBAuthoredDepot052QA.mod','LEBNpcFreightCold052QA.mod'),$utf)
    [pscustomobject]@{Run=$run;Name=$name;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg;Slot=(Join-Path $profile "save\$slot")}
}
function Validate-AnnexManifest([string]$json){
    $m=ConvertFrom-Json -InputObject $json -AsHashtable
    if(($m.apiVersion -isnot [int] -and $m.apiVersion -isnot [long]) -or $m.apiVersion -ne 11 -or
       $m.entry -cne 'LebNpcFreightCold052.Probe' -or $m.id -cne 'leb-native-npc-freight-cold-052-qa' -or
       $m.gameVersion -cne '0.52.0' -or $m.assemblies -isnot [array] -or
       $m.assemblies.Count -ne 1 -or $m.assemblies[0] -cne 'NativeNpcFreightCold052.dll'){
        throw 'Exact annex numeric API 11 manifest/entry required.'
    }
}
function Start-AnnexClock {[Diagnostics.Stopwatch]::StartNew()}
function AnnexElapsed($clock){$clock.Elapsed.TotalSeconds}
function Wait-Annex {
    $clock=Start-AnnexClock
    $warmPaces=0;$routeSteps=0;$ready=$false;$terminal=$null
    while((AnnexElapsed $clock) -lt 240){
        $terminal=Log 'NPC_ANNEX052_END |NPC_FREIGHT_COLD052_(?:STOP|REFUSED) '
        if($terminal){
            $status=if($terminal.Line -match 'NPC_ANNEX052_END pass=True twoExactNativePlans=True walked=False custodyAuthorized=False readOnly=True'){'path-queries-only'}else{'native-negative'}
            return @{Status=$status;Terminal=$terminal}
        }
        if(!$ready -and (Log 'NPC_ANNEX052_READY tick=\d+ nativeMesh=True exactLiveCustody=True readOnly=True')){$ready=$true}
        if(!$ready){
            if($warmPaces -ge 16){return @{Status='bounded-native-readiness-not-reached';Terminal=$null}}
            $warmPaces++
            # Native streaming/materialization is asynchronous. Let workers progress,
            # then advance 120 ticks so the world thread can consume completed results.
            Start-Sleep -Milliseconds 2500
        }else{
            if($routeSteps -ge 39){return @{Status='bounded-native-route-no-terminal';Terminal=$null}}
            $routeSteps++
        }
        if((AnnexElapsed $clock) -ge 240){break}
        Advance 120
    }
    return @{Status=if($ready){'native-route-wall-timeout'}else{'native-readiness-wall-timeout'};Terminal=$terminal}
}
function Pin-Package([string]$root){
    $files=@(Get-ChildItem -LiteralPath $root -Recurse -File -Force)
    if($files.Count -ne $packageHashes.Count){throw 'Unexpected annex package file count'}
    Tree $root
    foreach($part in $packageHashes.Keys){GameHash (Join-Path $root $part) $packageHashes[$part]}
    Validate-AnnexManifest (Get-Content -LiteralPath (Join-Path $root 'LEBNpcFreightCold052QA\meitou.json') -Raw)
}
$tag=Get-Date -Format 'yyyyMMdd-HHmmssfff'
$package=LabPath (Join-Path $lab 'NpcAnnex052-ReadOnly-Package-PacedApi11\game\mods')
$packageHashes=@{
 'LEBAuthoredDepot052QA\LEBAuthoredDepot052QA.mod'='CCDB2F5CC17874A1DB94CF24F25CF824E8E7FB24264900F538E20FD778233D5F'
 'LEBAuthoredDepot052QA\leveldata\interiors.level'='A5C7B2242B8FED4DB3C61948C4595F255365154BD51DE998ED004FF1135BECD0'
 'LEBAuthoredDepot052QA\leveldata\leveldata.level'='EB6704D6B91D674A8BCDA73821CC60E60AC4606933ABB946BBD705AF45FA3CE6'
 'LEBAuthoredDepot052QA\leveldata\zone.44.11.zone'='055142DB663BF7E268992A9091821A4D5182E3EC506357BF81FB71152CF3ACE2'
 'LEBNpcFreightCold052QA\LEBNpcFreightCold052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
 'LEBNpcFreightCold052QA\NativeNpcFreightCold052.dll'='4731960564BE82390FAF088D80AD6A1AF2CE5389CDC0C93864BDD7CFA3EDF9A0'
 'LEBNpcFreightCold052QA\meitou.json'='EC41A49956C7D360254FE24FE3C3642521BEF6236EC44215694AF613F2266DB7'
}
Pin-Package $package
$fp=Get-Content -LiteralPath (LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')) -Raw|ConvertFrom-Json
$null=LabPath $sourceGame;$null=LabPath $sourceClient;Tree $sourceClient
GameHash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
GameHash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
GameHash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
$archive=LabPath (Join-Path $lab 'FreightCold052-Archive-20261229')
$seed=Tree $archive -Hashes
$tree=[string[]]@(Get-ChildItem -LiteralPath $archive -Recurse -File -Force|ForEach-Object {
    $item=Plain $_.FullName
    "$([IO.Path]::GetRelativePath($archive,$item.FullName).Replace('\','/'))|$($item.Length)|$((Get-FileHash -LiteralPath $item.FullName).Hash)"
})
[Array]::Sort($tree,[StringComparer]::Ordinal)
$aggregate=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($utf.GetBytes([string]::Join([string][char]10,$tree))))
if($tree.Count -ne 45 -or $seed.Quick -cne '6F8B9E106DA372524DC5C37CB2FAD5A7ACE7D8B64C3B98088944AAFD0B648DB3' -or
   $aggregate -cne '6E15B87B15C9A9A5DF739A797EB2B43B00CC5983204FE1CA1789168ADCB8E736'){throw 'Exact isolated native freight archive changed'}
$old=@{};foreach($k in 'LEB052_NPC_COLD_PHASE','LEB052_NPC_COLD_OPT','KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME'){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
$dLabLease=$null;$stage=$null;$clean=$false;$status='not-started';$terminal=$null
try{
    if($LaunchApproved){
        . (Join-Path (Split-Path -Parent $PSScriptRoot) 'Shared052\DLabSlot.ps1')
        $dLabLease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $dLabLease
    }
    $stage=Stage 'annex' 'Bridge-QA-Freight052'
    CopyTree $archive $stage.Slot
    if(!(Same $seed (Tree $stage.Slot -Hashes))){throw 'Annex copy differs from immutable archive'}
    if($PrepareOnly){"PREPARED exact combined annex copy; no child or shared lease: $($stage.Run)";return}
    $lim=[long]0
    $allowed=[long][Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$lim) -lt 2;$i++){
        $b=[long]1 -shl $i;if($b -band $allowed){$lim=$lim -bor $b}
    }
    if(!$lim){throw 'No isolated CPU mask'}
    $status='boot-failed'
    Start-Stage $stage
    $status='bounded-no-terminal'
    $result=Wait-Annex
    $terminal=$result.Terminal
    $status=$result.Status
    Clean-Exit
    $clean=$true
    if(!(Same $seed (Tree $archive -Hashes)) -or !(Same $seed (Tree $stage.Slot -Hashes))){throw 'Native original or clone changed'}
    $last=Log 'NPC_ANNEX052_GATE '
    @{status=$status;terminal=if($terminal){$terminal.Line}else{$null};lastGate=if($last){$last.Line}else{$null};
      cleanNativeExit=$clean;quickSha256=$seed.Quick;treeSha256=$aggregate;
      unchangedArchiveAndClone=$true;readOnly=$true;walked=$false;custodyAuthorized=$false}|
        ConvertTo-Json|Set-Content -LiteralPath (Join-Path $stage.Run 'RESULT.json') -Encoding utf8NoBOM
    "ANNEX $status clean=$clean quick=$($seed.Quick) $($stage.Run)"
}catch{
    if(!$PrepareOnly -and $stage){
        @{status=$status;error=$_.Exception.Message;cleanNativeExit=$clean;quickSha256=$seed.Quick;treeSha256=$aggregate;readOnly=$true}|
            ConvertTo-Json|Set-Content -LiteralPath (Join-Path $stage.Run 'RESULT.json') -Encoding utf8NoBOM
    }
    throw
}finally{
    try{if($script:tcp){$script:tcp.Dispose()};if($dLabLease -and $script:owned){Stop-LEB052OwnedDChild $dLabLease $script:owned $script:current.Exe}}finally{
        try{foreach($k in $old.Keys){[Environment]::SetEnvironmentVariable($k,$old[$k])}}finally{if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:owned}}
    }
}
