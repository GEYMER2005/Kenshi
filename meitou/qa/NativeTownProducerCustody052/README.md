# Native authored town row 92 → 93 custody witness (.52, QA only)

This observer never orders, seeds, pays, opens doors, assigns identity/jobs, materializes a machine, reads saved worlds or writes game state. ProductionSystem.TownWorkOf is read-only lookup. Nothing mounted or packaged while authoring. Build with the installed D .52 assemblies and run the pure test executable:

    dotnet build meitou/qa/NativeTownProducerCustody052/LebNativeTownProducerCustody052.csproj -c Release -p:MeitouClientDirectory=D:/Kenshi-LEB-Test/client/0.52.0
    dotnet run --project meitou/qa/NativeTownProducerCustody052/Tests/EvidenceTests.csproj -c Release

If separately approved later, stage the only code mod LEBTownProducerCustody052QA (API v11 / .52, LivingEconomyBridge.Qa.TownCustody.NativeTownProducerCustody052, LebNativeTownProducerCustody052.dll) in virgin D:/Kenshi-LEB-Test/TownCustody052-Run-yyyyMMdd-HHmmssfff, exact canonical D copies/junctions as in flour QA, empty fresh run. Process environment: paired KENSHI_PATH/MEITOU_DATA_DIR, LEB052_TOWN_CUSTODY_OPT=OBSERVE-NATIVE-92-93-ONLY, exact ..._TOWN (placed city instance), ..._OWNER (faction record), ..._SOURCE and ..._TARGET (two full authored placement keys). No default destination or work actor. A later authorized operator may move only the player observer to load the city; the module never requests that movement or any other.

## Candidates in rank order

1. Producer→producer via native workplace goal 189: target type and SKU inferred from exact live authored source output and distinct target recipe. Eyesocket 158-rebirth-INGAME / 964-gamedata.base, rebirth record name Eyesocket, native faction 1084-gamedata.base. Candidate Well III 43.29:2175-Newwworld-INGAME / 1924-gamedata.base (functionality 1926-gamedata.base) to Cactus Farm XL 43.29:2299-rebirth-INGAME / 40546-small_changes_otto.mod (functionality 43315-rebirth.mod), raw static XZ approximately (51113,-10385) and (51452,-10729). Other native wells/farms are present; exact ownership/actual recipe/selected worker must be observed; nearest town is not proof. Some residents are slaver/shop templates, no adult free production runner has been identified. Module refuses enslaved or imprisoned participants rather than infer staffing. No wheat farm was located beside the three authored Eyesocket grain silos; this water/farm candidate is not flour evidence.
2. Native TownDuty storage/loose fetch: another read-only witness only, not implemented in the narrower observer. Core FillSources.Find walks input order, loose then usable ranked storage then eligible producing workplace. TownDutySystem.Duties is read-only and yields native Member, Kind=Fetch, actual donor Target or loose Item, planned Record. A store's actual StepFetch→TakeAt→FillDemand.TakeStored takes its first town-needed SKU without passing duty.Record as only; planned SKU does not prove individual receipt or exact destination. Unless a unique physically observed authorized stock row and unconfounded carrier→target chain exist, record dispatch only. Public storage filter does not bind producer fallback. This path does not buy goods.

## Proof limits

AiSystem.Planning row94 and AiSystem.Machines.WorkAtMachine are native: AiMind.Step + exact CollectFrom is row92 and exact FillTo is 93; ProductionSystem.TownWorkers applies physical output and input math at actual workplaces. Observer requires a distinct pre-pickup observation of the uniquely chosen existing nonplayer same-town adult worker with no matching stock at source; equal output decrement/carried increment with row92; intermediate physical same-variant custody and continuous measured movement; exact row93/contact and input increment equal matching carrier decrease. Source must remain stable in transit, other visible matching carrier stock/target work and same-SKU sale receipts must not confound, player wallet and target output must not change. No purchase/cold durability/paid delivery proved. Native source and machine input counters store no object-lot ID: a positive proves a conservative individual SKU/unit movement witness, not object-level provenance at a producer output counter. Same-tick effects, lack of a separate carried sample, or lack of public exact live step visibility are bounded nonproof (not absence of game behavior). Crop water may use partial input level; this v1 refuses nonzero levels rather than infer conservation across consumption.

