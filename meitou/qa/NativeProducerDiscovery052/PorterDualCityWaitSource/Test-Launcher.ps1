$ErrorActionPreference='Stop'
$errs=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Isolated.ps1'),[ref]$null,[ref]$errs)
if($errs){throw 'Launcher parse errors'}
foreach($fn in 'Start-Stage','Cmd'){
    $found=@($ast.FindAll({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $fn},$true))
    if($found.Count -ne 1){throw "Not exactly one $fn"}
    . ([scriptblock]::Create($found[0].Extent.Text))
}
$stage=[pscustomobject]@{Run='D:\dummy';Profile='D:\dummy\profile';Config='D:\dummy\mods.cfg';Game='D:\dummy\game';Exe='NEVER.exe'}
$Port=38484;$lim=[long]3;$VerifyOnly=$false;$LaunchApproved=$true;$dLabLease='offline-only'
$script:starts=0;$script:connected=0
function Assert-LEB052DLabIdle {if($args[0] -cne 'offline-only'){throw 'wrong lease'}}
function Test-Path {if($args[1] -like '*save'){return $script:mode -eq 'save'};return $true}
function Start-Sleep {throw 'No sleep in mock'}
function Listen {
    if($script:mode -eq 'occupied'){return [pscustomobject]@{OwningProcess=9000}}
    if($script:startedNow){return [pscustomobject]@{OwningProcess=if($script:mode -eq 'foreign'){9000}else{777}}}
}
function Log([string]$p){if($script:mode -eq 'mods' -and $p -match '3 enabled, 3 loaded'){return $false};return $true}
function Start-Process {
    param($FilePath,$WorkingDirectory,$ArgumentList,$WindowStyle,$RedirectStandardOutput,$RedirectStandardError,[switch]$PassThru)
    $script:starts++;$script:startedNow=$true
    if($FilePath -cne 'NEVER.exe' -or ($ArgumentList -contains '--load') -or !($ArgumentList -contains '--no-gpu') -or
       $ArgumentList[[Array]::IndexOf($ArgumentList,'--new-game')+1] -cne '"LEB QA City Porter Dual Scout"' -or
       $env:LEB052_PORTERDUAL_CITYWAIT_OPT -cne 'EXACT-AUTHORED-DUAL-PORTER-CITY-WAIT-NODE-PLAN'){
        throw 'wrong exact authored startup'
    }
    $proc=[pscustomobject]@{Id=777;HasExited=$false;ProcessorAffinity=[IntPtr]0}
    if($script:mode -eq 'limits'){
        $proc|Add-Member -MemberType ScriptProperty -Name PriorityClass -Value {[Diagnostics.ProcessPriorityClass]::Normal} -SecondValue {param($value)}
    }else{
        $proc|Add-Member -NotePropertyName PriorityClass -NotePropertyValue ([Diagnostics.ProcessPriorityClass]::Normal)
    }
    return $proc
}
function Connect-Control {$script:connected++}
function Check([string]$mode,[string]$want){
    $script:startedNow=$false;$script:mode=$mode
    try{Start-Stage $stage}catch{if($_.Exception.Message -like "$want*"){return};throw};throw 'Expected refusal'
}
$VerifyOnly=$true;Check good 'No authorized CityPorter';$VerifyOnly=$false
Check save 'Fresh authored start'
Check occupied 'D QA loopback port'
Check foreign 'Unexpected D QA native'
Check mods 'Unexpected D QA native'
Check limits 'CityPorterCityWait child process failed CPU limits'
if($script:starts -ne 3 -or $script:connected){throw 'Invalid stage connected or launched'}
$script:startedNow=$false;$script:mode='good'
Start-Stage $stage
if($script:starts -ne 4 -or $script:connected -ne 1 -or $script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
   [long]$script:owned.ProcessorAffinity -ne 3){throw 'Exact success path did not read back limits'}
