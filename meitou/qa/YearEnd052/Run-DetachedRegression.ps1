[CmdletBinding()]
param([Parameter(Mandatory)][string]$RunRoot,[Parameter(Mandatory)][string]$Dotnet)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$lab='D:\Kenshi-LEB-Test'
$native=Join-Path $lab 'client\0.52.0'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$RunRoot=[IO.Path]::GetFullPath($RunRoot)
if(!$RunRoot.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $RunRoot)){throw 'Fresh D-only run root required'}
foreach($path in @($lab,$native,(Split-Path -Parent $RunRoot))){
    $cursor=$path
    while($cursor.StartsWith($lab,[StringComparison]::OrdinalIgnoreCase)){
        if(!(Test-Path -LiteralPath $cursor) -or ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Missing or reparse path: $cursor"}
        if($cursor -ieq $lab){break}
        $cursor=Split-Path -Parent $cursor
    }
}
$pin=@{
 'Meitou.Core.dll'='226F90AC3D74529BA88273C6CB3659F141534FFACA21A29D40BDCA6884BB5EAF'
 'Meitou.Data.dll'='48720B3967CB5A3543DBC04CCE9D39757998067787D46FBD1774A863BE96C194'
 'Meitou.Simulation.dll'='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
 'MeitouClient.dll'='86787233AD2A8A94383D61A202EB3B7EF217643ACEB064755B632AC24C7F9874'
 'CoreMathSharp.dll'='B189661A17C1C35C09800170E784066DADFF778A4156C01E4B05A086BEC3C03D'
 '0Harmony.dll'='8C91FCA602D5D5B98BB6002B5092FCD6CD0A64DC5E91F267FEC58BC6C9D2BA88'
}
foreach($name in $pin.Keys){
    $path=Join-Path $native $name
    if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint -or (Get-FileHash -LiteralPath $path).Hash -cne $pin[$name]){throw "Not the sealed stock SDK: $name"}
}
$Dotnet=(Resolve-Path -LiteralPath $Dotnet).Path
$sdkVersion=(& $Dotnet --version)
if($LASTEXITCODE -ne 0 -or $sdkVersion -notmatch '^11\.'){throw 'Local .NET 11 SDK required'}
New-Item -ItemType Directory -Path $RunRoot | Out-Null
$env:DOTNET_CLI_HOME=Join-Path $RunRoot 'dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:MSBUILDDISABLENODEREUSE='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$cfg=Join-Path $PSScriptRoot 'NuGet.Config'
# Detached/pure only. None of these test entry points mounts the live game or accepts a save path.
$projects=@(
'meitou\Release052\Freight052.Tests\Freight052.Tests.csproj',
'meitou\Release052\CivicInput052.Tests\CivicInput052.Tests.csproj',
'meitou\CityPrices052\Tests\CityPrices.Tests.csproj',
'meitou\Release052\CivicAuthoredContact052.Tests\CivicAuthoredContact052.Tests.csproj',
'meitou\Release052\WarehouseOrderReceiptAudit052.Tests\WarehouseOrderReceiptAudit052.Tests.csproj',
'meitou\qa\NativeEconomySettlement052\NativeEconomySettlement052.Tests.csproj',
'meitou\qa\CityFlowV2Audit052\CityFlowV2Audit052.Tests.csproj',
'meitou\qa\ProducedCustody052\ProducedCustody052.Tests.csproj',
'meitou\qa\NaturalCaravanRoute052\Tests\Gate.Tests.csproj',
'meitou\qa\NativeProducerDiscovery052\CityPorterLedger\Porter.Tests.csproj'
)
$results=[Collections.Generic.List[object]]::new()
foreach($rel in $projects){
    $proj=Join-Path $repo $rel
    $label=[IO.Path]::GetFileNameWithoutExtension($proj)
    $out=Join-Path $RunRoot $label
    New-Item -ItemType Directory -Path $out | Out-Null
    $rc=0;$phase='restore';$count=0;$tail=''
    & $Dotnet restore $proj --configfile $cfg "-p:MeitouClientDirectory=$native" "-p:SdkDir=$native" *> "$out\restore.txt"
    $rc=$LASTEXITCODE
    if($rc -eq 0){
        $phase='build'
        & $Dotnet build $proj --no-restore --disable-build-servers -p:UseSharedCompilation=false "-p:MeitouClientDirectory=$native" "-p:SdkDir=$native" -o "$out\compiled" *> "$out\build.txt"
        $rc=$LASTEXITCODE
    }
    if($rc -eq 0){
        $phase='run'
        & $Dotnet "$out\compiled\$label.dll" *> "$out\result.txt"
        $rc=$LASTEXITCODE
        $lines=@(Get-Content -LiteralPath "$out\result.txt")
        $tail=$lines | Select-Object -Last 1
        if($rc -eq 0){
            if($tail -match '^(?:PASS\s+|Pure reducer:\s*)?(\d+)\s+(?:native|deterministic|installed|offline|detached|cases|checks)'){$count=[int]$Matches[1]}
            else{$count=@($lines|Where-Object {$_ -like 'PASS *'}).Count}
            if($count -le 0){$rc=1;$tail="No verified PASS: $tail"}
        }
    }
    $results.Add([pscustomobject]@{Suite=$label;Phase=$phase;Exit=$rc;Checks=$count;LastLine=$tail})
    $results | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath "$RunRoot\summary.json" -Encoding UTF8
    Write-Host "$label $phase exit=$rc checks=$count $tail"
}
$total=($results|Measure-Object -Property Checks -Sum).Sum
$failed=@($results|Where-Object {$_.Exit -ne 0})
Write-Host "TOTAL suites=$($results.Count) failed=$($failed.Count) checks=$total; detached and pure only"
if($failed.Count){exit 1}
