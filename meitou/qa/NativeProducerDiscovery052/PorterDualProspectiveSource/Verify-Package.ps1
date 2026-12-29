param([switch]$VerifyOnly)
$ErrorActionPreference='Stop'
if(!$VerifyOnly){throw 'Explicit VerifyOnly required; no active runner exists.'}
$lab='D:\Kenshi-LEB-Test';$sourceGame=Join-Path $lab 'game';$sourceClient=Join-Path $lab 'client\0.52.0'
function Plain([string]$path){
    $f=Get-Item -LiteralPath $path -Force
    if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse point not permitted: $path"}
    return $f
}
function LabPath([string]$path){
    $f=Plain $path
    if(!$f.FullName.StartsWith($lab+'\',[StringComparison]::OrdinalIgnoreCase)){throw "Not a D lab source: $path"}
    $current=$f.FullName
    while($current -ine $lab){$null=Plain $current;$current=Split-Path -Parent $current}
    return $f.FullName
}
function Tree([string]$root,[switch]$Hashes){
    $todo=[Collections.Generic.Queue[string]]::new();$todo.Enqueue($root)
    $rows=[Collections.Generic.List[string]]::new()
    while($todo.Count){
        $d=Plain ($todo.Dequeue())
        foreach($f in Get-ChildItem -LiteralPath $d.FullName -Force){
            $i=Plain $f.FullName
            if($i.PSIsContainer){$todo.Enqueue($i.FullName)}
            if($Hashes){
                $rel=[IO.Path]::GetRelativePath($root,$i.FullName)
                if($i.PSIsContainer){$rows.Add("D $rel");continue}
                $h=(Get-FileHash -LiteralPath $i.FullName -Algorithm SHA256).Hash
                $rows.Add("F $rel $($i.Length) $h")
                if($rows.Count -gt 3000){throw 'Unbounded native QA save tree.'}
            }
        }
    }
    if($Hashes){
        $line=$rows.ToArray();[Array]::Sort($line,[StringComparer]::Ordinal)
        [pscustomobject]@{List=[string]::Join("`n",$line);Quick=(Get-FileHash -LiteralPath (Plain (Join-Path $root 'quick.save')).FullName).Hash}
    }
}
function GameHash([string]$path,[string]$expected){
    if($expected -cnotmatch '^[A-F0-9]{64}$' -or (Get-FileHash -LiteralPath (Plain $path).FullName).Hash -cne $expected){
        throw "D test-fingerprint mismatch: $path"
    }
}
function Validate-Package([string]$root){
    Tree $root
    if(@(Get-ChildItem -LiteralPath $root -Directory -Force).Count -ne 3 -or
       @(Get-ChildItem -LiteralPath $root -Recurse -File -Force).Count -ne 7){throw 'Unexpected package layout.'}
    foreach($part in $packageHashes.Keys){GameHash (Join-Path $root $part) $packageHashes[$part]}
    $m=Get-Content -LiteralPath (Join-Path $root 'LEBCityPorterDualProspective052QA\meitou.json') -Raw|ConvertFrom-Json -AsHashtable
    if(($m.apiVersion -isnot [long] -and $m.apiVersion -isnot [int]) -or $m.apiVersion -ne 11 -or
        $m.gameVersion -cne '0.52.0' -or $m.entry -cne 'LebProducerDiscovery052.PorterProspectiveWitness' -or
        $m.id -cne 'leb-native-city-porter-dual-prospective-052-qa' -or @($m.assemblies).Count -ne 1 -or
        $m.assemblies[0] -cne 'PorterDualProspective052.dll'){throw 'Exact numeric API 11 manifest/entry required.'}
}

$packageHashes=@{
 'LEBCityPorterDual052QA\LEBCityPorterDual052QA.mod'='70F3224F44DF7D507F57C84C3959DADF03771A0CA9EE9A6418900560CC966D8B'
 'LEBCityPorterDual052QA\leveldata\leveldata.level'='ED2A7F1C236A733DFFD620E696A69633B33CE9E83106CA14E456E6690201B963'
 'LEBCityPorterDual052QA\leveldata\zone.44.11.zone'='F366A96D01F37509B3874A3B4A1D0F582B19FA6C2A54BF351F8BBCD7081BFB7E'
 'LEBCityPorterDualProspective052QA\LEBCityPorterDualProspective052QA.mod'='E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E'
 'LEBCityPorterDualProspective052QA\meitou.json'='22CEDA2E438F2A3C8A1B9A0D4AC232699BC12BF8E1824F7DF2E1083E326DE831'
 'LEBCityPorterDualProspective052QA\PorterDualProspective052.dll'='A5096BE4A86DF363FF14743179CAC6BA8E6F8B12B90114A288FC9BFA87C6BC06'
 'LEBCityPorterDualStart052QA\LEBCityPorterDualStart052QA.mod'='6CDD87EA8D6F78980137F502F6363C6C46420ECCC0DD205C1653E688985F610D'
}
$package=LabPath (Join-Path $lab 'CityPorterDualProspective052-Package-Api11\mods')
Validate-Package $package
$marker=LabPath (Join-Path $lab 'checkpoint\test-file-fingerprints.json')
$fp=Get-Content -LiteralPath $marker -Raw|ConvertFrom-Json
$null=LabPath $sourceGame;$null=LabPath $sourceClient;Tree $sourceClient
GameHash (Join-Path $sourceGame 'kenshi_x64.exe') $fp.steamExecutable
GameHash (Join-Path $sourceGame 'data\gamedata.base') $fp.steamGameData
GameHash (Join-Path $sourceClient 'MeitouClient.exe') $fp.testClient
'VERIFIED exact native prospective-node-only packet, API 11, seven file pins and native assets; no runner, staging, lease, or client.'