'PASS: exact mocked authored boot/no GPU/owned port and refuse save/foreign port/limit/VerifyOnly'
$script:tcp='offline';$script:seq=0
$script:writer=[IO.StringWriter]::new()
$script:reader=[IO.StringReader]::new((@('{"id":"porter-citywait-1","ok":true}','{"id":"porter-citywait-2","ok":true}','{"id":"porter-citywait-3","ok":true}') -join [Environment]::NewLine))
$utf=[Text.UTF8Encoding]::new($false)
$script:responses=Join-Path 'D:\Kenshi-LEB-Test' ('EyeWater052-Mock-'+[Guid]::NewGuid()+'.jsonl')
function Reject([string]$cmd){try{$null=Cmd $cmd}catch{if($_.Exception.Message -like '*parameter*'){return};throw};throw 'unexpected prohibited command accepted'}
try{
    foreach($cmd in 'quicksave bad','order move 1 1','door open','tp 1 1','speed 1','step 999'){Reject $cmd}
    if($script:writer.ToString()){throw 'Forbidden command reached mocked writer'}
    foreach($cmd in 'speed 0','step 30','quit'){$null=Cmd $cmd}
    if((($script:writer.ToString().Trim() -split '\r?\n') -join ';') -cne 'porter-citywait-1 speed 0;porter-citywait-2 step 30;porter-citywait-3 quit'){throw 'wrong exact allowlist writes'}
    'PASS: actual Cmd allows native pause/fixed step/quit only'
}finally{
    Microsoft.PowerShell.Management\Remove-Item -LiteralPath $script:responses -ErrorAction SilentlyContinue
}
foreach($fn in 'Distance3','NodeDetail','Dual-Status','City-Status','City-PathStatus'){
    . ([scriptblock]::Create($ast.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $fn},$true).Extent.Text))
}
function Mock-NodeDetail([int]$count,[int]$initial,[int]$selected,[double]$snap,[string]$site,[string]$record){
    $nodes=@()
    for($i=0;$i -lt $count;$i++){
        $raw=@{X=(10*$i);Y=0;Z=50};$floor=@{X=(10*$i);Y=$snap;Z=50}
        $nodes+=,@{Index=$i;Id="node$i";Raw=$raw;Floor=$floor;NativeMarkerFromFloor=$raw;RawExteriorLoaded=$true;RawWalkable=$true;RawOnSurface=$true;
            FloorExteriorLoaded=$true;FloorWalkable=$true;FloorOnSurface=$true;Stand=$true;StandDelta=0;DetachedNativeContact=$true}
    }
    $origin=@{X=0;Y=0;Z=0}
    $rejections=@($nodes|ForEach-Object {@{Index=$_.Index;flags=0;OriginDistance=(Distance3 $origin $_.Floor)}})
    @{tick=12;site=$site;record=$record;from=$origin;original=$nodes[$initial].Raw;candidates=$nodes;rejections=$rejections;chosen=$selected;
        originalIndex=$initial;alternate=($selected -ne $initial);snap=$snap;readOnly=$true}
}
$donor=Mock-NodeDetail 6 1 3 7.442383 '44.11:18205503-LEBCityPorterDual052QA-INGAME' '2073-gamedata.base'
$recipient=Mock-NodeDetail 8 2 2 0.6 '44.11:18205504-LEBCityPorterDual052QA-INGAME' '1863-gamedata.base'
function JSONLine($d){'mod: PORTERCITYWAIT052_NODE_DETAIL '+($d|ConvertTo-Json -Compress -Depth 9)}
$pass=@(
 'mod: PORTERCITYWAIT052_VIRGIN tick=1 stock=0 input=0'
 'mod: PORTERCITYWAIT052_MINER tick=3 actor=30.1 nativeOperate=True'
 'mod: PORTERCITYWAIT052_STOCK tick=9 miner=30.1 stock=1 existingNativeOutput=True'
 'mod: PORTERCITYWAIT052_OFFER tick=10 actor=31.2 nonce=1 slot=0 sku=native-record stock=1 expires=610'
 'mod: PORTERCITYWAIT052_START tick=11 actor=31.2 nonce=1 nativeCallback=True holdPending=True'
 'mod: PORTERCITYWAIT052_HOLD tick=11 actor=31.2 nonce=1 nativeHeld=True chooserAccepted=True'
 (JSONLine $donor)
 (JSONLine $recipient)
 'mod: PORTERCITYWAIT052_NODE tick=12 actor=31.2 site=44.11:18205503-LEBCityPorterDual052QA-INGAME original=1 chosen=3 snap=7.442383 alternate=True detachedNativeContact=True readOnly=True'
 'mod: PORTERCITYWAIT052_NODE tick=12 actor=31.2 site=44.11:18205504-LEBCityPorterDual052QA-INGAME original=2 chosen=2 snap=0.6 alternate=False detachedNativeContact=True readOnly=True'
 'mod: PORTERCITYWAIT052_LEG tick=13 actor=31.2 leg=1 complete=True exact=True walked=False'
 'mod: PORTERCITYWAIT052_LEG tick=14 actor=31.2 leg=2 complete=True exact=True walked=False'
 'mod: PORTERCITYWAIT052_QUERY_COMPLETE tick=14 actor=31.2 nonce=1 donorPlanOnly=True recipientPlanOnly=True walked=False cargo=False'
 'mod: PORTERCITYWAIT052_NATIVE_END tick=40 actor=31.2 nonce=1 reason=Displaced'
 'mod: PORTERCITYWAIT052_END pass=True tick=40 actor=31.2 nonce=1 reason=native-authored-node-two-leg-plan-no-custody nativeProspectiveOnly=True walked=False custody=False stockMutation=False'
)
if((Dual-Status $true $pass) -cne 'native-authored-node-two-leg-plan-only'){throw 'exact native prospective trace refused'}
$bad=Mock-NodeDetail 6 1 3 7.442383 '44.11:18205503-LEBCityPorterDual052QA-INGAME' '2073-gamedata.base'
$bad.candidates[3].NativeMarkerFromFloor=$bad.candidates[1].Raw
foreach($rows in @(@(),@($pass[1..14]),@($pass[0..5],(JSONLine $bad),$pass[7..14]),
    @($pass[0..7],$pass[8].Replace('chosen=3','chosen=4'),$pass[9..14]),
    @($pass[0..9],$pass[10].Replace('walked=False','walked=True'),$pass[11..14]),
    @($pass[0..13],$pass[14].Replace('nonce=1','nonce=2')),
    @($pass[0..11],'mod: PORTERCITYWAIT052_WALK tick=14 actor=31.2',$pass[12..14]))){
    if((Dual-Status $true $rows) -cne 'native-negative'){throw 'false prospective trace'}
}
if((Dual-Status $false $pass) -cne 'native-negative'){throw 'unarmed prospective trace'}
'PASS: exact distinct miner + held porter and exact selected authored node/marker/floor/contact details matched both two-leg no-walk route receipts; foreign/mismatch/walk negatives'
$local=@($pass[0..2])+@('mod: PORTERCITYWAIT052_CITY_READY tick=10 actor=31.2 nativeNodeGeometry=True cityCap=True noMovement=True')+@($pass[3..14])
if((City-Status $true $local) -cne 'native-authored-node-two-leg-plan-only'){throw 'exact local near-idle window receipt refused'}
if((City-Status $true $pass) -cne 'native-negative'){throw 'missing local pre-offer qualification accepted'}
if((City-Status $true @($local[0..2],$local[3].Replace('31.2','31.3'),$local[4..15])) -cne 'native-negative'){throw 'foreign local window accepted'}
$far=Mock-NodeDetail 6 1 3 7.442383 '44.11:18205503-LEBCityPorterDual052QA-INGAME' '2073-gamedata.base'
$far.rejections[3].flags=512
$far.rejections[3].OriginDistance=683.87
if((City-Status $true @($local[0..6],(JSONLine $far),$local[8..15])) -cne 'native-negative'){throw 'far origin rejection accepted'}
'PASS: exact local pre-offer same-actor native window and measured far-origin receipt negatives'
# Additional independent path receipt controls. Keep the two endpoint cuts exact.
$recipient.from=$donor.candidates[3].Floor
$recipient.rejections=@($recipient.candidates|ForEach-Object {@{Index=$_.Index;flags=0;OriginDistance=(Distance3 $recipient.from $_.Floor)}})
$local[8]=JSONLine $recipient
function PathLine([int]$leg,$from,$to,[int]$tick){
    'mod: PORTERCITYWAIT052_PATH_DETAIL '+(@{tick=$tick;actor='31.2';leg=$leg;request=$leg;sent=$tick-1;age=1;wallMs=0.1;from=$from;to=$to;points=@($from,$to);found=$true;unreachable=$false;provisional=$false;deadEnd=$false;exact=2;length=(Distance3 $from $to);withinCity=$true;readOnly=$true;town='18205500-LEBCityPorterDual052QA-INGAME';radius=937.5;endpointMax=1000;routeMax=1200}|ConvertTo-Json -Compress -Depth 9)
}
$path=@((PathLine 1 $donor.from $donor.candidates[3].Floor 13),(PathLine 2 $recipient.from $recipient.candidates[2].Floor 14))
if(!(City-PathStatus $local $path)){throw 'exact city path receipt not accepted'}
foreach($badPath in @($path[0].Replace('"provisional":false','"provisional":true'),$path[0].Replace('"withinCity":true','"withinCity":false'),$path[0].Replace('"routeMax":1200','"routeMax":1300'),$path[0].Replace('"actor":"31.2"','"actor":"31.3"'),$path[0].Replace('"exact":2','"exact":1'))){
    if(City-PathStatus $local @($badPath,$path[1])){throw 'invalid city path receipt accepted'}
}
if(City-PathStatus $local @($path[0])){throw 'missing second city path accepted'}
'PASS: exact native path point and length receipt, rejects provisional/foreign/over-cap/partial/missing legs'
foreach($badPath in @($path[0].Replace('"request":1','"request":3'),$path[0].Replace('"wallMs":0.1','"wallMs":8001'),$path[0].Replace('"age":1','"age":181'))){if(City-PathStatus $local @($badPath,$path[1])){throw 'invalid city query age/request receipt accepted'}}
'PASS: exact bounded asynchronous request and clocks in independent receipt'
