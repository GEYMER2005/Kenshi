param([Parameter(Mandatory)][string]$Repo,[Parameter(Mandatory)][string]$Client,[Parameter(Mandatory)][string]$Dotnet,[string]$Revision='8cfa78790e2c17d470ec711c68f12c4f5db358fe')
$ErrorActionPreference='Stop'
$root=Join-Path ([System.IO.Path]::GetTempPath()) ('leb-m30-uninstalled-'+[guid]::NewGuid().ToString('N'))
New-Item $root -ItemType Directory | Out-Null
Write-Output "SCRATCH=$root"
function Check($what){if($LASTEXITCODE -ne 0){throw "$what failed: $LASTEXITCODE"}}
$clientVersion='0.36.0+bdf6ea780452b81c983287fbb1068eea54722b88'
foreach($n in 'MeitouClient.exe','MeitouClient.dll','Meitou.Core.dll','Meitou.Data.dll','Meitou.Simulation.dll','0Harmony.dll'){
 $f=Get-Item -LiteralPath (Join-Path $Client $n)
 if($f.PSIsContainer -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Bad native reference: $n"}
 if($n -ne '0Harmony.dll' -and $f.VersionInfo.ProductVersion -cne $clientVersion){throw "Wrong native client build: $n $($f.VersionInfo.ProductVersion)"}
 "NATIVE $n $((Get-FileHash -LiteralPath $f.FullName).Hash)"
}
$env:DOTNET_CLI_HOME=Join-Path $root 'sdk-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$sdk=& $Dotnet --version
Check 'SDK query'
if($sdk -cne '11.0.101'){throw "Unexpected SDK: $sdk"}
$archive=Join-Path $root 'tracked-source.zip'
& git -c "safe.directory=$($Repo.Replace('\','/'))" -C $Repo archive --format=zip "--output=$archive" $Revision meitou/ConnectedOrder036
Check 'Tracked source archive'
Expand-Archive -LiteralPath $archive -DestinationPath $root
$src=Join-Path $root 'meitou/ConnectedOrder036'
$config=Join-Path $root 'NuGet.Config'
'<configuration><packageSources><clear /></packageSources></configuration>' | Set-Content -LiteralPath $config -Encoding ascii
$project=Join-Path $src 'ConnectedOrder.csproj'
$compiled=Join-Path $root 'compiled'
& $Dotnet restore $project --configfile $config "-p:MeitouClientDirectory=$Client" -p:NuGetAudit=false --nologo
Check 'Offline restore'
& $Dotnet build $project --no-restore -c Release -o $compiled "-p:MeitouClientDirectory=$Client" --nologo
Check 'Build'
$payload=Join-Path $root 'ConnectedOrder036-LOCAL-DRAFT-NOT-INSTALLED'
New-Item $payload -ItemType Directory | Out-Null
$manifest=Get-Content -LiteralPath (Join-Path $src 'meitou.json') -Raw | ConvertFrom-Json
$dll='LivingEconomyBridge.ConnectedOrder.dll'
if($manifest.id -cne 'bridge-connected-order-036' -or $manifest.apiVersion -ne 10 -or
   $manifest.gameVersion -cne '0.36.0' -or $manifest.version -cne '0.0.1-alpha.1' -or
   $manifest.entry -cne 'LivingEconomyBridge.ConnectedOrder.ConnectedOrderMod' -or
   @($manifest.assemblies).Count -ne 1 -or $manifest.assemblies[0] -cne $dll -or
   @($manifest.PSObject.Properties.Name) -contains 'dependencies'){throw 'Manifest mismatch'}
Copy-Item -LiteralPath (Join-Path $src 'meitou.json'),(Join-Path $compiled $dll) -Destination $payload
$name='ConnectedOrder036.mod'
$path=Join-Path $payload $name
$w=[IO.BinaryWriter]::new([IO.File]::Open($path,[IO.FileMode]::CreateNew))
try {
 $w.Write([int]16); $w.Write([int]1)
 foreach($field in 'GEYMER2005','ConnectedOrder036 local packaging smoke','',''){
  $bytes=[Text.Encoding]::UTF8.GetBytes($field); $w.Write([int]$bytes.Length); $w.Write($bytes)
 }
 $w.Write([int]1); $w.Write([int]0)
} finally {$w.Dispose()}
$r=[IO.BinaryReader]::new([IO.File]::OpenRead($path))
try {
 if($r.ReadInt32() -ne 16 -or $r.ReadInt32() -ne 1){throw 'Bad FCS header'}
 foreach($f in 'GEYMER2005','ConnectedOrder036 local packaging smoke','',''){
  $len=$r.ReadInt32(); if($len -lt 0 -or $len -gt 1024 -or [Text.Encoding]::UTF8.GetString($r.ReadBytes($len)) -cne $f){throw 'Bad FCS metadata'}
 }
 if($r.ReadInt32() -ne 1 -or $r.ReadInt32() -ne 0 -or $r.BaseStream.Position -ne $r.BaseStream.Length){throw 'Bad FCS tail'}
} finally {$r.Dispose()}
$names=@(Get-ChildItem -LiteralPath $payload -Name -Force | Sort-Object)
if(($names -join '|') -cne 'ConnectedOrder036.mod|LivingEconomyBridge.ConnectedOrder.dll|meitou.json'){throw 'Unexpected payload'}
$a=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $payload $dll))
if($a.Name -cne 'LivingEconomyBridge.ConnectedOrder'){throw 'Bad managed assembly'}
"LOCAL_DRAFT_ONLY revision=$Revision sdk=$sdk client=$clientVersion"
Get-ChildItem -LiteralPath $payload -File | Get-FileHash | ForEach-Object {"$($_.Hash) $($_.Path)"}
