$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ColdDriver.ps1')
. (Join-Path $PSScriptRoot 'MockTrace.ps1')
$lab=Join-Path $PSScriptRoot ('mock-'+(Get-Date -Format yyyyMMdd-HHmmssfff));$warm=Join-Path $lab 'WarehouseProductCustody052-Paired-20000101-000000000-active-two'
$profile=Join-Path $warm 'profile';$log=Join-Path $warm 'stdout.txt';$cold=Join-Path $lab 'WarehouseProductCold052-Run-20000101-000000000\profile'
$null=New-Item -ItemType Directory -Path $profile,$cold
$native=@{Site=@{Owner='18205502-LEBWarehousePorter052QA.mod';Instance='18205514-LEBWarehousePorter052QA-INGAME';WorldLineage='mock-world'};Generation='mock-warm';RuntimeNonce=('A'*32);Product='580-gamedata.base';Units=1;X=0;Y=0;Tick=120;Digest=('C'*64)}
$marker='WAREHOUSE_COLD052 WARM '+($native|ConvertTo-Json -Compress -Depth 8)
$lines+=@($marker);[IO.File]::WriteAllLines($log,[string[]]$lines)
$script:calls=[Collections.Generic.List[string]]::new()
function AskMock([string]$c){$script:calls.Add($c);if($c -eq 'observe --radius 1800'){return @{tick=121;paused=$true}}
    if($c -eq 'quicksave Bridge-QA-WarehouseProduct052'){
        $slot=Join-Path $profile 'save\Bridge-QA-WarehouseProduct052';$null=New-Item -ItemType Directory -Path $slot
        [IO.File]::WriteAllText((Join-Path $slot 'quick.save'),'MOCK ONLY')
        [IO.File]::WriteAllText((Join-Path $slot 'zone.44.11.zone'),'MOCK ONLY')
        [IO.File]::AppendAllText($log,"save mock Bridge-QA-WarehouseProduct052: captured mock written in mock`n");return @{ok=$true}}
    throw 'Unexpected mock command'
}
$argsCut=@{WarmProfile=$profile;WarmLog=$log;RouteTick=101;FinalTick=121;Generation='mock-warm';AssertOwned={};Ask={param($c) AskMock $c};AssertRawAndRoute={$true}}
$verify=Invoke-WarehouseProductSaveCut @argsCut -VerifyOnly
if(!$verify.verified -or $script:calls.Count){throw 'VerifyOnly issued command'}
function Reject($test){$ok=$false;try{& $test|Out-Null;$ok=$true}catch{};if($ok){throw 'Expected refusal'}}
foreach($name in 'missing-marker','double-cargo','wrong-variant','wrong-owner','duplicate-marker','wrong-terminal'){
    $bad=@($lines)
    switch($name){
        'missing-marker'{$bad=$bad[0..($bad.Count-2)]}
        'double-cargo'{$bad[-1]=$marker.Replace('"Units":1','"Units":2')}
        'wrong-variant'{$bad[-1]=$marker.Replace(('C'*64),'invalid')}
        'wrong-owner'{$bad[-1]=$marker.Replace('18205502-LEBWarehousePorter052QA.mod','foreign')}
        'duplicate-marker'{$bad+=@($marker)}
        'wrong-terminal'{$bad[-2]=$bad[-2].Replace('"pass":true','"pass":false')}
    }
    [IO.File]::WriteAllLines($log,[string[]]$bad)
    Reject {Invoke-WarehouseProductSaveCut @argsCut -LaunchApproved}
    if($script:calls.Count){throw "Invalid $name issued native command"}
}
[IO.File]::WriteAllLines($log,[string[]]$lines)
$cut=Invoke-WarehouseProductSaveCut @argsCut -LaunchApproved
if(($script:calls -join ',') -cne 'observe --radius 1800,quicksave Bridge-QA-WarehouseProduct052,observe --radius 1800'){throw 'Wrong mock command sequence'}
$export=Complete-WarehouseProductWarmCut -Cut $cut -WarmLog $log -AssertOwned {} -Ask {param($c) $script:calls.Add($c);@{ok=$true}} -AssertCleanExit {$true} -LaunchApproved
if(!(Test-Path -LiteralPath $export.receipt) -or $script:calls[-1] -cne 'quit'){throw 'Warm clean native export mock missing'}
$v=Copy-WarehouseProductColdSlot -WarmCut $cut -ColdProfile $cold -AssertWarmCleanExit {throw 'VerifyOnly callback'} -VerifyOnly
if(!$v.noCopy -or (Test-Path -LiteralPath (Join-Path $cold 'save'))){throw 'VerifyOnly staged copy'}
Reject {Copy-WarehouseProductColdSlot -WarmCut $cut -ColdProfile $cold -AssertWarmCleanExit {$false} -LaunchApproved}
$copy=Copy-WarehouseProductColdSlot -WarmCut $cut -ColdProfile $cold -AssertWarmCleanExit {$true} -LaunchApproved
$disk=@{exact=$true;nonempty=$true;treeSeal=$copy.tree.seal;digest=$native.Digest;units=1;product=$native.Product;x=0;y=0}
$receipt=@{pass=$true;generation='mock-cold';runtimeNonce=('B'*32);digest=$native.Digest;units=1;product=$native.Product;x=0;y=0;aliases=0;sourceCount=0;bagUnits=0;emptyBootstrap=$false;transfers=0;saves=0}
if(!(Confirm-WarehouseProductCold -Copy $copy -Disk $disk -Cold $receipt -AssertColdCleanExit {$true} -LaunchApproved).pass){throw 'Mock complete receipt refused'}
foreach($pair in @(@{k='units';v=2},@{k='runtimeNonce';v=$native.RuntimeNonce},@{k='emptyBootstrap';v=$true},@{k='saves';v=1},@{k='generation';v='mock-warm'})){
    $bad=$receipt.Clone();$bad[$pair.k]=$pair.v
    Reject {Confirm-WarehouseProductCold -Copy $copy -Disk $disk -Cold $bad -AssertColdCleanExit {$true} -LaunchApproved}
}
$clog=Join-Path (Split-Path -Parent $cold) 'stdout.txt'
$script:coldCalls=[Collections.Generic.List[string]]::new()
$disk.Tick=0;$receipt.Tick=15
$clArgs=@{Copy=$copy;ColdLog=$clog;AssertLease={};StartColdReadOnly={param($slot) $script:coldCalls.Add('START');if($slot -cne $copy.coldSlot){throw 'wrong cold load'};[IO.File]::WriteAllLines($clog,[string[]]@(('WAREHOUSE_COLD052 DISK '+($disk|ConvertTo-Json -Compress)),('WAREHOUSE_COLD052 END '+($receipt|ConvertTo-Json -Compress))))};Ask={param($cmd) $script:coldCalls.Add($cmd);@{tick=15}};AssertColdCleanExit={$true}}
if(!(Invoke-WarehouseProductColdRead @clArgs -VerifyOnly).noStart -or $script:coldCalls.Count){throw 'Cold VerifyOnly started process'}
if(!(Invoke-WarehouseProductColdRead @clArgs -LaunchApproved).pass -or ($script:coldCalls -join ',') -cne 'START,speed 0,step 15,quit'){throw 'Cold loop mock did not complete'}
[IO.File]::AppendAllText((Join-Path $copy.coldSlot 'quick.save'),'changed')
Reject {Confirm-WarehouseProductCold -Copy $copy -Disk $disk -Cold $receipt -AssertColdCleanExit {$true} -LaunchApproved}
'PASS mock VerifyOnly, exact command sequence, Save As complete, clean-copy gate, 13 negatives and immutable hash check; no game.'
