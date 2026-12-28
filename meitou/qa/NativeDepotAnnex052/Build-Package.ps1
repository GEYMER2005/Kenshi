[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$NewPackageRoot
)
$ErrorActionPreference='Stop'
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
if((Split-Path -Leaf $client) -ne '0.52.0' -or !(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.dll'))){
    throw 'Select the established Meitou 0.52.0 client directory.'
}
$root=[IO.Path]::GetFullPath($NewPackageRoot)
$base=$env:LOCALAPPDATA
if(!(Split-Path -Parent $root).Equals($base,[StringComparison]::OrdinalIgnoreCase) -or
   !(Split-Path -Leaf $root).StartsWith('Kenshi-DepotAnnex052-Package-',[StringComparison]::Ordinal) -or
   (Test-Path -LiteralPath $root)){throw 'Use a new local package root Kenshi-DepotAnnex052-Package-*.'}
$build=Join-Path $root 'compiled'
& $Dotnet build (Join-Path $PSScriptRoot 'NativeDepotAnnex052.csproj') -c Release -o $build "-p:MeitouClientDirectory=$client"
if($LASTEXITCODE){throw "Native depot annex QA build failed ($LASTEXITCODE)."}
$n='LEBDepotAnnex052QA'
$dir=Join-Path $root $n
New-Item -ItemType Directory -Path $dir|Out-Null
$dll='LivingEconomyBridge.NativeDepotAnnex052.QA.dll'
Copy-Item -LiteralPath (Join-Path $build $dll) -Destination $dir
$u=[Text.UTF8Encoding]::new($false)
$manifest=@{id='leb-depot-annex-052-qa';apiVersion=11;gameVersion='0.52.0';version='0.1.0';entry='LivingEconomyBridge.Qa.NativeDepotAnnex052';assemblies=@($dll)}
[IO.File]::WriteAllText((Join-Path $dir 'meitou.json'),($manifest|ConvertTo-Json -Compress),$u)
[IO.File]::WriteAllText((Join-Path $dir 'QA-PROBE-ONLY'),'For the isolated Meitou 0.52.0 depot annex test only.',$u)
$wr=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $dir "$n.mod"),[IO.FileMode]::CreateNew))
try{
    $wr.Write([int]16);$wr.Write([int]1)
    foreach($line in 'GEYMER2005','Isolated native depot annex QA','',''){
        $bytes=$u.GetBytes($line);$wr.Write([int]$bytes.Length);$wr.Write($bytes)
    }
    $wr.Write([int]1);$wr.Write([int]0)
}finally{$wr.Dispose()}
[IO.File]::WriteAllLines((Join-Path $root 'mods.cfg'),[string[]]@("$n.mod"),$u)
$dir
