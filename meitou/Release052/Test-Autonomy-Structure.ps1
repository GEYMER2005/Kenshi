[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [string]$Dotnet = 'dotnet'
)
$ErrorActionPreference='Stop'
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$base=Split-Path -Parent $PSScriptRoot
$qa=Join-Path $base 'BridgeMarket/QA/ConnectedOrder036'
function Invoke-Verified([string[]]$Arguments){
    & $Dotnet @Arguments
    if($LASTEXITCODE){throw "dotnet failed: $($Arguments -join ' ')"}
}
$reference="-p:MeitouClientDirectory=$client"
foreach($slice in 'Haul','Warehouse','Autonomy'){
    Invoke-Verified @('build',"$PSScriptRoot/LivingEconomyBridge.Release052.csproj",'-c','Release',"-p:BridgeSlice=$slice",$reference,'--nologo','-v:q')
}
Invoke-Verified @('build',"$base/ConnectedOrder036/ConnectedOrder.csproj",'-c','Release',$reference,'--nologo','-v:q')
Invoke-Verified @('run','--project',"$qa/NativeFenceCheck052/NativeFenceCheck052.csproj",'-c','Release')
Invoke-Verified @('run','--project',"$qa/ExactCargo052/ExactCargo052.csproj",'-c','Release',$reference,'--',$client)
Invoke-Verified @('run','--project',"$PSScriptRoot/Freight052.Tests/Freight052.Tests.csproj",'-c','Release')
Invoke-Verified @('run','--project',"$PSScriptRoot/CivicInput052.Tests/CivicInput052.Tests.csproj",'-c','Release')
Invoke-Verified @('run','--project',"$base/CityPrices052/Tests/CityPrices.Tests.csproj",'-c','Release')
Invoke-Verified @('run','--project',"$qa/BusinessRegistry052/BusinessRegistry052.csproj",'-c','Release')
Write-Host 'Structural checks passed. This did not launch a world or prove autonomous gameplay.'
