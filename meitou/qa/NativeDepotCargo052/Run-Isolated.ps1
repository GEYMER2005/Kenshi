[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedSourceGame,
    [Parameter(Mandatory)][string]$DataPackage,
    [Parameter(Mandatory)][string]$CargoPackage,
    [ValidateRange(35000,49000)][int]$Port=38451,
    [switch]$PrepareOnly,
    [switch]$LaunchApproved
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
$utf=[Text.UTF8Encoding]::new($false)
if($PrepareOnly -eq $LaunchApproved){throw 'Use exactly one of -PrepareOnly or -LaunchApproved (exclusive idle QA slot).'}
$local=(Resolve-Path -LiteralPath $env:LOCALAPPDATA).Path
$homeQA=Join-Path $local 'Kenshi-LEB-052-QA'
$template=(Resolve-Path -LiteralPath $IsolatedSourceGame).Path
$canonicalTemplate=(Resolve-Path -LiteralPath (Join-Path $homeQA 'qa052\game')).Path
if($template -ine $canonicalTemplate -or
   ((Get-Item -LiteralPath $template).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
   !(Test-Path -LiteralPath (Join-Path $template 'data\gamedata.base') -PathType Leaf)){
    throw 'Select only the established independent qa052/game template.'
}
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
if((Split-Path -Leaf $client) -cne '0.52.0' -or
   !(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.exe') -PathType Leaf)){
    throw 'Select the installed Meitou 0.52.0 client directory.'
}
$run=Join-Path $local ('Kenshi-DepotCargo052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
if(Test-Path -LiteralPath $run){throw 'QA run must be new.'}
$game=Join-Path $run 'game'
$profile=Join-Path $run 'profile'
$isolatedClient=Join-Path $run 'client'
$slotName='Bridge-QA-AuthoredDepot052-Warm'
$slot=Join-Path $profile "save\$slotName"
$save=Join-Path $slot 'quick.save'
New-Item -ItemType Directory -Path $game,$profile,$isolatedClient,(Join-Path $game 'mods')|Out-Null
"QA root: $run"
foreach($folder in 'data','locale'){
    $asset=Get-Item -LiteralPath (Join-Path $template $folder) -Force
    if(!$asset.PSIsContainer){throw "Bad QA asset input: $folder"}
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
}|Copy-Item -Destination $isolatedClient -Recurse
$exe=Join-Path $isolatedClient 'MeitouClient.exe'
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Missing isolated client copy.'}
$cache=Join-Path $homeQA 'qa052\profile\terrain'
if(Test-Path -LiteralPath $cache -PathType Container){
    $dest=Join-Path $profile 'terrain'
    New-Item -ItemType Directory -Path $dest|Out-Null
    Get-ChildItem -LiteralPath $cache -File -Filter 'heightmap-repair-*.bin'|Copy-Item -Destination $dest
}
function Stage-Package([string]$inputDir,[string]$name,[string]$prefix){
    $p=(Resolve-Path -LiteralPath $inputDir).Path
    $parent=Split-Path -Parent $p
    if((Split-Path -Leaf $p) -cne $name -or (Split-Path -Parent $parent) -ine $local -or
       (Split-Path -Leaf $parent) -cnotlike "$prefix*" -or
       (Get-Item -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint -or
       (Get-Item -LiteralPath $parent).Attributes -band [IO.FileAttributes]::ReparsePoint -or
       !(Test-Path -LiteralPath (Join-Path $p "$name.mod") -PathType Leaf)){throw "Not the named QA package: $name."}
    $todo=[Collections.Generic.Queue[string]]::new()
    $todo.Enqueue($p)
    while($todo.Count){
        foreach($row in Get-ChildItem -LiteralPath ($todo.Dequeue()) -Force){
            if($row.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected QA package: $name."}
            if($row.PSIsContainer){$todo.Enqueue($row.FullName)}
        }
    }
    Copy-Item -LiteralPath $p -Destination (Join-Path $game 'mods') -Recurse
}
$dataName='LEBAuthoredDepot052QA'
$probeName='LEBDepotCargo052QA'
Stage-Package $DataPackage $dataName 'Kenshi-AuthoredDepot052-Package-'
Stage-Package $CargoPackage $probeName 'Kenshi-DepotCargo052-Package-'
[IO.File]::WriteAllLines((Join-Path $run 'cargo.mods.cfg'),[string[]]@("$dataName.mod","$probeName.mod"),$utf)
if($PrepareOnly){'PREPARED; neither QA client nor saves were launched.';return}

function PortListener { @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) }
function Stop-Owned {
    if($script:tcp){$script:tcp.Dispose();$script:tcp=$null}
    if($script:proc -and !$script:proc.HasExited){
        $live=Get-Process -Id $script:proc.Id -ErrorAction SilentlyContinue
        if($live -and $live.Path -ieq $exe){Stop-Process -Id $live.Id}
    }
    $script:proc=$null
}
function Start-Stage([string]$stage){
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){
        throw 'Game/QA client slot occupied. No user process will be stopped.'
    }
    if(@(PortListener).Count -ne 0){throw 'The QA control port is already in use.'}
    $cfg=Join-Path $run "cargo.mods.cfg"
    $script:out=Join-Path $run "$stage.out.txt"
    $err=Join-Path $run "$stage.err.txt"
    $script:responses=Join-Path $run "$stage.control.jsonl"
    $env:MEITOU_LOG_NAME="cargo-$stage.log"
    $env:LEB052_DEPOT_CARGO_PHASE=$stage
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $cfg),'--quit-after','240')
    $arg+=@('--load',('"{0}"' -f $slot))
    $script:proc=Start-Process -FilePath $exe -WorkingDirectory $profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    try{$script:proc.PriorityClass='BelowNormal'}catch{}
    $deadline=[DateTime]::UtcNow.AddSeconds(115)
    do{
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "$stage world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    if(!(Log '2 enabled, 2 loaded, 0 problems') -or
        !(Log 'mod\s+leb-depot-cargo-052-qa: loaded from') -or !(Log '1 code mod\(s\) enabled')){
        throw "$stage used an unexpected mod set."
    }
    $owners=@(PortListener)
    if($owners.Count -eq 0 -or @($owners|Where-Object {$_.OwningProcess -ne $script:proc.Id}).Count -ne 0){
        throw 'Loopback listener is not owned by this exact QA process.'
    }
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $socket=$script:tcp.GetStream();$socket.ReadTimeout=22000
    $script:writer=[IO.StreamWriter]::new($socket);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($socket)
    $null=Require 'speed 0'
}
function Ask([ValidatePattern('^(speed 0|step 300|quit|order move (?:53145\.7 -95257\.4|53475\.297 -94893\.37)|observe --radius 1800|quicksave Bridge-QA-AuthoredDepot052-Cold)$')][string]$cmd){
    $id="cargo-fixture-"+(++$script:seq)
    $script:writer.WriteLine("$id $cmd")
    do{
        $line=$script:reader.ReadLine()
        if([string]::IsNullOrEmpty($line)){throw "No QA control reply: $cmd"}
        [IO.File]::AppendAllText($script:responses,$line+[Environment]::NewLine,$utf)
        $answer=$line|ConvertFrom-Json
    }until($answer.id -ceq $id)
    return $answer
}
function Require([string]$cmd){
    $r=Ask $cmd
    if(!$r.ok){throw "QA control rejected $cmd : $($r.error)"}
    return $r
}
function Log([string]$p){Select-String -LiteralPath $script:out -Pattern $p -Quiet}
function Advance([int]$n){$null=Require "step $n";Start-Sleep -Milliseconds 170}
function Close-Clean([string]$stage){
    try{$null=Require 'quit'}catch{if(!$script:proc.HasExited -and !$script:proc.WaitForExit(3000)){throw}}
    if(!$script:proc.WaitForExit(30000) -or $script:proc.ExitCode -ne 0){throw "$stage did not exit cleanly."}
    $script:tcp.Dispose();$script:tcp=$null;$script:proc=$null
}
function SlotFingerprint {
    $items=@(Get-ChildItem -LiteralPath $slot -Recurse -Force)
    if($items.Count -eq 0 -or @($items|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count -ne 0){
        throw 'The exact seed tree is absent or contains a reparse point.'
    }
    foreach($file in ($items|Where-Object {!$_.PSIsContainer}|Sort-Object FullName)){
        $rel=$file.FullName.Substring($slot.Length+1)
        "$rel = $((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash)"
    }
}

$donor=Join-Path $local 'Kenshi-DepotDiscovery052-Run-20261228-032246843\profile\save\Bridge-QA-DepotDiscovery052'
$warmSlot=$slot
$coldName='Bridge-QA-AuthoredDepot052-Cold'
foreach($folder in @($donor,(Split-Path -Parent $donor),(Split-Path -Parent (Split-Path -Parent $donor)),(Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $donor))))){
    $di=Get-Item -LiteralPath $folder -Force
    if(!$di.PSIsContainer -or ($di.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid QA donor path'}
}
$slot=$donor
$before=@(SlotFingerprint)
$slot=$warmSlot
$sha=(Get-FileHash -LiteralPath (Join-Path $donor 'quick.save') -Algorithm SHA256).Hash
if($sha -cne '23E65CABD49184E6DB17DD14839DAF60DBA0565BB543C9CAC5EF02BD170DFE43'){throw 'Only the verified empty cold donor is allowed.'}
New-Item -ItemType Directory -Path (Split-Path -Parent $warmSlot)|Out-Null
Copy-Item -LiteralPath $donor -Destination $warmSlot -Recurse
if(@(Compare-Object -ReferenceObject $before -DifferenceObject @(SlotFingerprint) -CaseSensitive).Count -ne 0){throw 'Warm copy not identical.'}
$oldEnv=@{}
$envKeys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_DEPOT_CARGO_PHASE','LEB052_DEPOT_CARGO_ACTOR','LEB052_DEPOT_CARGO_VENDOR','LEB052_DEPOT_CARGO_SKU','LEB052_DEPOT_CARGO_ROW_SHA256','LEB052_DEPOT_CARGO_BUYER_CATS'
foreach($key in $envKeys){$oldEnv[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:seq=0;$script:proc=$null;$script:tcp=$null
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeCargoDepot052')
$locked=$false
try {
    $locked=$gate.WaitOne(0)
    if(!$locked){throw 'Another depot cargo runner holds the exclusive mutex.'}
    $env:KENSHI_PATH=$game
    $env:MEITOU_DATA_DIR=$profile
    $env:LEB052_DEPOT_CARGO_ACTOR='1533661-rebirth.mod'
    $env:LEB052_DEPOT_CARGO_SKU='1913-gamedata.base'
    $env:LEB052_DEPOT_CARGO_VENDOR='43.11:12-Newwworld-INGAME'
    $env:LEB052_DEPOT_CARGO_ROW_SHA256=''
    $env:LEB052_DEPOT_CARGO_BUYER_CATS=''
    Start-Stage 'warm'
    $null=Require 'observe --radius 1800'
    $null=Require 'order move 53145.7 -95257.4'
    for($n=0;$n -lt 21 -and !(Log 'DEPOT_CARGO052_ROUTE |DEPOT_CARGO052_END ');$n++){Advance 300}
    if(!(Log 'DEPOT_CARGO052_BUY ') -or !(Log 'DEPOT_CARGO052_ROUTE ') -or (Log 'DEPOT_CARGO052_END ')){
        $null=Require 'observe --radius 1800'
        Close-Clean 'warm'; throw 'Paid exact vendor contact not proved; no Save As.'
    }
    $null=Require 'order move 53475.297 -94893.37'
    for($n=0;$n -lt 22 -and !(Log 'DEPOT_CARGO052_END ');$n++){Advance 300}
    $warm=@(Select-String -LiteralPath $script:out -Pattern 'DEPOT_CARGO052_END phase=warm pass=True .* buyerCats=(?<cats>[0-9]+) sellerCats=[0-9]+ rowSha256=(?<row>[0-9a-fA-F]{64}) noMoneyOnDeposit=True oneNativePut=True playerQaOnly=True')
    if($warm.Count -ne 1){
        $null=Require 'observe --radius 1800'
        Close-Clean 'warm'; throw 'Native deposit not proved; no Save As.'
    }
    $env:LEB052_DEPOT_CARGO_BUYER_CATS=$warm[0].Matches[0].Groups['cats'].Value
    $env:LEB052_DEPOT_CARGO_ROW_SHA256=$warm[0].Matches[0].Groups['row'].Value
    $slot=Join-Path $profile "save\$coldName"
    if(Test-Path -LiteralPath $slot){throw 'Unexpected cold slot.'}
    $null=Require "quicksave $coldName"
    $deadline=[DateTime]::UtcNow.AddSeconds(40)
    while(!(Test-Path -LiteralPath (Join-Path $slot 'quick.save') -PathType Leaf)){
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'Native cold Save As not written.'}
        Start-Sleep -Milliseconds 250
    }
    Close-Clean 'warm'
    $initial=@(SlotFingerprint)
    Start-Stage 'cold'
    for($n=0;$n -lt 26 -and !(Log 'DEPOT_CARGO052_END ');$n++){Advance 300}
    Close-Clean 'cold'
    if(@(Compare-Object -ReferenceObject $initial -DifferenceObject @(SlotFingerprint) -CaseSensitive).Count -ne 0){throw 'Cold save files changed.'}
    $cold=@((Select-String -LiteralPath $script:out -Pattern 'DEPOT_CARGO052_END phase=cold pass=True ').Line)
    if($cold.Count -ne 1){throw 'No unique native cold cargo witness.'}
    $result=[ordered]@{scope='purchased-single-unit-authored-depot-custody-qa';warm=$warm[0].Line;cold=$cold[0];nativeCourierProved=$false;gatewayOrderProved=$false}
    [IO.File]::WriteAllText((Join-Path $run 'PASS.json'),($result|ConvertTo-Json -Depth 4),$utf)
    $result|ConvertTo-Json -Depth 4
} finally {
    Stop-Owned
    foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$oldEnv[$key])}
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
    $slot=$donor
    if(@(Compare-Object -ReferenceObject $before -DifferenceObject @(SlotFingerprint) -CaseSensitive).Count -ne 0){throw 'Native empty donor changed.'}
}