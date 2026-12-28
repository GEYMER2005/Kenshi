[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedSourceGame,
    [Parameter(Mandatory)][string]$DataPackage,
    [Parameter(Mandatory)][string]$AnnexPackage,
    [ValidateRange(35000,49000)][int]$Port=38456,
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
$run=Join-Path $local ('Kenshi-DepotAnnex052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
if(Test-Path -LiteralPath $run){throw 'QA run must be new.'}
$game=Join-Path $run 'game'
$profile=Join-Path $run 'profile'
$isolatedClient=Join-Path $run 'client'
$slotName='Bridge-QA-DepotAnnex052'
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
$probeName='LEBDepotAnnex052QA'
Stage-Package $DataPackage $dataName 'Kenshi-AuthoredDepot052-Package-'
Stage-Package $AnnexPackage $probeName 'Kenshi-DepotAnnex052-Package-'
[IO.File]::WriteAllLines((Join-Path $run 'annex.mods.cfg'),[string[]]@("$dataName.mod","$probeName.mod"),$utf)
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
function Start-Stage([string]$stage,[switch]$Fresh){
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){
        throw 'Game/QA client slot occupied. No user process will be stopped.'
    }
    if(@(PortListener).Count -ne 0){throw 'The QA control port is already in use.'}
    $cfg=Join-Path $run "annex.mods.cfg"
    $script:out=Join-Path $run "$stage.out.txt"
    $err=Join-Path $run "$stage.err.txt"
    $script:responses=Join-Path $run "$stage.control.jsonl"
    $env:MEITOU_LOG_NAME="annex-$stage.log"
    $env:LEB052_DEPOT_ANNEX_QA=if($Fresh){''}elseif($stage -ceq 'bootstrap'){'prepare-read'}else{'read'}
    $arg=@('--no-gpu','--action-log','off','--control-port',"$Port",
        '--mods-cfg',('"{0}"' -f $cfg),'--quit-after','240')
    if($Fresh){$arg+=@('--new-game','"Гражданин Империи"')}
    else{$arg+=@('--load',('"{0}"' -f $slot))}
    $script:proc=Start-Process -FilePath $exe -WorkingDirectory $profile -ArgumentList $arg -WindowStyle Hidden -RedirectStandardOutput $script:out -RedirectStandardError $err -PassThru
    try{$script:proc.PriorityClass='BelowNormal'}catch{}
    $deadline=[DateTime]::UtcNow.AddSeconds(115)
    do{
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "$stage world did not boot."}
        if((Test-Path -LiteralPath $script:out) -and (Log 'no-gpu\s+world ready')){break}
        Start-Sleep -Milliseconds 250
    }while($true)
    if(!(Log '2 enabled, 2 loaded, 0 problems') -or
        !(Log 'mod\s+leb-depot-annex-052-qa: loaded from') -or !(Log '1 code mod\(s\) enabled')){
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
function Ask([ValidatePattern('^(speed 0|step 300|quit|tp 55400 -94710|camera focus 55400 -94710|observe --radius 1800|order move -?[0-9]+(?:\.[0-9]+)? -?[0-9]+(?:\.[0-9]+)?|quicksave Bridge-QA-(?:DepotAnnex052|AnnexBootstrap052))$')][string]$cmd){
    $id="annex-fixture-"+(++$script:seq)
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

$oldEnv=@{}
$envKeys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_DEPOT_ANNEX_QA'
foreach($key in $envKeys){$oldEnv[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:seq=0;$script:proc=$null;$script:tcp=$null
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeDepotAnnex052')
$locked=$false
try {
    $locked=$gate.WaitOne(0)
    if(!$locked){throw 'Another depot annex runner holds the exclusive mutex.'}
    $env:KENSHI_PATH=$game
    $env:MEITOU_DATA_DIR=$profile
    Start-Stage 'seed' -Fresh
    $null=Require 'tp 55400 -94710'
    $null=Require 'camera focus 55400 -94710'
    Advance 300; Advance 300; Advance 300
    $at=(Require 'observe --radius 1800').data.origin
    if($at.Count -ne 3 -or [Math]::Abs([double]$at[0]-55400) -gt 100 -or [Math]::Abs([double]$at[2]+94710) -gt 100){
        throw 'Fresh observer did not reach the annex QA exterior. No Save As.'
    }
    $finalSlot=$slot
    $bootName='Bridge-QA-AnnexBootstrap052'
    $slot=Join-Path $profile "save\$bootName"
    if(Test-Path -LiteralPath $slot){throw 'Exact isolated bootstrap already exists.'}
    $null=Require "quicksave $bootName"
    $deadline=[DateTime]::UtcNow.AddSeconds(40)
    while(!(Test-Path -LiteralPath (Join-Path $slot 'quick.save') -PathType Leaf)){
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'Native bootstrap Save As was not written.'}
        Start-Sleep -Milliseconds 250
    }
    Close-Clean 'seed'
    $bootSlot=$slot
    $bootFingerprint=@(SlotFingerprint)
    Start-Stage 'bootstrap'
    for($n=0;$n -lt 38 -and !(Log 'ANNEX052_BOOT_READY ');$n++){Advance 300}
    if(!(Log 'ANNEX052_BOOT_READY ')){
        Close-Clean 'bootstrap'
        throw 'Exact annex zone not yet natively visited; no final Save As.'
    }
    $slot=$finalSlot
    if(Test-Path -LiteralPath $slot){throw 'Exact isolated final Save As slot already exists.'}
    $null=Require "quicksave $slotName"
    $deadline=[DateTime]::UtcNow.AddSeconds(40)
    while(!(Test-Path -LiteralPath $save -PathType Leaf)){
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'Native exact annex Save As not written.'}
        Start-Sleep -Milliseconds 250
    }
    Close-Clean 'bootstrap'
    $slot=$bootSlot
    if(@(Compare-Object -ReferenceObject $bootFingerprint -DifferenceObject @(SlotFingerprint) -CaseSensitive).Count){throw 'Native bootstrap slot changed.'}
    $slot=$finalSlot
    if(!(Test-Path -LiteralPath (Join-Path $slot 'zone\zone.44.11.zone') -PathType Leaf)){throw 'Archived exact annex zone is still absent.'}
    $initial=@(SlotFingerprint)
    Start-Stage 'cold'
    for($n=0;$n -lt 55 -and !(Log 'ANNEX052_EMPTY_NAV |ANNEX052_END ');$n++){Advance 300}
    $empty=@(Select-String -LiteralPath $script:out -Pattern 'ANNEX052_EMPTY town=18205206-LEBAuthoredDepot052QA-INGAME parent=\S+ state=\S+ owner=[0-9]+ fixture=44\.11:18205201-LEBAuthoredDepot052QA-INGAME/0 containerRecord=654-gamedata.base .* empty=True diskEmpty=True exactNativeGrid=True homeRefs=0 shopRefs=0$' | ForEach-Object Line)
    $route=@(Select-String -LiteralPath $script:out -Pattern ('ANNEX052_EMPTY_NAV town=18205206-LEBAuthoredDepot052QA-INGAME owner=[0-9]+ fixture=44\.11:18205201-LEBAuthoredDepot052QA-INGAME/0 containerRecord=654-gamedata.base empty=True door=\S+ doorMotion=\S+ locked=False outside=(?<x>-?[0-9.]+),(?<y>-?[0-9.]+),(?<z>-?[0-9.]+) contact=(?<cx>-?[0-9.]+),(?<cy>-?[0-9.]+),(?<cz>-?[0-9.]+) '))
    if($empty.Count -eq 1 -and $route.Count -eq 1 -and !(Log 'ANNEX052_END ')){
        $want=$route[0].Matches[0].Groups
        $fmt=[Globalization.CultureInfo]::InvariantCulture
        function Coord([string]$part){$ok=[double]::Parse($want[$part].Value,$fmt);if(![double]::IsFinite($ok)){throw 'Invalid native path coordinate'};$ok}
        $outsideX=Coord 'x';$outsideZ=Coord 'z';$insideX=Coord 'cx';$insideZ=Coord 'cz'
        if([Math]::Abs($outsideX-55400) -gt 240 -or [Math]::Abs($outsideZ+94880) -gt 240 -or
           [Math]::Abs($insideX-55375.297) -gt 30 -or [Math]::Abs($insideZ+94973.37) -gt 30){throw 'Native path points disagree with exact annex.'}
        $null=Require "order move $($outsideX.ToString('0.###',$fmt)) $($outsideZ.ToString('0.###',$fmt))"
        $reached=$false
        for($n=0;$n -lt 10 -and !(Log 'ANNEX052_END ');$n++){
            Advance 300
            $at=(Require 'observe --radius 1800').data.origin
            if($at.Count -eq 3 -and [Math]::Abs([double]$at[0]-$outsideX) -le 25 -and [Math]::Abs([double]$at[2]-$outsideZ) -le 25){$reached=$true;break}
        }
        if($reached -and !(Log 'ANNEX052_END ')){
            $null=Require "order move $($insideX.ToString('0.###',$fmt)) $($insideZ.ToString('0.###',$fmt))"
            for($n=0;$n -lt 20 -and !(Log 'ANNEX052_END ');$n++){Advance 300}
        }
    }
    Close-Clean 'cold'
    $last=@(SlotFingerprint)
    if($initial.Count -ne $last.Count -or @(Compare-Object -ReferenceObject $initial -DifferenceObject $last -CaseSensitive).Count -ne 0){
        throw 'The pristine isolated annex slot files changed.'
    }
    $ends=@(Select-String -LiteralPath $script:out -SimpleMatch 'ANNEX052_END ' | ForEach-Object Line)
    $passed=$empty.Count -eq 1 -and $route.Count -eq 1 -and $ends.Count -eq 1 -and $ends[0] -cmatch 'ANNEX052_END pass=True town=18205206-LEBAuthoredDepot052QA-INGAME fixture=44\.11:18205201-LEBAuthoredDepot052QA-INGAME/0 empty=True actualContact=.*pathWitness=True readOnly=True custodyAuthorized=False'
    $result=[ordered]@{scope='native-empty-authored-annex';nativeDiskAndLiveEmpty=($empty.Count -eq 1);portalDirectionProved=($route.Count -eq 1);
                      realPlayerContact=$passed;unchangedSlot=$true;freight=$false;cargoMoved=$false;custodyAuthorized=$false;terminal=$ends}
    [IO.File]::WriteAllText((Join-Path $run 'OBSERVATION.json'),($result|ConvertTo-Json -Depth 4),$utf)
    $result|ConvertTo-Json -Depth 4
} finally {
    Stop-Owned
    foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$oldEnv[$key])}
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
}