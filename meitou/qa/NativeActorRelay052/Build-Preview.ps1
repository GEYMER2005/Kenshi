[CmdletBinding()]
param([Parameter(Mandatory)][string]$RunRoot,
      [Parameter(Mandatory)][string]$ClientDirectory,
      [string]$Dotnet = 'dotnet')
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $RunRoot).Path
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$local=(Resolve-Path -LiteralPath $env:LOCALAPPDATA).Path
if((Split-Path -Parent $root) -ne $local -or (Split-Path -Leaf $root) -cnotmatch '^Kenshi-ActorRelay052-Run-[0-9]{8}-[0-9]{9}$'){
    throw 'Select an owned Kenshi-ActorRelay052-Run-yyyyMMdd-HHmmssfff directory under LOCALAPPDATA.'
}
if((Split-Path -Leaf $client) -cne '0.52.0' -or !(Test-Path -LiteralPath (Join-Path $client 'MeitouClient.dll'))){
    throw 'Explicitly select Meitou 0.52.0.'
}
$game=Join-Path $root 'game'
$profile=Join-Path $root 'profile'
$mods=Join-Path $game 'mods'
foreach($dir in $root,$game,$profile,$mods){
    $actual=Get-Item -LiteralPath $dir
    if(!$actual.PSIsContainer -or ($actual.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw 'Use ordinary isolated game/profile/mods directories, not junctions.'
    }
}
foreach($file in 'data\gamedata.base','kenshi_x64.exe'){
    if(!(Test-Path -LiteralPath (Join-Path $game $file) -PathType Leaf)){throw "Isolated shell missing $file"}
}
$build=Join-Path $root 'relay-build'
$pkg=Join-Path $mods 'LEBActorRelay052'
$cfg=Join-Path $root 'relay.mods.cfg'
foreach($dest in $build,$pkg,$cfg){if(Test-Path -LiteralPath $dest){throw "Already exists: $dest"}}
& $Dotnet build (Join-Path $PSScriptRoot 'LebActorRelay052.csproj') -c Release -o $build "-p:MeitouClientDirectory=$client"
if($LASTEXITCODE){throw "Actor relay preview compile failed ($LASTEXITCODE)."}
New-Item -ItemType Directory -Path $pkg|Out-Null
$dll='LebActorRelay052.dll'
Copy-Item -LiteralPath (Join-Path $build $dll) -Destination $pkg
$utf=[Text.UTF8Encoding]::new($false)
$manifest=@{id='lebactorrelay052';apiVersion=11;gameVersion='0.52.0';version='0.1.0';entry='LebQa.NativeActorRelay052.RelayPreview';assemblies=@($dll)}
[IO.File]::WriteAllText((Join-Path $pkg 'meitou.json'),($manifest|ConvertTo-Json -Compress),$utf)
$writer=[IO.BinaryWriter]::new([IO.File]::Open((Join-Path $pkg 'LEBActorRelay052.mod'),[IO.FileMode]::CreateNew))
try {
    $writer.Write([int]16);$writer.Write([int]1)
    foreach($line in 'GEYMER2005','QA-only detached actor custody preview; never transfers live stock','',''){
        $bytes=$utf.GetBytes($line);$writer.Write([int]$bytes.Length);$writer.Write($bytes)
    }
    $writer.Write([int]1);$writer.Write([int]0)
} finally { $writer.Dispose() }
[IO.File]::WriteAllLines($cfg,[string[]]@('LEBActorRelay052.mod'),$utf)
Write-Host "Prepared read-only QA package: $pkg; resolved-list input: $cfg. Nothing started."