Pinned primary source: src/Meitou.Simulation/Ai/AiSystem.Planning.cs, Ai/AiSystem.Machines.cs, Production/ProductionSystem.TownWork.cs, Production/FillSources.cs, Production/FillDemand.cs, Kidnap/TownDutySystem.cs.

## Fixed D-only Eyesocket runtime harness (not executed during authoring)

Built package: D:/Kenshi-LEB-Test/TownCustody052-Package-20261228-064242103/LEBTownProducerCustody052QA. Complete hashes are beside the mod in FINGERPRINTS.json and fixed in Run-Isolated.ps1. The validated source packages are immutable. PrepareOnly stages a brand-new shell, exact mod and clean profile, then returns before asking the current Windows session-wide D lease or invoking the client.

    ./meitou/qa/NativeTownProducerCustody052/Run-Isolated.ps1 -Package 'D:/Kenshi-LEB-Test/TownCustody052-Package-20261228-064242103/LEBTownProducerCustody052QA' -PrepareOnly

A later exclusive live run requires LaunchApproved plus explicitly PlaceObserver; omit PrepareOnly. It uses the common Shared052 D lease, verifies no current D lab client/port ownership collision, exact PID+single loaded mod, and records the exact owned child only for cleanup. The single allowed placement is the test player's initial debug position (52075,-9675), not NPC movement evidence. Static audit puts it at least 243 native units from the closest authored defensive wall/ramp marker; this is a candidate, not an asserted native surface. Before placement the sole selected native Empire starter generation must be witnessed; afterward require exact same player identity near the fixed candidate, loaded strict walkable outdoor terrain surface and no combat. No retry or alternative. Once placed the actor stays put; no movement orders or camera overrides, native stock/job commands, saves, trades or user files. Only ordinary engine steps at speed 0, not time jumps, so NPC time/day schedule advances natively. MaxTicks defaults to 36000 (options 18000/36000/81000) and wall time to 12 minutes (3–18), plus finite boot and placement windows.

CENSUS reads naturally existing native adult and captive counts and exact public row92/93/machine IDs/counters separately from fulfillment. A town-owner roster alone is not actor/work authority. Absence of witnesses in the bounded window is a nonconfirmation. VIEWER/CENSUS may finish without DELIVERED; only the full multi-sample observer proof applies to water custody. No reconstructed missing stock, native shopping or flour claim.

Offline runner mock retained actual argument gates and D immutable package/exe hashes and intercepted process creation before OS call, replacing only physical staging, loopback query and shared lease. It also checked second placement and stock command refusal:

    ./meitou/qa/NativeTownProducerCustody052/Tests/Offline-Runner.ps1 -Source ./meitou/qa/NativeTownProducerCustody052/Run-Isolated.ps1

### Distinct no-placement camera-only stream diagnostic

063856262 transported only the test player to the exact candidate XZ but its aggregate viewer surface flag stayed false. Neither requested-only streaming nor unwalkability was determined. This new startup is deliberately not another landing attempt:

    ./meitou/qa/NativeTownProducerCustody052/Run-Isolated.ps1 -Package 'D:/Kenshi-LEB-Test/TownCustody052-Package-20261228-064242103/LEBTownProducerCustody052QA' -PrepareOnly -CameraOnly

For separately authorized live testing after the shared D slot is free, replace PrepareOnly with LaunchApproved and keep CameraOnly; never add PlaceObserver. The command gate rejects placement and any NPC order. One camera focus to the geometry candidate only, ordinary speed 1 with ~1.5 s wall-paced polling for no more than 90 s, then speed 0. Track the unchanged same sole native player at the vanilla start. Observer STREAM reports zone 43.29 requested, active, loaded, awaits mesh, strict exterior floored polygon near query, exact town and owner, authored site record and present machines separately. Independently validate a loaded kept polygon via navnear and exact town id via native town lookup when available. No navmesh or 2D snap is not evidence that the site is unwalkable; positive STREAM geometry is not a valid player landing, NPC spawn, native farming or custody. No runtime was launched during authoring.

