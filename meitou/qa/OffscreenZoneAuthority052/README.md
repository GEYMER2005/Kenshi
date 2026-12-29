# T08: native remote-active production authority, .52

## Verified scope and result

The installed isolated test SDK assembly, `Meitou.Simulation.dll` SHA256
`3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4`,
was inspected by the executable PE metadata test (never load or execute it).
26 member visibility checks passed. Run `dotnet run --project Audit.csproj -- <exact DLL>`.
No game, profile, stock, focus or clock was modified.

Neither existing public native API nor current mod API supplies an independent
production-zone request. Source evidence below is from the isolated archived
.52 native source; the metadata audit corroborates the exact installed ABI.

## Native responsibility boundaries

* Population/PopulationSystem.cs:1134 RefreshLoaded asks camera block, seat blocks,
  player boxes and town coverage; expires private _loadedUntil; computes Ready
  (collision + ZoneGate) and calls Buildings.HoldZones on the requested set.
  Ask (1293) is private, not an exposed engine service.
* 1263 AskTownZones expands loaded town coverage and propagates the largest
  existing expiry, not a new independent request; 1756 AskCoverage expands
  from its already-requested town zone. TownZones (PopulationHomeless.cs:1327)
  only returns authored geographic zones. Holding a town (2034) only removes
  override checks. Holding a platoon (PopulationRoaming.cs:2235/2252) is not
  requesting a zone, applies only to unloaded stand-in behavior of mod-owned
  roaming platoons, and refuses pinned town platoons.
* 1305 RefreshZones publishes the request then loads/unloads sites and steps
  wild sites, with native coverage/grace. 1439 PublishZones assigns
  World.RequestedZones = native _active and ActiveZones = LoadedZones; all
  collections published by population are ephemeral per tick. The public World
  setters (World.cs:1397-1409) aren't zone requests. Inserting a zone would
  bypass collision/navigation readiness and town and character lifecycle.
* 1457 StepZones (internal) only refreshes zone streaming during loading pause,
  not time, NPCs or production. ZoneGate (1493) answers readiness of a zone
  already requested; it can't create a request and returning true bypasses
  host navmesh safety. Native focus is an actual seat view (Inputs 455,
  CameraToLoad 1428); solo camera asks a 3x3 block, and existing player boxes
  and town coverage remain; it is not an independent selective lease.
* Production/ProductionSystem.cs:1760 native SlowWorld calls TownMachines,
  TownWorkers, machine/operator and power steps once in ordinary world tick
  order. TownWork.cs:447 requires registered fixtures for actual native
  machines. TownWork.cs:728 native TownWorkers requires actual living
  operator, native work intent, actual AtTownWork, exact owner machine,
  native Live and power. Offscreen resident schedules merely re-place
  residents when a town becomes loaded after hours (PopulationData.cs:1634).
* ProductionSystem.cs:2430 Live allows global UnloadedProduction or native
  active zone. Crucially 1993 WateredFarAway makes nonplayer farms outside the
  active zones grow as if watered when the global setting is enabled; 1981
  vanilla catch-up also ignores water for NPC farms. Neither does actual
  resident work. SettingsLink.cs:164 assigns this global preference to
  the native production system. Do not silently set it for LEB or use
  catch-up/counted growth as proof of physical goods.

## Historical evidence and the smallest honest next test

09fd385 / HolyFarmProspectiveLive records real loaded/native harvest 0 -> 14,
actual free same-owner operators in increments 1..13, natural rain. This is
not an offscreen staffed yield. The historical fully absent lane witnessed
stock persistence, not new output; old remote focus trials did not witness
new harvest in dry ecology. NativeHolyFarm052/FocusRelay.cs uses exact
operator-confirmed one-time native FocusCommand and return for the QA seat;
a remote-active case is not fully absent, and it changes camera and requests
a block rather than the single production zone. NativeOffscreenLoom052 warm
fixture builds machines and explicitly stages three hemp, then tests
unattended consumption in a fully absent native zone with the global option.
Even if eventually positive, this is a distinct mechanism, neither natural
NPC harvest nor proven delivery.

Only an engine-supported independent lease can satisfy the selective
remote-active requirement. Proposed native extension (not implemented,
not a new release mod): serial population owner accepts default-off scoped
lease proposals before RefreshLoaded's AskTownZones and expiry. Validate
same world/session, existing stable exact authored town/site/building/owner,
actual current recipe and authorized managed capacity, finite zone in grid,
bounded expiry and native complete town coverage; reject ambiguity, override
or destruction, stale generation and non-native scope. One bounded lease,
no overlapping zones counted twice, renew only while scope and eligibility
remain exact. No camera, player or NPC movements; no fixture creation,
machine writer, inventory changes, forced weather or tick advancement.
Use native Ask/Ready/HoldZones/PublishZones/RefreshZones and native one
clock; allow normal town coverage activation, not isolate a single NPC
machine from its native dependencies. On release allow vanilla linger and
actual unload; no manually removing zones another source still needs.

Required offline tests for any future engine hook: default-off makes no
requests; exact eligible scope produces native requests only for required
coverage, deduplicates overlaps and rejects over-budget coverage; expiry,
owner/recipe override and invalid site reject; native camera requests
untouched; collision/mesh denied remains pending and never active; no
duplicate production steps; never unconditionally retain unowned/foreign
sites. No safe channel in installed .52 to wire this hook without modifying
the engine, so no fictitious "scheduler" is exposed or mounted.

Required real isolated proof after an audited supported extension: exact
actual site initially loaded/stock zero, lawful same owner and live native
worker package, native unforced weather/water/power and correct input
baseline; stationary distant player and unrelated camera, target-only
native request/ready/active through the bounded lease and dependence
coverage; native site, worker identity, actual WorkOperate/AtTownWork and
adjacent physical output increase, no external receipts or generated goods;
native release/linger/unload, preserve actual output on separate cold
read-only check. Explicitly label result remote-active, not fully unloaded.
If native dry/idle or no native output, record bounded negative instead
of simulating output or raising global settings. Compare independent
unleased scene and identical untouched native dependency state.
