[CmdletBinding()]param([string]$Dotnet,[Parameter(Mandatory)][string]$Output,[switch]$VerifyOnly)
$ErrorActionPreference='Stop';$lab='D:\Kenshi-LEB-Test';$sdk=Join-Path $lab 'client\0.52.0';$donor=Join-Path $lab 'WarehouseProductCustody052-TwoLotPacket-20261230-030440202\mods'
$Output=[IO.Path]::GetFullPath($Output)
if((Split-Path -Parent $Output) -ine $lab -or (Split-Path -Leaf $Output) -cnotmatch '^WarehouseProductCold052-Package-[0-9]{8}-[0-9]{9}$'){throw 'Exact new D package path required'}
$pins=[ordered]@{
 'LEBWarehousePorter052QA\LEBWarehousePorter052QA.mod'='D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A'
 'LEBWarehousePorter052QA\leveldata\leveldata.level'='0802743A1BA1C4ADCFDE3E76C93C525FF286CE1E9C814D5371D0BFAFB442620C'
 'LEBWarehousePorter052QA\leveldata\zone.44.11.zone'='41E851764A9402137D47F393F96B935D1A1CBEB0B6F72E4A71FA06E63F8AEDE2'
 'LEBWarehousePorterStart052QA\LEBWarehousePorterStart052QA.mod'='A994C03E3D73B3EB3A274040FF845681C31D45983017131D673974492EE78A66'
}
function Plain([string]$path){$p=[IO.Path]::GetFullPath($path);while($p -ine $lab){if(!$p.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase) -or (Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected lab member'};$p=Split-Path -Parent $p};if((Get-Item -LiteralPath $lab).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected lab'}}
function Hash([string]$path,[string]$want){Plain $path;if((Get-FileHash -LiteralPath $path).Hash -cne $want){throw "Wrong bytes $path"}}
Hash (Join-Path $sdk 'Meitou.Simulation.dll') '3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
foreach($key in $pins.Keys){Hash (Join-Path $donor $key) $pins[$key]}
$mod='LEBWarehouseProductCold052QA';$pinPath=Join-Path $Output 'PINS.json'
if(!$VerifyOnly){
    if(!$Dotnet -or (Test-Path -LiteralPath $Output)){throw 'Build requires unused package path and dotnet'}
    foreach($key in $pins.Keys){$parent=Split-Path -Parent (Join-Path $Output $key);$null=New-Item -ItemType Directory -Force -Path $parent;Copy-Item -LiteralPath (Join-Path $donor $key) -Destination (Join-Path $Output $key)}
    $null=New-Item -ItemType Directory -Path (Join-Path $Output $mod)
    & $Dotnet run --project (Join-Path $PSScriptRoot 'Audit.csproj') -p:SdkDir=$sdk -- --emit-mod (Join-Path $Output "$mod\$mod.mod")
    if($LASTEXITCODE){throw 'Native code-only .mod failed'}
    & $Dotnet build (Join-Path $PSScriptRoot 'Observer.csproj') -p:SdkDir=$sdk -m:1
    if($LASTEXITCODE){throw 'Native cold observer compile failed'}
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\Debug\net11.0\LebWarehouseNonemptyCold052.dll') -Destination (Join-Path $Output $mod)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'meitou.json') -Destination (Join-Path $Output $mod)
    $all=[ordered]@{};foreach($key in $pins.Keys){$all[$key]=$pins[$key]}
    foreach($key in @("$mod\$mod.mod","$mod\LebWarehouseNonemptyCold052.dll","$mod\meitou.json")){$all[$key]=(Get-FileHash -LiteralPath (Join-Path $Output $key)).Hash}
    $all|ConvertTo-Json|Set-Content -LiteralPath $pinPath -Encoding utf8NoBOM
}
Plain $pinPath;$sealed=Get-Content -LiteralPath $pinPath -Raw|ConvertFrom-Json -AsHashtable
if($sealed.Count -ne 7){throw 'Wrong package pin count'}
foreach($key in $pins.Keys){if($sealed[$key] -cne $pins[$key]){throw 'Wrong authored data pin'}}
foreach($key in @("$mod\$mod.mod","$mod\LebWarehouseNonemptyCold052.dll","$mod\meitou.json")){if(!$sealed.Contains($key)){throw 'Missing code pin'}}
foreach($key in $sealed.Keys){Hash (Join-Path $Output $key) $sealed[$key]}
$manifest=Get-Content -LiteralPath (Join-Path $Output "$mod\meitou.json") -Raw|ConvertFrom-Json
if($manifest.apiVersion -isnot [long] -or $manifest.apiVersion -ne 11 -or $manifest.entry -cne 'LebQa.Warehouse.ColdObserver' -or ($manifest.assemblies -join ',') -cne 'LebWarehouseNonemptyCold052.dll'){throw 'Wrong native manifest'}
$entries=@(Get-ChildItem -LiteralPath $Output -Recurse -Force)
if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count -or @($entries|Where-Object {!$_.PSIsContainer}).Count -ne 8){throw 'Unexpected cold package entries'}
[pscustomobject]@{package=$Output;pinSha=(Get-FileHash -LiteralPath $pinPath).Hash;verified=$true;mounted=$false;launched=$false}|ConvertTo-Json -Compress
