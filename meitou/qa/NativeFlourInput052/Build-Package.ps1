[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,
      [Parameter(Mandatory)][string]$Dotnet,
      [Parameter(Mandatory)][string]$NewPackageRoot)
$ErrorActionPreference='Stop'
$lab='D:\Kenshi-LEB-Test'
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
if((Split-Path -Leaf $client) -cne '0.52.0' -or !(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.dll'))){
    throw 'Select the established Meitou 0.52.0 SDK directory (read-only input).'
}
$root=[IO.Path]::GetFullPath($NewPackageRoot)
if((Split-Path -Parent $root) -ine $lab -or (Split-Path -Leaf $root) -cnotlike 'FlourInput052-Package-*' -or (Test-Path -LiteralPath $root) -or
   (Get-Item -LiteralPath $lab).Attributes -band [IO.FileAttributes]::ReparsePoint){
    throw 'Use an unused ordinary D:\Kenshi-LEB-Test\FlourInput052-Package-* path.'
}
New-Item -ItemType Directory -Path $root|Out-Null
$env:DOTNET_CLI_HOME=Join-Path $root 'sdk-state'
$env:TEMP=Join-Path $root 'temp';$env:TMP=$env:TEMP
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false';$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
New-Item -ItemType Directory -Path $env:TEMP|Out-Null
$build=Join-Path $root 'compiled'
& $Dotnet build (Join-Path $PSScriptRoot 'NativeFlourInput052.csproj') -c Release -o $build "-p:MeitouClientDirectory=$client"
if($LASTEXITCODE){throw "Native flour input build failed ($LASTEXITCODE)."}
$n='LEBFlourInput052QA';$dir=Join-Path $root $n;New-Item -ItemType Directory -Path $dir|Out-Null
$dll='LivingEconomyBridge.NativeFlourInput052.QA.dll'
Copy-Item -LiteralPath (Join-Path $build $dll) -Destination $dir
$u=[Text.UTF8Encoding]::new($false)
$manifest=@{id='leb-flour-input-052-qa';apiVersion=11;gameVersion='0.52.0';version='0.1.0';entry='LivingEconomyBridge.Qa.NativeFlourInput052';assemblies=@($dll)}
[IO.File]::WriteAllText((Join-Path $dir 'meitou.json'),($manifest|ConvertTo-Json -Compress),$u)
[IO.File]::WriteAllText((Join-Path $dir 'QA-PROBE-ONLY'),'D lab only. No NPC assignments, inventory synthesis, worker or power staging.',$u)
$wr=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $dir "$n.mod"),[IO.FileMode]::CreateNew))
try{
    $wr.Write([int]16);$wr.Write([int]1)
    foreach($line in 'GEYMER2005','Isolated paid wheat to native grain silo QA','',''){
        $bytes=$u.GetBytes($line);$wr.Write([int]$bytes.Length);$wr.Write($bytes)
    }
    $wr.Write([int]1);$wr.Write([int]0)
}finally{$wr.Dispose()}
[IO.File]::WriteAllLines((Join-Path $root 'mods.cfg'),[string[]]@("$n.mod"),$u)
$dir
