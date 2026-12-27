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
   !(Split-Path -Leaf $root).StartsWith('Kenshi-CivicProduction052-Package-',[StringComparison]::Ordinal) -or
   (Test-Path -LiteralPath $root)){throw 'Use a new local package root Kenshi-CivicProduction052-Package-*.'}
$build=Join-Path $root 'compiled'
& $Dotnet build (Join-Path $PSScriptRoot 'CivicProductionFixture052.csproj') -c Release -o $build "-p:MeitouClientDirectory=$client"
if($LASTEXITCODE){throw "Native civic production observer QA build failed ($LASTEXITCODE)."}
$n='LEBCivicProduction052QA'
$dir=Join-Path $root $n
New-Item -ItemType Directory -Path $dir|Out-Null
$dll='LivingEconomyBridge.CivicProductionFixture052.QA.dll'
Copy-Item -LiteralPath (Join-Path $build $dll) -Destination $dir
$u=[Text.UTF8Encoding]::new($false)
$manifest=@{id='leb-civic-production-052-qa';apiVersion=11;gameVersion='0.52.0';version='0.1.0';entry='LivingEconomyBridge.Qa.CivicProductionFixture052';assemblies=@($dll)}
[IO.File]::WriteAllText((Join-Path $dir 'meitou.json'),($manifest|ConvertTo-Json -Compress),$u)
[IO.File]::WriteAllText((Join-Path $dir 'QA-PROBE-ONLY'),'For the isolated Meitou 0.52.0 civic production observer test only.',$u)
$wr=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $dir "$n.mod"),[IO.FileMode]::CreateNew))
try{
    $wr.Write([int]16);$wr.Write([int]1)
    foreach($line in 'GEYMER2005','Isolated civic production observer QA','',''){
        $bytes=$u.GetBytes($line);$wr.Write([int]$bytes.Length);$wr.Write($bytes)
    }
    $wr.Write([int]1);$wr.Write([int]0)
}finally{$wr.Dispose()}
[IO.File]::WriteAllLines((Join-Path $root 'mods.cfg'),[string[]]@("$n.mod"),$u)
$dir
