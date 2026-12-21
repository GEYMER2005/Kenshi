param(
  [Parameter(Mandatory=$true)][string]$MeitouClientDirectory,
  [Parameter(Mandatory=$true)][string]$Dotnet,
  [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference='Stop'
$client=(Resolve-Path -LiteralPath $MeitouClientDirectory).Path
$sdk=(Resolve-Path -LiteralPath $Dotnet).Path
$source=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..\ConnectedOrder036')).Path
if(Test-Path -LiteralPath $OutputDirectory){throw 'Use a fresh scratch directory'}
$work=(New-Item -ItemType Directory -Path $OutputDirectory).FullName
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ExactCargoTransferChecks.cs'),(Join-Path $source 'ExactCargoTransfer.cs'),(Join-Path $source 'PlainGoodsIdentity.cs') -Destination $work
$paths=@('Meitou.Core','Meitou.Data','Meitou.Simulation')
$refs=foreach($name in $paths){
    $path=Join-Path $client ($name+'.dll')
    if(!(Test-Path -LiteralPath $path -PathType Leaf)){throw "Missing Meitou assembly: $name"}
    $escaped=[Security.SecurityElement]::Escape($path)
    '<Reference Include="'+$name+'" HintPath="'+$escaped+'" Private="false"/>'
}
$project=Join-Path $work 'Checks.csproj'
('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework><OutputType>Exe</OutputType><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup>'+($refs -join '')+'</ItemGroup></Project>') |
    Set-Content -LiteralPath $project -Encoding UTF8
'<configuration><packageSources><clear /></packageSources></configuration>' |
    Set-Content -LiteralPath (Join-Path $work 'NuGet.Config') -Encoding UTF8
$previous=$env:DOTNET_CLI_HOME
try {
    $env:DOTNET_CLI_HOME=Join-Path $work 'dotnet-home'
    & $sdk run --project $project -c Release -- $client
    if($LASTEXITCODE){throw "Exact cargo tests failed: $LASTEXITCODE"}
} finally {
    $env:DOTNET_CLI_HOME=$previous
}
