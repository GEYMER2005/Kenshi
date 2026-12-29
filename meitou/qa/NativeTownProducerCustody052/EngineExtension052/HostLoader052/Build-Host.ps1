[CmdletBinding()]
param([Parameter(Mandatory)][string]$Dotnet,[Parameter(Mandatory)][string]$EngineBuild,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test';$sdk=Join-Path $root 'client\0.52.0'
$EngineBuild=[IO.Path]::GetFullPath($EngineBuild)
$Output=[IO.Path]::GetFullPath($Output)
if((Split-Path -Parent $EngineBuild) -ine $root -or (Split-Path -Leaf $EngineBuild) -cnotmatch '^DryNativeEngine052Build-[0-9]{8}-[0-9]{9}$' -or
   (Split-Path -Parent $Output) -ine $root -or (Split-Path -Leaf $Output) -cnotmatch '^DryWorkshop052-Host-[0-9]{8}-[0-9]{9}$' -or
   (Test-Path -LiteralPath $Output)){throw 'Only unused physical D host export from an exact isolated source build.'}
$engine=Join-Path $EngineBuild 'bin\Release\net11.0\Meitou.Simulation.dll'
foreach($p in $root,$sdk,(Split-Path -Parent $sdk),$EngineBuild,(Join-Path $EngineBuild 'bin'),(Join-Path $EngineBuild 'bin\Release'),(Split-Path -Parent $engine),$engine){
    if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected build/SDK: $p"}
}
if([Reflection.AssemblyName]::GetAssemblyName($engine).FullName -cne
   [Reflection.AssemblyName]::GetAssemblyName((Join-Path $sdk 'Meitou.Simulation.dll')).FullName){
    throw 'Private assembly identity differs from exact installed 0.52 Simulation.'
}
$sha=(Get-FileHash -LiteralPath $engine).Hash
if($sha -ceq '3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'){
    throw 'The ordinary .52 SDK binary is not the privately compiled QA source.'
}
$work=Join-Path $Output '_build'
$pkg=Join-Path $Output 'LEBDryWorkshopHost052QA'
$null=New-Item $work,$pkg -ItemType Directory
$pin=Join-Path $work 'EnginePin.Generated.cs'
[IO.File]::WriteAllText($pin,'namespace LivingEconomyBridge.Qa.DryWorkshopHost; internal static class EnginePin { internal const string Sha256="'+$sha+'"; }')
foreach($file in 'Loader.cs','Loader.csproj'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $work}
& $Dotnet build (Join-Path $work 'Loader.csproj') -c Release "-p:SdkDir=$sdk" "-p:EngineAssembly=$engine" "-p:EnginePinSource=$pin"
if($LASTEXITCODE){throw 'Reviewed host/engine assembly compile failed.'}
Copy-Item -LiteralPath $engine -Destination (Join-Path $Output 'Meitou.Simulation.QA-REVIEW-ONLY.dll')
Copy-Item -LiteralPath (Join-Path $work 'bin\Release\net11.0\LebDryWorkshopHost052.dll') -Destination $pkg
'{"id":"leb-private-dry-carry-052-qa","apiVersion":11,"gameVersion":"0.52.0","version":"0.1.0","entry":"LivingEconomyBridge.Qa.DryWorkshopHost.Loader","assemblies":["LebDryWorkshopHost052.dll"]}' |
    Set-Content -LiteralPath (Join-Path $pkg 'meitou.json') -NoNewline -Encoding utf8NoBOM
$mod=Join-Path $pkg 'LEBDryWorkshopHost052QA.mod'
$w=[IO.BinaryWriter]::new([IO.File]::Open($mod,[IO.FileMode]::CreateNew))
try{
    $w.Write([int]16);$w.Write([int]1)
    foreach($a in 'LEB QA','Private review-only code mod; no stock or payload','',''){
        $b=[Text.Encoding]::UTF8.GetBytes($a);$w.Write([int]$b.Length);$w.Write($b)
    }
    $w.Write([int]1);$w.Write([int]0)
}finally{$w.Dispose()}
$result=[ordered]@{}
$result['Engine.SHA256']=$sha
foreach($file in Get-ChildItem -LiteralPath $pkg -File){$result[$file.Name]=(Get-FileHash -LiteralPath $file.FullName).Hash}
$result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Output 'FINGERPRINTS.json') -Encoding utf8NoBOM
$result | ConvertTo-Json
