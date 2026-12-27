[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$NewPackageRoot,
    [Parameter(Mandatory)][string]$Csc
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($NewPackageRoot)
$client = (Resolve-Path -LiteralPath $ClientDirectory).Path
$csc = (Resolve-Path -LiteralPath $Csc).Path
if (Test-Path -LiteralPath $root) { throw 'Output must be a new staging folder.' }
foreach ($name in '0Harmony.dll','Meitou.Core.dll','Meitou.Data.dll','Meitou.Simulation.dll','MeitouClient.dll','System.Private.CoreLib.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $client $name))) { throw "Missing pinned Meitou 0.52 client reference: $name" }
}
$mod = Join-Path $root 'LebQaNativeWarehouseRuntime052'
New-Item -ItemType Directory -Path $mod | Out-Null
$out = Join-Path $mod 'LebQa.NativeWarehouseRuntime052.dll'
$rsp = Join-Path $root 'compile.rsp'
$references = Get-ChildItem -LiteralPath $client -File | Where-Object { $_.Name -match '^(Meitou(Core|Client)?|Meitou\.(Core|Data|Simulation)|0Harmony|System(\..*)?|mscorlib|netstandard)\.dll$' -and $_.Name -notmatch '^System\.(Native|.*\.Native)\.dll$' }
$utf8 = [Text.UTF8Encoding]::new($false)
$adapter = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../Release052/NativeWarehouseUi052.cs')).Path
[IO.File]::WriteAllLines($rsp, [string[]](@('/nostdlib+','/target:library','/langversion:preview','/nullable:enable','/warnaserror+',('/out:"{0}"' -f $out)) + @($references | ForEach-Object {'/r:"{0}"' -f $_.FullName}) + @(('"{0}"' -f $adapter), ('"{0}"' -f (Join-Path $PSScriptRoot 'RuntimeProbe.cs')))), $utf8)
& $csc "@$rsp"
if ($LASTEXITCODE -ne 0) { throw "Probe compiler exited $LASTEXITCODE" }
[IO.File]::WriteAllText((Join-Path $mod 'meitou.json'), @"
{"id":"leb-qa-native-warehouse-052","apiVersion":11,"gameVersion":"0.52.0","version":"0.0.1","entry":"LebQa.NativeWarehouseRuntime052.RuntimeProbe","assemblies":["LebQa.NativeWarehouseRuntime052.dll"]}
"@, $utf8)
$writer = [IO.BinaryWriter]::new([IO.File]::Open((Join-Path $mod 'LebQaNativeWarehouseRuntime052.mod'), [IO.FileMode]::CreateNew))
try {
    $writer.Write([int]16)
    $writer.Write([int]1)
    foreach ($field in 'QA', 'Read-only native trader UI probe: NOT FOR RELEASE', '', '') {
        $bytes = $utf8.GetBytes($field)
        $writer.Write([int]$bytes.Length)
        $writer.Write($bytes)
    }
    $writer.Write([int]1)
    $writer.Write([int]0)
} finally { $writer.Dispose() }
[IO.File]::WriteAllText((Join-Path $root 'mods.cfg'), "LebQaNativeWarehouseRuntime052.mod`r`n", $utf8)
Write-Host "QA package staged only: $mod"
