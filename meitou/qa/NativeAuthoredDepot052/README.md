# Private authored empty warehouse QA fixture, Meitou 0.52.0

This source builds a data-only private mod in a new local QA package. The
authoring console does not start Meitou or Kenshi, edit the base game, write a
save, or alter any existing building. Do not copy the content into ordinary
Meitou or Steam; native data-only levels are loaded wherever enabled, so the
isolated shell/profile is an operator boundary, not a feature switch inside
the data file.

## Author and verify offline

PowerShell 7 from an isolated checkout:

```powershell
./Build-Package.ps1 -ClientDirectory "$env:LOCALAPPDATA\Meitou\versions\0.52.0" `
  -Dotnet <path-to-established-.NET-11-SDK-dotnet.exe> `
  -NewPackageRoot "$env:LOCALAPPDATA\Kenshi-AuthoredDepot052-Package-001"
```

The offline tool writes one additive `zone.43.11.zone` and one
`interiors.level` under the new package. It then loads both with Meitou's real
0.52.0 `LoadOrder`, `WorldLevelData`, `BuildingLayouts`, and `TownBuildings`.
Verification requires exactly one new placement and the same record/position/
rotation for **all** existing placements. The new authored Small Shack adds one
private `LEB QA Depot` layout and exactly one vanilla Barrel A
(`654-gamedata.base`), whose native fixture declaration has an 18x18 grid,
function -1, no merchant capability flags, and matches the authored child
world XYZ. No inventory or item-placement state is authored.

Expected witness: `OFFLINE-WITNESS.txt`, exact town `155-rebirth-INGAME`,
parent `43.11:18205201-LEBAuthoredDepot052QA-INGAME`, state
`18205201-LEBAuthoredDepot052QA-INGAME-S23`, child
`43.11:18205201-LEBAuthoredDepot052QA-INGAME/0`, owner
`defaultEmpireFactionSID`. The QA plot at horizontal `53500,-94800` was
211.4824 units from the nearest native placement center; this is a center
distance, not a collision or pathfinding test. The native resolved fixture
world XYZ is `53475.297,1015.83386,-94893.37`.

## First live test (exclusive slot, not performed during authoring)

1. Stage only `LEBAuthoredDepot052QA.mod` (data) plus
   `LEBDepotDiscovery052QA.mod` (read-only probe) in a virgin isolated vanilla
   shell and Meitou profile `%LOCALAPPDATA%/Kenshi-DepotDiscovery052-Run-*/profile`.
   Append the second filename to the staged config. Validate both loaded, no
   other mods, no ordinary Kenshi/Meitou process. Set
   `LEB052_DEPOT_DISCOVERY_QA=read` with that exact isolated profile.
2. Launch headless with staged `--mods-cfg`, `--new-game`, private
   `--control-port`, and bounded `--quit-after`. Move only the staged QA
   observer near `53500 -94800`; advance until the Sho-Battai zone is active.
   Do not interact with any object. Save As once to `Bridge-QA-DepotDiscovery052`
   in that virgin QA profile, then cleanly exit.
3. Cold launch `--load "<profile>/save/Bridge-QA-DepotDiscovery052"` with the
   same two mods, no movement and no save. Step until the discovery terminal
   at tick 3600. Require `DEPOT_DISCOVERY052_EMPTY` for exactly the above native
   parent/child/record with resolved XYZ, zero home/shop aliases, real empty
   native runtime grid, and the known resident-owned storage excluded.
   Verify the exact copied/isolated slot remained unchanged during cold.
   An absent sidecar is permitted only for this empty first phase; it is not
   evidence that cargo persists. No positive assumption if the grid does not appear.
4. Any future actual cargo transfer is a distinct authorized physical custody
   test. Use a QA courier with already verified cargo, no spontaneous stock, no
   residential/merchant inventory, and require source depletion, one native
   deposit, variant/quantity identity before/after a new cold Save As, and no
   cargo reconstruction on failure. This asset and offline verification do
   not prove native logistics, runtime creation, or unloaded production.

### Revision: exclude private infrastructure from native resident allocation

The first runtime seed replaced the supplied `LEB QA Depot` role on the
vanilla Small Shack with `Power Station` and native resident template
`1974-gamedata.base`. On disk the exact placement stayed put. The cause was
`ResidentHomes.Order.Candidate`, which accepts buildings with `CanHouse`.
`TownBuildingBuilder.NewBuilding` chooses `CanHouse` from the actual building
record (a normal interior with no links qualifies). The revised package adds
one private building record `18205205-LEBAuthoredDepot052QA.mod`, cloned from the
native Small Shack template, and sets its native `links together` flag. The
offline native loader now explicitly requires `CanHouse=False` and
`HasInterior=True`, confirms the same fixture coordinates and no shop, and
still checks no other level placement changed. This does not claim that the
private shell is walkable at runtime. Start a fresh isolated new game, not a
copy of the earlier resident-occupied seed. Same parent/fixture IDs and
runtime command sequence; match the new private shell record in the evidence.
