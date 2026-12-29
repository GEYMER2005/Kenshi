[CmdletBinding()]
param([string]$Dotnet,[Parameter(Mandatory)][string]$Output,[switch]$VerifyOnly)
$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test';$sdk=Join-Path $root 'client\0.52.0'
$Output=[IO.Path]::GetFullPath($Output)
if((Split-Path -Parent $Output) -ine $root -or (Split-Path -Leaf $Output) -cnotmatch '^DryWarehouse052-Observer-[0-9]{8}-[0-9]{9}$'){throw 'Use only exact private D observer output.'}
$fixtureName='LEBDryWarehouse052QA';$observerName='LEBDryWarehouseObserve052QA'
$donor=Join-Path $root "DryWarehouse052-Package-20261230-011710247\$fixtureName"
$fixture=Join-Path $Output $fixtureName;$observer=Join-Path $Output $observerName
$expected=@{
 "$fixtureName.mod"='96038120A9AD3E7946486292842377BF19BC8715031642C44CC95249EBA53C54'
 'leveldata\leveldata.level'='7EF192EA09A957018B5148846FBC029F46660C80899031474AA80D98A1D05349'
 'leveldata\zone.44.11.zone'='9DCC3E00619429314BE2B4204CE800C96793B126E83817288E17669B26AD2180'
}
function Plain([string]$p){if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected path $p"}}
foreach($p in $root,$sdk,(Split-Path -Parent $donor),$donor,(Join-Path $donor 'leveldata')){Plain $p}
foreach($k in $expected.Keys){$p=Join-Path $donor $k;Plain $p;if((Get-FileHash -LiteralPath $p).Hash -cne $expected[$k]){throw 'Wrong donor bytes.'}}
if(-not $VerifyOnly){
 if(-not $Dotnet -or (Test-Path -LiteralPath $Output)){throw 'Build requires an unused D output and exact SDK dotnet.'}
 $null=New-Item -ItemType Directory -Path (Join-Path $fixture 'leveldata'),$observer
 foreach($k in $expected.Keys){Copy-Item -LiteralPath (Join-Path $donor $k) -Destination (Join-Path $fixture $k)}
 & $Dotnet run --project (Join-Path $PSScriptRoot 'Verify\Verify.csproj') -c Release "-p:SdkDir=$sdk" -- (Join-Path $observer "$observerName.mod")
 if($LASTEXITCODE){throw 'Native SDK signature test failed.'}
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\Release\net11.0\LebDryWarehouseObserve052.dll') -Destination $observer
 '{"id":"leb-native-dry-warehouse-052-qa","apiVersion":11,"gameVersion":"0.52.0","version":"0.1.0","entry":"LivingEconomyBridge.Qa.DryWarehouse.Observer","assemblies":["LebDryWarehouseObserve052.dll"]}' | Set-Content -LiteralPath (Join-Path $observer 'meitou.json') -NoNewline -Encoding utf8NoBOM
 $pins=@{};Get-ChildItem -LiteralPath $observer -File | ForEach-Object {$pins[$_.Name]=(Get-FileHash -LiteralPath $_.FullName).Hash}
 $pins | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Output 'OBSERVER-PINS.json') -Encoding utf8NoBOM
}
foreach($p in $Output,$fixture,(Join-Path $fixture 'leveldata'),$observer){Plain $p}
foreach($k in $expected.Keys){$p=Join-Path $fixture $k;Plain $p;if((Get-FileHash -LiteralPath $p).Hash -cne $expected[$k]){throw 'Wrong fixture bytes.'}}
$pinFile=Join-Path $Output 'OBSERVER-PINS.json';Plain $pinFile
$pins=Get-Content -LiteralPath $pinFile -Raw | ConvertFrom-Json -AsHashtable
if($pins.Count -ne 3 -or @(Get-ChildItem -LiteralPath $observer -File).Count -ne 3){throw 'Unexpected observer contents.'}
foreach($k in @("$observerName.mod",'LebDryWarehouseObserve052.dll','meitou.json')){if(!$pins.ContainsKey($k)){throw 'Missing exact pin.'};$p=Join-Path $observer $k;Plain $p;if((Get-FileHash -LiteralPath $p).Hash -cne $pins[$k]){throw 'Observer hash mismatch.'}}
$pins | ConvertTo-Json
'PASS VerifyOnly artifact hashes; no game launch.'
