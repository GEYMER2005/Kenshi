[CmdletBinding()]
param([Parameter(Mandatory)][string]$Dotnet,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test';$sdk=Join-Path $root 'client\0.52.0'
if((Split-Path -Parent ([IO.Path]::GetFullPath($Output))) -ine $root){throw 'Use new D QA output only.'}
& $Dotnet run --project (Join-Path $PSScriptRoot 'Author') -c Release "-p:SdkDir=$sdk" -- $Output
if($LASTEXITCODE){throw 'Native spectator author failed.'}
& $Dotnet build (Join-Path $PSScriptRoot 'Observer.csproj') -c Release "-p:SdkDir=$sdk"
if($LASTEXITCODE){throw 'Observer compile failed.'}
$start=Join-Path $Output 'LEBDryWorkshopStart052QA'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\Release\net11.0\LebDryWorkshopObserve052.dll') -Destination $start
'{"id":"leb-native-dry-workshop-052-qa","apiVersion":11,"gameVersion":"0.52.0","version":"0.1.0","entry":"LivingEconomyBridge.Qa.DryWorkshop.Observer","assemblies":["LebDryWorkshopObserve052.dll"]}' |
    Set-Content -LiteralPath (Join-Path $start 'meitou.json') -Encoding utf8NoBOM -NoNewline
Get-ChildItem -LiteralPath $Output -Recurse -File | Get-FileHash
