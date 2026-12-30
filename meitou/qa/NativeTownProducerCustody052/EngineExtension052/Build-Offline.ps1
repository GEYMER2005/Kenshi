[CmdletBinding()]
param([Parameter(Mandatory)][string]$Dotnet,[switch]$WarehouseSibling,[switch]$WarehouseRouteSibling,[switch]$WarehouseCustodySibling,[switch]$LocalStampSibling,[switch]$PassivePorterSibling)
$ErrorActionPreference='Stop'
if($WarehouseRouteSibling -and !$WarehouseSibling){throw 'Route sibling requires exact warehouse sibling compile.'}
if($WarehouseCustodySibling -and !$WarehouseRouteSibling){throw 'Custody sibling requires route sibling compile.'}
if($LocalStampSibling -and !$WarehouseRouteSibling){throw 'Local stamp needs exact route sibling.'}
if($PassivePorterSibling -and !$WarehouseRouteSibling){throw 'Passive identity split needs exact route sibling.'}
$lab='D:\Kenshi-LEB-Test'
$offline=Join-Path $lab 'FoodSaveRead052\MeitouClient-0.52.0'
$sdk=Join-Path $lab 'client\0.52.0'
$game=Join-Path $lab 'game'
foreach($directory in $lab,(Split-Path $offline),$offline,(Split-Path $sdk),$sdk,$game){
    if((Get-Item -LiteralPath $directory -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){
        throw "Redirected offline test input: $directory"
    }
}
foreach($entry in 'Meitou.Simulation','Meitou.Data','Meitou.Core'){
    if((Get-Item -LiteralPath (Join-Path $sdk "$entry.dll") -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){
        throw "Redirected SDK file: $entry"
    }
}
$pins=@{
    (Join-Path $offline 'src\Meitou.Simulation\Production\ProductionSystem.cs')='9811F093B2E108820BB30F52A62091BAC99CF0068CB4AE42012F8100DE5EC375'
    (Join-Path $offline 'src\Meitou.Simulation\Production\ProductionSystem.TownWork.cs')='AF71AC1DEA6D8EAB6D8EE651F80060065D2D7170B7EE797C33CC05431A4D3F2F'
    (Join-Path $sdk 'Meitou.Simulation.dll')='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
}
foreach($entry in $pins.GetEnumerator()){
    if((Get-Item -LiteralPath $entry.Key -Force).Attributes -band [IO.FileAttributes]::ReparsePoint -or
       (Get-FileHash -LiteralPath $entry.Key).Hash -cne $entry.Value){throw "Wrong Meitou 0.52 source/SDK fingerprint: $($entry.Key)"}
}
$run=Join-Path $lab ("DryNativeEngine052Build-"+(Get-Date -Format yyyyMMdd-HHmmssfff))
if(Test-Path -LiteralPath $run){throw 'Fresh D source copy required.'}
$null=New-Item -ItemType Directory -Path $run
& robocopy.exe $offline $run /E /R:0 /W:0 /XJ /XD .git bin obj /NFL /NDL /NJH /NJS /NP|Out-Null
if($LASTEXITCODE -ge 8){throw 'Source copy failed.'}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ProductionSystem.DryQaUnit.cs') -Destination (Join-Path $run 'src\Meitou.Simulation\Production')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ProductionSystem.DryQaPlanner.cs') -Destination (Join-Path $run 'src\Meitou.Simulation\Production')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ProductionSystem.DryQaHost.cs') -Destination (Join-Path $run 'src\Meitou.Simulation\Production')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ProductionSystem.DryWarehouseRoute.cs') -Destination (Join-Path $run 'src\Meitou.Simulation\Production')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ProductionSystem.DryWarehouseCustody.cs') -Destination (Join-Path $run 'src\Meitou.Simulation\Production')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AiSystem.DryQaSandbox.cs') -Destination (Join-Path $run 'src\Meitou.Simulation\Ai')
& (Join-Path $PSScriptRoot 'Apply-WorldHook.ps1') -Copy $run
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DryEngineAssembly.csproj') -Destination $run
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'DryEngineTests') -Destination $run -Recurse
$null=New-Item -ItemType Directory -Path (Join-Path $run 'offline-packages'),(Join-Path $run '.tmp')
$vars='DOTNET_CLI_HOME','DOTNET_CLI_TELEMETRY_OPTOUT','TMP','TEMP'
$restore=@{};foreach($k in $vars){$restore[$k]=[Environment]::GetEnvironmentVariable($k)}
try {
    $env:DOTNET_CLI_HOME=Join-Path $run '.dotnet-home'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    $env:TEMP=$env:TMP=Join-Path $run '.tmp'
    Push-Location $run
    try {
        & $Dotnet build .\DryEngineAssembly.csproj -c Release "-p:SdkDir=$sdk" '-p:DryEnable=false' -m:1
        if($LASTEXITCODE){throw 'Default-compiled Simulation failed.'}
        & $Dotnet run --project .\DryEngineTests -c Release "-p:SdkDir=$sdk" "-p:WarehouseEnable=$($WarehouseSibling.IsPresent.ToString().ToLowerInvariant())" "-p:WarehouseRouteEnable=$($WarehouseRouteSibling.IsPresent.ToString().ToLowerInvariant())" "-p:WarehouseCustodyEnable=$($WarehouseCustodySibling.IsPresent.ToString().ToLowerInvariant())" "-p:LocalStampEnable=$($LocalStampSibling.IsPresent.ToString().ToLowerInvariant())" "-p:PassivePorterEnable=$($PassivePorterSibling.IsPresent.ToString().ToLowerInvariant())"
        if($LASTEXITCODE){throw 'Opt-in native transfer tests failed.'}
    } finally {Pop-Location}
} finally {
    foreach($k in $vars){
        if($null -eq $restore[$k]){[Environment]::SetEnvironmentVariable($k,[NullString]::Value)}
        else{[Environment]::SetEnvironmentVariable($k,$restore[$k])}
    }
}
"Offline source package only: $run"
