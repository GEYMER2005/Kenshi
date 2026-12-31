[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RunRoot,
    [Parameter(Mandatory)][string]$Dotnet,
    [string]$MeitouSdk='D:\Kenshi-LEB-Test\client\0.52.0',
    [string]$SourceDir='D:\Kenshi-LEB-Test\DryNativeEngine052Source\src\Meitou.Simulation'
)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$lab='D:\Kenshi-LEB-Test'
function Require-LabPath([string]$Path,[switch]$Fresh){
    $full=[IO.Path]::GetFullPath($Path)
    if(!$full.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Outside isolated lab: $full"}
    if($Fresh -and (Test-Path -LiteralPath $full)){throw "Run root exists: $full"}
    $cursor=if($Fresh){Split-Path -Parent $full}else{$full}
    while($cursor.StartsWith($lab,[StringComparison]::OrdinalIgnoreCase)){
        if(!(Test-Path -LiteralPath $cursor)){throw "Missing path: $cursor"}
        if((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse refused: $cursor"}
        if($cursor -ieq $lab){break}
        $cursor=Split-Path -Parent $cursor
    }
    return $full
}
$RunRoot=Require-LabPath $RunRoot -Fresh
$MeitouSdk=Require-LabPath $MeitouSdk
$SourceDir=Require-LabPath $SourceDir
$Dotnet=(Resolve-Path -LiteralPath $Dotnet).Path
$sdkHash='3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4'
if((Get-FileHash -LiteralPath (Require-LabPath (Join-Path $MeitouSdk 'Meitou.Simulation.dll'))).Hash -cne $sdkHash){throw 'Not exact stock Windows 0.52 simulation'}
$nativeFile=Require-LabPath (Join-Path $SourceDir 'Trading\NpcTrade.cs')
if((Get-FileHash -LiteralPath $nativeFile).Hash -cne 'D3669C325CF1AFEC2D6E8F0C6282B68D66E3001872F7DA9E73FBB5F6089A9021'){throw 'Not exact official 0.52 NpcTrade source'}
$raw=[IO.File]::ReadAllText($nativeFile)
$nl=[string][char]10
$old='            if (rules is not null && purse is not null && purse != owner)'+$nl+'                world.SystemOf<TradeSystem>()?.TopUpShopper(world, purse, rules);'
$snippet=@('#if LEB_CITY_BUDGET_QA','            // Explicit QA-owned native budget priority: same native quote, no price/stock/purse writes.','            // NoItem leaves this discretionary list row pending and lets the native shopper try the next function.','            if (CityBudgetQa.Defer(world, market, buyer, building, stock, owner, site, unit, price, purse, player, shared, counter))','                return NpcSale.NoItem;','#endif','') -join $nl
if([regex]::Matches($raw,[regex]::Escape($old)).Count -ne 1){throw 'Native splice not unique'}
$patched=$raw.Replace($old,$snippet+$old)
New-Item -ItemType Directory -Path $RunRoot|Out-Null
$env:DOTNET_CLI_HOME=Join-Path $RunRoot 'dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='1'
$env:MSBUILDDISABLENODEREUSE='1'
$cfg=Join-Path $PSScriptRoot 'NuGet.Config'
foreach($mode in @('enabled','disabled')){
    $target=Join-Path $RunRoot $mode
    $eng=Join-Path $target 'engine'
    $can=Join-Path $target 'canary'
    New-Item -ItemType Directory -Path $target,$eng,$can | Out-Null
    foreach($name in @('NativeEngine.csproj','CityBudgetQa.cs')){Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\engine" $name) -Destination $eng}
    [IO.File]::WriteAllText((Join-Path $eng 'NpcTrade.Patched.cs'),$patched,[Text.UTF8Encoding]::new($false))
    $prop=($mode -ceq 'enabled').ToString().ToLowerInvariant()
    $engine=Join-Path $eng 'NativeEngine.csproj'
    & $Dotnet restore $engine --configfile $cfg "-p:SdkDir=$MeitouSdk" "-p:SourceDir=$SourceDir" "-p:BudgetQa=$prop" *> "$target\engine-restore.log"
    if($LASTEXITCODE -ne 0){throw "$mode engine restore failed"}
    & $Dotnet build $engine --configuration Release --no-restore --disable-build-servers -m:1 -p:UseSharedCompilation=false "-p:SdkDir=$MeitouSdk" "-p:SourceDir=$SourceDir" "-p:BudgetQa=$prop" -o "$eng\out" *> "$target\engine-build.log"
    if($LASTEXITCODE -ne 0){throw "$mode engine build failed"}
    $engineDll=Join-Path $eng 'out\Meitou.Simulation.dll'
    foreach($name in @('Canary.csproj','Program.cs')){Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\canary" $name) -Destination $can}
    $cp=Join-Path $can 'Canary.csproj'
    & $Dotnet restore $cp --configfile $cfg "-p:SdkDir=$MeitouSdk" "-p:EngineDll=$engineDll" *> "$target\canary-restore.log"
    if($LASTEXITCODE -ne 0){throw "$mode canary restore failed"}
    & $Dotnet build $cp --configuration Release --no-restore --disable-build-servers -m:1 -p:UseSharedCompilation=false "-p:SdkDir=$MeitouSdk" "-p:EngineDll=$engineDll" -o "$can\out" *> "$target\canary-build.log"
    if($LASTEXITCODE -ne 0){throw "$mode canary build failed"}
    if((Get-FileHash -LiteralPath "$can\out\Meitou.Simulation.dll").Hash -cne (Get-FileHash -LiteralPath $engineDll).Hash){throw 'Stale assembly copy'}
    foreach($dep in (Get-ChildItem -LiteralPath $MeitouSdk -File -Filter '*.dll')){
       if(!(Test-Path -LiteralPath (Join-Path "$can\out" $dep.Name))){Copy-Item -LiteralPath $dep.FullName -Destination "$can\out"}
    }
    & $Dotnet "$can\out\Canary.dll" "$can\fixture.mod" $mode *> "$target\result.log"
    if($LASTEXITCODE -ne 0){throw "$mode native canary failed"}
    $count=[regex]::Match((Get-Content -LiteralPath "$target\result.log" -Tail 1),'^PASS (\d+) exact native city budget assertions$')
    if(!$count.Success -or ($mode -eq 'enabled' -and [int]$count.Groups[1].Value -ne 98)){throw "$mode unexpected assertion count"}
    "PASS mode=$mode assertions=$($count.Groups[1].Value) engineSHA=$((Get-FileHash -LiteralPath $engineDll).Hash)"
}
'PASS detached native city-budget QA enabled and excluded; no installed game'|Set-Content -LiteralPath "$RunRoot\RESULT.txt"
