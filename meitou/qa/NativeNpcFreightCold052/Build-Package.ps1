[CmdletBinding()]
param([Parameter(Mandatory)][string]$Dotnet,[Parameter(Mandatory)][string]$PackageRoot)
$ErrorActionPreference='Stop'
$lab='D:\Kenshi-LEB-Test'
$sdk=Join-Path $lab 'client\0.52.0'
if(!(Test-Path -LiteralPath (Join-Path $sdk 'Meitou.Simulation.dll') -PathType Leaf)){throw 'Missing audited .52 SDK'}
$root=[IO.Path]::GetFullPath($PackageRoot)
if((Split-Path -Parent $root) -ine $lab -or (Split-Path -Leaf $root) -cnotmatch '^NpcFreightCold052-Package-[0-9]{8}-[0-9]{9}$' -or
   (Test-Path -LiteralPath $root) -or ((Get-Item -LiteralPath $lab).Attributes -band [IO.FileAttributes]::ReparsePoint)){
    throw 'Use a new physical timestamped D-only package root'
}
$out=Join-Path $root 'compiled'
& $Dotnet build (Join-Path $PSScriptRoot 'NativeNpcFreightCold052.csproj') -c Release -o $out "-p:MeitouClientDirectory=$sdk"
if($LASTEXITCODE){throw 'NPC custody QA build failed'}
$name='LEBNpcFreightCold052QA'
$pkg=Join-Path $root $name
$null=New-Item -ItemType Directory -Path $pkg
$dll='NativeNpcFreightCold052.dll'
Copy-Item -LiteralPath (Join-Path $out $dll) -Destination $pkg
$u=[Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText((Join-Path $pkg 'meitou.json'),'{"id":"leb-native-npc-freight-cold-052-qa","apiVersion":11,"gameVersion":"0.52.0","version":"0.1.0","entry":"LebNpcFreightCold052.Probe","assemblies":["NativeNpcFreightCold052.dll"]}',$u)
$wr=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $pkg "$name.mod"),[IO.FileMode]::CreateNew))
try {
    $wr.Write([int]16);$wr.Write([int]1)
    foreach($line in 'OpenAI Dot','Read-only native NPC custody QA','',''){
        $b=$u.GetBytes($line);$wr.Write([int]$b.Length);$wr.Write($b)
    }
    $wr.Write([int]1);$wr.Write([int]0)
} finally {$wr.Dispose()}
Get-ChildItem -LiteralPath $pkg -File|Get-FileHash
