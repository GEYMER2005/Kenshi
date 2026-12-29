[CmdletBinding()]
param([Parameter(Mandatory)][string]$HostExport,[Parameter(Mandatory)][string]$ObserverBuild,
      [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$EngineSha,
      [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$HostSha,
      [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$ObserverSha,[switch]$TwoLot,[long]$ControlHorizonTick=0,[long]$WallSeconds=0,[switch]$SpectatorReceipt,[switch]$SpectatorStartup)
$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test'
function CheckPath([string]$p,[string]$filter){
    $p=[IO.Path]::GetFullPath($p)
    if($p -inotmatch ('^D:\\Kenshi-LEB-Test\\'+$filter+'$')){throw 'Wrong physical D packet source.'}
    $p
}
function File([string]$path){
    $f=Get-Item -LiteralPath $path -Force
    if($f.PSIsContainer){throw 'Expected regular file.'}
    for($p=$f.FullName;;$p=Split-Path -Parent $p){
        if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected D packet source: $p"}
        if($p -ieq $root){break}
    }
    $f.FullName
}
$hostDir=CheckPath $HostExport 'DryWorkshop052-Host-[0-9]{8}-[0-9]{9}'
$watchDir=CheckPath $ObserverBuild 'DryWorkshop052-PairedObserver-[0-9]{8}-[0-9]{9}'
$sibling=Join-Path $root 'DryWorkshop052-ClaimedSibling-20261229-045051310'
$spectator=Join-Path $root 'DryWorkshop052-Observer-20261229-043236157'
$fixture='LEBDryWorkshop052QA';$start='LEBDryWorkshopStart052QA';$hostMod='LEBDryWorkshopHost052QA'
$parts=[ordered]@{
  'Meitou.Simulation.QA-REVIEW-ONLY.dll'=@((Join-Path $hostDir 'Meitou.Simulation.QA-REVIEW-ONLY.dll'),$EngineSha)
  "mods\$fixture\$fixture.mod"=@((Join-Path $sibling "$fixture\$fixture.mod"),'0B15A611A2D72FFBD8C8184939E61E629190C40E10886A6DD961B4D3CCB42790')
  "mods\$fixture\leveldata\leveldata.level"=@((Join-Path $sibling "$fixture\leveldata\leveldata.level"),'CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6')
  "mods\$fixture\leveldata\zone.44.11.zone"=@((Join-Path $sibling "$fixture\leveldata\zone.44.11.zone"),'B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F')
  "mods\$start\$start.mod"=@((Join-Path $spectator "$start\$start.mod"),'488AF3791119C6649F8C712D3F3F625163562E48193F8C6BB2B2184415C09FF5')
  "mods\$start\meitou.json"=@((Join-Path $spectator "$start\meitou.json"),'1E619510E4D352554EE951CD9882729D6F19FB2520C54DC2CCEEAE2D23F311DF')
  "mods\$start\LebDryWorkshopObserve052.dll"=@((Join-Path $watchDir 'bin\Release\net11.0\LebDryWorkshopObserve052.dll'),$ObserverSha)
  "mods\$hostMod\$hostMod.mod"=@((Join-Path $hostDir "$hostMod\$hostMod.mod"),'4022B5309AAD6606017768701031D46B025CD88EE20A67B49A5CAC313C2C3252')
  "mods\$hostMod\meitou.json"=@((Join-Path $hostDir "$hostMod\meitou.json"),'68DE691803B9FD8528ACA313278EA59E903919ED77E2665CBCE0B2CEADFCEC07')
  "mods\$hostMod\LebDryWorkshopHost052.dll"=@((Join-Path $hostDir "$hostMod\LebDryWorkshopHost052.dll"),$HostSha)
}
foreach($entry in $parts.Values){if((Get-FileHash -LiteralPath (File $entry[0])).Hash -cne $entry[1]){throw "Wrong packet input hash: $($entry[0])"}}
if($SpectatorStartup -and !$SpectatorReceipt){throw 'Startup receipt requires explicit spectator mode.'}
if($SpectatorReceipt -and !$TwoLot){throw 'Separate native spectator receipt requires TwoLot.'}
if($TwoLot -and ($ControlHorizonTick -lt 18000 -or $ControlHorizonTick -gt 36000 -or $WallSeconds -lt 1080 -or $WallSeconds -gt 1440)){
    throw 'Provide matched native horizon 18000–36000 and wall seconds 1080–1440.'
}
if(!$TwoLot -and ($ControlHorizonTick -or $WallSeconds)){throw 'Only TwoLot seals admit an explicit horizon.'}
if($SpectatorReceipt){
    . (Join-Path $PSScriptRoot 'ObserverReceiptMetadata.ps1')
    Assert-DrySpectatorObserverMetadata -Path (File $parts["mods\$start\LebDryWorkshopObserve052.dll"][0]) -Startup:$SpectatorStartup
}
$packetName=if($TwoLot){'DryWorkshop052-TwoLotPacket-'}else{'DryWorkshop052-PairPacket-'}
$packet=Join-Path $root ($packetName+(Get-Date -Format yyyyMMdd-HHmmssfff))
if(Test-Path -LiteralPath $packet){throw 'Fresh D packet path required.'}
$null=New-Item -ItemType Directory -Path $packet
foreach($name in $parts.Keys){
    $dest=Join-Path $packet $name
    [IO.Directory]::CreateDirectory((Split-Path -Parent $dest))|Out-Null
    Copy-Item -LiteralPath $parts[$name][0] -Destination $dest
    if((Get-FileHash -LiteralPath (File $dest)).Hash -cne $parts[$name][1]){throw "Packet copy hash changed: $name"}
}
$pins=Join-Path $packet 'PINS.json'
$seal=[ordered]@{host=$HostSha;observer=$ObserverSha;simulation=$EngineSha}
if($TwoLot){$seal.protocol=if($SpectatorStartup){'DRY2_052/3'}elseif($SpectatorReceipt){'DRY2_052/2'}else{'DRY2_052/1'};$seal.nativeTickCap=$ControlHorizonTick+1;$seal.controlHorizonTick=$ControlHorizonTick;$seal.wallSeconds=$WallSeconds}
$seal|ConvertTo-Json -Compress|Set-Content -LiteralPath $pins -Encoding utf8NoBOM
$sha=(Get-FileHash -LiteralPath $pins).Hash
& (Join-Path $PSScriptRoot 'Run-Pair.ps1') -Packet $packet -ReviewedPacketPins $sha -VerifyOnly -TwoLot:$TwoLot -SpectatorReceipt:$SpectatorReceipt -SpectatorStartup:$SpectatorStartup|Write-Host
[pscustomobject]@{packet=$packet;pinsSha=$sha;mounted=$false;launched=$false}|ConvertTo-Json -Compress
