[CmdletBinding()]param([Parameter(Mandatory)][string]$Dotnet,[Parameter(Mandatory)][string]$EngineBuild,[Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$ReviewedEngineSha)
$ErrorActionPreference='Stop';$lab='D:\Kenshi-LEB-Test';$old=Join-Path $lab 'WarehouseProductRoute052-Driver-20261230-025033805';$sealPath=Join-Path $old 'DRIVER-SEAL.json'
if((Get-FileHash -LiteralPath $sealPath).Hash -cne '4D12E6B905DA3292108666F15826AF6B2BADA0B016F6645BECC4D4AAD5465594'){throw 'Wrong immutable prospective driver seal'}
foreach($p in $lab,$old,$sealPath){if((Get-Item -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected prior driver'}}
$entries=@(Get-ChildItem -LiteralPath $old -Force -Recurse);if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'Redirected prior source member'}
$oldSeal=Get-Content -LiteralPath $sealPath -Raw|ConvertFrom-Json -AsHashtable
foreach($name in $oldSeal.Keys){if((Get-FileHash -LiteralPath (Join-Path $old $name)).Hash -cne $oldSeal[$name]){throw "Wrong prior driver $name"}}
function Once([string]$s,[string]$old,[string]$new){if([regex]::Matches($s,[regex]::Escape($old)).Count -ne 1){throw "Custody driver splice ambiguous $old"};$s.Replace($old,$new)}
$hostBuild=& (Join-Path $PSScriptRoot 'Build-CustodyHost.ps1') -Dotnet $Dotnet -EngineBuild $EngineBuild -ReviewedEngineSha $ReviewedEngineSha
$hostExport=$hostBuild|Select-Object -Last 1|ConvertFrom-Json
$driver=Join-Path $lab ('WarehouseProductCustody052-Driver-'+(Get-Date -Format yyyyMMdd-HHmmssfff));if(Test-Path -LiteralPath $driver){throw 'Fresh D driver required'};New-Item -ItemType Directory -Path $driver|Out-Null
foreach($item in Get-ChildItem -LiteralPath $old -Force|Where-Object Name -CNE 'DRIVER-SEAL.json'){Copy-Item -LiteralPath $item.FullName -Destination $driver -Recurse}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WarehouseCustodyEvidence.ps1') -Destination $driver
$enc=[Text.UTF8Encoding]::new($false)
foreach($file in 'Build-Observer.ps1','Make-PairPacket.ps1','Run-Pair.ps1','TwoLotEvidence.ps1','WarehouseRouteEvidence.ps1'){
    $path=Join-Path $driver $file;$s=[IO.File]::ReadAllText($path).Replace('WarehouseProductRoute052-Paired-','WarehouseProductCustody052-Paired-').Replace('WarehouseProductRoute052-TwoLotPacket-','WarehouseProductCustody052-TwoLotPacket-').Replace("'DRY2_052/3+WAREHOUSE_ROUTE052/1'","'DRY2_052/3+WAREHOUSE_ROUTE052/1+WAREHOUSE_CUSTODY052/1'")
    if($file -ceq 'TwoLotEvidence.ps1'){
        $s=Once $s '[switch]$NoSaves,[long]$ControlHorizonTick=0)' '[switch]$NoSaves,[long]$ControlHorizonTick=0,[switch]$IntermediateNativeCut)'
        $s=Once $s 'if(!$CleanExit -or !$NoSaves -or $NativeFinalTick -le 0)' 'if(($CleanExit -eq $IntermediateNativeCut) -or ($IntermediateNativeCut -and $Arm -cne ''active-two'') -or !$NoSaves -or $NativeFinalTick -le 0)'
    }
    if($file -ceq 'WarehouseRouteEvidence.ps1'){
        $s=Once $s '[switch]$CleanExit,[switch]$NoSaves){' '[switch]$CleanExit,[switch]$NoSaves,[switch]$IntermediateNativeCut){'
        $s=Once $s 'if(!$CleanExit -or !$NoSaves -or $RawPhaseTick' 'if(($CleanExit -eq $IntermediateNativeCut) -or !$NoSaves -or $RawPhaseTick'
    }
    if($file -ceq 'Run-Pair.ps1'){
        $s=Once $s "'PROSPECTIVE-ONLY'" "'PHYSICAL-CUSTODY'"
        $s=Once $s '$rawFinal=$loop.final;$final=$rawFinal;$route=$null' '$rawFinal=$loop.final;$final=$rawFinal;$route=$null;$custody=$null'
        $s=Once $s '                $route=Invoke-WarehouseRouteProspectiveLoop' @'
                . (Join-Path $PSScriptRoot 'WarehouseCustodyEvidence.ps1');. (Join-Path $PSScriptRoot 'WarehouseEvidence.ps1')
                if($rawFinal.paused -ne $true -or $rawFinal.tick -isnot [long]){throw 'Raw output intermediate pause/cut missing'}
                $rawPrefix=@(Read-WarehouseCustodyPrefix -LogPath $script:log -Profile $a.Profile)
                $rawGate=Confirm-DryTwo052Evidence -Lines $rawPrefix -Arm $mode -NativeFinalTick $rawFinal.tick -ControlHorizonTick $pin.controlHorizonTick -IntermediateNativeCut -NoSaves
                Confirm-WarehouseTwo052 -Lines $rawPrefix -Arm $mode -FinalTick $rawFinal.tick
                if(!$rawGate.pass -or $rawGate.output -ne 1 -or $rawGate.delivered -ne 2){throw 'Independent actual raw receipt refused before route'}
                @{status='positive-intermediate-cut-not-clean-exit';raw=$rawGate}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $a.Run 'WAREHOUSE-RAW-PREFIX.json') -Encoding utf8NoBOM
                $route=Invoke-WarehouseRouteProspectiveLoop
'@
        $s=Once $s '                $final=$route.final' @'
                $final=$route.final
                if($route.pass){
                    . (Join-Path $PSScriptRoot 'WarehouseCustodyEvidence.ps1')
                    if($route.final.paused -ne $true -or $route.final.tick -isnot [long]){throw 'Route intermediate pause/cut missing'}
                    $routePrefix=@(Read-WarehouseCustodyPrefix -LogPath $script:log -Profile $a.Profile)
                    $routeGate=Confirm-WarehouseRoute052 -Lines $routePrefix -RawPhaseTick $rawFinal.tick -FinalTick $route.final.tick -IntermediateNativeCut -NoSaves
                    if(!$routeGate.pass -or $routeGate.stock -ne 1 -or $routeGate.grid -ne 0 -or $routeGate.bag -ne 0 -or $routeGate.transfers -ne 0 -or $routeGate.actualMovement -ne $false){throw 'Independent actual route receipt refused before product custody'}
                    @{status='positive-intermediate-cut-not-clean-exit';route=$routeGate}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $a.Run 'WAREHOUSE-ROUTE-PREFIX.json') -Encoding utf8NoBOM
                    $custody=Invoke-WarehouseCustodyLoop -LogPath $script:log -RouteCut $route.final.tick -WallSeconds 300 -Ask {param($cmd) Ask $cmd}
                    $final=$custody.final
                }
'@
        $s=Once $s 'routeTerminal=$route.terminal;actualFinalTick=$final.tick' 'routeTerminal=$route.terminal;actualFinalTick=$route.final.tick'
        $s=Once $s '-RawPhaseTick $rawFinal.tick -FinalTick $final.tick -CleanExit -NoSaves' '-RawPhaseTick $rawFinal.tick -FinalTick $route.final.tick -CleanExit -NoSaves'
        $s=Once $s '                $proof.finalTick=$final.tick' @'
                if(!$custody){throw 'Missing physically separate native product custody phase'}
                @{routeCut=$route.final.tick;terminal=$custody.terminal;actualFinalTick=$final.tick;pass=$custody.pass}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $a.Run 'WAREHOUSE-PRODUCT-CUSTODY.json') -Encoding utf8NoBOM
                if(!$custody.pass){throw 'Native product custody failed; route and raw proofs remain separate'}
                $custodyProof=Confirm-WarehouseCustody052 -Lines $all -RouteTick $route.final.tick -FinalTick $final.tick -CleanExit -NoSaves
                $proof|Add-Member -NotePropertyName warehouseProductCustody -NotePropertyValue $custodyProof
                $proof.finalTick=$final.tick
'@
        $s=Once $s '            if($SpectatorReceipt){$proof|Add-Member' '            if($mode -ceq ''control-two'' -and @($all|Where-Object {$_ -cmatch ''WAREHOUSE_(ROUTE|CUSTODY)052 ''}).Count){throw ''Control issued unexpected route/custody markers''};if($SpectatorReceipt){$proof|Add-Member'
        $s=Once $s 'productTransferProved=$false;prospectiveRouteOnly=$true' 'productTransferProved=$true;prospectiveRouteOnly=$false'
    }
    [IO.File]::WriteAllText($path,$s,$enc)
}
$observerRaw=& (Join-Path $driver 'Build-Observer.ps1') -Dotnet $Dotnet -Simulation (Join-Path $hostExport.host 'Meitou.Simulation.QA-REVIEW-ONLY.dll') -SimulationSha $ReviewedEngineSha -SpectatorReceipt
$observer=$observerRaw|Select-Object -Last 1|ConvertFrom-Json
$hostPins=Get-Content -LiteralPath (Join-Path $hostExport.host 'FINGERPRINTS.json') -Raw|ConvertFrom-Json
& (Join-Path $driver 'Make-PairPacket.ps1') -HostExport $hostExport.host -ObserverBuild $observer.build -EngineSha $ReviewedEngineSha -HostSha $hostPins.'LebDryWorkshopHost052.dll' -ObserverSha $observer.observerSha -TwoLot -SpectatorReceipt -SpectatorStartup -ControlHorizonTick 36000 -WallSeconds 1440
$seal=[ordered]@{};foreach($f in Get-ChildItem -LiteralPath $driver -Recurse -File){$seal[$f.FullName.Substring($driver.Length+1)]=(Get-FileHash -LiteralPath $f.FullName).Hash};$newSeal=Join-Path $driver 'DRIVER-SEAL.json';$seal|ConvertTo-Json|Set-Content -LiteralPath $newSeal -Encoding utf8NoBOM
[pscustomobject]@{driver=$driver;driverSeal=(Get-FileHash -LiteralPath $newSeal).Hash;host=$hostExport.host;observer=$observer.build;mounted=$false;launched=$false}|ConvertTo-Json -Compress
