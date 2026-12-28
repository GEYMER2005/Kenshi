[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,
      [Parameter(Mandatory)][string]$Dotnet,
      [Parameter(Mandatory)][string]$NewPackageRoot)
$ErrorActionPreference='Stop'
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$exact=Join-Path $env:LOCALAPPDATA 'Meitou\versions\0.52.0'
if(!$client.Equals($exact,[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath (Join-Path $client 'Meitou.Data.dll'))){throw 'Use the canonical local Meitou 0.52.0 SDK.'}
$source=Join-Path $env:LOCALAPPDATA 'Kenshi-LEB-052-QA\qa052\game'
& $Dotnet run --project (Join-Path $PSScriptRoot 'NativeAuthoredDepot052.csproj') -c Release "-p:MeitouClientDirectory=$client" -- $source $NewPackageRoot
if($LASTEXITCODE){throw "Offline authoring/verification failed ($LASTEXITCODE). Do not stage any partial package."}
