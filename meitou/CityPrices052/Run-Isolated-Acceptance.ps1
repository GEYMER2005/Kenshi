[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$IsolatedBaseGame,
    [Parameter(Mandatory)][string]$IsolatedTerrain,
    [Parameter(Mandatory)][string]$PricePackage,
    [Parameter(Mandatory)][string]$NewRunRoot,
    [ValidatePattern('^[\p{L} ][\p{L} ]{0,79}$')][string]$StartName = 'Гражданин Империи',
    [int]$Port = 37451,
    [switch]$VerifyCold,
    [switch]$IntegratedProbe,
    [ValidatePattern('^[A-Za-z0-9._:-]{1,180}$')][string[]]$ExcludeTown=@(),
    [ValidatePattern('^[A-Za-z0-9._:-]{1,180}$')][string[]]$ExcludeItem=@()
)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
if(Get-Process -Name MeitouClient,kenshi_x64 -ErrorAction SilentlyContinue){throw 'Close any running Kenshi/Meitou instance before this isolated acceptance run.'}
$base=(Resolve-Path -LiteralPath $IsolatedBaseGame).Path
$baseItem=Get-Item -LiteralPath $base
if ($base -match '(?i)(?:^|[\\/])(?:steamapps|SteamLibrary|common)(?:[\\/]|$)' -or
    ($baseItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    !(Test-Path -LiteralPath (Join-Path $base 'mods\LivingEconomyBridge\LivingEconomyBridge.mod'))) {
  throw 'Use the existing separate LEB alpha.30 QA fixture (not the Steam game or junction).'
}
$client=(Resolve-Path -LiteralPath $ClientDirectory).Path
$root=[IO.Path]::GetFullPath($NewRunRoot)
if (Test-Path -LiteralPath $root) {throw 'Use a new empty run root.'}
if ($root.StartsWith($base + '\', [StringComparison]::OrdinalIgnoreCase)) {throw 'Run root must be outside the input fixture.'}
$resolvedMods=if($IntegratedProbe){'1 enabled, 1 loaded, 0 problems'}else{'2 enabled, 2 loaded, 0 problems'}
$priceModName=if($IntegratedProbe){'LivingEconomyBridge'}else{'LivingEconomyBridgeCityPrices'}
$preferredTrader='Гармофоя'
$preferredItem='97903-rebirth.mod'
$searchFrom=@('', 'Скуин', 'Хаб')
$target=$null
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
function Quote([string]$record) {
    $q=(Send 'trade')
    if(!$q.ok -or !$q.data.trader){return $null}
    $rows=@($q.data.stock | Where-Object record -CEq $record)
    if($rows.Count -eq 0){return $null}
    $prices=@($rows | Select-Object -ExpandProperty unitPrice -Unique)
    $reported=if($prices.Count -eq 1){[long]$prices[0]}else{$null}
    return [pscustomobject]@{
        Trader=$q.data.traderName; TraderId=$q.data.trader; Name=$rows[0].name;
        Record=$record; Qty=[int](($rows | Measure-Object qty -Sum).Sum); Price=$reported;
        Total=[long](($rows | Measure-Object price -Sum).Sum)
    }
}
function ProvenShops {
    $marker='CityPriceQA shop '
    foreach($line in (Get-Content -LiteralPath "$dir\stdout.txt" -Encoding utf8)){
        $at=$line.IndexOf($marker,[StringComparison]::Ordinal)
        if($at -lt 0){continue}
        try{
            $row=$line.Substring($at+$marker.Length) | ConvertFrom-Json
            if($row.town -and $row.building -and $row.leader){$row}
        }catch{}
    }
}
function CharacterKey([string]$id) {
    if($id -cmatch '^(?:c:)?([0-9]+\.[0-9]+)$'){return 'c:'+$Matches[1]}
    return $null
}
function FindFixture([bool]$control, [object]$expectedCold = $null) {
    $routes=if($control){$searchFrom}else{@($target.Route)}
    $minQty=if($expectedCold){[int]$expectedCold.Qty}else{2}
    foreach($route in $routes){
        if($route){
            $null=Require "tp $route"
            $null=Require 'step 400'
            $position=(Require 'observe --radius 15000').origin
            if($position.Count -eq 3){
                $fmt=[Globalization.CultureInfo]::InvariantCulture
                $x=[Convert]::ToString($position[0],$fmt); $z=[Convert]::ToString($position[2],$fmt)
                $null=Require "camera focus $x $z"
            }
        }
        for($i=0;$i -lt 5;$i++){
            $null=Require 'step 400'
            $proven=@(ProvenShops)
            $traders=(Require 'observe --radius 15000').nearby.traders |
                Sort-Object @{Expression={if($_.name -eq $preferredTrader){0}else{1}}},dist
            # Debug observe lists suggested traders, not every loaded shop owner.
            # The probe carries the exact live engine ID; the trade view must confirm it.
            $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            $candidates=@($traders) + @($proven | ForEach-Object { @{id=(CharacterKey $_.leader)} })
            foreach($trader in $candidates){
                if(!($traderId=CharacterKey $trader.id) -or !$seen.Add($traderId)){continue}
                $witness=@($proven | Where-Object { (CharacterKey $_.leader) -ceq $traderId } | Select-Object -Last 1)
                if($witness.Count -ne 1){continue}
                $witness=$witness[0]
                if(!$control -and ($witness.town -cne $target.Town -or
                    $witness.building -cne $target.Building -or !$witness.active)){continue}
                if($control -and $witness.active){throw 'Control fixture unexpectedly active.'}
                if($control -and $ExcludeTown -ccontains $witness.town){continue}
                $null=Send 'trade close'
                $open=Send "trade open $traderId"
                if(!$open.ok){continue}
                $null=Require 'step 300'
                $view=Send 'trade'
                if(!$view.ok -or (CharacterKey $view.data.trader) -cne $traderId){continue}
                $stock=@($view.data.stock | Where-Object { !$_.stolen -and $_.qty -ge $minQty -and $_.unitPrice -ge 4 -and $_.name -and $_.record })
                if(!$control){$stock=@($stock | Where-Object record -CEq $target.Item)}
                $stock=$stock | Sort-Object @{Expression={if($_.record -ceq $preferredItem){0}else{1}}},record
                foreach($item in $stock){
                    # The native debug trade command chooses by visible name; no ambiguous names.
                    $sameName=@($view.data.stock | Where-Object name -CEq $item.name)
                    if($sameName.Count -ne 1){continue}
                    if($control -and $ExcludeItem -ccontains $item.record){continue}
                    $candidate=Quote $item.record
                    # Warm discovery requires uniform base stock. Cold selection instead binds the
                    # exact saved row, including independently rounded aggregate and quantity.
                    $correctQuote=$candidate -and $(if($expectedCold){
                        $candidate.Price -eq $expectedCold.Price -and $candidate.Qty -eq $expectedCold.Qty -and
                        $candidate.Total -eq $expectedCold.Total
                    }else{$candidate.Total -eq ($candidate.Qty*$candidate.Price)})
                    if($candidate -and $candidate.Price -ge 4 -and $correctQuote -and
                        (CharacterKey $candidate.TraderId) -ceq $traderId){
                        return [pscustomobject]@{
                            Quote=$candidate; Town=$witness.town; Building=$witness.building;
                            Item=$item.record; Route=$route
                        }
                    }
                }
            }
        }
    }
    throw "No proven city trader with eligible physical stock; see CityPriceQA shop evidence in $dir. Travelling traders are intentionally excluded."
}
try {
    New-Item -ItemType Directory $root | Out-Null
    $game=Join-Path $root 'game'
    # Copy the isolated QA shell, not its shared game assets. The two junctions
    # below are inputs only; this harness writes only to run root and profiles.
    $excluded=@((Join-Path $base 'data'),(Join-Path $base 'locale'))
    if($IntegratedProbe){$excluded+=Join-Path $base 'mods'}
    & robocopy.exe $base $game /E /XJ /XD @excluded /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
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
    $gameMods=Join-Path $game 'mods'
    if(!(Test-Path -LiteralPath $gameMods)){New-Item -ItemType Directory -Path $gameMods|Out-Null}
    $mod=Join-Path $gameMods $priceModName
    if(Test-Path -LiteralPath $mod){throw 'Unexpected price package in the fixture copy.'}
    $package=Resolve-Path -LiteralPath $PricePackage
    if(!(Test-Path -LiteralPath (Join-Path $package "$priceModName.mod")) -or
        !(Test-Path -LiteralPath (Join-Path $package 'QA-PROBE-ONLY'))){
        throw 'Use the matching acceptance-only build, not a regular installation.'
    }
    Copy-Item -LiteralPath $package -Destination $mod -Recurse
    $modList=@('LivingEconomyBridge.mod')
    if(!$IntegratedProbe){$modList+='LivingEconomyBridgeCityPrices.mod'}
    $modList | Set-Content "$root\mods.cfg" -Encoding utf8NoBOM
    $env:KENSHI_PATH=$game
    $results=@{}
    foreach($case in @('outside','active')){
        $dir=Join-Path $root $case
        $profile=Join-Path $dir 'profile'
        New-Item -ItemType Directory $profile -Force | Out-Null
        Copy-Item -LiteralPath $IsolatedTerrain -Destination "$profile\terrain" -Recurse
        $env:MEITOU_DATA_DIR=$profile
        $town=if($case -eq 'active'){$target.Town}else{'unmatched-qa-towntarget'}
        $settings=@{Enabled=$true; Towns=@($town); RetentionHours=72; PressureUnits=1; MaxChangePercent=25}
        if($case -eq 'active'){$settings.Items=@($target.Item)}
        $settings | ConvertTo-Json | Set-Content "$mod\city-prices.json" -Encoding utf8NoBOM
        $proc=Start-Process "$client\MeitouClient.exe" -WorkingDirectory $profile -ArgumentList @('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f "$root\mods.cfg"),'--new-game',('"{0}"' -f $StartName),'--control-port',"$Port",'--quit-after','100') -WindowStyle Hidden -RedirectStandardOutput "$dir\stdout.txt" -RedirectStandardError "$dir\stderr.txt" -PassThru
        try {
            try{$proc.PriorityClass='BelowNormal'}catch{}
            $deadline=[DateTime]::UtcNow.AddSeconds(115)
            while(-not (Select-String -LiteralPath "$dir\stdout.txt" -Pattern 'no-gpu\s+world ready' -Quiet)){
                if($proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw "$case boot failed"}
                Start-Sleep -Milliseconds 300
            }
            if(!(Select-String -LiteralPath "$dir\stdout.txt" -SimpleMatch $resolvedMods -Quiet)){throw 'Wrong resolved mod set.'}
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
            $selected=FindFixture ($case -eq 'outside')
            if($case -eq 'outside'){$target=$selected}
            $item=$selected.Item
            $before=$selected.Quote
            if((Quote $item).Price -ne $before.Price){throw 'Opening/refreshing quote moved price.'}
            $purse0=[long](Require 'observe --radius 15000').money
            if($purse0 -lt $before.Price){
                $null=Require 'money 100000' # test-only funding in the isolated new profile
                $null=Require 'step 2'        # wait for native frame commit before control baseline
                $funded=[long](Require 'observe --radius 15000').money
                if($funded-$purse0 -ne 100000 -or $funded -lt $before.Price){throw 'Test-only funding was not witnessed.'}
                $purse0=$funded
            }
            $miss=Send 'trade buy __missing_price_control__ 1'
            if($miss.ok){throw 'Engine unexpectedly accepted the absent-item purchase.'}
            $null=Require 'step 2'
            $unchanged=Quote $item
            if($unchanged.Price -ne $before.Price -or $unchanged.Qty -ne $before.Qty -or $unchanged.Total -ne $before.Total -or
                [long](Require 'observe --radius 15000').money -ne $purse0){
                throw 'Failed purchase changed price/stock/money.'
            }
            $buy=Require "trade buy $($before.Name) 1"
            $null=Require 'step 2'
            $after=Quote $item
            $purse1=[long](Require 'observe --radius 15000').money
            # The native receipt rounds a one-unit quote and the complete row independently.
            # E.g. 1454 x 1.25 gives unit 1818, but three units total 5453 (not 5454).
            $factor=if($case -eq 'active'){[decimal]1.25}else{[decimal]1}
            $rawUnit=[decimal]$before.Price*$factor
            $wanted=[long][math]::Round($rawUnit,0,[MidpointRounding]::AwayFromZero)
            $wantedTotal=[long][math]::Round($rawUnit*($before.Qty-1),0,[MidpointRounding]::AwayFromZero)
            if(!$after -or $after.Qty -ne ($before.Qty-1) -or $after.Price -ne $wanted -or $after.Total -ne $wantedTotal -or ($purse0-$purse1) -ne $before.Price){
                throw "$case wrong post-buy price/stock/payment: after=$($after | ConvertTo-Json -Compress), targetUnit=$wanted, targetTotal=$wantedTotal, payment=$($purse0-$purse1)"
            }
            $coldQuote=$null
            if($VerifyCold -and $case -eq 'active'){
                $slot=Join-Path $profile 'save\Bridge-QA-Price052'
                $file=Join-Path $slot 'quick.save'
                if(Test-Path -LiteralPath $slot){throw 'Unexpected pre-existing cold slot.'}
                $null=Require 'quicksave Bridge-QA-Price052'
                $deadline=[DateTime]::UtcNow.AddSeconds(36)
                while(!(Test-Path -LiteralPath $file)){
                    if($proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'Price test slot was not written.'}
                    Start-Sleep -Milliseconds 250
                }
                try{$null=Send 'quit'}catch{if(!$proc.HasExited){throw}}
                if(!$proc.WaitForExit(20000) -or $proc.ExitCode -ne 0){throw 'Unclean exit before price cold reload.'}
                $socket.Dispose();$socket=$null;$proc=$null
                $dir=Join-Path $root 'active-cold'
                New-Item -ItemType Directory -Path $dir | Out-Null
                $proc=Start-Process "$client\MeitouClient.exe" -WorkingDirectory $profile -ArgumentList @('--no-gpu','--action-log','off','--mods-cfg',('"{0}"' -f "$root\mods.cfg"),'--load',('"{0}"' -f $slot),'--control-port',"$Port",'--quit-after','110') -WindowStyle Hidden -RedirectStandardOutput "$dir\stdout.txt" -RedirectStandardError "$dir\stderr.txt" -PassThru
                try{$proc.PriorityClass='BelowNormal'}catch{}
                $deadline=[DateTime]::UtcNow.AddSeconds(115)
                while(!(Select-String -LiteralPath "$dir\stdout.txt" -Pattern 'no-gpu\s+world ready' -Quiet)){
                    if($proc.HasExited -or [DateTime]::UtcNow -gt $deadline){throw 'Cold price world did not boot.'}
                    Start-Sleep -Milliseconds 300
                }
                if(!(Select-String -LiteralPath "$dir\stdout.txt" -SimpleMatch $resolvedMods -Quiet)){
                    throw 'Cold price world used a different resolved mod set.'
                }
                $socket=[Net.Sockets.TcpClient]::new('127.0.0.1',$Port)
                $io=$socket.GetStream();$io.ReadTimeout=14000
                $writer=[IO.StreamWriter]::new($io);$writer.AutoFlush=$true;$reader=[IO.StreamReader]::new($io)
                $null=Require 'speed 0'
                # City/building/item are unchanged; the native actor handle need not be the same.
                $coldFixture=FindFixture $false $after
                $coldQuote=$coldFixture.Quote
                if(!$coldQuote -or $coldQuote.Price -ne $after.Price -or $coldQuote.Qty -ne $after.Qty -or $coldQuote.Total -ne $after.Total -or
                    [long](Require 'observe --radius 15000').money -ne $purse1){
                    throw 'Cold price, actual stock or wallet did not match the saved transaction.'
                }
            }
            $sell=Require "trade sell $($before.Name) 1"
            $null=Require 'step 2'
            $back=Quote $item
            $purse2=[long](Require 'observe --radius 15000').money
            $received=$purse2-$purse1
            $nativeBuybackSeparated=$false
            if($coldQuote -and $back -and $received -gt $before.Price -and $back.Qty -eq $before.Qty){
                # Meitou reports one combined displayed row when a fresh buyback unit and
                # the ordinary stack share a record. unitPrice can be the special lot price;
                # price is the sum of all units (e.g. 16*40+1*50). Require the exact immutable
                # stock/cash decomposition plus the native factor/quote witness after sale.
                $sku=[regex]::Escape($item)
                $trace=@(Get-Content -LiteralPath "$dir\stdout.txt" | Select-String -Pattern "CityPriceQA (?:commit|quote)-hook=.* record=$sku ")
                $commit=@($trace | Where-Object Line -Match "commit-hook=\d+ record=$sku applied=True factor=1$") | Select-Object -Last 1
                $hook=if($commit.Line -match 'commit-hook=(\d+)'){$Matches[1]}else{$null}
                $nativeBuybackSeparated=$null -ne $hook -and
                    @($trace | Where-Object { $_.LineNumber -gt $commit.LineNumber -and $_.Line -match "quote-hook=$hook record=$sku factor=1 base=$($before.Price)$" }).Count -gt 0 -and
                    $back.Total -eq (($back.Qty-1)*$before.Price+$received)
            }
            $uniform=$back -and $back.Price -eq $before.Price -and $back.Total -eq ($back.Qty*$before.Price)
            if(!$back -or $back.Qty -ne $before.Qty -or $received -le 0 -or (!$uniform -and !$nativeBuybackSeparated)){
                throw "$case sale did not return physical stock, money and ordinary price: back=$($back | ConvertTo-Json -Compress)"
            }
            $results[$case]=@{fixture=$selected;before=$before;after=$after;cold=$coldQuote;back=$back;nativeBuybackSeparated=$nativeBuybackSeparated;ordinaryAfterSale=$before.Price;paid=($purse0-$purse1);received=($purse2-$purse1)}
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
