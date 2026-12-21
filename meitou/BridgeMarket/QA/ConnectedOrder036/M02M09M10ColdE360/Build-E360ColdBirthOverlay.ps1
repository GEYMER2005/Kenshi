param(
 [Parameter(Mandatory)][string]$RepositoryRoot,
 [Parameter(Mandatory)][string]$OutputDirectory,
 [Parameter(Mandatory)][string]$MeitouClientDirectory,
 [Parameter(Mandatory)][string]$PrivateSealedManifest,
 [string]$Dotnet='dotnet'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $RepositoryRoot).Path.TrimEnd([IO.Path]::DirectorySeparatorChar)
$out=[IO.Path]::GetFullPath($OutputDirectory)
$client=(Resolve-Path -LiteralPath $MeitouClientDirectory).Path
if($out.TrimEnd([IO.Path]::DirectorySeparatorChar) -eq $root -or
   $out.StartsWith($root + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or
   (Test-Path -LiteralPath $out)){throw 'Choose a new, explicit build directory outside the repository.'}
$prod=Join-Path $root 'meitou/ConnectedOrder036'
if(!(Test-Path -LiteralPath (Join-Path $prod 'ConnectedOrder.csproj') -PathType Leaf)){throw 'Exact ConnectedOrder source not found.'}
foreach($base in @($prod,$PSScriptRoot,$client)){
 if((Get-Item -LiteralPath $base).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Linked input is not allowed.'}
}
foreach($ref in @('MeitouClient.dll','Meitou.Core.dll','Meitou.Data.dll','Meitou.Simulation.dll','0Harmony.dll')){
 if(!(Test-Path -LiteralPath (Join-Path $client $ref) -PathType Leaf)){throw 'Use the isolated Meitou 0.36.0 reference directory.'}
}
New-Item -ItemType Directory -Path $out | Out-Null
Get-ChildItem -LiteralPath $prod -File | Where-Object Extension -In '.cs','.csproj','.json' | ForEach-Object {
 if($_.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Linked source file is not allowed.'}
 Copy-Item -LiteralPath $_.FullName -Destination $out
}
foreach($name in @('ConnectedOrderMod.cs','ManagedPeriodicRestockRuntime.cs','E360SellerQaBinder.cs','QaArchivedSellerLease.cs','E360ArchivedLoadProofCandidate.cs','ConnectedOrder.csproj','GenericColdE360.cs')){
 $input=Join-Path $PSScriptRoot $name
 if((Get-Item -LiteralPath $input).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Linked overlay is not allowed.'}
 Copy-Item -LiteralPath $input -Destination (Join-Path $out $name)
}
$manifest=(Resolve-Path -LiteralPath $PrivateSealedManifest).Path
if((Get-Item -LiteralPath $manifest).Attributes -band [IO.FileAttributes]::ReparsePoint -or
   (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash -ne 'A2890CF75A77C342946BFDAD408EE1CEF5F37208D7497E56AC78C3FD66CE6FE0'){
   throw 'Use the exact original private E360 manifest; do not generate a substitute.'
}
Copy-Item -LiteralPath $manifest -Destination (Join-Path $out 'E360-RouteCheckpoint.files.sha256.tsv')
[IO.File]::WriteAllText((Join-Path $out 'NuGet.Config'),'<configuration><packageSources><clear /></packageSources></configuration>')
$env:DOTNET_CLI_HOME=Join-Path $out '.dotnet';$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false';$env:DOTNET_NOLOGO='1'
& $Dotnet build (Join-Path $out 'ConnectedOrder.csproj') -c Release "-p:MeitouClientDirectory=$client" -p:NuGetAudit=false
if($LASTEXITCODE){throw 'QA overlay build failed.'}