### Optional generic live candidate inventory

In a separately authorized already loaded isolated D city, set
LEB052_TOWN_CUSTODY_PREQUALIFY=1 with the usual OPT, TOWN and OWNER.
SOURCE/TARGET are omitted in this mode; CAMERA_ONLY is mutually exclusive.
No present authored city is assumed prequalified. PREQUALIFY observations
never seed, assign, order or mutate. A candidate needs the one same-town
native free adult Civilian physically operating at its native WorkOperate
and matching WorkPost/WorkBuilding, exact same owner, nonshop, real FillOrder,
positive matching native donor with supported function, and exterior active
floored endpoints with complete native paths both directions. Existing exact
custody guards are bypassed only to report this independent discovery census;
all pickup/arrival/delivery flags are always false. A future witnessed unique
pair must be passed to a separate ordinary exact custody run. Ambiguous
carrier/donor identities emit no selection, and caps fail closed.

### Distinct Holy Farm authored-start inventory

`-HolyPrequalify` is an exclusive startup (no NativeStart, CameraOnly or
PlaceObserver flags alongside it). In a D-only isolated package, the native
NewGameStartoff clone of Holy Nation Citizen is namespaced separately and
uses a fixed initial world generation point (-36360,-30060). Holy Farm
record 18024-Newwworld.mod has multiple authored placements, so the shared
record alone would not bind the intended site. No actor moves after boot.
Only the historic authored layout and no mutation command allowlist apply;
first real floor/selected actor/position verification can still refuse.

Exact static comparison: placed Holy Farm 7-Newwworld-INGAME, faction
1083-gamedata.base, Well 24.25:2948-Newwworld-INGAME (model 1921-gamedata.base,
functionality 1926-gamedata.base) produces Water 1914-gamedata.base. Local
staffed wheat family 2742/2745/2748 uses functionality 1912-gamedata.base
with a native water input. The older live harvested wheat/worker witness is
independent, not proof this donor will have stock or that water moves.

    ./meitou/qa/NativeTownProducerCustody052/Run-Isolated.ps1 -Package 'D:/Kenshi-LEB-Test/TownCustody052-Package-20261229-003511390/LEBTownProducerCustody052QA' -HolyPrequalify -PrepareOnly

A separately approved run may replace PrepareOnly with LaunchApproved.
Report only PREQUALIFY evidence, never pickup/arrival/delivery. NativeStart
authoring mode --holy-prequalify verifies the clone and unchanged base
layout offline by round-tripping FCS, no client.

### Optional bounded Holy water-state diagnostic

Use -HolyExactCustody -HolyWaterState with the separately pinned package
D:/Kenshi-LEB-Test/TownCustody052-Package-20261229-035530824/LEBTownProducerCustody052QA.
Select PrepareOnly or explicitly LaunchApproved. The prior exact package
and all default modes remain unchanged; cross-loading either package fails.
The diagnostic emits WATER_STATE and keeps custody evidence unchanged.
Prior natural drying at t36150 left .719 level and needs approximately
14.4 more game hours of uninterrupted dry conditions; no such interval
was proven. This diagnostic refuses the 81000 cap and is not delivery.

### Optional dry material prequalification (source/SDK verification only)

On a separately approved isolated D QA host using a newly built probe (not an old pinned runner/package), set `LEB052_TOWN_CUSTODY_PREQUALIFY=1` and `LEB052_TOWN_CUSTODY_DRY_MATERIAL=1` before launch. The existing `OPT=OBSERVE-NATIVE-92-93-ONLY`, exact verified `TOWN`/`OWNER` and physical D fingerprint constraints still apply. Leave `SOURCE`, `TARGET`, `CAMERA_ONLY` and `HOLY_EXACT` unset. Those scope inputs are supplied by the host, not compiled candidate IDs. This adds no launcher opt-in to a previously pinned package and does not change any supported existing mode.

