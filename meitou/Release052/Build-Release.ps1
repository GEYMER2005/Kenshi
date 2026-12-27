[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$NewPackageRoot,
    [string]$Dotnet = 'dotnet',
    [ValidateSet('Quote', 'Machine', 'Supply', 'Haul', 'Warehouse', 'Autonomy')][string]$Slice = 'Haul'
)
$ErrorActionPreference = 'Stop'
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
& $Dotnet build (Join-Path $PSScriptRoot 'LivingEconomyBridge.Release052.csproj') --configuration Release --output $compiled "-p:MeitouClientDirectory=$client" "-p:BridgeSlice=$sliceProperty"
if ($LASTEXITCODE) { throw "Bridge compilation failed ($LASTEXITCODE)." }

New-Item -ItemType Directory -Path $package | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'meitou.json'), (Join-Path $compiled 'LivingEconomyBridge.Release052.dll') -Destination $package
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
Write-Host "Prepared standalone package: $package"
