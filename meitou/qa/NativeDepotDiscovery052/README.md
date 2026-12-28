# Read-only authored depot discovery (Meitou 0.52)

This observer never moves a character or an item, opens a container, assigns an
owner, creates a building, saves the world, or approves use of any property.
The existing residential persistence comparison is not a depot candidate list.

## Exact isolated run

Build with PowerShell 7: `Build-Package.ps1 -ClientDirectory <versions/0.52.0>
-Dotnet <.NET 11 SDK executable> -NewPackageRoot
<new %LOCALAPPDATA%/Kenshi-DepotDiscovery052-Package-*>`.
Use a separated vanilla shell/client and this QA mod only. Copy the full
witnessed Freight donor slot from the furniture QA protocol (never write to
it) into a virgin `%LOCALAPPDATA%/Kenshi-DepotDiscovery052-Run-*/profile/save/Bridge-QA-DepotDiscovery052`.
Keep the existing observer in Sho-Battai. Use `KENSHI_PATH=<isolated shell>`,
`MEITOU_DATA_DIR=<profile>`, and `LEB052_DEPOT_DISCOVERY_QA=read`. Cold load
that exact slot, pause, then bounded step to tick 3600 in the operator's
exclusive headless QA slot. Quit without saving after `DEPOT_DISCOVERY052_END`;
verify donor and copied full-slot hashes. No other command is needed. A
completed scan with zero results is not an error and does not prove a global negative.

This is a deliberately bounded census in Sho-Battai native town
`155-rebirth-INGAME`, zone `43.11`, exact city faction and persisted known
infrastructure role. It considers `General Storage` or the proposed distinct
`LEB QA Depot` role only. It rejects live/saved resident templates, known
live squad and stored platoon home references, all native shop flags/pointers
(parent, Stock, Containers and alias-equal inventories), player ownership,
inventory that already has contents, and candidates without exact registered
native layout child, fixture record, identity and resolved world position.
Packed rows log provenance; missing per-container sidecar is reported as
absent, not as evidence of crash/cold cargo persistence.

## Known negative and next separately authorized fixture

The vanilla General Storage building `73541-rebirth-INGAME` in the
witnessed Freight copy has record `4092-TwoStorey.mod`, exact state
`73541-rebirth-INGAME-S23`, owner `defaultEmpireFactionSID`, and the native
`residents template`, `squad template`, and `meitou template` fields all point
to `56041-rebirth.mod` (Storehouse UC). This state has no group container
sidecar. This is NPC-home property, not an available civic stash. Both
Power Stations in this same save also have resident templates. Police,
barracks, noble houses, inns and homes are intentionally not alternatives.
There is no approved empty vanilla depot established here.

The supported substrate to test next is a **distinct QA content asset**, not a
runtime spawned BuildSite and not edited household data: dedicated authored
town building with one uniquely keyed interior layout/container child, city
owner, no resident template, no vendor/shop association, and no starting
inventory. The native level/layout pipeline (`WorldLevelData` → `TownBuildingContents`
→ `BuildingLayouts.Place` → native fixture registration; then
`FixtureRegistry.WriteBuilding` and native restore via the group-keyed
`ContainerSave` path) is the same one already demonstrated for authored
furniture. Use an opt-in QA-only mod/zone layout with a private new ID and
no replacements to existing buildings. First prove native materialization
and the read-only empty candidate row on a freshly made isolated save. Only
after separate approval test a physical transfer from a verified carrier,
save as a new slot, and require source depletion, no replacement or aliases,
same grid's exact persisted JSON and live cold output. If native content
registration cannot produce the exact approved role, retain verified carrier
custody and stop; do not construct inventories from disk or use household stock.
