[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$NewPackageRoot,
    [string]$Dotnet = 'dotnet',
    [switch]$AcceptanceProbe
)
$ErrorActionPreference = 'Stop'
$client = (Resolve-Path -LiteralPath $ClientDirectory).Path
if (!(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.dll'))) {
  throw 'Select the Meitou 0.52.0 client directory.'
}
$root = [IO.Path]::GetFullPath($NewPackageRoot)
if (Test-Path -LiteralPath $root) { throw 'Output folder must not already exist.' }
New-Item -ItemType Directory -Path $root | Out-Null
$compiled = Join-Path $root 'compiled'
$package = Join-Path $root 'LivingEconomyBridgeCityPrices'
& $Dotnet build (Join-Path $PSScriptRoot 'CityPrices052.csproj') --configuration Release --output $compiled "-p:MeitouClientDirectory=$client" "-p:CityPricesAcceptanceProbe=$($AcceptanceProbe.IsPresent.ToString().ToLowerInvariant())"
if ($LASTEXITCODE) { throw "Bridge compilation failed ($LASTEXITCODE)." }
New-Item -ItemType Directory -Path $package | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'meitou.json'), (Join-Path $PSScriptRoot 'city-prices.example.json'), (Join-Path $compiled 'LivingEconomyBridge.CityPrices052.dll') -Destination $package
$writer = [IO.BinaryWriter]::new([IO.File]::Open((Join-Path $package 'LivingEconomyBridgeCityPrices.mod'), [IO.FileMode]::CreateNew))
try {
  $writer.Write([int]16)
  $writer.Write([int]1)
  foreach ($field in 'GEYMER2005', 'LivingEconomyBridge City Prices for Meitou 0.52', '', '') {
    $bytes = [Text.Encoding]::UTF8.GetBytes($field)
    $writer.Write([int]$bytes.Length)
    $writer.Write($bytes)
  }
  $writer.Write([int]1)
  $writer.Write([int]0)
} finally { $writer.Dispose() }
if($AcceptanceProbe){[IO.File]::WriteAllText((Join-Path $package 'QA-PROBE-ONLY'), 'Acceptance-only build. Do not copy to the regular game.')}
Write-Host "Prepared optional package: $package"
