# Exact authored town storage identity, .52 (QA only)

Default-off SDK read-only resolver and immutable empty cut contract; no
loader, registration, item generation, movement, order, save writer,
runtime patch, or game launch. Exact authorization supplied by caller;
generation must identify actual native World lifetime, never a transient
numeric index. Call only in native serial read phase. Full save tree
hash/lineage must be independently verified by the isolated host; this
resolver carries the digest but does not calculate the disk path or trust
user-supplied raw path. Do not mount this as release code.

Native .52 source audit:
- Existing ManagedBusinessStock.Read requires Buildings.Find(key) and
  Machines.Find(key), which can resolve a native player/level BuildSite but
  does not resolve authored NPC TownWork. Native ProductionSystem.TownWorkOf
  (TownWork.cs:711) is read-only Machines.Find(WorkSiteId(building));
  authored level building RuntimeKey=null maps to townwork:zone:instance,
  a player-built stand-in RuntimeKey uses the raw BuildSite id. TownWork
  (310+) constructs native site/machine; never call it from an observer.
- TownWork.cs:606 IsTownMachine intentionally excludes ordinary storage;
  some storages are independent native fixtures, some registered
  TownWork storages require a worker/order or explicitly authorized
  empty bootstrap. Do not count both as stock. TownGoods (619) supplies
  actual native owner, record, site key and position, not merely town
  ownership or machine data ID. Strict class2 storage, exact complete
  native town and explicit same-owner authorized site, no interior/house
  or shop, three native zone sets true and no pending mesh.
- Machine instance data/position/registered lookup and dimensions,
  stack bonus and limited flag must agree. Distinct distant same Data.Id
  is not alias; reject colocated same-record alternative native holder,
  same actual grid references, BuildSite or fixture competitors, counter
  stock/custody and nested character inventory aliases. Exact scope
  cannot treat absent grid as empty stock. Native HasRoomIn only answers
  room for ONE unit, not an arbitrary stack; enforce one unit, exact
  native MachineData.Accepts and physical grid. No route/contact/access
  permission or transfer is implied.
- Native TownMachineSave.Write (Saving/TownMachineSave.cs:36) writes
  matching authored zone instance GAMESTATE_BUILDING and inventory;
  BuildingKey.Of is zone + instance ID because raw instance IDs repeat.
  A fallback CAMERA entry contains progress/count counters but not
  physical Storage; no building state or layout-piece save ambiguity is
  accepted. FurnitureInventorySave is another native mechanism for
  fixtures, not machine identity. MachineSave.WriteInventory removes
  inventory state when empty; an absent record on its own does not
  prove physical registration or restore. Disk parser requires unique
  exact instance, record, pose and state owner, unique linked record,
  native backpack_content only, no unresolved/nested/aliased rows.
  A nonempty disk row is disk-only, never an empty-bootstrap permission.
- Existing measured empty results:
  WarehouseObserve/NATIVE-EMPTY-COLD-NEGATIVE.md warm 015118903
  actual empty grid, ordinary cold 015213670 absent through t1801.
  NATIVE-EMPTY-COLD-BOOTSTRAP-PASS.md cold 015912335 exact sealed
  empty state, 30 ticks physical/native aliases absent, separately
  authorized one-time TownWork reconstruction t45, grid valid t60.
  This confirms empty bootstrap only. Nothing here reconstructs a grid,
  treats nonempty as empty or claims new output/cold cargo. A true
  nonempty native restore requires a separately approved exact state
  restorer on genuine existing lot, adjacent saved/readback variant
  and quantity proof; cannot mint stock or use ordinary initialized
  empty grid as substitute.

## Tests

dotnet run --project Audit.csproj -p:SdkDir=D:/Kenshi-LEB-Test/client/0.52.0 -m:1

36 actual installed-sdk detached checks passed. Actual TownBuilding,
MachineRegistry, MachineData, Inventory, BuildSite, Fixture, StealSource,
native SaveZone/SaveInventory, SavedKit used. The test only uses the
internal MachineRegistry.Add via reflection for detached setup; the
resolver uses no reflection or constructor. Native read-only world
adapter compiles against exact .52 SDK but has not been run against live
game. Actual whole slot save hash must be supplied by independently sealed
runner, not by this test. Synthetic inventory row is a detached parser
test, not a game item or cargo. Negative controls: no permit; stale
generation/ownership; missing/unregistered/duplicate/alias; actual
physical capacity and wrong SKU/type; incorrect save zone/record/owner,
wrong tree seal or lineage; same-generation cold; explicit empty-state,
nonempty or malformed/duplicate disk rows. Existing ordinary cold
negative remains valid.
