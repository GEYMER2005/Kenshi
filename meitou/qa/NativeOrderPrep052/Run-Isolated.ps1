[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedSourceGame,
    [Parameter(Mandatory)][string]$Dotnet,
    [ValidateRange(35000,49000)][int]$Port=38443,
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
$run=Join-Path $local ('Kenshi-OrderCold052-Run-'+(Get-Date -Format 'yyyyMMdd-HHmmssfff'))
if(Test-Path -LiteralPath $run){throw 'QA run must be new.'}
$game=Join-Path $run 'game'
$profile=Join-Path $run 'profile'
$isolatedClient=Join-Path $run 'client'
$slotName='Bridge-QA-OrderCold052'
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
function Stage-Mod([string]$name,[string]$project,[string]$dll,[string]$manifest){
    $out=Join-Path $run "build-$name"
    & $Dotnet build $project -c Release -o $out "-p:MeitouClientDirectory=$isolatedClient"
    if($LASTEXITCODE){throw "Build failed: $name"}
    $directory=Join-Path $game "mods\$name"
    New-Item -ItemType Directory -Path $directory|Out-Null
    Copy-Item -LiteralPath (Join-Path $out $dll) -Destination $directory
    Copy-Item -LiteralPath $manifest -Destination (Join-Path $directory 'meitou.json')
    $w=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $directory "$name.mod"),[IO.FileMode]::CreateNew))
    try{
        $w.Write([int]16);$w.Write([int]1)
        foreach($line in 'GEYMER2005',"$name isolated acceptance",'',''){
            $b=[Text.Encoding]::UTF8.GetBytes($line);$w.Write([int]$b.Length);$w.Write($b)
        }
        $w.Write([int]1);$w.Write([int]0)
    }finally{$w.Dispose()}
    [IO.File]::WriteAllLines((Join-Path $run "$name.cfg"),[string[]]@("$name.mod"),$utf)
}
$surveyRoot=Join-Path $PSScriptRoot '..\NativeOrderSurvey052'
Stage-Mod 'LebOrderPrepQa052' (Join-Path $PSScriptRoot 'NativeOrderPrep052.csproj') 'LebOrderPrepQa052.dll' (Join-Path $PSScriptRoot 'meitou.json')
Stage-Mod 'LebOrderSurveyQa052' (Join-Path $surveyRoot 'NativeOrderSurvey052.csproj') 'LebOrderSurveyQa052.dll' (Join-Path $surveyRoot 'meitou.json')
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
function Start-Stage([string]$stage,[string]$mod,[string]$modId,[switch]$Fresh){
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){
        throw 'Game/QA client slot occupied. No user process will be stopped.'
    }
    if(@(PortListener).Count -ne 0){throw 'The QA control port is already in use.'}
    $cfg=Join-Path $run "$mod.cfg"
    $script:out=Join-Path $run "$stage.out.txt"
    $err=Join-Path $run "$stage.err.txt"
    $script:responses=Join-Path $run "$stage.control.jsonl"
    $env:MEITOU_LOG_NAME="order-fixture-$stage.log"
    $env:LEB052_ORDER_PREP=if($Fresh){'fixture-setup-conserved'}else{''}
    $env:LEB052_ORDER_SURVEY_MODE=if($Fresh){''}else{'copy'}
    $env:LEB052_ORDER_SURVEY_SLOT=if($Fresh){''}else{$slotName}
    $env:LEB052_ORDER_STAGE=''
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
    if(!(Log '1 enabled, 1 loaded, 0 problems') -or
        !(Log ('mod\s+'+[regex]::Escape($modId)+': loaded from'))){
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
function Ask([string]$cmd){
    $id="order-fixture-"+(++$script:seq)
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
function JsonRows([string]$pattern){
    foreach($row in @(Select-String -LiteralPath $script:out -Pattern $pattern)){
        $row.Matches[0].Groups['json'].Value
    }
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
$envKeys='KENSHI_PATH','MEITOU_DATA_DIR','MEITOU_LOG_NAME','LEB052_ORDER_PREP','LEB052_ORDER_SURVEY_MODE','LEB052_ORDER_SURVEY_SLOT','LEB052_ORDER_STAGE'
foreach($key in $envKeys){$oldEnv[$key]=[Environment]::GetEnvironmentVariable($key)}
$script:seq=0;$script:proc=$null;$script:tcp=$null
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeOrderFixture052')
$locked=$false
try{
    $locked=$gate.WaitOne(0)
    if(!$locked){throw 'Another dedicated order-fixture runner holds the exclusive mutex.'}
    $env:KENSHI_PATH=$game
    $env:MEITOU_DATA_DIR=$profile

    Start-Stage 'prep' 'LebOrderPrepQa052' 'leb-order-prep-052-qa' -Fresh
    for($i=0;$i -lt 17 -and !(Log 'LEB_ORDER_PREP052 READY ');$i++){
        $fault="system 'leb-native-order-prep-052' stopped for this world"
        if((Log $fault) -or (Select-String -LiteralPath (Join-Path $run 'prep.err.txt') -SimpleMatch $fault -Quiet)){
            throw 'Native preparation probe threw; not saving. See prep.err.txt.'
        }
        if(Log 'LEB_ORDER_PREP052 FAIL '){throw 'Setup failed in the dedicated scene; not saving. See prep.out.txt.'}
        Advance 300
    }
    $staged=@(JsonRows 'LEB_ORDER_PREP052 STAGED (?<json>\{.+\})$')
    $config=@(JsonRows 'LEB_ORDER_PREP052 CONFIG (?<json>\{.+\})$')
    $ready=@(Select-String -LiteralPath $script:out -Pattern 'LEB_ORDER_PREP052 READY save-as Bridge-QA-OrderCold052;')
    if($staged.Count -ne 1 -or $config.Count -ne 1 -or $ready.Count -ne 1 -or (Log 'LEB_ORDER_PREP052 FAIL ')){
        throw 'Unique STAGED/CONFIG/READY evidence missing; seed will not be saved.'
    }
    # Keep emitted decimal tokens byte-for-byte; never reserialize native UInt64s.
    $doc=[Text.Json.JsonDocument]::Parse($config[0])
    try{
        $co=$doc.RootElement
        $expected=[ordered]@{}
        foreach($k in 'Counter','Depot','Owner','Record'){
            $expected[$k]=$co.GetProperty($k).GetString()
            if([string]::IsNullOrWhiteSpace($expected[$k])){throw "Bad emitted $k"}
        }
        foreach($k in 'Buyer','Seller','Porter'){
            $id=$co.GetProperty($k).GetUInt64()
            if($id -eq 0){throw "Zero native $k ID"}
            $expected[$k]=$id.ToString([Globalization.CultureInfo]::InvariantCulture)
        }
        $expected['Units']=$co.GetProperty('Units').GetInt32()
        if($expected.Units -ne 2 -or $expected.Counter -ceq $expected.Depot -or
            @(@($expected.Buyer,$expected.Seller,$expected.Porter)|Select-Object -Unique).Count -ne 3){
            throw 'Unexpected emitted order configuration.'
        }
    }finally{$doc.Dispose()}
    $setup=$staged[0]|ConvertFrom-Json
    if(!$setup.setupOnly -or $setup.record -cne $expected.Record -or $setup.target -cne $expected.Counter -or
       $setup.supplier -ceq $expected.Counter -or $setup.targetShelf -ne 0 -or
       $setup.sourceBefore-$setup.sourceAfter -ne $expected.Units -or
       $setup.depotBefore -ne 0 -or $setup.depotAfter -ne $expected.Units){
        throw 'Independent native conserved-staging witness did not match CONFIG.'
    }
    [IO.File]::WriteAllText((Join-Path $profile 'order-cold-052.json'),$config[0],$utf)
    if(Test-Path -LiteralPath $slot){throw 'Exact isolated Save As slot already exists.'}
    $null=Require "quicksave $slotName"
    $deadline=[DateTime]::UtcNow.AddSeconds(36)
    while(!(Test-Path -LiteralPath $save -PathType Leaf)){
        if($script:proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'Native Save As did not write the exact QA slot.'}
        Start-Sleep -Milliseconds 250
    }
    Close-Clean 'prep'
    $initial=@(SlotFingerprint)
    $idsPath=Join-Path $slot 'meitou-mods\character-ids.json'
    if(!(Test-Path -LiteralPath $idsPath -PathType Leaf)){throw 'Native save lacks stable actor sidecar.'}
    $idsDoc=[Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($idsPath))
    try{
        $actualIds=@($idsDoc.RootElement.GetProperty('characters').EnumerateArray()|ForEach-Object{
            $_.GetProperty('id').GetUInt64().ToString([Globalization.CultureInfo]::InvariantCulture)
        })
        foreach($k in 'Buyer','Seller','Porter'){
            if(@($actualIds|Where-Object {$_ -ceq $expected[$k]}).Count -ne 1){throw "Seed sidecar did not persist exact $k ID."}
        }
    }finally{$idsDoc.Dispose()}
    "PREPARED NATIVE SEED; slot=$slot; validated raw u64 IDs; no order executed."

    Start-Stage 'survey' 'LebOrderSurveyQa052' 'leb-order-survey-052-qa'
    for($n=0;$n -lt 10;$n++){Advance 300}
    Close-Clean 'survey'
    $last=@(SlotFingerprint)
    if($initial.Count -ne $last.Count -or @(Compare-Object -ReferenceObject $initial -DifferenceObject $last -CaseSensitive).Count -ne 0){
        throw 'The isolated named seed changed during the read-only survey.'
    }
    $summaries=@(JsonRows 'LEB_ORDER_SURVEY052 summary (?<json>\{.+\})$')
    if($summaries.Count -eq 0){throw 'Exact copied slot did not activate Survey; see survey.out.txt.'}
    $pairs=@(JsonRows 'LEB_ORDER_SURVEY052 pair (?<json>\{.+\})$'|ForEach-Object {$_|ConvertFrom-Json})
    $exact=@($pairs|Where-Object {
        $_.counter -ceq $expected.Counter -and $_.depot -ceq $expected.Depot -and
        $_.owner -ceq $expected.Owner -and $_.record -ceq $expected.Record
    })
    $restored=@($exact | Where-Object {
        $_.depotQty -eq $expected.Units -and $_.buyer -ceq $expected.Buyer -and
        $_.seller -ceq $expected.Seller -and $_.porter -ceq $expected.Porter -and
        $_.contact -gt 0 -and $_.spaceInContact -gt 0
    })
    if($restored.Count -eq 0){
        $seen=if($exact.Count){$exact[-1]|ConvertTo-Json -Compress -Depth 4}else{'No exact counter/depot/owner/SKU pair observed.'}
        throw "COLD WITNESS MISSING. $seen Last bounded summary: $($summaries[-1]) No measured order was attempted."
    }
    $result=[ordered]@{stage='seed-readiness-only';windowQuoteTested=$false;orderAttempted=$false;
        slotUnchanged=$true;witness=$restored[-1]}
    [IO.File]::WriteAllText((Join-Path $run 'FIXTURE-RESTORED.json'),($result|ConvertTo-Json -Depth 6),$utf)
    'PASS cold fixture readiness: exact native stock and actors were observed; unchanged seed; no order or GUI confirmation tested.'
    $result|ConvertTo-Json -Depth 6
}finally{
    Stop-Owned
    foreach($key in $envKeys){[Environment]::SetEnvironmentVariable($key,$oldEnv[$key])}
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
}
