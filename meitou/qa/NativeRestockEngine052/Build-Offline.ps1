[CmdletBinding()]param([string]$Dotnet,[switch]$VerifyOnly)
$ErrorActionPreference='Stop';$lab='D:\Kenshi-LEB-Test';$source=Join-Path $lab 'FoodSaveRead052\MeitouClient-0.52.0';$sdk=Join-Path $lab 'client\0.52.0'
$f=Join-Path $source 'src\Meitou.Simulation\Trading\TradeSystem.cs'
function Plain([string]$p){if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected lab input'}}
foreach($p in $lab,$source,$sdk,$f,(Join-Path $sdk 'Meitou.Simulation.dll')){Plain $p}
if((Get-FileHash -LiteralPath $f).Hash -cne 'D7203434F916EF0523BF18A4CC7AE889BE1A201C00D882C9B3C3B5F0472AEC84' -or
   (Get-FileHash -LiteralPath (Join-Path $sdk 'Meitou.Simulation.dll')).Hash -cne '3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'){throw 'Exact source/SDK changed'}
function Once([string]$text,[string]$old,[string]$new){if([regex]::Matches($text,[regex]::Escape($old)).Count -ne 1){throw "Missing exact source splice: $old"};$text.Replace($old,$new)}
$s=[IO.File]::ReadAllText($f).Replace("`r`n","`n")
$s=Once $s 'public sealed class TradeSystem : ITickSystem, ITradeSource' 'public sealed partial class TradeSystem : ITickSystem, ITradeSource'
$s=Once $s '        bool done = shop.Building is not null ? RefillBuilding(world, squad, shop, template) : RefillSquad(world, squad, shop, template);' @'
#if MEITOU_RESTOCK_QA
        int beforeQaFills=shop.Fills;
#endif
        bool done = shop.Building is not null ? RefillBuilding(world, squad, shop, template) : RefillSquad(world, squad, shop, template);
'@
$s=Once $s '        DailyRestock.Schedule(world, shop, template, PlayersSquad(world, squad));' @'
        DailyRestock.Schedule(world, shop, template, PlayersSquad(world, squad));
#if MEITOU_RESTOCK_QA
        if(shop.Building is not null)RestockQaObserveGenesis(world,squad,shop,template,beforeQaFills);
#endif
'@
$old='        var boxes = BoxesOf(world, shop, squad, out _);'+"`n"+'        if (squad.HomeBuilding is null || boxes.Count == 0 || held || shop.View.Pending) return false;'
$s=Once $s $old @'
#if MEITOU_RESTOCK_QA
        var boxes = BoxesOf(world, shop, squad, out bool qaAll);
#else
        var boxes = BoxesOf(world, shop, squad, out _);
#endif
        if (squad.HomeBuilding is null || boxes.Count == 0 || held || shop.View.Pending) return false;
'@
$s=Once $s '        var usable = OpenBoxes(world, boxes, template, shop.Terms.Faction);' @'
#if MEITOU_RESTOCK_QA
        switch(RestockQaBeforeClear(world,squad,shop,template,boxes,qaAll))
        {
            case RestockQaDecision.Wait:return false;
            case RestockQaDecision.Suppress:return true;
        }
#endif
        var usable = OpenBoxes(world, boxes, template, shop.Terms.Faction);
'@
if($VerifyOnly){'PASS exact native source splices, default-off pre-clear and post-completed genesis; no writes/build/mount';return}
if(!$Dotnet){throw 'Exact dotnet required'}
$out=Join-Path $lab ('NativeRestockEngine052-Build-'+(Get-Date -Format yyyyMMdd-HHmmssfff));if(Test-Path -LiteralPath $out){throw 'Fresh D output required'}
$null=New-Item -ItemType Directory -Path $out,(Join-Path $out 'offline-packages'),(Join-Path $out '.tmp')
[IO.File]::WriteAllText((Join-Path $out 'TradeSystem.cs'),$s,[Text.UTF8Encoding]::new($false))
foreach($name in 'RestockEngine.csproj','TradeSystem.ScopedRestockQa.cs'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $out}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Tests') -Destination $out -Recurse
$env:DOTNET_CLI_HOME=Join-Path $out '.dotnet';$env:TEMP=$env:TMP=Join-Path $out '.tmp';$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
& $Dotnet build (Join-Path $out 'RestockEngine.csproj') -c Release "-p:SourceRoot=$source" "-p:SdkDir=$sdk" '-p:RestockEnable=false' -m:1
if($LASTEXITCODE){throw 'Native disabled build failed'}
$disabled=Join-Path $out "disabled-Meitou.Simulation.dll";Copy-Item -LiteralPath (Join-Path $out "bin\Release\net11.0\Meitou.Simulation.dll") -Destination $disabled
& $Dotnet run --project (Join-Path $out 'Tests\Tests.csproj') -c Release "-p:SourceRoot=$source" "-p:SdkDir=$sdk" '-p:RestockEnable=true' -- $disabled
if($LASTEXITCODE){throw 'Native enabled tests failed'}
[pscustomobject]@{build=$out;simulation=(Get-FileHash -LiteralPath (Join-Path $out 'bin\Release\net11.0\Meitou.Simulation.dll')).Hash;mounted=$false;launched=$false}|ConvertTo-Json -Compress
