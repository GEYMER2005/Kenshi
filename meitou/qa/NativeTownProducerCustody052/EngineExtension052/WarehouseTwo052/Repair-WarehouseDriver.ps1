[CmdletBinding()]param([Parameter(Mandatory)][switch]$VerifyOnly)
$ErrorActionPreference='Stop';. (Join-Path $PSScriptRoot 'WarehouseMarkerProtocol.ps1')
$lab='D:\Kenshi-LEB-Test';$old=Join-Path $lab 'WarehouseTwo052-Driver-20261230-021813282';$packet=Join-Path $lab 'WarehouseTwo052-TwoLotPacket-20261230-021816655';$pins='E2B1137B24F4AB3D671908A679F2B31EBEE3046C67D08518E4E6368AB836B857'
foreach($path in $lab,$old,$packet){if((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected path'}}
$expected=@{'TwoLotArmLoop.ps1'='63A21215E13A151211ACECBE2A2C4AC795FBE066530A96FD6B073B6B33701343';'TwoLotEvidence.ps1'='6B593C290727F1721BB7690D35B37E70F244493923D6E094CD10BBE712D520CA'}
foreach($k in $expected.Keys){if((Get-FileHash -LiteralPath (Join-Path $old $k)).Hash -cne $expected[$k]){throw 'Wrong immutable prior parser'}}
if((Get-FileHash -LiteralPath (Join-Path $packet 'PINS.json')).Hash -cne $pins){throw 'Wrong existing packet'}
$entries=@(Get-ChildItem -LiteralPath $old -Force -Recurse);if(@($entries|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count){throw 'Redirected driver member'}
$new=Join-Path $lab ('WarehouseTwo052-Driver-'+(Get-Date -Format yyyyMMdd-HHmmssfff));if(Test-Path -LiteralPath $new){throw 'Fresh driver required'}
New-Item -ItemType Directory -Path $new|Out-Null
foreach($item in Get-ChildItem -LiteralPath $old -Force){Copy-Item -LiteralPath $item.FullName -Destination $new -Recurse}
foreach($k in $expected.Keys){$p=Join-Path $new $k;$src=[IO.File]::ReadAllText($p);[IO.File]::WriteAllText($p,(Convert-WarehouseMarkerReader $src $k),[Text.UTF8Encoding]::new($false))}
$seal=[ordered]@{};foreach($f in $entries|Where-Object {!$_.PSIsContainer}){$key=$f.FullName.Substring($old.Length+1);$actual=(Get-FileHash -LiteralPath (Join-Path $new $key)).Hash;$prior=(Get-FileHash -LiteralPath $f.FullName).Hash;if(($key -cin $expected.Keys) -eq ($actual -ceq $prior)){throw "Unexpected driver delta $key"};$seal[$key]=$actual}
$sealPath=Join-Path $new 'DRIVER-SEAL.json';$seal|ConvertTo-Json|Set-Content -LiteralPath $sealPath -Encoding utf8NoBOM
& (Join-Path $new 'Run-Pair.ps1') -Packet $packet -ReviewedPacketPins $pins -TwoLot -SpectatorReceipt -SpectatorStartup -VerifyOnly
[pscustomobject]@{driver=$new;driverSeal=(Get-FileHash -LiteralPath $sealPath).Hash;packet=$packet;packetPins=$pins;launched=$false}|ConvertTo-Json -Compress
