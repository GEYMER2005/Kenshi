[CmdletBinding()]param([string]$Dotnet)
$ErrorActionPreference='Stop'
$lab='D:\Kenshi-LEB-Test';$source=Join-Path $lab 'FoodSaveRead052\MeitouClient-0.52.0\src\Meitou.Simulation';$sdk=Join-Path $lab 'client\0.52.0';$stock=Join-Path $source 'Trading\TradeSystem.cs'
foreach($p in $lab,$source,$sdk,$stock,(Join-Path $sdk 'Meitou.Simulation.dll')){if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected lab input'}}
if((Get-FileHash -LiteralPath $stock).Hash -cne 'D7203434F916EF0523BF18A4CC7AE889BE1A201C00D882C9B3C3B5F0472AEC84' -or (Get-FileHash -LiteralPath (Join-Path $sdk 'Meitou.Simulation.dll')).Hash -cne '3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'){throw 'Exact source/Windows SDK changed'}
if(!$Dotnet){throw 'Exact local .NET11 SDK is required'}
$here=$PSScriptRoot;$run=Join-Path $here ('windows-run-'+[Guid]::NewGuid().ToString('N'));$null=New-Item -ItemType Directory -Path $run
$utf=[Text.UTF8Encoding]::new($false);$nl=[string][char]10
function Once([string]$text,[string]$old,[string]$new){if([regex]::Matches($text,[regex]::Escape($old)).Count -ne 1){throw "Missing exact source splice: $old"};$text.Replace($old,$new)}
$s=[IO.File]::ReadAllText($stock);$old='        var usable = OpenBoxes(world, boxes, template, shop.Terms.Faction);'+$nl+'        bool clearAll = world.ShopRestockClearFix && shop.Fills > 0;'
$prefix=@"
#if LEB_MANAGED_RESTOCK_QA
        // Explicit detached QA only: a witnessed physical supply may suppress this one due fill,
        // before any lock opening, clear, roll, purse reset or view replacement.
        if (ManagedRestockQa.TrySkip(world, _data, squad, shop, template, boxes)) return true;
#endif
"@
$s=Once $s $old ($prefix.Replace("`r`n",$nl)+$nl+$old)
$old='        if (squad.HomeFilled) return;'+$nl+$nl+'        var terms = new Trader(squad.Town, squad.Faction, template.BuyMult, template.BuysStolen, template.BuysIllegal);'
$new=@"
        if (squad.HomeFilled) return;
#if LEB_MANAGED_RESTOCK_QA
        // Previously authenticated known seller/home may no longer be a trading shop.
        if (ManagedRestockQa.ProtectHomeFill(world, _data, squad, home)) return;
#endif

        var terms = new Trader(squad.Town, squad.Faction, template.BuyMult, template.BuysStolen, template.BuysIllegal);
"@
$s=Once $s $old ($new.Replace("`r`n",$nl))
$old='        if (!HoldsStock(template, FactionRecord(faction))) return;'+$nl+$nl+'        var links = ShopFiller.VendorLinks(template, FactionRecord(faction));'
$new=@"
        if (!HoldsStock(template, FactionRecord(faction))) return;
#if LEB_MANAGED_RESTOCK_QA
        // No resident here: preserve only a previously authenticated exact physical home anchor.
        if (ManagedRestockQa.ProtectEmptyHome(world, _data, home, site, faction)) return;
#endif

        var links = ShopFiller.VendorLinks(template, FactionRecord(faction));
"@
$s=Once $s $old ($new.Replace("`r`n",$nl))
$old='        bool living = Living(world, squad);'+$nl+'        if (squad.Shop is { } open) SettleView(world, open, squad);'
$new=@"
        bool living = Living(world, squad);
        if (squad.Shop is { } open) SettleView(world, open, squad);
#if LEB_MANAGED_RESTOCK_QA
        // Flag a previously managed known seller/home whose generation/template is lost,
        // even if native HomeFilled already prevents an alternate stock fill.
        ManagedRestockQa.NoteShopGeneration(world, _data, squad);
#endif
"@
$s=Once $s $old ($new.Replace("`r`n",$nl))
$env:DOTNET_CLI_HOME=Join-Path $run 'cli';$env:DOTNET_CLI_TELEMETRY_OPTOUT='1';$env:DOTNET_NOLOGO='1';$env:DOTNET_CLI_USE_MSBUILD_SERVER='0';$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1';$env:MSBUILDDISABLENODEREUSE='1';$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$cfg=Join-Path $here 'NuGet.Config';$common=@('-c','Release','-m:1','-p:UseSharedCompilation=false','--disable-build-servers','--configfile',$cfg,'-p:NuGetAudit=false')
$enabled=$null;$disabled=$null
foreach($mode in @('enabled','disabled')){
  $eng=Join-Path $run "$mode\engine";$null=New-Item -ItemType Directory -Path $eng
  foreach($n in 'NativeEngine.csproj','BuildNative.py','ManagedRestockQa.cs','NativePlainTransfer.cs'){Copy-Item -LiteralPath (Join-Path $here "engine\$n") -Destination $eng}
  [IO.File]::WriteAllText((Join-Path $eng 'TradeSystem.Patched.cs'),$s,$utf)
  $on=($mode -eq 'enabled').ToString().ToLowerInvariant();$out=Join-Path $eng 'out'
  & $Dotnet build (Join-Path $eng 'NativeEngine.csproj') @common "-p:SdkDir=$sdk" "-p:SourceDir=$source" "-p:RestockQa=$on" -o $out 2>&1 | Tee-Object (Join-Path $run "$mode-engine.txt");if($LASTEXITCODE -ne 0){throw "$mode engine failed"}
  $dll=Join-Path $out 'Meitou.Simulation.dll'
  if($mode -eq 'enabled'){
    $enabled=$dll;$can=Join-Path $run 'enabled\canary';$null=New-Item -ItemType Directory -Path $can
    foreach($n in 'Canary.csproj','Program.cs','NativePlainTransfer.cs'){Copy-Item -LiteralPath (Join-Path $here "canary\$n") -Destination $can}
    $co=Join-Path $can 'out'
    & $Dotnet build (Join-Path $can 'Canary.csproj') @common "-p:SdkDir=$sdk" "-p:EngineDll=$enabled" -o $co 2>&1 | Tee-Object (Join-Path $run 'canary-build.txt');if($LASTEXITCODE -ne 0){throw 'canary build failed'}
    if((Get-FileHash $enabled).Hash -cne (Get-FileHash (Join-Path $co 'Meitou.Simulation.dll')).Hash){throw 'stale engine assembly copy'}
    Push-Location $can
    try { & $Dotnet (Join-Path $co 'Canary.dll') (Join-Path $can 'synthetic-restock-multishop-windows') 2>&1 | Tee-Object (Join-Path $run 'canary-result.txt');if($LASTEXITCODE -ne 0){throw 'canary failed'} }
    finally { Pop-Location }
    if((Get-Content (Join-Path $run 'canary-result.txt') -Tail 1) -cne 'PASS 41 actual native independent managed-shop checks; no game.'){throw 'missing exact final canary evidence'}
  }else{$disabled=$dll}
}
$pe=Join-Path $run 'pe';$null=New-Item -ItemType Directory -Path $pe
foreach($n in 'Pe.csproj','Program.cs'){Copy-Item -LiteralPath (Join-Path $here "pe\$n") -Destination $pe}
$po=Join-Path $pe 'out'
& $Dotnet build (Join-Path $pe 'Pe.csproj') @common -o $po 2>&1 | Tee-Object (Join-Path $run 'pe-build.txt');if($LASTEXITCODE -ne 0){throw 'PE build failed'}
& $Dotnet (Join-Path $po 'Pe.dll') $enabled $disabled 2>&1 | Tee-Object (Join-Path $run 'pe-result.txt');if($LASTEXITCODE -ne 0){throw 'PE gate failed'}
if(@(Select-String -Path (Join-Path $run 'pe-result.txt') -Pattern '^PASS PE ').Count -ne 2){throw 'missing two PE assertions'}
Get-FileHash $enabled,$disabled
Write-Output "PASS independent same-world native managed-shop Windows canary and compiled-out default $run"