The `DRY_PREQUALIFY` observation scans real enrolled workers at their actual native posts and already loaded same-owner authored non-shop machines. It rejects duplicate authored aliases before filtering, bank/warehouse/storage and weather-fed farms/collectors/water-extraction endpoints, fractional or stray units in the demanded slot, ambiguous native input mappings, mismatched capacity, and destinations with blocked/full output. It retains native FillSources function/type compatibility, real FillOrder, exact local exterior contact plus complete bidirectional loaded paths and existing civilian safety/ownership predicates. A separate `DRY_REPEAT` marker means the same uniquely qualified actor/target/donor/SKU was seen on the immediately preceding bounded census, not persistent identity across saves. It does not claim that no other native source exists, that the AI picked this route, that permission to transfer has been granted, or that pickup, delivery, production or persistence occurred. This first dry scope deliberately excludes some legitimate production classes/geometry rather than infer them; it does not classify materials by name or ID. No client runtime has been launched for this change.

### Pinned first dry scout: Stone Camp (prequalification only)

Use the explicit `-DryStonePrequalify` runner mode and pinned package:
```powershell
.\Run-Isolated.ps1 -DryStonePrequalify -PrepareOnly -Package 'D:\Kenshi-LEB-Test\TownCustody052-Package-20261229-040437453\LEBTownProducerCustody052QA'
```
Only the root QA operator may substitute `-LaunchApproved` for `-PrepareOnly`. The QA start is a one-record offline clone of Empire Citizen, bound by vanilla FCS to the unique Stone Camp town `187-rebirth-INGAME` / `1785-gamedata.base`; no force-position field, no placement/camera commands after startup, no commerce, no stock manipulation, no save. The offline FCS readback verified unchanged vanilla town/building placements and unchanged original start. No free civilian, native spawn safety, live same-owner endpoint, or qualified pair is assumed from this data. No launch or runtime result was performed for this package.

The D-only child uses Idle priority/two CPUs, allows up to 360s for boot, and observes up to 18,000 native ticks (also wall-bounded) or until the first repeated unambiguous tuple. The runner requires an observed sole stationary QA player near the authored town, exact native observer markers, zero save slots and clean exit before emitting `DRY-OBSERVATION.json`. Even a positive repeat is prequalification, not authority to command or evidence of custody.

`DRY_GATES` (new diagnostic build only) separates the first actor rejection from machine-side observations made independently of actors: live exact native post and contact; loaded unique aliases; canonical same-town squad; dry real FillOrder slots with integer room; positive verified-size donor piles; and compatible in-range potential endpoint pairs. These marginals do not establish joint eligibility or native pickup. The existing pinned Stone Camp package does not emit this marker and is not changed.

Historical control `040548149` ended cleanly at t18151 with 13 observations and no repeatable candidate. Independent existing native console replies showed Stone Processor III `42.13:370-Newwworld-INGAME` unstaffed on all 61 replies; nearby Stone Mine IV `42.13:366-Newwworld-INGAME` showed two operators on 59 replies, one on one, and zero on one. Those replies do not identify their labor status or attest stock. Authored candidate towns with an existing vanilla dry recipe pair did not show an explicit free production roster: Stone Camp, South Stone Camp and Port North use work-camp security/shop/cage templates, and Rebirth's explicit groups are guard/clerical/shop/storage. Do not retry these as though an eligible free processor were already attested. Next decisive QA input is a separately scoped native-authored dry depot/worksite under its own isolated QA town authority: actual zero-loaded-input Quarry to Stone Processor, two independent authenticated civilian roles, begin by observing native quarry stock and the processor post, never supply invented goods or borrow an occupied/coercive workplace. Until an engine-authored workflow manifests both roles, report a fixture gap rather than a runtime transfer bug.

