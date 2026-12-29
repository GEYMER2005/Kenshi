[CmdletBinding()]param([Parameter(Mandatory)][string]$Dotnet,[Parameter(Mandatory)][string]$EngineBuild,[Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$ReviewedEngineSha)
$ErrorActionPreference='Stop';$lab='D:\Kenshi-LEB-Test';$old=Join-Path $lab 'WarehouseScout052-Driver-20261230-023330248';$sealPath=Join-Path $old 'DRIVER-SEAL.json'
if((Get-FileHash -LiteralPath $sealPath).Hash -cne '871AA157D7A973D5991B1DAABE2AF53A32A92ECFFCCD3E76B58E6EE3BC6B0E5C'){throw 'Wrong immutable scout driver seal'}
foreach($p in $lab,$old,$sealPath){if((Get-Item -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected prior scout driver'}}
$entries=@(Get-ChildItem -LiteralPath $old -Force -Recurse);if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'Redirected scout source member'}
$oldSeal=Get-Content -LiteralPath $sealPath -Raw|ConvertFrom-Json -AsHashtable
foreach($name in $oldSeal.Keys){if((Get-FileHash -LiteralPath (Join-Path $old $name)).Hash -cne $oldSeal[$name]){throw "Wrong scout driver $name"}}
function Once([string]$s,[string]$old,[string]$new){if([regex]::Matches($s,[regex]::Escape($old)).Count -ne 1){throw "Route driver splice ambiguous $old"};$s.Replace($old,$new)}
$hostBuild=& (Join-Path $PSScriptRoot 'Build-RouteHost.ps1') -Dotnet $Dotnet -EngineBuild $EngineBuild -ReviewedEngineSha $ReviewedEngineSha
$hostExport=$hostBuild|Select-Object -Last 1|ConvertFrom-Json
$driver=Join-Path $lab ('WarehouseProductRoute052-Driver-'+(Get-Date -Format yyyyMMdd-HHmmssfff));if(Test-Path -LiteralPath $driver){throw 'Fresh D driver required'};New-Item -ItemType Directory -Path $driver|Out-Null
foreach($item in Get-ChildItem -LiteralPath $old -Force|Where-Object Name -CNE 'DRIVER-SEAL.json'){Copy-Item -LiteralPath $item.FullName -Destination $driver -Recurse}
foreach($f in 'WarehouseRouteEvidence.ps1','WarehouseRouteArmLoop.ps1'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $f) -Destination $driver}
$enc=[Text.UTF8Encoding]::new($false)
foreach($file in 'Build-Observer.ps1','Make-PairPacket.ps1','Run-Pair.ps1'){
    $path=Join-Path $driver $file;$s=[IO.File]::ReadAllText($path).Replace('WarehouseScout052-Paired-','WarehouseProductRoute052-Paired-').Replace('WarehouseScout052-TwoLotPacket-','WarehouseProductRoute052-TwoLotPacket-').Replace("'DRY2_052/3'","'DRY2_052/3+WAREHOUSE_ROUTE052/1'")
    if($file -ceq 'Run-Pair.ps1'){
        $s=Once $s '$env:LEB052_DRY_MODE=$arm.Mode;' '$env:LEB052_WAREHOUSE_PRODUCT_ROUTE=''PROSPECTIVE-ONLY'';$env:LEB052_DRY_MODE=$arm.Mode;'
        $s=Once $s '''LEB052_DRY2_SPECTATOR_RECEIPT''' '''LEB052_DRY2_SPECTATOR_RECEIPT'',''LEB052_WAREHOUSE_PRODUCT_ROUTE'''
        $s=Once $s '            $final=$loop.final' @'
            $rawFinal=$loop.final;$final=$rawFinal;$route=$null
            if($mode -ceq 'active-two' -and $loop.pass){
                . (Join-Path $PSScriptRoot 'WarehouseRouteEvidence.ps1');. (Join-Path $PSScriptRoot 'WarehouseRouteArmLoop.ps1')
                $route=Invoke-WarehouseRouteProspectiveLoop -LogPath $script:log -RawNativeCut $rawFinal.tick -WallSeconds 90 -Ask {param($cmd) Ask $cmd}
                $final=$route.final
            }
'@
        $s=Once $s '-NativeFinalTick $final.tick -ControlHorizonTick' '-NativeFinalTick $rawFinal.tick -ControlHorizonTick'
        $s=Once $s 'Confirm-WarehouseTwo052 -Lines $all -Arm $mode -FinalTick $final.tick' @'
Confirm-WarehouseTwo052 -Lines $all -Arm $mode -FinalTick $rawFinal.tick
            if($mode -ceq 'active-two'){
                if(!$route){throw 'Missing separate warehouse product route phase'}
                @{rawNativeCut=$rawFinal.tick;routeTerminal=$route.terminal;actualFinalTick=$final.tick;pass=$route.pass;transfers=0;actualMovement=$false}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $a.Run 'WAREHOUSE-PRODUCT-ROUTE.json') -Encoding utf8NoBOM
                if(!$route.pass){throw 'Native product prospective route/hold did not pass; raw and route evidence remain separate'}
                $routeProof=Confirm-WarehouseRoute052 -Lines $all -RawPhaseTick $rawFinal.tick -FinalTick $final.tick -CleanExit -NoSaves
                $proof|Add-Member -NotePropertyName rawPhaseNativeCut -NotePropertyValue $rawFinal.tick
                $proof|Add-Member -NotePropertyName warehouseProductRoute -NotePropertyValue $routeProof
                $proof.finalTick=$final.tick
            }
'@
        $s=Once $s 'mount=''D-QA-only'';refineryOutput=$active.Proof.output}' 'mount=''D-QA-only'';refineryOutput=$active.Proof.output;productTransferProved=$false;prospectiveRouteOnly=$true}'
    }
    [IO.File]::WriteAllText($path,$s,$enc)
}
$observerRaw=& (Join-Path $driver 'Build-Observer.ps1') -Dotnet $Dotnet -Simulation (Join-Path $hostExport.host 'Meitou.Simulation.QA-REVIEW-ONLY.dll') -SimulationSha $ReviewedEngineSha -SpectatorReceipt
$observer=$observerRaw|Select-Object -Last 1|ConvertFrom-Json
$hostPins=Get-Content -LiteralPath (Join-Path $hostExport.host 'FINGERPRINTS.json') -Raw|ConvertFrom-Json
& (Join-Path $driver 'Make-PairPacket.ps1') -HostExport $hostExport.host -ObserverBuild $observer.build -EngineSha $ReviewedEngineSha -HostSha $hostPins.'LebDryWorkshopHost052.dll' -ObserverSha $observer.observerSha -TwoLot -SpectatorReceipt -SpectatorStartup -ControlHorizonTick 36000 -WallSeconds 1440
$seal=[ordered]@{};foreach($f in Get-ChildItem -LiteralPath $driver -Recurse -File){$seal[$f.FullName.Substring($driver.Length+1)]=(Get-FileHash -LiteralPath $f.FullName).Hash};$newSeal=Join-Path $driver 'DRIVER-SEAL.json';$seal|ConvertTo-Json|Set-Content -LiteralPath $newSeal -Encoding utf8NoBOM
[pscustomobject]@{driver=$driver;driverSeal=(Get-FileHash -LiteralPath $newSeal).Hash;host=$hostExport.host;observer=$observer.build;mounted=$false;launched=$false}|ConvertTo-Json -Compress
