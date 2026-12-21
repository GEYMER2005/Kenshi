param([Parameter(Mandatory=$true)][string]$Source)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSCommandPath
$src=(Resolve-Path -LiteralPath $Source).Path
$c=Get-Content -LiteralPath "$src\CustodyPreflight.cs" -Raw
$m=[regex]::Match($c,'(?ms)^    internal static byte\[\]\? Section\(byte\[\] data,string section\).*?^    }\s*(?=    sealed class Probe\()')
$b=[regex]::Match($c,'(?m)^    const int ContainerLimit=\d+;\s*$')
if(!$m.Success -or !$b.Success){throw 'Expected source sections not found; adapt harness to extracted pure parser'}
$fixture=Join-Path $root 'run'
if(Test-Path -LiteralPath $fixture){$fixture=Join-Path $root ("run-"+[guid]::NewGuid().ToString('N'))}
New-Item -ItemType Directory -Path $fixture|Out-Null
('using System; using System.IO; using System.Text; namespace LivingEconomyBridge.ConnectedOrder; internal static class CustodyPreflight {'+$b.Value+$m.Value+'}')|Set-Content -LiteralPath "$fixture\NativeParser.cs" -Encoding UTF8
Copy-Item -LiteralPath "$root\Program.cs","$src\BusinessCustodyEnvelope.cs","$src\CarriedCheckoutEnvelope.cs","$src\CustodySaveFence.cs" -Destination $fixture
'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>'|Set-Content -LiteralPath "$fixture\Structural.csproj"
'<configuration><packageSources><clear /></packageSources></configuration>'|Set-Content -LiteralPath "$fixture\NuGet.Config"
$env:DOTNET_CLI_HOME="$fixture\.cli";$env:DOTNET_NOLOGO='1'
& "$env:ProgramFiles\dotnet\dotnet.exe" run --project "$fixture\Structural.csproj" -c Release
if($LASTEXITCODE -ne 0){throw 'M01 structural failed'}
