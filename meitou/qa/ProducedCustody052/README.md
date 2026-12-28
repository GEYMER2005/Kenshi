# Produced flour custody: native Meitou 0.52, isolated QA only

The actual screened active run had native flour one at t73260. It was not
saved there; a finished process is not a source of that item. No reconstruction
is allowed. A new lane requires a newly observed equivalent paid+work result
in a live isolated D run, or a separately authenticated still-running source
where the actual output remains accessible. Never copy the older C farm or
normal user data.

## Important native distinctions

* The dynamically placed town silo is serialized by MachineSave.Write, but
  MachineSave.Read skips its ordinary town-owned BuildSite: TownPowerSite asks
  ProductionSystem.GetsMachine, whose NPC gates are TownBuilt and generator,
  battery, or consumer not opening inventory. Native silo is not in this set.
  Ensure creates a view, not physical cold provenance.
* Separately, native authored townwork/layout-piece IDs have an engine-managed
  TownMachineSave route: WriteInto calls MachineSave.WriteInventory and stores
  state, Restorer restores matching native town/layout pieces and ReadState
  restores bounded recipe counts/progress. This is normal rule coverage, not
  license to call Restorer over an unsupported dynamic silo. Exact existing
  Holy Farm key townwork:24.25:2745-Newwworld-INGAME had older isolated C positive
  disk/live witness; no D candidate inherits it. A future exact authored QA
  blueprint must produce and prove its own physical output and zero twin.
* ModContext.AddSaveWritten is an after-write observation callback; IWorldReady
  can observe first eligible live frame. RegisterSnapshotExtra is simulation
  network state, not supported native item Save As/restore ownership. Do not
  write custom slot/stock metadata, use setters, transfer ownership or patch
  save guards to create/fill inventories.

## Exact integration candidate, not an installed test

1. Bind same D lease, freshly isolated profile, exact paid seed/site/twin and
   real eligible native Civic work receipt. After real warm yield require one
   ordinary flour output from exact current station, no flour carried/stocked,
   and no extra source. One physical native exchange only. The output slot before
   extraction is a native recipe count, not a fully instantiated item to hash.
2. First demonstrate authority read-only: same authorized owner/right to remove
   that actual output, real active/exact contact and actor. Town faction,
   proximity, private fixture permission or paying for wheat alone is **not**
   permission to remove city flour. Native ProductionSystem.Take checks
   owner/TownGoods and CaughtTaking, may classify a mark/crime. Never send
   TakeFromMachine merely to see if it will steal. No actor, recipe or ownership
   changes to make it work. If the engine exposes no lawful authority for the
   tested player or present NPC, stop and log exact refusal. NPC observation
   must remain read-only unless actual native same-owner task/transfer evidence
   establishes authority; no QA commands issued to an unrelated NPC.
3. For an expressly authorized player QA route, use only genuine selected-player
   contact and a native authorized output removal/transfer operation. Reconcile
   output 1→0 and same actual bag 0→1 with no purses/unrelated pack changes,
   no stolen/altered goods. Capture canonical item fields after native extraction
   (record/type/material/company/colour/tags/quality/crafter/charge/stolen/equip
   and grid) and leave scope unchanged. An authorized sale is a distinct design:
   it needs an actual independently verified seller inventory/receipt and full
   measured purses; a flour SKU match after a purchase is not output provenance.
4. Lowest additional scope: end with one flour in exact authorized carrier's
   native inventory. Native Save As only into a new bounded D slot after exact
   transfer. If depot needed, first authorize the separately witnessed private
   V3 annex fixture (not the same as source authority), repeat ordinary verified
   exterior-to-interior contact, native deposit one and actual carrier 1→0,
   fixture 0→1. Do not use unrelated homes, town warehouse guesses or shop stock.
   V3 empty fixture placement/path and native container durability are prior
   separate evidence, not proof this lot can travel there or that NPC owns it.
5. Native cold slot immutable. Read full signed/hashes of exact produced save,
   not the donor. For carrier, use native SaveGame.Load exact player/platoon
   inventory, strict identity and exact unique item grid; verify same first
   eligible live actor/inventory with cargo and nothing else. For depot, prove
   exact authored owner/town/layout alias/XYZ, independent native
   FixtureRegistry/ContainerSave sidecar and actual first loaded live same grid;
   exclude shops/home aliases and unchanged carrier/source/twin. Inspect disk
   and live independently, no Ensure/Restore/Take/controller actions. Refuse
   reparse, duplicates, unknown zero, re-signed stock, or any mismatch.
6. Evidence nouns must remain separate: actual NPC-made output; NPC authorized
   native custody versus PLAYER QA custody; native disk storage versus first
   cold runtime; no inference to autonomous logistics from player QA. Even a
   positive custody test does not make the unsupported dynamic output slot
   itself persistent.

The sibling C# reducer is deliberately pure: it only checks normalized evidence;
booleans are not evidence until plugged into independently verified native
readers and actual leave/arrive, custody and permission markers. Run the tests
with a .NET 11 SDK; the 16 cases are schema/regression tests, not runtime proof.
