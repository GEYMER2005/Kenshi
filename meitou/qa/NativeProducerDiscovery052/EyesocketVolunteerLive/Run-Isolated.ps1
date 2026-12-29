param([switch]$VerifyOnly,[switch]$LaunchApproved,[ValidateRange(35000,49000)][int]$Port=38463)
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
function Cmd([ValidatePattern('^(speed 0|step (?:120|240|300)|quit)$')][string]$cmd){
    if(!$LaunchApproved -or $VerifyOnly -or !$dLabLease -or !$script:tcp){throw 'No authorized native child.'}
    $id="eye-water-"+(++$script:seq);$script:writer.WriteLine("$id $cmd")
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
    if(@(Get-ChildItem -LiteralPath $root -Directory -Force).Count -ne 2 -or
       @(Get-ChildItem -LiteralPath $root -Recurse -File -Force).Count -ne 4){throw 'Unexpected package layout.'}
    foreach($part in $packageHashes.Keys){GameHash (Join-Path $root $part) $packageHashes[$part]}
    $m=Get-Content -LiteralPath (Join-Path $root 'LEBEyesocketWater052QA\meitou.json') -Raw|ConvertFrom-Json -AsHashtable
    if(($m.apiVersion -isnot [long] -and $m.apiVersion -isnot [int]) -or $m.apiVersion -ne 11 -or
        $m.gameVersion -cne '0.52.0' -or $m.entry -cne 'LebProducerDiscovery052.EyesocketWitness' -or
        $m.id -cne 'leb-native-eyesocket-water-052-qa' -or @($m.assemblies).Count -ne 1 -or
        $m.assemblies[0] -cne 'EyesocketWater052.dll'){throw 'Exact numeric API 11 manifest/entry required.'}
}
function Stage {
    $tag=Get-Date -Format 'yyyyMMdd-HHmmssfff'
    $run=Join-Path $lab "EyesocketVolunteer052-Run-$tag"
    if(Test-Path -LiteralPath $run){throw 'Nonvirgin Eyesocket D shell.'}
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
    $cfg=Join-Path $run 'eyesocket.mods.cfg'
    [IO.File]::WriteAllLines($cfg,[string[]]@('LEBTownProducerCustody052QA.mod','LEBEyesocketWater052QA.mod'),$utf)
    [pscustomobject]@{Run=$run;Game=$game;Profile=$profile;Client=$client;Exe=$exe;Config=$cfg}
}
function Start-Stage($stage){
    if(!$LaunchApproved -or $VerifyOnly -or !$dLabLease){throw 'No authorized Eyesocket live launch.'}
    if(Test-Path -LiteralPath (Join-Path $stage.Profile 'save')){throw 'Fresh authored start only; no native save path allowed.'}
    Assert-LEB052DLabIdle $dLabLease
    if(@(Listen).Count){throw "D QA loopback port $Port already in use."}
    $script:current=$stage
    $env:KENSHI_PATH=$stage.Game;$env:MEITOU_DATA_DIR=$stage.Profile;$env:MEITOU_LOG_NAME='eyesocket-volunteer052.log'
    $env:LEB052_EYESOCKET_WATER_OPT='EXACT-EYESOCKET-AUTHORED-WATER-READ-ONLY'
    $env:LEB052_EYESOCKET_WATER_ROUTE='EXACT-NATIVE-VOLUNTEER-PLAN-ONLY'
    $script:out=Join-Path $stage.Run 'stdout.txt';$err=Join-Path $stage.Run 'stderr.txt'
    $script:responses=Join-Path $stage.Run 'control.jsonl'
    $argv=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $stage.Config),'--quit-after','1500','--new-game','"LEB QA Eyesocket Start"')
    $script:owned=Start-Process -FilePath $stage.Exe -WorkingDirectory $stage.Profile -ArgumentList $argv -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    $script:owned.PriorityClass=[Diagnostics.ProcessPriorityClass]::Idle
    $script:owned.ProcessorAffinity=[IntPtr]$lim
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
       [long]$script:owned.ProcessorAffinity -ne $lim){throw 'Eyesocket child process failed CPU limits.'}
    $until=[DateTime]::UtcNow.AddSeconds(360)
    do{
        if($script:owned.HasExited -or [DateTime]::UtcNow -gt $until){throw 'Eyesocket child native boot not reached.'}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    $ports=@(Listen)
    if(!(Log '2 enabled, 2 loaded, 0 problems') -or !(Log '1 code mod\(s\) enabled') -or
       !(Log 'mod\s+leb-native-eyesocket-water-052-qa: loaded from LEBEyesocketWater052QA') -or
       !$ports.Count -or @($ports|Where-Object {$_.OwningProcess -ne $script:owned.Id}).Count){
        throw 'Unexpected D QA native mod count or loopback ownership.'
    }
    Connect-Control
}
function Volunteer-Status([bool]$armed,[string[]]$rows){
    if($armed -and $rows.Count -eq 1 -and
       $rows[0] -match 'EYE_VOLUNTEER052_END pass=True actor=\d+\.\d+ nativeTwoLegPlanOnly=True walked=False pickupAuthorized=False readOnly=True$'){
        return 'native-volunteer-two-leg-plan-only'
    }
    'native-negative'
}
function Require-NoSave($stage){
    if(Test-Path -LiteralPath (Join-Path $stage.Profile save)){throw 'Unexpected native save path; preserve for inspection.'}
}
$packageHashes=@{
 'LEBTownProducerCustody052QA\LEBTownProducerCustody052QA.mod'='36DF4F4850A7C0D493DF1F53CE7C7DE4D9C0F4D5C141B65F84F0187FB481D93B'
 'LEBEyesocketWater052QA\LEBEyesocketWater052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
 'LEBEyesocketWater052QA\EyesocketWater052.dll'='A5D5185D695C9B5B11F6747AA968788828DDA3BA8D0EC972B542E805ADF68D75'
 'LEBEyesocketWater052QA\meitou.json'='2DDDAAAFAFBFEF71FF3C93ECAD1629446FAF73AD63340CB39F6EC1E5C1327453'
}
$package=LabPath (Join-Path $lab 'EyesocketVolunteer052-Package-Api11\mods')
Validate-Package $package
$marker=LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')
$fp=Get-Content -LiteralPath $marker -Raw|ConvertFrom-Json
$null=LabPath $sourceGame;$null=LabPath $sourceClient;Tree $sourceClient
GameHash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
GameHash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
GameHash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
if($VerifyOnly){'VERIFIED exact Eyesocket native start/observer, API 11, four file pins, native binaries; no files written, lease or client.';return}
$old=@{};foreach($k in 'KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_EYESOCKET_WATER_OPT','LEB052_EYESOCKET_WATER_ROUTE'){$old[$k]=[Environment]::GetEnvironmentVariable($k)}
$dLabLease=$null;$stage=$null;$clean=$false;$status='not-started';$terminal=$null
try{
    if(!$LaunchApproved){throw 'No explicit Eyesocket live approval.'}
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
    $armed=$false
    for($i=0;$i -le 76 -and $clock.Elapsed.TotalSeconds -lt 480;$i++){
        if(!$armed){$armed=[bool](Log 'EYE_WATER052_ARMED .*readOnly=True')}
        $terminal=Log 'EYE_VOLUNTEER052_END |EYE_WATER052_(?:END|REFUSED) '
        if($terminal){
            $volunteers=@(Select-String -LiteralPath $script:out -Pattern 'EYE_VOLUNTEER052_END ')
            if($volunteers.Count -eq 1){$terminal=$volunteers[0]}
            $status=Volunteer-Status $armed @($volunteers | ForEach-Object Line)
            break
        }
        if($i -lt 76){
            if(!(Log 'EYE_WATER052_SAMPLE ')){Start-Sleep -Milliseconds 1500}
            $null=Cmd 'step 240'
        }
    }
    Clean-Exit
    $clean=$true
    Require-NoSave $stage
    Validate-Package (Join-Path $stage.Game mods)
    $last=Log 'EYE_(?:WATER052_(?:SAMPLE|WAIT)|VOLUNTEER052_(?:WAIT|REQUEST)) '
    @{status=$status;terminal=if($terminal){$terminal.Line}else{$null};lastNative=if($last){$last.Line}else{$null};
      cleanNativeExit=$clean;archiveUsed=$false;noSave=$true;npcOrders=0;transfer=$false;walked=$false;pickupAuthorized=$false;readOnly=$true;filePins=$packageHashes}|
        ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $stage.Run RESULT.json) -Encoding utf8NoBOM
    "EYESOCKET $status clean=$clean $($stage.Run)"
}catch{
    if($stage){@{status=$status;error=$_.Exception.Message;cleanNativeExit=$clean;readOnly=$true}|
        ConvertTo-Json|Set-Content -LiteralPath (Join-Path $stage.Run RESULT.json) -Encoding utf8NoBOM}
    throw
}finally{
    try{if($script:tcp){$script:tcp.Dispose()};if($dLabLease -and $script:owned){Stop-LEB052OwnedDChild $dLabLease $script:owned $script:current.Exe}}finally{
        try{foreach($k in $old.Keys){[Environment]::SetEnvironmentVariable($k,$old[$k])}}finally{if($dLabLease){Exit-LEB052DLabSlot $dLabLease $script:owned}}
    }
}
