[CmdletBinding()]param([Parameter(Mandatory)][string]$Dotnet,[Parameter(Mandatory)][string]$EngineBuild)
$ErrorActionPreference='Stop'; . (Join-Path $PSScriptRoot '..\WarehouseTwo052\WarehouseMarkerProtocol.ps1'); $lab='D:\Kenshi-LEB-Test'; $root=Split-Path -Parent $PSScriptRoot; $pair=Join-Path $root 'Paired052';$hostDir=Join-Path $root 'HostLoader052'
$originalFixture=Join-Path $lab 'WarehousePorter052-DataOnly-20261230-020339389'
$fixture=Join-Path $lab 'WarehouseScout052-DataOnly-20261230-023247880'
& (Join-Path $root '..\..\NativeProducerDiscovery052\PorterDualRoleAuthor\Verify-WarehouseSibling.ps1') -Package $originalFixture -VerifyOnly
$fixed=[ordered]@{
 'LEBWarehousePorter052QA\LEBWarehousePorter052QA.mod'='D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A';
 'LEBWarehousePorter052QA\leveldata\leveldata.level'='0802743A1BA1C4ADCFDE3E76C93C525FF286CE1E9C814D5371D0BFAFB442620C';
 'LEBWarehousePorter052QA\leveldata\zone.44.11.zone'='41E851764A9402137D47F393F96B935D1A1CBEB0B6F72E4A71FA06E63F8AEDE2';
 'LEBWarehousePorterStart052QA\LEBWarehousePorterStart052QA.mod'='A994C03E3D73B3EB3A274040FF845681C31D45983017131D673974492EE78A66'
}
foreach($entry in $fixed.GetEnumerator()){
    $path=Join-Path $fixture $entry.Key
    for($q=$path;$q -ine $lab;$q=Split-Path -Parent $q){if((Get-Item -LiteralPath $q -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected scout package: $q"}}
    if((Get-FileHash -LiteralPath $path).Hash -cne $entry.Value){throw "Scout package hash mismatch: $path"}
}
$engine=Join-Path $EngineBuild 'bin\Release\net11.0\Meitou.Simulation.dll';$sha=(Get-FileHash -LiteralPath $engine).Hash
$stage=Join-Path $lab ('WarehouseScout052-Driver-'+(Get-Date -Format yyyyMMdd-HHmmssfff));if(Test-Path -LiteralPath $stage){throw 'Fresh D driver required'}
$null=New-Item -ItemType Directory -Path $stage,(Join-Path $stage 'HostLoader052'),(Join-Path $stage 'Observer052')
$enc=[Text.UTF8Encoding]::new($false)
$map=[ordered]@{
 '18205330-LEBDryWorkshop052QA'='18205500-LEBWarehousePorter052QA';'18205331-LEBDryWorkshop052QA'='18205501-LEBWarehousePorter052QA';'18205332-LEBDryWorkshop052QA'='18205502-LEBWarehousePorter052QA';'18205333-LEBDryWorkshop052QA'='18205503-LEBWarehousePorter052QA';'18205334-LEBDryWorkshop052QA'='18205504-LEBWarehousePorter052QA';'18205335-LEBDryWorkshop052QA'='18205510-LEBWarehousePorter052QA';'18205336-LEBDryWorkshop052QA'='18205511-LEBWarehousePorter052QA';
 'LEBDryWorkshop052QA'='LEBWarehousePorter052QA';'LEBDryWorkshopStart052QA'='LEBWarehousePorterStart052QA';'LEB QA Dry Workshop Scout'='LEB QA Warehouse Porter Scout';
 'DryWorkshop052-Paired-'='WarehouseScout052-Paired-';'DryWorkshop052-TwoLotPacket-'='WarehouseScout052-TwoLotPacket-';
 '0B15A611A2D72FFBD8C8184939E61E629190C40E10886A6DD961B4D3CCB42790'='D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A';
 'CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6'='0802743A1BA1C4ADCFDE3E76C93C525FF286CE1E9C814D5371D0BFAFB442620C';
 'B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F'='41E851764A9402137D47F393F96B935D1A1CBEB0B6F72E4A71FA06E63F8AEDE2';
 '488AF3791119C6649F8C712D3F3F625163562E48193F8C6BB2B2184415C09FF5'='A994C03E3D73B3EB3A274040FF845681C31D45983017131D673974492EE78A66';
 '$pos[0]-56300'='$pos[0]-57040'; '$pos[2]+94020'='$pos[2]+93240';
}
function Map([string]$s){foreach($k in $map.Keys){$s=$s.Replace($k,$map[$k])};$s}
function Once([string]$s,[string]$old,[string]$new){if([regex]::Matches($s,[regex]::Escape($old)).Count -ne 1){throw "Unexpected splice: $old"};$s.Replace($old,$new)}
function WriteText([string]$path,[string]$s){[IO.File]::WriteAllText($path,$s,$enc)}
$loader=Map ([IO.File]::ReadAllText((Join-Path $hostDir 'Loader.cs')))
$loader=Once $loader 'mode is not ("control" or "active" or "diagnose" or "active-two" or "control-two")' '!ProductionSystem.DryQaWarehouseFixture||mode is not ("active-two" or "control-two")'
$loader=Once $loader 'true,ctx.Log,horizon)' 'true,ctx.Log,horizon,warehouseStage:true)'
WriteText (Join-Path $stage 'HostLoader052\Loader.cs') $loader
foreach($f in 'Build-Host.ps1','Loader.csproj'){Copy-Item -LiteralPath (Join-Path $hostDir $f) -Destination (Join-Path $stage 'HostLoader052')}
$hostExport=Join-Path $lab ('DryWorkshop052-Host-'+(Get-Date -Format yyyyMMdd-HHmmssfff))
& (Join-Path $stage 'HostLoader052\Build-Host.ps1') -Dotnet $Dotnet -EngineBuild $EngineBuild -Output $hostExport
# Retain the original hashed read-only Watch implementation; only substitute its exact FCS constants after byte-identical body check.
foreach($f in 'Observer.cs','Observer.csproj'){Copy-Item -LiteralPath (Join-Path $root "Observer052\$f") -Destination (Join-Path $stage 'Observer052')}
$ob=[IO.File]::ReadAllText((Join-Path $pair 'Build-Observer.ps1'))
$ob=Once $ob '$vanilla=Join-Path $PSScriptRoot ''..\Observer052''' '$vanilla=Join-Path $PSScriptRoot ''Observer052'''
$ob=Map $ob
# The generated code has a scope map (no substitutions inside the Watch body except exact native scope tokens).
$insert='[IO.File]::WriteAllText((Join-Path $out ''Observer.cs''),$after,$enc)'
$mapping=($map.GetEnumerator()|ForEach-Object {'$after=$after.Replace('''+$_.Key.Replace("'","''")+''','''+$_.Value.Replace("'","''")+''')'}) -join "`n"
$ob=Once $ob $insert ($mapping+"`n"+$insert)
WriteText (Join-Path $stage 'Build-Observer.ps1') $ob
$receipt=[IO.File]::ReadAllText((Join-Path $pair 'SpectatorReceipt.cs'))
$receipt=Once $receipt 'if(original.IsNone)original=id;' ('if(original.IsNone){var spawn=chars.Next[i].Position;'+"`n"+'            if(WorldLayout.ZoneOf(spawn.X,spawn.Z).ToString()!="44.11"||Vector2.Distance(new(spawn.X,spawn.Z),new(57040,-93240))>.5f)'+"`n"+'            {log("DRY2_SPECTATOR052 INVALID "+JsonSerializer.Serialize(new{tick=w.Tick,reason="wrong authored remote native spawn"}));enabled=false;return;}'+"`n"+'            original=id;}')
WriteText (Join-Path $stage 'SpectatorReceipt.cs') $receipt
$observerRaw=& (Join-Path $stage 'Build-Observer.ps1') -Dotnet $Dotnet -Simulation (Join-Path $hostExport 'Meitou.Simulation.QA-REVIEW-ONLY.dll') -SimulationSha $sha -SpectatorReceipt
$observer=$observerRaw|Select-Object -Last 1|ConvertFrom-Json
# Reuse independent native quarry/spectator validation and physical launch bounds, under a distinct D name+asset seals only.
foreach($f in 'Evidence.ps1','TwoLotEvidence.ps1','SpectatorContinuity.ps1','TwoLotArmLoop.ps1','ObserverReceiptMetadata.ps1','Run-Pair.ps1','Make-PairPacket.ps1'){
    $s=Map ([IO.File]::ReadAllText((Join-Path $pair $f)))
    if($f -cin @('TwoLotArmLoop.ps1','TwoLotEvidence.ps1')){$s=Convert-WarehouseMarkerReader $s $f}
    if($f -eq 'Run-Pair.ps1'){
        $s=Once $s ' -gt 40000){throw ''Non-native spectator placement.''}' ' -gt .25){throw ''Wrong exact remote authored spectator placement.''}'
        $s=Once $s 'Set-StrictMode -Version Latest' ('Set-StrictMode -Version Latest'+"`n"+'if(!$TwoLot -or !$SpectatorReceipt -or !$SpectatorStartup -or $DiagnoseOnly){throw ''Exact warehouse /two /3 only''}')
        $s=Once $s "'..\..\..\Shared052\DLabSlot.ps1'" "'DLabSlot.ps1'"
        $s=Once $s '            if($SpectatorReceipt){$proof|Add-Member' ('            . (Join-Path $PSScriptRoot ''WarehouseEvidence.ps1'')'+"`n"+'            Confirm-WarehouseTwo052 -Lines $all -Arm $mode -FinalTick $final.tick'+"`n"+'            if($SpectatorReceipt){$proof|Add-Member')
    }
    if($f -eq 'Make-PairPacket.ps1'){
        $s=Once $s 'DryWorkshop052-ClaimedSibling-20261229-045051310' 'WarehouseScout052-DataOnly-20261230-023247880'
        $s=Once $s '(Join-Path $spectator "$start\$start.mod")' '(Join-Path $sibling "$start\$start.mod")'
        $s=Once $s '(Join-Path $spectator "$start\meitou.json")' '(Join-Path $spectator "LEBDryWorkshopStart052QA\meitou.json")'
    }
    WriteText (Join-Path $stage $f) $s
}
Copy-Item -LiteralPath (Join-Path $root '..\..\Shared052\DLabSlot.ps1') -Destination $stage
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\WarehouseTwo052\WarehouseEvidence.ps1') -Destination $stage
$hostPins=Get-Content -LiteralPath (Join-Path $hostExport 'FINGERPRINTS.json') -Raw|ConvertFrom-Json
& (Join-Path $stage 'Make-PairPacket.ps1') -HostExport $hostExport -ObserverBuild $observer.build -EngineSha $sha -HostSha $hostPins.'LebDryWorkshopHost052.dll' -ObserverSha $observer.observerSha -TwoLot -SpectatorReceipt -SpectatorStartup -ControlHorizonTick 36000 -WallSeconds 1440
$driverSeal=[ordered]@{};foreach($f in Get-ChildItem -LiteralPath $stage -File){$driverSeal[$f.Name]=(Get-FileHash -LiteralPath $f.FullName).Hash};$driverSeal|ConvertTo-Json -Compress|Set-Content -LiteralPath (Join-Path $stage 'DRIVER-SEAL.json') -Encoding utf8NoBOM
"Warehouse remote scout driver: $stage"
