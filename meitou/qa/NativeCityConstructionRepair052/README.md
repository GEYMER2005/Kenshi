# M19 — native city construction, repair, and cold continuation (Meitou 0.52 detached SDK)

**Construction + warm repair + consumed-material native cold resume proven in detached synthetic SDK. First output from repaired/new NPC runtime factory NOT proven; stock engine intentionally does not auto-register that type of machine.** This is a private synthetic canary, not a released game mod or real-map certification.

## Reproduce

From the cloud project root:
```sh
sdk="$PWD/offline-052/sdk/Meitou-0.52.0-linux-x64"
DOTNET_CLI_HOME="$PWD/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1 \
 workshop-fixture-check/runtime/sdk11/dotnet run \
 --project native-city-construction-repair052/Canary.csproj --disable-build-servers \
 -p:UseSharedCompilation=false -p:MeitouSdk="$sdk" -- \
 /tmp/native-city-warm-$(date +%s%N).mod
DOTNET_CLI_HOME="$PWD/.dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1 \
 workshop-fixture-check/runtime/sdk11/dotnet run \
 --project native-city-construction-repair052/Canary.csproj --disable-build-servers \
 -p:UseSharedCompilation=false -p:MeitouSdk="$sdk" -- \
 /tmp/native-city-cold-$(date +%s%N).mod /tmp/native-city-save-$(date +%s%N)
```
Only detached SDK and private authored FCS fixture, no real game process, user saves, proprietary assets, Git, or write to existing sources. Warm tests use a registered synthetic flat open-ground zone. The cold continuation uses actual native PopulationSystem, SaveCapture, disk SaveGame.Write/Load, SaveLoader, native focus and actual native actor reconstitution.

## Native warm construction

Initial source is native registered TownWork with zero input/stock, genuine authored native FCS row189 AutoLabouringMines actor, no AI mind/work post/order/job seeded. Native chooser and native movement set actual role/post t2, operate t185, first output t195 (183 actual miner movement frames in warm). No part is preseeded or manually synthesized. The original source hook uses stock native **ConstructionSystem.TakeFrom**, bound by a typed private SDK method delegate, after exact nonplayer civilian chooser-selected authored owned FCS role, ownership, one remaining part, native source registry identity, actor stationary at source and dry bidirectional path preflight. It is a scoped mod role calling the native inventory/stock primitive, not a claim that the stock engineer finder autonomously sees raw level TownWork output. The canary itself never writes a stock count or directly adds a part. Native primitive real output1→0, one actual unit in physical inventory, exact native EngineerWork selects named city-owned target, native ConstructionSystem Build handler owns movement/delivery/progress; no manual orders/jobs and no work post. Native BuildingMaterial item-use observer yields one exact part at exact site. Completion t2314, 330 actual engineer movement frames, progress1/target1, complete true, no remaining cargo. Foreign and same-faction paused adjacent sites unchanged.

Negative arms no producer, foreign target, paused target, blocked native surface; zero pickup/movement/material/progress. All path polyline segments are independently sampled dry; narrow water barrier had admitted optimistic OpenGround route in an initial probe (aborted), so the final broad barrier and sampled dry path are explicit. Scope loss stops only the exact owned held task, never another order.

## Native warm repair

Existing authored city-owned enterprise is initialized as a completed but damaged native BuildSite with 0.4/1 progress and all original construction materials delivered (a synthetic fixture baseline, **not an observed damage attack or damage API event**). Exact selected engineer walks and invokes the same native Build handler. Native complete-building repair takes no new material by design; confirmed progress0.4→1 at t1313 with 330 actual movement frames, no pickup/material event, native goal ended, other sites/purses unchanged. Foreign/paused damaged controls remain at 0.4. No automatic server maintenance enabled.

## Native disk cold continuation

The separate cold run mounts actual PopulationSystem. Same native autonomous stock miner and exact native build path, real one-part receipt then naturally reached partial progress0.2505557/1 with delivered1, actor cargo0. SaveCapture creates real native disk checkpoint with exact stable lasting identity. Native SaveLoader + PopulationSystem load actor cd48f4f200000001 (same record/template/faction/purse) and exact city-owned BuildSite ID, owner, static town, material1, progress0.2505557 in fresh World. After seal/receipt checks in the detached canary, fresh role is selected, native completion at cold t1383 without new pickup or material event, both adjacent sites unchanged; disk unchanged. No old task/path is resurrected. Native tree SHA-256 `5B098A10D0A6621AE4815E37349C628917B23BE63DABB93DC30B3B974F8A1C33` from the sealed run. This is native cold persistence and no double spending; the canary grants resume based on its same-process verified prefix and hash, **not** a production signed persistent mod-side receipt or replay ledger. Before release, bind resume capability to stored native save/role/actor/site and reject replay, altered owner, missing/wrong receipt across external process save lifecycle.

## Engine authority / unsupported factory seam

* `Meitou.Simulation/Construction/ConstructionSystem.cs:2742-2816`: stock engineer raw material finder accepts native registered BuildSite-owned machine output, not detached level `townwork:` machines; it requires `world.Buildings.Find(m.Site)`. The canary's exact typed native `TakeFrom` delegate is intentionally scoped to the real lawful native TownWork source, one owed unit, exact stationary native contact and chosen role. It uses engine's own stock/inventory primitive (`2982-3004`), not fake count or recipe-specific resource injection; a public upstream authority endpoint would be preferable for release.
* `Production/ProductionSystem.cs:398-407,447-450`: NPC `TownBuilt` runtime goods machine not automatically registered except generators/batteries/noninventory consumers; engine explicitly excludes goods-opening NPC runtime machines for theft/ownership authority. Both completed and repaired goods-producing expansion site have no native machine; observed native first output is **not** claimed. Neither directly creating a machine, forcing native WorkOperate nor pretending level TownWork is the same runtime site is acceptable.
* `Construction/ConstructionSystem.cs:2366-2367,2400-2417`: stock complete damaged repair clamps progress and uses no materials; normal construction calls Finish and switches an existing machine on. `:3116-3120` only clears broken flag on machine registered under exact BuildSite ID.
* `Saving/BuildingSave.cs:317-325`: completed sites are loaded as progress target; cold unfinished construction progress/material is preserved (tested), but a cold partially damaged complete site cannot be presumed to retain damage. Warm repair and cold construction are separate evidence.
* `Locks/FixtureRegistry.Ruins.cs:109-162` uses separate level town condition/ruin API; `Construction/InfrastructureMaintenance.cs:225-260` is server timer maintenance, not actual engineer repair. Neither is used to fake production or repair.

Next gate: supported native city expansion goods/inventory/workplace ownership and theft registry, real map/native approach points/zone unload, cold grant/replay/owner negatives and exact post-repair production (actual native machine available, chooser-selected worker and native output). Keep incomplete items labeled partial. No release claim.
