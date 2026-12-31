[CmdletBinding()]
param([string]$Source='D:\Kenshi-LEB-Test\FoodSaveRead052\MeitouClient-0.52.0\src\Meitou.Simulation')
$ErrorActionPreference='Stop'
$lab='D:\Kenshi-LEB-Test'
$Source=[IO.Path]::GetFullPath($Source)
if(!$Source.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Only isolated D source corpus'}
$cursor=$Source
while($cursor.StartsWith($lab,[StringComparison]::OrdinalIgnoreCase)){
    if(!(Test-Path -LiteralPath $cursor) -or ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Missing or redirected source: $cursor"}
    if($cursor -ieq $lab){break};$cursor=Split-Path -Parent $cursor
}
$qa=Split-Path -Parent $PSScriptRoot
$runtime=Join-Path $qa 'NativeRuntimeWorkplace052'
$patch=Get-Content -LiteralPath (Join-Path $runtime 'engine\PatchSpec.json') -Raw|ConvertFrom-Json
$base=@{}
foreach($line in Get-Content -LiteralPath (Join-Path $runtime 'BASE-SOURCE-SHA256.txt')){
    if($line -notmatch '^([0-9A-Fa-f]{64})\s+([A-Za-z0-9_/.]+)$'){throw "Invalid base line: $line"}
    if($base.ContainsKey($Matches[2])){throw "Duplicate base path"}
    $base.Add($Matches[2],$Matches[1].ToUpperInvariant())
}
$n=[string][char]10
$trade=@(
 ('        var usable = OpenBoxes(world, boxes, template, shop.Terms.Faction);'+$n+'        bool clearAll = world.ShopRestockClearFix && shop.Fills > 0;'),
 ('        if (squad.HomeFilled) return;'+$n+$n+'        var terms = new Trader(squad.Town, squad.Faction, template.BuyMult, template.BuysStolen, template.BuysIllegal);'),
 ('        if (!HoldsStock(template, FactionRecord(faction))) return;'+$n+$n+'        var links = ShopFiller.VendorLinks(template, FactionRecord(faction));'),
 ('        bool living = Living(world, squad);'+$n+'        if (squad.Shop is { } open) SettleView(world, open, squad);')
)
$budget=@('            if (rules is not null && purse is not null && purse != owner)'+$n+'                world.SystemOf<TradeSystem>()?.TopUpShopper(world, purse, rules);')
$rows=[Collections.Generic.List[object]]::new()
foreach($r in $patch){
    if(!$base.ContainsKey($r.path)){throw "Missing runtime source pin: $($r.path)"}
    $rows.Add([pscustomobject]@{Feature='RuntimeWorkplace';Path=$r.path;Hash=$base[$r.path];Anchors=@($r.changes|ForEach-Object {$_.old})})
}
$rows.Add([pscustomobject]@{Feature='ManagedRestock';Path='Trading/TradeSystem.cs';Hash='D7203434F916EF0523BF18A4CC7AE889BE1A201C00D882C9B3C3B5F0472AEC84';Anchors=$trade})
$rows.Add([pscustomobject]@{Feature='CityBudget';Path='Trading/NpcTrade.cs';Hash='D3669C325CF1AFEC2D6E8F0C6282B68D66E3001872F7DA9E73FBB5F6089A9021';Anchors=$budget})
if($rows.Count -ne 9 -or @($rows|Group-Object Path|Where-Object Count -ne 1).Count){throw 'Patch source paths overlap'}
$flags=@{NativeRuntimeWorkplace052='LEB_RUNTIME_WORKPLACE_QA';NativeManagedMultishop052='LEB_MANAGED_RESTOCK_QA';NativeCityBudgetPriority052='LEB_CITY_BUDGET_QA'}
if(@($flags.Values|Select-Object -Unique).Count -ne 3){throw 'Duplicate compile flag'}
foreach($feature in $flags.Keys){
    $project=[IO.File]::ReadAllText((Join-Path $qa "$feature\engine\NativeEngine.csproj"))
    if(!$project.Contains($flags[$feature]) -or @($flags.Values|Where-Object {$project.Contains($_)}).Count -ne 1){throw "Unexpected flag scope: $feature"}
}
$allAnchors=0
foreach($r in $rows){
    if($r.Path.Contains('..')){throw 'Invalid relative source'}
    $file=Join-Path $Source $r.Path
    if((Get-Item -LiteralPath $file).Attributes -band [IO.FileAttributes]::ReparsePoint -or (Get-FileHash -LiteralPath $file).Hash -cne $r.Hash){throw "Source fingerprint changed: $($r.Path)"}
    $text=[IO.File]::ReadAllText($file)
    foreach($a in $r.Anchors){
        $count=[regex]::Matches($text,[regex]::Escape($a)).Count
        if($count -ne 1){throw "Expected exact one-match splice: $($r.Path), got $count"}
        $allAnchors++
    }
    Write-Output "PASS $($r.Feature) $($r.Path) pinned $($r.Hash) exactAnchors=$($r.Anchors.Count)"
}
Write-Output "PASS 3 distinct feature flags, 9 disjoint source files, $allAnchors exact single-match native anchors. Static preflight only; no combined assembly was compiled or run."
