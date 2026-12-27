[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedBaseGame,
    [Parameter(Mandatory)][string]$IsolatedTerrain,
    [Parameter(Mandatory)][string]$PricePackage,
    [Parameter(Mandatory)][string]$NewRunRoot,
    [int]$Port = 37451
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
if(Get-Process -Name MeitouClient,kenshi_x64 -ErrorAction SilentlyContinue){throw 'Close any running Kenshi/Meitou instance before this isolated acceptance run.'}
$base=(Resolve-Path -LiteralPath $IsolatedBaseGame).Path
$baseItem=Get-Item -LiteralPath $base
if ($base -match 'steamapps|SteamLibrary|\common\' -or
    ($baseItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    !(Test-Path -LiteralPath (Join-Path $base 'mods\LivingEconomyBridge\LivingEconomyBridge.mod'))) {
  throw 'Use the existing separate LEB alpha.30 QA fixture (not the Steam game or junction).'
}
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$root=[IO.Path]::GetFullPath($NewRunRoot)
if (Test-Path -LiteralPath $root) {throw 'Use a new empty run root.'}
if ($root.StartsWith($base + '\', [StringComparison]::OrdinalIgnoreCase)) {throw 'Run root must be outside the input fixture.'}
$pressureTown='42.22:7736-rebirth-INGAME'  # native townwork prefix in the fresh Trader fixture; validated by registration log
$traderName='Гармофоя'
$item='97903-rebirth.mod'
$proc=$null
$socket=$null
$savedGame=$env:KENSHI_PATH
$savedProfile=$env:MEITOU_DATA_DIR
function Send([string]$command){
    $id="price"+(++$script:seq)
    $writer.WriteLine("$id $command")
    do {
        $line=$reader.ReadLine()
        if(!$line){throw "No response: $command"}
        [IO.File]::AppendAllText("$dir\responses.jsonl",$line+[Environment]::NewLine)
        $reply=$line | ConvertFrom-Json
    } until($reply.id -eq $id)
    return $reply
}
function Require([string]$command){
    $reply=Send $command
    if(!$reply.ok){throw "Rejected: $command :: $($reply | ConvertTo-Json -Compress -Depth 10)"}
    return $reply.data
}
function Quote {
    $q=(Require "leb-quote $item").text
    if ($q -notmatch '^(?<trader>[^:]+): (?<name>.+?) \[(?<record>[^\]]+)\];.*?: (?<qty>[0-9]+);.*?: (?<price>[0-9]+) катов/шт\.$') {
        return $null
    }
    return [pscustomobject]@{ Trader=$Matches.trader; Name=$Matches.name; Record=$Matches.record; Qty=[int]$Matches.qty; Price=[long]$Matches.price }
}
try {
    New-Item -ItemType Directory $root | Out-Null
    $game=Join-Path $root 'game'
    # Copy the isolated QA shell, not its shared game assets. The two junctions
    # below are inputs only; this harness writes only to run root and profiles.
    & robocopy.exe $base $game /E /XJ /XD (Join-Path $base 'data') (Join-Path $base 'locale') /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if($LASTEXITCODE -ge 8){throw "Fixture copy failed ($LASTEXITCODE)"}
    foreach($asset in 'data','locale'){
        $sourceAsset=Join-Path $base $asset
        $destAsset=Join-Path $game $asset
        $assetEntry=Get-Item -LiteralPath $sourceAsset
        if(!$assetEntry.PSIsContainer -or (Test-Path -LiteralPath $destAsset)){
            throw "Fixture asset input invalid or destination already exists: $asset"
        }
        # Reuse an existing QA-junction target or the actual QA asset folder.
        # Neither the target nor a file under the resulting junction is ever
        # written/copied into, patched or removed by this script.
        $assetInput=if($assetEntry.LinkType -eq 'Junction'){$assetEntry.Target}else{$sourceAsset}
        if(!$assetInput -or !(Test-Path -LiteralPath $assetInput -PathType Container)){
            throw "Bad QA asset input: $asset"
        }
        New-Item -ItemType Junction -Path $destAsset -Target $assetInput | Out-Null
    }
    $mod=Join-Path $game 'mods\LivingEconomyBridgeCityPrices'
    if(Test-Path -LiteralPath $mod){throw 'Fixture already contains city prices; use fresh standalone alpha.30.'}
    Copy-Item -LiteralPath $PricePackage -Destination $mod -Recurse
    if(!(Test-Path -LiteralPath "$mod\LivingEconomyBridgeCityPrices.mod")){throw 'Wrong price package folder.'}
    @('LivingEconomyBridge.mod','LivingEconomyBridgeCityPrices.mod') | Set-Content "$root\mods.cfg" -Encoding utf8NoBOM
    $env:KENSHI_PATH=$game
    $results=@{}
    foreach($case in @('active','outside')){
        $dir=Join-Path $root $case
        $profile=Join-Path $dir 'profile'
        New-Item -ItemType Directory $profile -Force | Out-Null
        Copy-Item -LiteralPath $IsolatedTerrain -Destination "$profile\terrain" -Recurse
        $env:MEITOU_DATA_DIR=$profile
        $town=if($case -eq 'active'){$pressureTown}else{'unmatched-qa-towntarget'}
        @{Enabled=$true; Towns=@($town); RetentionHours=72; PressureUnits=1; MaxChangePercent=25; Items=@($item)} |
            ConvertTo-Json | Set-Content "$mod\city-prices.json" -Encoding utf8NoBOM
        $proc=Start-Process "$client\MeitouClient.exe" -WorkingDirectory $profile -ArgumentList @('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f "$root\mods.cfg"),'--new-game','"Странствующий торговец"','--control-port',"$Port",'--quit-after','100') -WindowStyle Hidden -RedirectStandardOutput "$dir\stdout.txt" -RedirectStandardError "$dir\stderr.txt" -PassThru
        try {
            try{$proc.PriorityClass='BelowNormal'}catch{}
            $deadline=[DateTime]::UtcNow.AddSeconds(115)
            while(-not (Select-String -LiteralPath "$dir\stdout.txt" -Pattern 'no-gpu\s+world ready' -Quiet)){
                if($proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "$case boot failed"}
                Start-Sleep -Milliseconds 300
            }
            $expectRegistered=if($case -eq 'active'){'1/1'}else{'0/1'}
            if(!(Select-String -LiteralPath "$dir\stdout.txt" -SimpleMatch "CityPrices052: ${expectRegistered} exact" -Quiet)){
                throw "$case expected $expectRegistered town identities resolved"
            }
            $socket=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
            $io=$socket.GetStream(); $io.ReadTimeout=14000
            $writer=[IO.StreamWriter]::new($io); $writer.AutoFlush=$true; $reader=[IO.StreamReader]::new($io)
            $script:seq=0
            $null=Require 'speed 0'
            $null=Require 'speed 1'; Start-Sleep -Seconds 7; $null=Require 'speed 0'
            $before=$null
            for($i=0;$i -lt 12 -and !$before;$i++){
                $null=Require 'step 400'
                $before=Quote
                if($before){break}
                $trader=(Require 'observe --radius 15000').nearby.traders | Where-Object name -eq $traderName | Select-Object -First 1
                if($trader){$null=Require "trade open $($trader.id)"; $null=Require 'step 300'; $before=Quote}
            }
            if(!$before -or $before.Trader -ne $traderName -or $before.Record -ne $item -or $before.Qty -lt 2){throw 'Need exact native trader and two in-stock items.'}
            if((Quote).Price -ne $before.Price){throw 'Opening/refreshing quote moved price.'}
            $null=Require 'money 100000' # test-only debug funding in new sandbox profile; not a mod mechanic
            $purse0=[long](Require 'observe --radius 15000').money
            if($purse0 -lt $before.Price){throw 'Test-only money command did not fund a purchase.'}
            $null=Send 'trade buy __missing_price_control__ 1'
            $null=Require 'step 2'
            $unchanged=Quote
            if($unchanged.Price -ne $before.Price -or $unchanged.Qty -ne $before.Qty -or
                [long](Require 'observe --radius 15000').money -ne $purse0){
                throw 'Failed purchase changed price/stock/money.'
            }
            $buy=Require "trade buy $($before.Name) 1"
            $null=Require 'step 2'
            $after=Quote
            $purse1=[long](Require 'observe --radius 15000').money
            $wanted=if($case -eq 'active'){[long][math]::Round($before.Price*1.25,0,[MidpointRounding]::AwayFromZero)}else{$before.Price}
            if(!$after -or $after.Qty -ne ($before.Qty-1) -or $after.Price -ne $wanted -or ($purse0-$purse1) -ne $before.Price){
                throw "$case wrong post-buy price/stock/payment: after=$($after | ConvertTo-Json -Compress), target=$wanted, payment=$($purse0-$purse1)"
            }
            $sell=Require "trade sell $($before.Name) 1"
            $null=Require 'step 2'
            $back=Quote
            $purse2=[long](Require 'observe --radius 15000').money
            if(!$back -or $back.Qty -ne $before.Qty -or $back.Price -ne $before.Price -or $purse2 -le $purse1){
                throw "$case sale did not return physical stock, money and price: back=$($back | ConvertTo-Json -Compress)"
            }
            $results[$case]=@{before=$before;after=$after;back=$back;paid=($purse0-$purse1);received=($purse2-$purse1)}
            try{$null=Send 'quit'}catch{if(!$proc.HasExited){throw}}
            if(!$proc.WaitForExit(15000) -or $proc.ExitCode -ne 0){throw 'Unclean exit'}
        } finally {
            if($socket){$socket.Dispose(); $socket=$null}
            if($proc -and !$proc.HasExited){Stop-Process -Id $proc.Id}
            $proc=$null
        }
    }
    if($results.active.before.Price -ne $results.outside.before.Price){throw 'Initial active quote differed from out-of-scope fixture.'}
    $results | ConvertTo-Json -Depth 6 | Set-Content "$root\PASS.json" -Encoding utf8NoBOM
    Get-Content "$root\PASS.json"
} finally {
    $env:KENSHI_PATH=$savedGame
    $env:MEITOU_DATA_DIR=$savedProfile
}
