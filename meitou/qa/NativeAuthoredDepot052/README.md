# V3 private authored depot annex, Meitou 0.52.0

This source builds a data-only private mod in a new local QA package. The
authoring console does not start Meitou or Kenshi, edit the base game, write a
save, or alter existing buildings. Never load an earlier V1/V2 QA save with
the V3 data asset. Native additive level files are active wherever the mod is
enabled, so only stage this package in the isolated QA shell.

## Offline author and verify

Run `Build-Package.ps1 -ClientDirectory <exact versions/0.52.0>
-Dotnet <established .NET 11 SDK executable> -NewPackageRoot
<new %LOCALAPPDATA%/Kenshi-AuthoredDepot052-Package-*>`.

The offline tool adds one private native town annex, one private Small Shack
shell with unchanged ordinary native geometry and one Barrel A (18x18
general non-merchant grid, `654-gamedata.base`). There are no item-placement
groups or starting cargo. It reopens the package via installed native
`LoadOrder`, `WorldLevelData`, `TownBuildings`, `BuildingLayouts` and verifies:

- All existing town placements and every native building placement,
  orientation and building→town assignment remain unchanged.
- The one new parent and Barrel A belong to one distinct private annex
  native town `18205206-LEBAuthoredDepot052QA-INGAME`, town record
  `18205207-LEBAuthoredDepot052QA.mod`, not Sho-Battai. Native faction remains
  `defaultEmpireFactionSID`. Shared faction is **not** ledger/business,
  release authority, ownership of marketplace stock, or approval to
  transport anything.
- `ResidentsOverride=True` and zero town resident/default refs, empty native
  `ResidentHomes.Entries`, no native default resident, and no allocated
  resident from the actual native `ResidentHomes.Assign`.
- Ordinary unlinked `CanHouse=True` shell with actual accepted
  `ZoneGeometryGatherer.IsShellWithInterior` predicate and its exact native
  `InteriorSites` entry. This accepts the geometry into the native build
  pipeline, not proof of a connected walkable floor at runtime.
- Exact plot X/Z `55400,-94880`, zone `44.11`, 1026.16 units to nearest
  old building center, 1593.78 to nearest old town center. Exact live
  candidate ID will be `44.11:18205201-LEBAuthoredDepot052QA-INGAME/0`;
  native offline XYZ was `55375.297,992.86957,-94973.37`.

## Why V1/V2 were insufficient

V1's ordinary vanilla Small Shack was eligible for residential allocation;
the new game's native Power Station template claimed it. V2 had a new
private shell registered as no-residents via `links together=true`, but
`ZoneGeometryGatherer.IsPlainBuilding` also rejects linked buildings for
normal nav interior, even with `TownBuilding.HasInterior=True`. The actual
V2 path probe found no depot interior at the Barrel A and stopped about 33
world units away on the higher outside surface. Moving the barrel would
not restore the missing nav classification. Keeping an unlinked clone with
only a private layout **inside Sho-Battai** was tested offline too:
`ResidentHomes.Assign` still assigned a generic resident with empty required
layout. No native same-town solution was found that keeps ordinary interior
geometry and excludes those generic residents without altering Sho-Battai's
existing civic rules or ownership. The V3 annex deliberately separates those
questions rather than modifying the existing town.

First run the separate `NativeDepotAnnex052` read-only acceptance before any
cargo probe. A physically purchased item from Sho-Battai can be a future
transport source only under separately verified merchant and business
authorization, not because both sites share a faction.
