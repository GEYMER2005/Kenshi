[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [string]$Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $PSScriptRoot 'LivingEconomyBridge'
$client = (Resolve-Path -LiteralPath $ClientDirectory).Path
$build = Join-Path $root ('local-backups\meitou-packages\' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))
$compiled = Join-Path $build 'compiled'
$package = Join-Path $build 'LivingEconomyBridge'
$project = Join-Path $source 'LivingEconomyBridge.Meitou.csproj'

& $Dotnet build $project --configuration Release --output $compiled "-p:MeitouClientDirectory=$client"
if ($LASTEXITCODE) { throw "Bridge compilation failed ($LASTEXITCODE)." }

New-Item -ItemType Directory -Path $package | Out-Null
Copy-Item -LiteralPath (Join-Path $source 'meitou.json'), (Join-Path $compiled 'LivingEconomyBridge.Meitou.dll') -Destination $package

# FCS V16: header version, four length-prefixed UTF-8 strings, next ID and record count.
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $package 'LivingEconomyBridge.mod')))
try {
    $writer.Write([int]16)
    $writer.Write([int]1)
    foreach ($field in 'GEYMER2005', 'LivingEconomyBridge for Meitou', '', '') {
        $bytes = [Text.Encoding]::UTF8.GetBytes($field)
        $writer.Write([int]$bytes.Length)
        $writer.Write($bytes)
    }
    $writer.Write([int]1)
    $writer.Write([int]0)
} finally {
    $writer.Dispose()
}
Write-Host "Package prepared: $package"
