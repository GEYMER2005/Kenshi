[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$NewPackageRoot,
    [string]$Dotnet = 'dotnet',
    [ValidateSet('Quote', 'Machine', 'Supply', 'Haul', 'Warehouse', 'Autonomy')][string]$Slice = 'Haul',
    [switch]$PriceAcceptanceProbe,
    [switch]$ProducerPorterDiscovery,
    [switch]$VoluntaryPorterClaim
)
$ErrorActionPreference = 'Stop'
if($PriceAcceptanceProbe -and $Slice -ne 'Autonomy'){throw 'The price probe requires the isolated Autonomy build.'}
if($ProducerPorterDiscovery -and $Slice -ne 'Autonomy'){throw 'Producer/porter read-only discovery requires explicit Autonomy build.'}
if($VoluntaryPorterClaim -and (!$ProducerPorterDiscovery -or $Slice -ne 'Autonomy')){throw 'Voluntary porter requires explicit discovery and Autonomy build.'}
$client = (Resolve-Path -LiteralPath $ClientDirectory).Path
if (!(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.dll'))) {
    throw 'Select the isolated Meitou 0.52.0 client directory.'
}
$root = [IO.Path]::GetFullPath($NewPackageRoot)
if (Test-Path -LiteralPath $root) { throw 'Output folder must not already exist.' }
New-Item -ItemType Directory -Path $root | Out-Null
$compiled = Join-Path $root 'compiled'
$package = Join-Path $root 'LivingEconomyBridge'
$sliceProperty = if($Slice -eq 'Quote'){''}else{$Slice}
& $Dotnet build (Join-Path $PSScriptRoot 'LivingEconomyBridge.Release052.csproj') --configuration Release --output $compiled "-p:MeitouClientDirectory=$client" "-p:BridgeSlice=$sliceProperty" "-p:AutonomyPriceAcceptanceProbe=$($PriceAcceptanceProbe.IsPresent.ToString().ToLowerInvariant())" "-p:ProducerPorterDiscovery=$($ProducerPorterDiscovery.IsPresent.ToString().ToLowerInvariant())" "-p:VoluntaryPorterClaim=$($VoluntaryPorterClaim.IsPresent.ToString().ToLowerInvariant())"
if ($LASTEXITCODE) { throw "Bridge compilation failed ($LASTEXITCODE)." }

New-Item -ItemType Directory -Path $package | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'meitou.json'), (Join-Path $compiled 'LivingEconomyBridge.Release052.dll'), (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'LICENSE.md') -Destination $package
$writer = [IO.BinaryWriter]::new([IO.File]::Open((Join-Path $package 'LivingEconomyBridge.mod'), [IO.FileMode]::CreateNew))
try {
    $writer.Write([int]16)
    $writer.Write([int]1)
    foreach ($field in 'GEYMER2005', 'LivingEconomyBridge for Meitou 0.52', '', '') {
        $bytes = [Text.Encoding]::UTF8.GetBytes($field)
        $writer.Write([int]$bytes.Length)
        $writer.Write($bytes)
    }
    $writer.Write([int]1)
    $writer.Write([int]0)
} finally { $writer.Dispose() }
if($PriceAcceptanceProbe){[IO.File]::WriteAllText((Join-Path $package 'QA-PROBE-ONLY'), 'Acceptance-only unified build. Do not copy to the regular game.')}
if($ProducerPorterDiscovery){[IO.File]::WriteAllText((Join-Path $package 'READ-ONLY-DISCOVERY-QA'), 'Read-only candidate discovery compile only. No native assignment or custody. Do not copy to the regular game.')}
if($VoluntaryPorterClaim){[IO.File]::WriteAllText((Join-Path $package 'VOLUNTARY-CHOOSER-HOLD-QA'), 'Native voluntary chooser witness only. No act-out or stock. No enabling configuration. Never install to ordinary game.')}
Write-Host "Prepared standalone package: $package"