### Native dry workshop bootstrap: supported pieces and exact blocker

Offline proof command (reads physically separate vanilla D lab, writes no game data):
```powershell
dotnet run --project NativeStart -c Release -p:MeitouClientDirectory=D:\Kenshi-LEB-Test\client\0.52.0 -- --audit-dry-fixture
```
Native FCS `WorldLevelData.Load` and `MachineData.From` resolve Quarry `2073-gamedata.base` / mine functionality `1517-gamedata.base`; Raw Stone `1515-gamedata.base` to Building Material `580-gamedata.base`; the original Stone Camp target `1904-gamedata.base` needs 15 power. For private fixture geometry choose unpowered Manual Stone Processor `1863-gamedata.base` / same `1516-gamedata.base` functionality. The source reference for an authored non-coercive civilian workshop role is Holy Farmer `43929-rebirth.mod`, native Civilian (4), squad `43928-rebirth.mod`, package `42198-rebirth.mod`, no slave/prisoner links. It is an example of a native work package, not an available licensed worker for another town or a refinery assignment to copy blindly.

There is no independently verified native FCS link for a residential civilian cohort to a particular operating refinery. `AiSystem.WorkplacesFor` and `PickWork` choose the native real-work list for goal 189; `RealWork` accepts a no-input mine but excludes a dry empty refinery even with correct power. The assigned-work path still calls `WorksAt` and `RealWork`, and the only native `Squad.AssignedWork` writers located are explicit `SquadAutonomy` and its own save reader. Neither an assignment label nor goal 190 pretend is proof.

Smallest next **mod-owned** entry is an explicitly scoped authored voluntary workshop role with its own `IChooserOwner` / `IModGoal` type and exact serial `TaskStart.Walk(..., TaskSource.Goal)` route, revalidating loaded same-owner exact workplaces, actual extant donor output and a real target FillOrder. Use `AiSystem.HoldWorkSlot` only for an acknowledged matching live contract; release on End and never reconstruct a lot on load. The public `TakeFromMachine` / `PutInMachine` command scope is player only (`ProductionSystem.Near` requires `IsPlayer:true`); the native town `AiMind.CollectFrom/FillTo` values are derived transient worker columns, and `TownWorkers.TakeOutput` chooses a town-wide lot without a scoped native receipt. Do not impersonate a player, patch private methods, repurpose security/slave AI, or write raw counts.

The detached `DryWorkshopPlan` accepts only one unambiguous exact role/source/target/SKU/recipe lot, planning a real approach, one acknowledged native pickup, physical carried travel and one acknowledged native deposit. The evidence adapter must provide exact action/actor/site/lot-correlated receipts, inspect whose native inventory holds the original legal items, and fail closed on all interruptions; an uncertain lot is never retried, refunded, regenerated, or reallocated. Strict independent integer conservation remains required; if native production can consume in the deposit boundary, the separate authoritative consumption witness must be added before enabling side effects. Earliest enabling prerequisite is a supported typed native **NPC** take/put transaction (or engine-supported claimed exact worker contract) with exact lot/permission/receipt and atomic inventory precondition; then run a paired disabled/active virgin private D workshop with truly empty machine, output first produced by the engine (not stamped), and a separate output witness. No action integration or fixture is published because that prerequisite is not verified.

### NPC transaction API cut (Meitou 0.52, no action mount)

The public APIs cannot form a safe machine-to-NPC leg with rollback. `Inventory.HasRoomFor` is a one-unit dry run; `Inventory.Add` may top up/place part of a lot and return false; `InventoryCommands.MoveUnits/MoveInto` return units moved for inventory grids, not a transaction covering a town machine. `InventoryCommands.Transfer` only targets inventory grids, whereas `OutputSlot.Count` is a virtual record count and `InputSlot.Count/Level` are recipe state, not item grids. Reassembling these by decrementing a machine count and creating/adding an item or by undoing counts afterward would skip native guards and native change side effects (stack merges, marks, container/item identity, machine status/version, observers). No such fallback is implemented.

