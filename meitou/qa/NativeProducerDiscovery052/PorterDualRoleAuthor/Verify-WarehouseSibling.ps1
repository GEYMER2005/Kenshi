[CmdletBinding()]param([Parameter(Mandatory)][string]$Package,[Parameter(Mandatory)][switch]$VerifyOnly)
$ErrorActionPreference='Stop'
$lab='D:\Kenshi-LEB-Test'; $p=[IO.Path]::GetFullPath($Package)
if($p -cne "$lab\WarehousePorter052-DataOnly-20261230-020339389"){throw 'Exact reviewed D package required'}
$expected=[ordered]@{
 'OFFLINE-FIXTURE.json'='93D6E029E830B36104120276A3A7902A9D44EEEE52FE635B1A67799A9302F5F2'
 'LEBWarehousePorter052QA\LEBWarehousePorter052QA.mod'='D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A'
 'LEBWarehousePorter052QA\leveldata\leveldata.level'='0802743A1BA1C4ADCFDE3E76C93C525FF286CE1E9C814D5371D0BFAFB442620C'
 'LEBWarehousePorter052QA\leveldata\zone.44.11.zone'='41E851764A9402137D47F393F96B935D1A1CBEB0B6F72E4A71FA06E63F8AEDE2'
 'LEBWarehousePorterStart052QA\LEBWarehousePorterStart052QA.mod'='21114CF630EFA7914A5B4E9374946820396088940CF1E1AE62B6C5CBC9DA67EA'
}
function Plain([string]$path){$f=Get-Item -LiteralPath $path;if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected: $path"}}
Plain $lab;Plain $p
foreach($k in $expected.Keys){$f=Join-Path $p $k;$dir=Split-Path $f;while($dir -cne $p){Plain $dir;$dir=Split-Path $dir};Plain $f;if((Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash -cne $expected[$k]){throw "Hash mismatch $k"}}
# Do not follow an unknown alias introduced anywhere under this packet.
$actual=Get-ChildItem -LiteralPath $p -Force -Recurse
if(@($actual|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count -ne 0){throw 'Unexpected packet reparse'}
$files=@($actual|Where-Object {-not $_.PSIsContainer})
if($files.Count -ne $expected.Count -or @($files|Where-Object {-not $expected.Contains($_.FullName.Substring($p.Length+1))}).Count -ne 0){throw 'Unexpected packet file'}
$j=Get-Content -LiteralPath (Join-Path $p 'OFFLINE-FIXTURE.json') -Raw|ConvertFrom-Json
if(!$j.warehouseMode -or !$j.noAuthoredGoods -or !$j.runtimeNotVerified -or $j.actualOfferIssued -or $j.actualNativeClaimantMounted -or $j.warehouseNative.rawCount -ne 0 -or !$j.warehouseNative.empty -or !$j.warehouseNative.foreignRejected -or $j.warehouseNative.product -cne $j.targetProduct -or $j.warehouseNative.nativeOwner -ne 103 -or $j.worker -ceq $j.minerWorker -or !$j.minerNativeGoals.Leader.Contains('37201:0:24:1') -or !$j.nativeGoals.Leader.Contains('37211:0:24:1')){throw 'Wrong native constructor/roles evidence'}
Write-Output 'PASS VerifyOnly native-authored warehouse+two distinct roles; no launch/registration/mutation/production proof'
