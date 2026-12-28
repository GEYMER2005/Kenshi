[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$PricePackage,
    [ValidateRange(35000,49000)][int]$Port=38457,
    [switch]$LaunchApproved
)
$ErrorActionPreference='Stop'
if(!$LaunchApproved){throw 'Use only the exclusive isolated QA client slot.'}
$local=(Resolve-Path -LiteralPath $env:LOCALAPPDATA).Path
$qaHome=Join-Path $local 'Kenshi-LEB-052-QA'
$package=(Resolve-Path -LiteralPath $PricePackage).Path
$parent=Split-Path -Parent $package
if((Split-Path -Parent $parent) -ine $local -or
   (Split-Path -Leaf $parent) -cnotmatch '^Kenshi-Union052-PricePair-[0-9]{8}-[0-9]{9}$' -or
   (Split-Path -Leaf $package) -cne 'LivingEconomyBridge'){throw 'Use an isolated pinned QA Autonomy package only.'}
foreach($p in $parent,$package){
    if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected QA package.'}
}
foreach($file in 'LivingEconomyBridge.mod','LivingEconomyBridge.Release052.dll','meitou.json','QA-PROBE-ONLY'){
    $item=Get-Item -LiteralPath (Join-Path $package $file) -Force
    if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid QA package member.'}
}
function Fingerprint {
    'LivingEconomyBridge.mod','LivingEconomyBridge.Release052.dll','meitou.json','QA-PROBE-ONLY'|ForEach-Object{
        (Get-FileHash -LiteralPath (Join-Path $package $_) -Algorithm SHA256).Hash
    }
}
function Idle {
    if(Get-Process -Name MeitouClient,kenshi_x64,cs2,javaw,RustClient,FactoryGameSteam -ErrorAction SilentlyContinue){throw 'Exclusive QA slot occupied.'}
}
$initial=@(Fingerprint)
$tag=Get-Date -Format yyyyMMdd-HHmmssfff
$root=Join-Path $local "Kenshi-Union052-TwoMarkets-$tag"
if(Test-Path -LiteralPath $root){throw 'Need a unique result directory.'}
New-Item -ItemType Directory -Path $root|Out-Null
"QA suite: $root"
$r1=Join-Path $root 'city-a'
$r2=Join-Path $root 'city-b'
$settings=@{
    ClientDirectory=$ClientDirectory
    IsolatedBaseGame=(Join-Path $qaHome 'qa052\game')
    IsolatedTerrain=(Join-Path $qaHome 'qa052\profile\terrain')
    PricePackage=$package
    VerifyCold=$true
    IntegratedProbe=$true
    Port=$Port
}
$gate=[Threading.Mutex]::new($false,'Local\LivingEconomyBridgeTwoMarkets052')
$locked=$false
try {
    $locked=$gate.WaitOne(0)
    if(!$locked){throw 'Another two-market QA suite is active.'}
    Idle
    & (Join-Path $PSScriptRoot 'Run-Isolated-Acceptance.ps1') @settings -NewRunRoot $r1 -StartName 'Гражданин Империи'
    $a=Get-Content -LiteralPath (Join-Path $r1 'PASS.json') -Raw|ConvertFrom-Json
    if(!$a.active.cold -or $a.active.fixture.Town -cne '155-rebirth-INGAME' -or !$a.active.fixture.Item -or
       @(Compare-Object -ReferenceObject $initial -DifferenceObject @(Fingerprint) -SyncWindow 0 -CaseSensitive).Count){throw 'No exact first-city cold evidence or binary changed.'}
    Idle
    & (Join-Path $PSScriptRoot 'Run-Isolated-Acceptance.ps1') @settings -NewRunRoot $r2 -StartName 'Искатели свободы' -ExcludeTown $a.active.fixture.Town -ExcludeItem $a.active.fixture.Item
    $b=Get-Content -LiteralPath (Join-Path $r2 'PASS.json') -Raw|ConvertFrom-Json
    if(!$b.active.cold -or $b.active.fixture.Town -ceq $a.active.fixture.Town -or
       !$b.active.fixture.Town -or !$b.active.fixture.Item -or $b.active.fixture.Item -ceq $a.active.fixture.Item -or
       @(Compare-Object -ReferenceObject $initial -DifferenceObject @(Fingerprint) -SyncWindow 0 -CaseSensitive).Count){throw 'No distinct native cold trade or binary changed.'}
    $result=[ordered]@{scope='two-native-markets-same-unchanged-Autonomy-DLL';sha256=$initial[1];
                       cityA=$a.active.fixture.Town;itemA=$a.active.fixture.Item;cityB=$b.active.fixture.Town;itemB=$b.active.fixture.Item;
                       coldBoth=$true;sameWorld=$false;intercityFreightProved=$false;fullEconomyReleaseProved=$false}
    [IO.File]::WriteAllText((Join-Path $root 'PAIR-PASS.json'),($result|ConvertTo-Json -Depth 4),[Text.UTF8Encoding]::new($false))
    $result|ConvertTo-Json -Depth 4
} finally {
    if($locked){$gate.ReleaseMutex()}
    $gate.Dispose()
}