`ProductionSystem.Take/Put` is player-scoped at `Near`; `TownWorkers` drives native NPC pickup/fill only from exact current task/at-work conditions. Its `TakeOutput` can move a partial town-demand lot (one unit per native iteration), not an exact caller-requested lot; `FillInputs` scans all matching backpack/main rows and every eligible recipe input without a token/lot acknowledgement. Neither supports caller-owned rollback. `IGoodsTakenObserver` is evidence for its native paths, not authority to execute and not a receipt for TownWorkers' stock changes.

The minimal missing native API is an exact **serial, nonplayer** take/put pair (one invocation per endpoint, not an atomic trip) using the same canonical ordinary unit semantics as native machine slots, refusing without observable writes. Inputs must identify an authenticated QA town authority/owner, worker and unchanged duty, exact unique source/target and input slot, actual loaded native in-contact reach, expected source and target revisions, exact native recipe record, a conservative plain non-stolen variant and exact integer lot; put consumes the exact carried token(s) obtained by the matching take. Engine-side reserve/recheck all placements, stack capacity, destination room, and token provenance, then commit the one endpoint plus carrier changes atomically at a serial fence, or return refusal with no version/stock/inventory/observer side effects. Ack must bind a fresh request id, actor, ends, variant, slot and exact moved count. A refusal with a net-zero count but any unrelated digest drift is not proof of no mutation. A software receipt alone is not proof: before/after need independent same-fence snapshots covering all relevant writes, including storage, status/progress/version and conservation, without a tick or concurrent operation in the middle. If native slot semantics cannot retain a variant, restrict to native canonical plain fungible units or refuse. No branch enables execution until that API and physical route interruption behavior are independently verified.

`DryNativeReceipt` is deliberately a detached verifier: exact take and put, unchanged refusal, wrong request/variant/cut/count, wrong owner/worker/contact, hidden side effects and partial settlement. It never writes, repairs, retries or admits a game-side operation.

### Runnable isolated SDK stub (not an engine patch)

`NativeUnitStub` is a console test target built against the actual 0.52 `Meitou.Simulation` binary. It cannot register with any world and does not run/load the game. It uses actual `Inventory.Copy`, `Inventory.HasRoomFor`, `Inventory.AddTo` and `InputSlot.FillRoom` on detached synthetic records. `TryTransferUnit` publishes exactly one private ownership aggregate after all checks under a lock, or leaves the old aggregate untouched; it never attempts rollback. It models one dedicated unmerged ordinary unit, exact two endpoints, same authored authorization binding by value, expected revision, once-per-step valid native-contact fence (supplied test fact), explicit reason codes, and unchanged snapshots on refusals. It does not derive actual contact/authority, support backpacks or trade variants, or make the shipped engine's mutable objects atomic. Verify power, native startup routes, and custody independently later.

```powershell
dotnet run --project NativeUnitStub -c Release -p:MeitouClientDirectory=D:\Kenshi-LEB-Test\client\0.52.0
```

Unlike the stub, live `CharacterCold.Inventory` is independently held by the engine (and may be the source of other item/container/receipt references); `Machine.Inputs` and `OutputSlot` are separate mutable objects. A swap of an inventory copy plus two count assignments is therefore not a transaction and can break reference lineage or callback order. The shipped public SDK also does not expose `ItemInstance.Buyback`; public field fingerprints alone cannot authenticate a bare universal live variant. The native extension belongs inside the engine's serial production phase: compute a detached **delta** (slot count/status, exact carrier insert/remove and reference, machine/inventory version and one receipt); require a bounded unmerged lot, fresh nonce, unchanged native owner and catalog state and one in-contact authorized role; preflight every condition including identity-sensitive variants before any edit; ensure either a no-fail write phase under the phase's ownership or one engine-owned aggregate publish. Existing vanilla entry points remain unchanged. No implementation here applies this delta to a world.
