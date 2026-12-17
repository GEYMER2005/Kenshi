[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'economy-data')
)

$ErrorActionPreference = 'Stop'
$fields = [ordered]@{
    items = 'record','category','itemFunction','charges','stackable','tradeItem','value','value_1','weightKg','craft_time_hrs','ingredients','madeAt','ammo','material','materialCost'
    buildings = 'record','definedBy','value'
    towns = 'record','biome','buildingTypes','isPublic','radius','residents','roaming','shops','townType','walls','overrides'
    factions = 'record','defaultRelation','fundamentalType','notReal','relations'
    shops = 'record','buyMult','buysIllegal','buysStolen','fillItems','refreshHours','slaveShop','squad','town','townId','type','vendors'
    vendors = 'record','items','manufacturers','moneyChance','moneyMax','moneyMin'
    zones = 'biome','file','towns'
    squads = 'record','factionSource','leader','members','trader','unique'
    research = 'record','blueprintOnly','capacityIncrease','cost','hours','improves','level','money','powerIncrease','productionMult','requires','unlocks'
    overrides = 'record','characters','factions','rule','town','townId','variants'
}

$catalogs = [ordered]@{}
foreach ($kind in $fields.Keys) {
    $path = Join-Path $SourceDirectory "$kind.json"
    $inputData = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    if (!$inputData.factsOnly -or $inputData.modded -ne $false -or
        $inputData.loadIssues.Count -ne 0 -or $inputData.entries.Count -eq 0) {
        throw "Expected a nonempty facts-only vanilla export without load errors: $path"
    }

    $entries = foreach ($entry in $inputData.entries) {
        $row = [ordered]@{ id = $entry.id; name = $entry.name; kind = $entry.kind }
        foreach ($key in 'aliases','faction','region','x','z','zone') {
            if ($null -ne $entry.$key) { $row[$key] = $entry.$key }
        }
        foreach ($key in $fields[$kind]) {
            if ($null -ne $entry.data.$key) { $row[$key] = $entry.data.$key }
        }
        $row
    }
    $catalogs[$kind] = [ordered]@{
        schema = 1
        source = $inputData.source
        loadOrder = $inputData.loadOrder
        entries = @($entries)
    }
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
foreach ($kind in $catalogs.Keys) {
    $path = Join-Path $OutputDirectory "$kind.json"
    $json = ConvertTo-Json -InputObject $catalogs[$kind] -Depth 40
    [IO.File]::WriteAllText($path, ($json -replace "\r?\n", "`n") + "`n")
}
