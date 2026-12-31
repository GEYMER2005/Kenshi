[CmdletBinding()]
param([Parameter(Mandatory)][string]$RunRoot,[Parameter(Mandatory)][string]$Dotnet)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$lab='D:\Kenshi-LEB-Test'
$root=[IO.Path]::GetFullPath($RunRoot)
if(!$root.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $root) -or (Test-Path -LiteralPath "$root.logs")){throw 'fresh isolated output root required'}
$c=Split-Path -Parent $root
while($true){
    if(!(Test-Path -LiteralPath $c -PathType Container) -or ((Get-Item -LiteralPath $c -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "nonplain path $c"}
    if($c -ieq $lab){break}; $c=Split-Path -Parent $c
}
if((Get-Volume -DriveLetter D).FileSystem -ne 'NTFS'){throw 'local NTFS required'}
$logs="$root.logs";New-Item -ItemType Directory -Path $logs|Out-Null
$Dotnet=(Resolve-Path -LiteralPath $Dotnet).Path
$env:DOTNET_CLI_HOME=Join-Path $logs 'dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:MSBUILDDISABLENODEREUSE='1'
$proj=Join-Path $PSScriptRoot 'AuthorityEpoch.Tests.csproj'
$cfg=Join-Path $PSScriptRoot 'NuGet.Config'
& $Dotnet restore $proj --configfile $cfg *> "$logs\restore.log"
if($LASTEXITCODE -ne 0){throw 'restore failed'}
& $Dotnet build $proj -c Release --no-restore --disable-build-servers -p:UseSharedCompilation=false 2>&1 | Tee-Object "$logs\build.log"
if($LASTEXITCODE -ne 0){throw 'build failed'}
$dll=Join-Path $PSScriptRoot 'bin\Release\net11.0\AuthorityEpoch.Tests.dll'
& $Dotnet $dll run $root 2>&1 | Tee-Object "$logs\result.log"
if($LASTEXITCODE -ne 0 -or !(Select-String -LiteralPath "$logs\result.log" -Pattern '^AUTHORITY_EPOCH_TESTS_OK detached epochs=4 successors=3 real_contenders=6 crash_exit=73$' -Quiet)){throw 'test failed'}