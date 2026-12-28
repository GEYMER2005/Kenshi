# NativeOrderPrep052: one-shot staging only

An explicitly armed, QA-only fresh-world fixture for the existing
NativeOrderCold052 driver. It does NOT run the order or create goods or cats.
Launch it only in a dedicated game copy with a brand-new isolated profile.

* Build with .NET 11: dotnet build NativeOrderPrep052.csproj -c Release
  -p:MeitouClientDirectory=<0.52.0>. Install only the compiled DLL and
  meitou.json, with an empty LebOrderPrepQa052.mod marker, under a new
  LebOrderPrepQa052 directory in the copied game's mods area. Enable only
  that module in an isolated --mods-cfg file.
* Create a direct LocalAppData child Kenshi-OrderCold052-Run-<unique> with
  non-reparse profile subdirectory. Set MEITOU_DATA_DIR to it and set
  LEB052_ORDER_PREP=fixture-setup-conserved. The exact slot
  profile\save\Bridge-QA-OrderCold052 must not yet exist.
* Start a fresh vanilla Sho-Battai world (the Citizen of the Empire start in
  the Russian client previously produced the expected town). Select the real
  player actor. The probe verifies the exact native town 155-rebirth-INGAME and
  refuses reload, other towns, nonlocal player, multiplayer, or explicit
  per-player vendor cats. Advance from tick 180; the scan is bounded to 12
  visits every 300 ticks, 12 shops, 16 grids per supplier, 32 lots per grid,
  32 distinct compatible-item queries and a porter slot below 4096.
* The probe chooses two different stationary same-faction native shops,
  requiring exact owner and uniquely registered countertop per Terms.Site.
  The supplier must already own an ordinary uncharged passive lot and the
  target must have no unit of that SKU in either stock or attested physical
  shelf fixtures. The existing same-owner non-shop porter must be available,
  near clear outdoor terrain, able to fit the lot, and pass the same
  unguided-inventory item guard as native reservation. It places only one
  real town-owned storage via DebugPlacePlayerBuildings(TownOwned), confirms
  the resulting exact building, city, owner, storage, and contact, and then
  uses the native inventory operations to stage 2 extant units from the
  supplier. Postconditions require equal and opposite quantity changes,
  stock only at the new depot, zero target shelf and all three cash balances
  unchanged. Staging is explicitly not a legitimate purchase. No actor is
  spawned/moved. Native durable IDs are set only after those checks.
* Require exactly one LEB_ORDER_PREP052 STAGED, CONFIG, READY; FAIL or missing
  lines mean do not save. Save As (the only allowed persistent fixture
  action, performed separately by the operator/runner) to Bridge-QA-OrderCold052
  and exit cleanly. The staging plugin should never load in the measured run.
  Extract the CONFIG JSON tail verbatim to profile\order-cold-052.json.
  Decimal IDs are native u64 numbers; do not round them in JavaScript or a
  spreadsheet. Use the subsequent NativeOrderCold052 driver notes.
* Inspect the saved durable IDs/roles, target's zero shelf, depot units and
  current porter contact in the independent cold survey before claiming a
  runnable measured fixture. If native city storage evaporates on save/load,
  actors change, the window is not real, or the inventory is consumed, the
  fixture is not valid. Don't stage again into a previously changed copy.

Compiled with the supplied Meitou 0.52.0 assemblies. No game, GUI, fixture
placement, transfer, save, order, or cold verification was run in this
worktree. Limits are not a claim about all of Kenshi; clipboard logs are
local, and no binary/log/save is checked into source control.

### Courier and geometry diagnostics

Each summary now distinguishes squad, unique member, lot/courier and
geometry gates. Squad eligibility excludes shops, contracts and known
map campaign, held or QA-spawned groups. Members are enumerated by actual
owned squad membership (not just leaders) and require native adult civilian
behaviour or genuine idle, no work/order, no combat, no captivity, same-owner
active outdoor location and ordinary native capacity. Member counts are
per scan; lot/courier counts can repeat for different real lots or shops.
Geometry checks each eligible carrier position at most once per scan, with
24 bearings on eight close rings, an eight-unit walkable snap, active outdoors
and existing 40-unit building-centre clearance. Planned points allow only
54 units of three-dimensional contact and 15 vertical units; actual native
placement still must verify 55/18 and unchanged owner/town. A missing gate
is diagnosed; the probe does not transfer, spawn or move actors to bypass it.
