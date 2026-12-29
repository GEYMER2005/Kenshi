[CmdletBinding()]param([string]$Dotnet,[Parameter(Mandatory)][string]$Output,[switch]$VerifyOnly)
$ErrorActionPreference='Stop';$lab='D:\Kenshi-LEB-Test';$sdk=Join-Path $lab 'client\0.52.0';$output=[IO.Path]::GetFullPath($Output)
if((Split-Path -Parent $Output) -ine $lab -or (Split-Path -Leaf $Output) -cnotmatch '^CivicSourceFree052-Observer-[0-9]{8}-[0-9]{9}$'){throw 'Exact isolated D packet expected'}
$fixture='LEBCivicSourceFree052QA';$mod='LEBCivicSourceFreeObserve052QA';$donor=Join-Path $lab "CivicSourceFree052-Package-20261230-022359887\$fixture"
$fixed=[ordered]@{"$fixture.mod"='451F6A74A4EE3DE954BB68FA8F9149BA19AE49A8BA65EB19C53D6CCC9FB69658';'leveldata\leveldata.level'='CB5A18148E39676B1EEDFED550C183C1562CECED1DF7011CBB91F02CE494F194';'leveldata\zone.44.11.zone'='2B9E2EF4B220B1BC7A9F7DE68A022A15D6CC3D854D23DC0A137EDE580A983D55'}
function Plain([string]$p){if((Get-Item -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Redirected $p"}}
function Hash([string]$p,[string]$want){Plain $p;if((Get-FileHash -LiteralPath $p).Hash -cne $want){throw "Wrong pin $p"}}
foreach($p in $lab,$sdk,(Split-Path -Parent $sdk),(Split-Path -Parent $donor),$donor,(Join-Path $donor 'leveldata')){Plain $p}
Hash (Join-Path (Split-Path -Parent $donor) 'OFFLINE-FIXTURE.json') '0EDA9F6D5976AC31048FC8FD93132A98BD883B7DFC952F7355B10D858BABFF7B'
foreach($k in $fixed.Keys){Hash (Join-Path $donor $k) $fixed[$k]}
if(!$VerifyOnly){
    if(!$Dotnet -or (Test-Path -LiteralPath $Output)){throw 'Build requires unused physical D destination'}
    New-Item -ItemType Directory -Path (Join-Path $Output "$fixture\leveldata"),(Join-Path $Output $mod)|Out-Null
    foreach($k in $fixed.Keys){Copy-Item -LiteralPath (Join-Path $donor $k) -Destination (Join-Path $Output "$fixture\$k")}
    & $Dotnet run --project (Join-Path $PSScriptRoot 'Observer\Verify\Verify.csproj') -c Release "-p:SdkDir=$sdk" -- (Join-Path $Output "$mod\$mod.mod")
    if($LASTEXITCODE){throw 'Native SDK observer canary failed'}
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Observer\bin\Release\net11.0\LebCivicSourceFreeObserve052.dll') -Destination (Join-Path $Output $mod)
    '{"id":"leb-native-civic-sourcefree-052-qa","apiVersion":11,"gameVersion":"0.52.0","version":"0.1.0","entry":"LivingEconomyBridge.Qa.CivicSourceFree.Observer","assemblies":["LebCivicSourceFreeObserve052.dll"]}'|Set-Content -LiteralPath (Join-Path $Output "$mod\meitou.json") -NoNewline -Encoding utf8NoBOM
    $pins=[ordered]@{};foreach($f in Get-ChildItem -LiteralPath (Join-Path $Output $mod) -File){$pins[$f.Name]=(Get-FileHash -LiteralPath $f.FullName).Hash};$pins|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $Output 'OBSERVER-PINS.json') -Encoding utf8NoBOM
}
foreach($p in $Output,(Join-Path $Output $fixture),(Join-Path $Output "$fixture\leveldata"),(Join-Path $Output $mod)){Plain $p}
foreach($k in $fixed.Keys){Hash (Join-Path $Output "$fixture\$k") $fixed[$k]}
$pins=Get-Content -LiteralPath (Join-Path $Output 'OBSERVER-PINS.json') -Raw|ConvertFrom-Json -AsHashtable
if($pins.Count -ne 3){throw 'Wrong code pins'}
foreach($k in "$mod.mod",'meitou.json','LebCivicSourceFreeObserve052.dll'){Hash (Join-Path $Output "$mod\$k") $pins[$k]}
$members=@(Get-ChildItem -LiteralPath $Output -Recurse -Force);if(@($members|Where-Object {$_.Attributes -band [IO.FileAttributes]::ReparsePoint}).Count -or @($members|Where-Object {!$_.PSIsContainer}).Count -ne 7){throw 'Unexpected packet files'}
$pins|ConvertTo-Json;"PASS VerifyOnly artifact hashes, no game: $Output";"Pins SHA $((Get-FileHash -LiteralPath (Join-Path $Output 'OBSERVER-PINS.json')).Hash)"
