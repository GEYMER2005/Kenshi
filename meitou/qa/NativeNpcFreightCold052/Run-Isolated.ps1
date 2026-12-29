param([switch]$PrepareOnly,[switch]$LaunchApproved,[switch]$BindingDiagnostic,[ValidateRange(35000,49000)][int]$Port=38459)
$ErrorActionPreference='Stop'
if($PrepareOnly -eq $LaunchApproved){throw 'Use either PrepareOnly or LaunchApproved.'}
$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
$utf=[Text.UTF8Encoding]::new($false)
$script:owned=$null;$script:tcp=$null;$script:seq=0;$script:saved=$false;$script:cut=$null;$script:current=$null
$cutSlot='Bridge-QA-Freight052-PostMotion'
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
    if($stage.Name -cnotin @('watch','cold') -or !(Test-Path -LiteralPath (Join-Path $stage.Slot 'quick.save') -PathType Leaf)){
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
    if(!(Log '1 enabled, 1 loaded, 0 problems') -or !(Log '1 code mod\(s\) enabled') -or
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
function Cmd([ValidatePattern('^(speed 0|step (?:120|240|300)|quit|quicksave Bridge-QA-Freight052-PostMotion)$')][string]$cmd){
    if(!$LaunchApproved -or $PrepareOnly -or !$dLabLease -or !$script:tcp){throw 'No authorized native child.'}
    if($script:current.Name -ceq 'cold' -and $cmd -notmatch '^(speed 0|step (?:120|240|300)|quit)$'){throw 'Cold commands are read-only.'}

    if($cmd.StartsWith('quicksave')){
        if($script:current.Name -cne 'watch' -or !$script:cut -or $script:saved -or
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
    $mp=Join-Path $game 'mods\LEBNpcFreightCold052QA';CopyTree $package $mp
    foreach($file in $packageHashes.Keys){GameHash (Join-Path $mp $file) $packageHashes[$file]}
    $cfg=Join-Path $run 'paid-cargo.mods.cfg'
    [IO.File]::WriteAllText($cfg,"LEBNpcFreightCold052QA.mod"+[Environment]::NewLine,$utf)
    [pscustomobject]@{Run=$run;Name=$name;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg;Slot=(Join-Path $profile "save\$slot")}
}
function Await([string]$pattern,[int]$limit){
    for($i=0;$i -le $limit;$i++){
        if($x=Log $pattern){return $x}
        if($x=Log 'NPC_FREIGHT_COLD052_(?:STOP|REFUSED) '){return $null}
        if($i -lt $limit){Advance 120}
    }
    return $null
}
$tag=Get-Date -Format 'yyyyMMdd-HHmmssfff'
$package=LabPath (Join-Path $lab ($(if($BindingDiagnostic){'NpcFreightCold052-Diagnostic-Package-Api11\LEBNpcFreightCold052QA'}else{'NpcFreightCold052-Package-Api11\LEBNpcFreightCold052QA'})))
$packageHashes=@{
 'LEBNpcFreightCold052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
 'NativeNpcFreightCold052.dll'=if($BindingDiagnostic){'5E7CB3E0DA91B9B58F8948CB0AC0761207AC1F8301B60B3A7A5E9411D5AAD55A'}else{'FC9DF7C4FB877A51138A68728C0CD393CC36E3150226B03EC7D2E8ECF65C1958'}
 'meitou.json'='EC41A49956C7D360254FE24FE3C3642521BEF6236EC44215694AF613F2266DB7'
}
$all=@(Get-ChildItem -LiteralPath $package -Force)
if($all.Count -ne $packageHashes.Count -or @($all|Where-Object {$_.PSIsContainer -or !$packageHashes.ContainsKey($_.Name)}).Count){throw 'Unexpected QA package files'}
foreach($f in $all){GameHash $f.FullName $packageHashes[$f.Name]}
$manifest=Get-Content -LiteralPath (Join-Path $package 'meitou.json') -Raw|ConvertFrom-Json
if($manifest.apiVersion -isnot [long] -or $manifest.apiVersion -ne 11 -or
   $manifest.id -cne 'leb-native-npc-freight-cold-052-qa' -or $manifest.gameVersion -cne '0.52.0' -or
   $manifest.entry -cne 'LebNpcFreightCold052.Probe' -or @($manifest.assemblies).Count -ne 1 -or
   $manifest.assemblies[0] -cne 'NativeNpcFreightCold052.dll'){throw 'Exact packaged code-mod API or entry mismatch'}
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
if($tree.Count -ne 45 -or $seed.Quick -cne '6F8B9E106DA372524DC5C37CB2FAD5A7ACE7D8B64C3B98088944AAFD0B648DB3' -or
   [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($utf.GetBytes([string]::Join([string][char]10,$tree)))) -cne
   '6E15B87B15C9A9A5DF739A797EB2B43B00CC5983204FE1CA1789168ADCB8E736'){throw 'Exact isolated native freight archive changed'}
$keys='PHASE','OPT','QUICK','VARIANT','LIVE','X','Y','Z'|% {"LEB052_NPC_COLD_$_"}
$old=@{};foreach($k in @($keys)+@('KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME')){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
$dLabLease=$null
try{
    if($LaunchApproved){
        . (Join-Path (Split-Path -Parent $PSScriptRoot) 'Shared052\DLabSlot.ps1')
        $dLabLease=Enter-LEB052DLabSlot $lab;Assert-LEB052DLabIdle $dLabLease
    }
    $warm=Stage 'watch' 'Bridge-QA-Freight052'
    $cold=Stage 'cold' $cutSlot
    CopyTree $archive $warm.Slot
    if(!(Same $seed (Tree $warm.Slot -Hashes)) -or (Test-Path -LiteralPath $cold.Slot)){throw 'Invalid independent staging'}
    if($PrepareOnly){"PREPARED two isolated NPC cargo cases; no child or shared lease: $($warm.Run), $($cold.Run)";return}
    $lim=[long]0
    $allowed=[long][Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity
    for($i=0;$i -lt 63 -and [System.Numerics.BitOperations]::PopCount([ulong]$lim) -lt 2;$i++){
        $b=[long]1 -shl $i;if($b -band $allowed){$lim=$lim -bor $b}
    }
    if(!$lim){throw 'No isolated CPU mask'}
    Start-Stage $warm
    $d=Await 'NPC_FREIGHT_COLD052_DISK phase=watch .*variant=([A-F0-9]{64}) .*readOnly=True' 10
    if(!$d){throw 'Native courier archive was not independently witnessed'}
    $variant=$d.Matches[0].Groups[1].Value
    $coord='-?(?:[0-9]+(?:\.[0-9]+)?)(?:[Ee][+-]?[0-9]+)?'
    $re="NPC_FREIGHT_COLD052_CUT tick=(\d+) x=($coord) y=($coord) z=($coord) stable=1259756148920156161 variant=$variant live=([A-F0-9]{64}) readOnly=True"
    if(!(Await $re 40)){
        $reason=Log 'NPC_FREIGHT_COLD052_(?:STOP|REFUSED) '
        Clean-Exit
        if(!(Same $seed (Tree $archive -Hashes)) -or !(Same $seed (Tree $warm.Slot -Hashes)) -or
           (Test-Path -LiteralPath (Join-Path $warm.Profile "save\$cutSlot"))){throw 'Native archive changed despite no cut'}
        if($reason -and $reason.Line -notmatch 'bounded no stationary qualifying motion'){throw $reason.Line}
        "BOUNDED NEGATIVE: no qualifying native motion, no save or cold launch: $($warm.Run)"
        return
    }
    $null=Cmd 'speed 0'
    $cuts=@(Select-String -LiteralPath $script:out -Pattern $re)
    if($cuts.Count -ne 1 -or @(Select-String -LiteralPath $script:out -Pattern 'NPC_FREIGHT_COLD052_CUT ').Count -ne 1){throw 'Ambiguous exact CUT'}
    $g=$cuts[0].Matches[0].Groups
    $script:cut=$cuts[0]
    $savedPath=Join-Path $warm.Profile "save\$cutSlot"
    $reply=Cmd "quicksave $cutSlot"
    if($reply.data.text -cne "save queued: $savedPath"){throw 'Native save did not acknowledge exact owned path'}
    $until=[DateTime]::UtcNow.AddSeconds(25)
    while(!(Test-Path -LiteralPath (Join-Path $savedPath 'quick.save') -PathType Leaf)){
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'No exact native post-motion Save As'}
        Start-Sleep -Milliseconds 250
    }
    Clean-Exit
    $written=Tree $savedPath -Hashes
    if(Test-Path -LiteralPath $cold.Slot){throw 'Cold path ceased to be virgin'}
    CopyTree $savedPath $cold.Slot
    if(!(Same $written (Tree $cold.Slot -Hashes))){throw 'Cold bytes differ from Save As'}
    $env:LEB052_NPC_COLD_QUICK=$written.Quick;$env:LEB052_NPC_COLD_VARIANT=$variant;$env:LEB052_NPC_COLD_LIVE=$g[5].Value
    $env:LEB052_NPC_COLD_X=$g[2].Value;$env:LEB052_NPC_COLD_Y=$g[3].Value;$env:LEB052_NPC_COLD_Z=$g[4].Value
    Start-Stage $cold
    if(!(Await "NPC_FREIGHT_COLD052_DISK phase=cold .*variant=$variant .*readOnly=True" 10) -or
       !(Await "NPC_FREIGHT_COLD052_PASS .*stable=1259756148920156161 variant=$variant readOnly=True" 26)){throw 'Exact native disk/live second cold did not pass'}
    Clean-Exit
    if(!(Same $seed (Tree $archive -Hashes)) -or !(Same $seed (Tree $warm.Slot -Hashes)) -or
       !(Same $written (Tree $savedPath -Hashes)) -or !(Same $written (Tree $cold.Slot -Hashes))){throw 'Native archive or copied slot changed'}
    @{warm=$warm.Run;cold=$cold.Run;quick=$written.Quick;units=2;oneSaveAs=$true;qaPreparedNpc=$true;unload=$false}|ConvertTo-Json|
        Set-Content -LiteralPath (Join-Path $cold.Run 'PASS.json') -Encoding utf8NoBOM
}finally{
    try{if($script:tcp){$script:tcp.Dispose()};if($dLabLease -and $script:owned){Stop-LEB052OwnedDChild $dLabLease $script:owned $script:current.Exe}}finally{
        try{foreach($k in $old.Keys){if($null -eq $old[$k]){[Environment]::SetEnvironmentVariable($k,[NullString]::Value)}else{[Environment]::SetEnvironmentVariable($k,$old[$k])}}}finally{if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:owned}}
    }
}
