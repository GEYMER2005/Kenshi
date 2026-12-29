$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Evidence.ps1')
$town='18205330-LEBDryWorkshop052QA-INGAME';$owner='18205332-LEBDryWorkshop052QA.mod'
$mine='44.11:18205333-LEBDryWorkshop052QA-INGAME';$mill='44.11:18205334-LEBDryWorkshop052QA-INGAME'
$raw='1515-gamedata.base';$who='7.2'
function Log($lane,$marker,$data){'mod       QA: '+$lane+' '+$marker+' '+($data|ConvertTo-Json -Compress -Depth 8)}
function Arm($mode){Log DRY_CARRY052 ARMED @{Tick=0;mode=$mode;town=$town;owner=$owner;donor=$mine;target=$mill}}
$start=Log WORKSHOP052 ARMED @{Tick=0;town=$town;owner=$owner;donor=$mine;target=$mill;readOnly=$true}
$base=@(
    (Log WORKSHOP052 EMPTY @{Tick=15;fixtureTown=$town;quarry=0;refineryInput=0;refineryOutput=0;readOnly=$true})
    (Log WORKSHOP052 OPERATOR @{Tick=500;actor=$who;record='18205335-LEBDryWorkshop052QA.mod';squad='18205336-LEBDryWorkshop052QA.mod';post=$mine;nativeClass='Civilian';orders=0})
    (Log WORKSHOP052 QUARRY @{Tick=5000;actor=$who;source=$mine;before=0;stock=1;raw=$raw;readOnly=$true;refineryInput=0;refineryOutput=0})
    (Log WORKSHOP052 END @{Tick=5000;outcome='native-quarry-output-only';pass=$true;transfers=0;ordersIssued=0;stockStaged=0})
)
function Transfer($code,$t,$v,$ss,$es,$sb,$eb,$si,$ei,$token){
    Log DRY_CARRY052 $code @{Tick=$t;mode='active';actor=$who;source=$mine;target=$mill;raw=$raw;token=$token;
        before=@{Tick=$t;Version=$v;Source=$ss;Bag=$sb;Target=$si};after=@{Tick=$t;Version=$v+1;Source=$es;Bag=$eb;Target=$ei}}
}
$tail=Log DRY_CARRY052 CONTROL @{Tick=6200;mode='control';actor=$who;source=$mine;target=$mill;raw=$raw;bag=0;refineryInput=0;refineryOutput=0;quarryStock=1;orders=0}
$control=@($start;(Arm control);$base;$tail)
$pick=Transfer PICKUP 5010 100 1 0 0 1 0 0 1
$put=Transfer PUT 5230 105 0 0 1 0 0 1 1
$wrong=Transfer PUT 5230 105 0 0 1 0 0 1 2
$walk=Log DRY_CARRY052 STATE @{Tick=5120;mode='active';actor=$who;step='Travelling';holdingGoal=$true;walkFrames=40}
$end=Log DRY_CARRY052 END @{Tick=5230;mode='active';pass=$true;actor=$who;terminal='put-sealed';save=$false;npcOrders=0}
$prefix=@($start;(Arm active);$base;$pick)
$active=@($prefix;$walk;$put;$end)
if((Confirm-Dry052Evidence $control control 6300 $true $true).transfers -ne 0){throw 'Control expected zero.'}
if((Confirm-Dry052Evidence $active active 5231 $true $true).transfers -ne 1){throw 'Active expected one.'}
function Reject([string]$name,[scriptblock]$test){$rejected=$false;try{&$test|Out-Null}catch{$rejected=$true};if(!$rejected){throw "Accepted invalid $name"}}
Reject next-tick {Confirm-Dry052Evidence $active active 5232 $true $true}
Reject other-token {Confirm-Dry052Evidence @($prefix;$walk;$wrong;$end) active 5231 $true $true}
Reject no-held-walk {Confirm-Dry052Evidence @($prefix;$put;$end) active 5231 $true $true}
Reject unclean {Confirm-Dry052Evidence $active active 5231 $false $true}
Reject saved {Confirm-Dry052Evidence $active active 5231 $true $false}
Reject mixed-arm {Confirm-Dry052Evidence @($control;$pick) control 6300 $true $true}
$blocked=Log DRY_CARRY052 END @{Tick=5001;mode='active';pass=$false;actor=$who;terminal='blocked';outcome='no-strict-outdoor-contact-candidates';save=$false;npcOrders=0}
try {
    Confirm-Dry052Evidence @($start;(Arm active);$base;$blocked) active 5002 $true $true | Out-Null
    throw 'Accepted blocked run.'
} catch {
    if($_.Exception.Message -cne 'Active stopped before pickup: no-strict-outdoor-contact-candidates.'){throw}
}
Reject duplicate {Confirm-Dry052Evidence @($prefix;$walk;$put;$put;$end) active 5231 $true $true}
'PASS paired marker acceptance and eight refusals (synthetic only, no game).'

$diagEnd=Log DRY_CARRY052 DIAGNOSTIC @{Tick=18000;mode='diagnose';readOnly=$true;outcome='no-qualified-virgin-edge'}
$interruption=Log DRY_CARRY052 INTERRUPTION @{Tick=4905;mode='diagnose';readOnly=$true;actor=$who;state=@{Combat=$true}}
$passive=@($start;(Arm diagnose);$interruption;$diagEnd)
if((Confirm-Dry052Diagnosis $passive 18001 $true $true).transferProof){throw 'Passive never proves transfer.'}
Reject diag-action {Confirm-Dry052Diagnosis @($start;(Arm diagnose);$pick;$diagEnd) 18001 $true $true}
Reject diag-early {Confirm-Dry052Diagnosis $passive 17999 $true $true}
Reject diag-save {Confirm-Dry052Diagnosis $passive 18001 $true $false}
Reject diag-missing {Confirm-Dry052Diagnosis @($start;(Arm diagnose)) 18001 $true $true}
'PASS passive diagnostic record and four refusals (synthetic only, no game).'

$geo=Log DRY_CARRY052 GEOMETRY @{Tick=5709;mode='diagnose';readOnly=$true;actor=$who;geometry=@{reject=4}}
$geoEnd=Log DRY_CARRY052 DIAGNOSTIC @{Tick=5709;mode='diagnose';readOnly=$true;actor=$who;outcome='gate-pass-no-action'}
if(!(Confirm-Dry052Diagnosis @($start;(Arm diagnose);$geo;$geoEnd) 5851 $true $true).geometryRecorded){throw 'Expected exact geometry witness.'}
Reject diag-geometry-duplicate {Confirm-Dry052Diagnosis @($start;(Arm diagnose);$geo;$geo;$geoEnd) 5851 $true $true}
Reject diag-geometry-no-edge {Confirm-Dry052Diagnosis @($start;(Arm diagnose);$geo;$diagEnd) 18001 $true $true}
'PASS live-bound geometry schema (synthetic only, no game).'
