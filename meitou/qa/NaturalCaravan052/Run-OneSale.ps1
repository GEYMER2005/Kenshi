[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedSourceGame,
    [Parameter(Mandatory)][string]$Dotnet,
    [ValidateRange(35000,49000)][int]$Port=38453,
    [switch]$PrepareOnly,
    [switch]$TraceNativeBirth,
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
$run=Join-Path $local ('Kenshi-NaturalCaravan052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
if(Test-Path -LiteralPath $run){throw 'QA run must be new.'}
$game=Join-Path $run 'game'
$profile=Join-Path $run 'profile'
$isolatedClient=Join-Path $run 'client'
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
& (Join-Path $PSScriptRoot 'Build-Observer.ps1') -RunRoot $run -ClientDirectory $client -Dotnet $Dotnet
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
    $cfg=Join-Path $run "natural.mods.cfg"
    $script:out=Join-Path $run "$stage.out.txt"
    $err=Join-Path $run "$stage.err.txt"
    $script:responses=Join-Path $run "$stage.control.jsonl"
    $env:MEITOU_LOG_NAME="natural-sale-$stage.log"
    $env:LEB052_NATURAL_CARAVAN_MODE='LEB052-OBSERVE-NATURAL-CARAVAN'
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $cfg),'--quit-after','360')
    $arg+=@('--new-game','"Гражданин Империи"')
    $script:proc=Start-Process -FilePath $exe -WorkingDirectory $profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    try{$script:proc.PriorityClass='BelowNormal'}catch{}
    $deadline=[DateTime]::UtcNow.AddSeconds(115)
    do{
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "$stage world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    if(!(Log '1 enabled, 1 loaded, 0 problems') -or
        !(Log 'mod\s+lebnaturalcaravan052: loaded from') -or !(Log '1 code mod\(s\) enabled')){
        throw "$stage used an unexpected mod set."
    }
    $owners=@(PortListener)
    if($owners.Count -eq 0 -or @($owners|Where-Object {$_.OwningProcess -ne $script:proc.Id}).Count -ne 0){
        throw 'Loopback listener is not owned by this exact QA process.'
    }
    $script:tcp=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
    $socket=$script:tcp.GetStream();$socket.ReadTimeout=90000
    $script:writer=[IO.StreamWriter]::new($socket);$script:writer.AutoFlush=$true
    $script:reader=[IO.StreamReader]::new($socket)
    $null=Require 'speed 0'
}
function Ask([ValidatePattern('^(speed 0|step (?:90|150|300|600)|quit|order move -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|trade open c:[0-9]+\.[0-9]+|observe --radius 1800)$')][string]$cmd){
    $id="natural-"+(++$script:seq)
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
$oldEnv=@{}
$envKeys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_NATURAL_CARAVAN_MODE','LEB052_NATURAL_CARAVAN_SPAWN_TRACE','LEB052_NATURAL_CARAVAN_SALE'
foreach($key in $envKeys){$oldEnv[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:seq=0;$script:proc=$null;$script:tcp=$null
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeNaturalSale052')
$locked=$false
try {
    $locked=$gate.WaitOne(0)
    if(!$locked){throw 'Another natural-sale QA runner holds the exclusive mutex.'}
    $env:KENSHI_PATH=$game
    $env:MEITOU_DATA_DIR=$profile
    $env:LEB052_NATURAL_CARAVAN_SALE='ONE-WILD-HIVER-CLOTH'
    Start-Stage 'sale'
    if(!(Log 'NATCAR052 ARMED fresh world, read-only')){throw 'Wrong native world or observer scope.'}

    # Wait for the actual native loaded target. Never supply an NPC ID in a move.
    for($i=0;$i -lt 109 -and !(Log 'WILDSALE052 (?:PACK_BASELINE|STOP) ');$i++){Advance 300}
    if(!(Log 'WILDSALE052 PACK_BASELINE ') -or (Log 'WILDSALE052 STOP ')){
        Close-Clean 'sale'; throw 'No unique eligible live native pack baseline.'
    }
    function Track {
        $row=Select-String -LiteralPath $script:out -Pattern 'WILDSALE052 TRACK (?<json>\{.+\})$'|Select-Object -Last 1
        if(!$row){throw 'No tracked seller.'}
        $row.Matches[0].Groups['json'].Value|ConvertFrom-Json
    }
    $initial=Track
    $seller=[string]$initial.seller
    if($seller -cnotmatch '^[0-9]+\.[0-9]+$'){throw 'Invalid native seller handle.'}
    $started=0
    $fmt=[Globalization.CultureInfo]::InvariantCulture
    for($i=0;$i -lt 85 -and !(Log 'WILDSALE052 (?:PASS|STOP) ');$i++){
        $pos=Track
        if($pos.seller -cne $seller -or $pos.squad -ne $initial.squad -or $pos.buyer -cne $initial.buyer){throw 'Tracked actor changed.'}
        if(!$started -and $pos.distance -le 31 -and $pos.movementFromDiscovery -ge 25){
            $null=Require "trade open c:$seller"; $started=1
        }
        elseif(!$started -and ($i%2 -eq 0) -and $pos.distance -gt 31){
            $x=([double]$pos.x).ToString('0.###',$fmt); $z=([double]$pos.z).ToString('0.###',$fmt)
            $null=Require "order move $x $z"
        }
        Advance 90
    }
    Close-Clean 'sale'
    $pass=@((Select-String -LiteralPath $script:out -Pattern 'WILDSALE052 PASS (?<json>\{.+\})$')|ForEach-Object {$_.Matches[0].Groups['json'].Value|ConvertFrom-Json})
    if($pass.Count -ne 1 -or $pass[0].receipts -ne 1 -or $pass[0].oldPack-$pass[0].newPack -ne 1 -or $pass[0].buyerClothAfter-$pass[0].buyerClothBefore -ne 1 -or $pass[0].buyerCatsBefore-$pass[0].buyerCatsAfter -ne $pass[0].price -or $pass[0].sellerCatsAfter-$pass[0].sellerCatsBefore -ne $pass[0].price){
        throw 'No single native paid sale with physical reconciliation. Do not retry the same session.'
    }
    $result=[ordered]@{scope='native-single-wild-Hiver-sale';physicalPaidSale=$true;receipt=$pass[0];freight=$false;cityOwnership=$false;completedRoute=$false}
    [IO.File]::WriteAllText((Join-Path $run 'SALE-PASS.json'),($result|ConvertTo-Json -Depth 6),$utf)
    $result|ConvertTo-Json -Depth 6
} finally {
    Stop-Owned
    foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$oldEnv[$key])}
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
}