# Native Holy Farm observer for Meitou 0.52.0

A bounded QA-only observer. Does not create, hydrate, move, assign, feed,
irrigate, save, change weather or time, or mutate any engine inventory. No
client run or observed worker is claimed by this package build.

## Exact native candidate

Four base DB files only: gamedata.base, Newwworld.mod, Dialogue.mod,
rebirth.mod. Authored TownPlacement record: Holy Farm, 7-Newwworld-INGAME,
town record 18024-Newwworld.mod, Holy Nation 1083-gamedata.base, center XZ
(-36079.906,-30346.535). The three actual intact Wheat Farm S layout entries
are 24.25:2742-Newwworld-INGAME (-36209.316,-29984.549), 24.25:2745
(-36326.484,-29869.574), and 24.25:2748 (-36440.48,-29764.658), all with
suffix -Newwworld-INGAME. Model 40548-small_changes_otto.mod. The observer
admits only their exact native townwork: keys, reports nearby same-model
aliases separately, and does not access or credit them. Authored well
24.25:2948-Newwworld-INGAME, model 1921-gamedata.base, XZ
(-36031.113,-30444.201), exact same owner. No evidence yet that the well
outputs or water reaches the fields.

Native town residents, not faction guesses: local squad templates
43928-rebirth.mod (farm village barracks) and 43930-rebirth.mod (farm village
residential) reference Holy Farmer 43929-rebirth.mod (7–10 in squad links)
and AI package 42198-rebirth.mod (working mines and farms). Native leader
goal 5261-gamedata.base is task enum 189 AutoLabouringMines, available 0–24;
the separate 43932-rebirth.mod enum 190 is AutoLabouringMinesPretend and
does not qualify as work. Package inherits 14461-rebirth.mod's night
scheduling: leader sleep 23–08, first squad sleep 22–10, squad2 sleep
10–22. Aim to observe active non-player operators during local 08–20,
preferably 10–18; actual native behaviour, not the clock alone, qualifies.

Wheat data 40545-small_changes_otto.mod: 25 plants, authored growth 22,
harvest 48, consumption rate 2, drought multiplier 0, fertility multipliers
green 1 / arid 0.5 / swamp 0. Functionality 1912-gamedata.base consumes
Water 1914-gamedata.base and produces Wheatstraw 1913-gamedata.base. The raw
water row's values 10/200 are not a claim about actual inventory uptake.
Inspect live crop match, power, phase, wetness, input count/level and
machine output blocking. A dry, resource-starved, hungry, sleeping or
contested worker is diagnostically distinct from a working operator.
Water/power, food and rain must arrive natively, not from QA commands.
Growth or Harvest status alone is not produced inventory.

## Isolated run and approach

* Build with .NET 11: dotnet build NativeHolyFarm052.csproj -c Release
  -p:MeitouClientDirectory=<0.52.0>. Stage only LebHolyFarmQa052.dll and the
  supplied meitou.json with one empty LebHolyFarmQa052.mod marker in the
  isolated game; use an explicit single-mod mods.cfg.
* Set MEITOU_DATA_DIR to a non-reparse LocalAppData direct child
  Kenshi-HolyFarm052-Run-<unique>\profile. Set LEB052_HOLY_FARM_MODE=fresh and
  start clean 0.52.0 with --new-game "Гражданин Святой Нации"; the known
  runtime launch point was Bad Teeth (-33385,-19953), about 10.74k from
  this farm. Mode copy allows only exact existing
  profile\save\Bridge-QA-HolyFarm052 with an unchanged copied save.
* The observer starts when the real player is within 1.5k of the exact
  Holy Farm. Normal route: walk from Bad Teeth toward XZ (-36360,-30060),
  a spectator point near the wheat but outside the middle of the field.
  In a separated QA scene, operator may move only the player observer
  (for example control command tp -36360 -30060, followed by step and
  observe to attest the actual position). The observer never moves a
  character. Fresh headless relocation may fail to materialize native
  town squads; verify active/loaded and roster or stop inconclusive. In a
  subsequent approved copied QA load, use the same physical spectator
  location. Do not fast-forward or change time by bypassing native systems.
* Inspect LEB_HOLY_FARM052 field/sources rows. They sample every 300 native
  ticks for up to 300 nearby observations (through the following native morning). A HARVEST_WITNESS requires
  exact native field identity and the same machine instance in two samples,
  same real awake actor with exact native WorkOperate and WorkActive at both
  ends (explicit pretend task excluded), positive native operator count,
  increasing native harvested count and physical wheat output. Start with
  zero, or document the initial nonzero inventory and require the separate
  increment. This is native loaded harvest in a bounded interval, not
  automated irrigation logistics, offscreen production or cold durability.
* Negative comparators: Swamp Village 55-Newwworld-INGAME previously
  showed growth/Harvest with zero proven labor or output at
  townwork:18.39:717-rebirth-INGAME. A town/field absent from the active
  registry, a worker targeting a different field or merely a WorkPost,
  AutoLabouringMinesPretend, missing true hydrated/powered output, or
  indefinitely unchanged inventory is not a pass. Inspect separate water
  and role evidence; do not stage actors or inputs to rescue this proof.

On the project's established isolated Windows shell, `Run-Isolated.ps1
-ClientDirectory <0.52.0> -IsolatedSourceGame <qa052/game> -Dotnet <.NET 11>
-LaunchApproved` automates the fresh observer-only run. It refuses to open
a second game, verifies the exact player position after the QA-only move,
issues only native bounded steps, and does not save. `-PrepareOnly` builds
and stages without a client. `OBSERVATION.json` reporting zero harvest is
not success.

### Optional cold archive check (no offline production claim)

The normal fresh runner stays read-only and never saves. In a separate
exclusive run, only after an exact native `HARVEST_WITNESS`, pause before any
more steps, record the **latest actual** units at the central field
`24.25:2745-Newwworld-INGAME` (not necessarily the quantity in the first
witness), confirm the observer is still near the farm, and use the native
`quicksave Bridge-QA-HolyFarm052` only in this QA profile. Do not copy items
or change farms. Wait for the new native save, then quit cleanly. Hash the
native slot files you intend to verify before and after the read-only run.

Using the same isolated client/shell/profile and only this rebuilt mod, start
a separate process with `--load "<profile>\save\Bridge-QA-HolyFarm052"`,
`LEB052_HOLY_FARM_MODE=cold-archive`, and
`LEB052_HOLY_FARM_EXPECTED_WHEAT=<exact pre-save integer>`. Advance only
enough for the exact native field to load. Require
`HOLY_FARM052_COLD_END pass=True`: an independently read native inventory
out section bound to a single exact authored field instance and the first
exact live machine both match the pre-save count of Wheatstraw. No seeding,
mover, archive restorer, native save write, migration, or retries. Archive
reader accepts only the unique authored base ID or its exact zone-qualified
ID under zone 24.25, expected native model and XZ, linked inventory state,
and wheat in its native `out` section. Missing layout/links, unsupported
serialization, ambiguity or count divergence remain negative results;
this is not evidence that no other native serialization route exists.

A later offscreen production test must be independent of this persistence
test. Known automatic loom evidence is unattended only; do not infer a
staffed TownWork route. If a native read-only farm witness is retained after
observer departure, require actual distance and source Active/Loaded/Requested
all false, record same exact output baseline at the offscreen transition and
observe a native increment while absent, not after returning. An unresolved
or absent live machine is unknown, not zero output and not permission to
rehydrate. This phase tests no labor compensation or wheat delivery.

### Optional staffed offscreen lane (read-only, same world)

Stage only this rebuilt mod in the isolated QA shell and use a new
`Kenshi-HolyFarm052-Run-*/profile` with `LEB052_HOLY_FARM_MODE=offscreen`
and a fresh game. The existing fresh/copy/cold behavior is unchanged.
The ordinary fresh wrapper has its own near-only witness protocol; this
phase uses a separately operated launch with the same trusted QA setup.

Use the prior transparent exterior positioning only before qualification.
Wait for `HOLY_FARM052_OFFSCREEN_ARM`: exact active/loaded/requested
central field, same registered native machine and same awake native
`AutoLabouringMines` worker(s) across two frames with actual Wheatstraw
and harvested count increasing. Only then leave on foot using normal
player `order move X Z` to confirmed walkable waypoints; no teleport,
NPC orders, camera-only proof, forced unload or setting change.
Do not start a parallel production clock or introduce cargo/irrigation.

`BASELINE` starts the absence window only when all three zone flags are
false and the actual sole observer is more than 1500 units from the
exact field. The positive result requires sampled continuous absence and
a physical increment wholly inside it, plus overlapping original live
worker identity, exact operating task and contemporaneous harvested
progress. Physical increment without those is labeled as such separately.
Live and archived platoon state is reported; archived membership is
attested individually only when a lasting ID already exists. The probe
never assigns one. A missing/replaced field/machine, changed native
setting, discontinuous player movement, frame gap or reentry after the
absence baseline closes the attempt. The movement rate guard detects
large discontinuities, not every possible small teleport: only use
normal native player walking and preserve the operator command log.

The observer has no save writes, no machine hydration and no native work
invocations. After 16,000 continuous fully-absent ticks without physical
increment it reports that bounded observation; failure to get full
unload is distinct. Results do not imply payroll, delivery, global
impossibility or the ability to continue staffed work after actors archive.

### Independent parallel-play lab

On the owned Windows PC, first physically copy the base game and the pinned
Meitou client into a separate Kenshi-LEB-Test directory. Keep the ordinary
Steam installation and normal Meitou profile out of it. The lab records
hashes for its independent base-game executable/data and client in
checkpoint/test-file-fingerprints.json. The optional
`Run-Offscreen.ps1 -ParallelLabRoot <owned lab>` mode accepts only that
verified copy and opens one hidden QA process under the lab, at Idle priority
and limited to two available CPU threads. It permits the ordinary user
client to remain open; it never terminates or changes that process. The
per-run data aliases point only into the independent lab, not Steam.
Existing LocalAppData-only QA behavior is unchanged by default.

### Optional remote-focus sector experiment (D lab only)

From this directory inside the separate D lab source, when the **D lab slot
is available**:

```powershell
$sdk=(Get-ChildItem "$env:USERPROFILE\Documents\ChatGPT\*\.tools\dotnet11\dotnet.exe"|Select-Object -First 1).FullName
./Run-Offscreen.ps1 -RemoteFocus -ParallelLabRoot 'D:\Kenshi-LEB-Test' -ClientDirectory 'D:\Kenshi-LEB-Test\client\0.52.0' -IsolatedSourceGame 'D:\Kenshi-LEB-Test\game' -Dotnet $sdk -Port 38463 -LaunchApproved
```

Compile/stage-only can use `-PrepareOnly` instead. Neither flag is run by
the observer. The optional switch uses the existing independently audited
D lab, low-impact process limits and owned native client; it must never
attach to an ordinary game. It uses no saves. Without `-RemoteFocus` the
original fully-unloaded negative lane and markers remain unchanged.

After real active harvest, the sole observer travels via existing normal
player waypoints. `HOLY_FARM052_REMOTE_BASELINE` requires all three native
source zone bits false. Only after reaching stationary coordinates does
the operator request the farm via native camera focus; the observer reads
actual population focus, not just console acknowledgment. With the player
remaining distant and stationary, `ACTIVE` requires exact source zone
requested, loaded and active. `HARVEST` requires native wheat and harvested
count rising in one interval wholly inside that window with overlapping
awake, exact, genuinely operating native Holy Farmers. Those may be newly
resident actors; the identity match is between the two native work samples,
not by assuming any old runtime handle survived the unload.

The budget is one camera request at a time, max 6,200 ticks to materialize,
24,000 ticks active, up to 32 additional native active/loaded/requested
zones and 256 additional high-water character slots relative to baseline.
These are observed stop thresholds, not a way to limit native coverage
before scheduling. The operator returns native camera focus to the actual
stationary player on `RETURN_REQUIRED`, then verifies all three source
bits fall false within the 8,600-tick release budget. `RESULT` with
`remoteActiveHarvest=true` and `releaseProved=true` is the combined
positive. Missing work, crop dormancy, focus rejection, overbudget sector,
reentry, lost exact identity or unavailable nav remain bounded negative
or unknown. **A positive is real distant but loaded-sector production,
not fully unloaded staffed production.** No new labour, cargo, commands,
settings, handoff, payroll, hydration or simulation ticks are issued by the
observer, and no UI/client launch was used for building it.

#### Explicit native focus queue (separate diagnostic opt-in)

The installed NoGPU console `camera focus X Z` returns the client camera
pivot. Its JSON `focus` is the followed **character**, not
`PopulationSystem.Focus`. `AgentWorld.CameraFocus` calls `CameraRig.Place`;
the independent `HeadlessGameLoop.MoveCamera → CameraSync.SendFocus` is
responsible for submitting native `FocusCommand` later (and de-duplicates
nearby positions). A successful console response alone does not establish
that this native command reached the simulation.

Run the same D-only command above with **both `-RemoteFocus -NativeFocusQueue`**
to enable a guarded operator console pair `leb-holy-farm-sector farm` /
`leb-holy-farm-sector return`. The simulation submits exactly one public
native `FocusCommand(field.Position)` and one return to the exact original
stationary observer, at the next native tick on local seat 0. No user-supplied
target coordinates, repeated command, direct loading, state override, or
synthetic step. No renderer camera command at the remote point in this
variant. The native command is an explicit reversible **focus action**;
the harvest witness itself remains read-only. Requests are refused before
the exact absent stationary baseline and on the wrong live scope. The
ordinary camera-only remote lane is left unchanged as a control.

Look for `NATIVE_FOCUS_QUEUED` / `NATIVE_RETURN_QUEUED` and also the regular
native `FOCUS_REQUEST` / `ACTIVE` / `RESULT`. Queue markers and console
acceptance alone prove neither activation, harvest nor release. The
simulation input handler still has to publish actual focus, request active
coverage, materialize native work and emit existing strict evidence.
Runtime testing is pending.

#### Optional native rain gate

Add `-WaitForNativeRain` to **both** `-RemoteFocus -NativeFocusQueue` in the
D-only runner. This variant keeps the already distant sole player stationary
and the exact source continuously inactive, unloaded and unrequested. It
awaits a native weather value at the exact field (not at the player) of at
least `0.4` over two observer samples, the value documented in the previous
actual staffed wheat harvest. This is a conservative measured trigger, not
a claim that 0.4 is the engine minimum or that rain guarantees labor.

The natural weather wait is bounded to 72,000 world ticks measured from the
first fully absent sample. Null/dry readings never arm it. A stale rain
marker is withdrawn and native wetness is rechecked at the single explicit
focus dispatch. If no qualifying sample arrives, `WET_TIMEOUT` records a
bounded negative and no activation or return is needed. With a qualified
dispatch, the original one-shot focus/return, stationary actor, active
coverage, physical harvest and budget gates remain in force. An active but
dry, immature, unstaffed or non-increasing crop is still a negative result.

Look for `WAIT_WET`, `WET_READY` (or `WET_EXPIRED`/`WET_TIMEOUT`), then
`NATIVE_FOCUS_QUEUED` with the actual wetness and absence tick, followed by
ordinary `ACTIVE`, `HARVEST`, and `RESULT` only if witnessed. This phase
does not change weather, time-of-day, staff, crop, inputs or the clock rate;
the operator advances normal simulation ticks where the original runner
already did so. It does not claim production in a fully-unloaded sector.

#### Optional known road-stall retry

Add `-RetryKnownRoadStall` to the remote experiment when testing route
recovery. The route and normal 22-observation leg budget stay unchanged.
Both recorded D runs reached the preceding `(-33754,-27719)`; the successful
one then paused with native task/order `GoTo/GoTo` at
`(-33743.7,1052.5,-27647.1)` before actually reaching
`(-33610,-26714)`. The other stopped before absence on the same road leg.

Only after the ordinary leg fails may the runner reissue that **same already
traversed goal** once, for at most 12 more 300-tick chunks. It must have
verified the preceding actual waypoint, exact same selected living sole
player, no combat, and six stationary native GoTo/GoTo frames at the known
road fingerprint. No alternate coordinates, teleport, waypoint credit by
acknowledgment, NPC order, or relaxed arrival or absence gate. If still
blocked, the result records the exact goal, attempt, final frames/task/order,
and stage `route-blocked-before-native-absence`; that's not a rain timeout.
Raw native replies remain in the run control JSONL. Source-side replay
checking used recorded success/failure snapshots and a mock command sink;
it is not a new game result.

#### Read-only planning survey at the known road bottleneck

After the confirmed same-target retry failure, do not repeat it. For the D
runner use **`-RemoteFocus -DiagnoseKnownRoadStall`** without the rain,
native-focus-queue or retry switches. This is intentionally a *planning
only* run: after initial genuine active harvest and the same prior native
waypoints, stop at actual arrival at `(-33754,-27719)`. The runner gives no
order for the blocked next target or any speculative detour, does not ask
for remote activation, and does not determine true zone absence.

The diagnostic requires the same sole, healthy, stationary selected
player near the known anchor. It compares a direct query to
`(-33610,-26714)` with six local two-leg detour templates, at up to three
bounded samples. Each required endpoint needs the actual native
active/loaded/requested zone, ready nav mesh, terrain-near outdoor
`FloorNear` and `IsOnSurface`. Both links must pass native `FindPath`
with complete exact points and no provisional/unreachable result,
finite bounded path and small endpoint error. No cached nav guesses or
changes to zones/settings. Read `HOLY_FARM052_ROAD_NAV_{START,OPTION,END}`
including actual zone flags, floor, native exact point counts and
endpoint residual. An accepted candidate is only an attested **plan**.
It must not be called a traversed detour, retry success, unloaded
farm, or wet-window result; only a separate later physically observed
native move can qualify those.

#### Optional one adjacent road-sector prewarm

The previous read-only road test observed 24.26 requested but inactive,
unloaded and mesh-pending at both the target and all detours; that is not
evidence of impassable terrain. For the D-only runner add
`-PrewarmRoadSector` to **`-RemoteFocus -DiagnoseKnownRoadStall`** (not the
farm-focus queue, wetness wait or route retry). No move after the genuine
pre-cross anchor. The op console pair `leb-holy-road-focus prewarm` /
`return` accepts no coordinates: one public native `FocusCommand` to
the exact 24.26 vanilla road vertex (-33610.28, 1035.89, -26713.60),
only within 1200 units of the sole stationary player in active 24.25.
The return command restores native focus to the actual verified same
player position. Both use the next native tick, no write to zone sets or nav.

Require actual population-focus readback at the fixed point, all three
target-zone bits true and `AwaitsMesh=false`, then repeat the bounded
planning survey only. If those were already ready before dispatch, no
prewarm is ordered or attributed; ordinary planning can still be recorded.
The runner gives no movement order for the target or any detour. The
request, attach, path sampling and return all have finite bounds (2,700
ticks to submit, 4,500 to activate+mesh, at most three path samples, 3,200
to verify return). Stop on unsupported geometry, stationary identity loss,
excess native requested zones/character slots, or unconfirmed native
focus. The positive focus evidence is
`HOLY_FARM052_ROAD_NAV_PREWARM_RESULT activated=true returnVerified=true`;
`planned` separately counts nav planning candidates, not arrivals. It is
normal for some adjacent zones to remain requested by an anchored player;
return is native focus readback, not a zone-unload claim. No rain,
farm active work, wheat, save, market, or fully unloaded proof in this lane.

#### Optional same-profile native road cache prime

This differs from camera prewarm and repeated manual tick loops. In 0.52
the client wires the population zone gate to actual
`NavSystem.Walkability.World.Contains(zone)`. The worker writes a native
`.nav` cache before publishing the mesh into that world. In a failed
prewarm, the 24.26 file was written after the last gameplay log; the earlier
successful drive had the file while gameplay still ran. Bytes at offsets
20–23 of otherwise identical-length meshes differed between isolated
runs, so external cache copying is not a valid test. This probe grants no
route authorization based merely on a file's existence or signature.

From the D-only lab runner, use **`-RemoteFocus -DiagnoseKnownRoadStall
-PrimeNativeRoadCache`**, not camera prewarm, native farm focus, rain or
route-retry flags. It uses two sequential processes in one fresh isolated
run/shell/profile; the first has no route observer, the second is a fresh
new game (not a save load).

1. Prime process: the exact D profile initially has no 24.26 tile.
   Perform one declared QA player placement at the existing vanilla
   road point (-33610.28, -26713.60) and allow ordinary native speed 1.
   No camera focus on 24.26 and no movement/crossing claimed. Wait at
   most 300 real wall seconds rather than issuing a new rapid batch of
   ticks. Qualification requires the exact real sole player on the
   outdoor native surface, zone 24.26 active/loaded/requested, mesh
   ready, plus the same freshly generated
   `profile/navmesh/zone.24.26.nav` stable across consecutive polls.
2. Pause and quit that exact process cleanly; require no save and
   verify the native tile SHA256 is unchanged. Record the status,
   timestamp, hash and native ready frame in `NATIVE-ROAD-PRIME.json`.
   No cache is imported, installed, edited, copied or seeded. Baseline
   failure records `native-road-cache-prime-not-qualified` and starts no
   continuation.
3. Restart a second fresh game on the same original mods/game/profile.
   Complete only the already verified prior travel to the anchor and
   perform the native planning diagnostic. Still do not issue the
   previously stalled sixth move. The recorded prior SHA does not
   bypass new-process readiness, active-zone or path query guards;
   `OBSERVATION.json` reports the prime evidence, tile readback,
   and new-process planner result separately. A rebuild, missing mesh
   or no exact path is a bounded result, not a reason to transplant a
   cache or force native loading.

The only intended file writes in the run are normal engine cache and
runner logs. The observer never writes, and the runner never saves a
world. Neither running a process nor measuring a route is part of the
source/build validation of this switch.

#### Optional authored south road departure (no 24.26)

Run the D-only existing command with **`-RemoteFocus -SouthAuthoredRoad`**
for a walk-to-full-absence test. This is separate from all north retry,
nav/prewarm/cache variants. Do not mix them. To allow the existing one-shot
farm focus *after* witnessed southern absence and stationary natural rain,
also add **both `-NativeFocusQueue -WaitForNativeRain`**. South alone
stops after the actual tri-false endpoint, with no farm focus.

The read-only observer obtains the sole vanilla `399-Newwworld` road
(3053→3303) from the exact D QA game's native road registry. It enumerates
authored vertices 15–40, from the previously physically reached
(-34726.23, -30405.81) through 24.25, 24.24, 23.24, back toward 24.24,
then 24.23. It creates no waypoint between vertices. The same strict
native active farm harvest must arm first. Every edge needs a still sole
selected, alive noncombat player, active/loaded/requested native zones,
ready mesh, actual player surface and matching outdoor native floor,
and a complete nonprovisional local native path. Only then is one normal
player `order move` allowed for that actual vertex. Arrival is read back
at the exact same actor within the existing 60-unit tolerance and
stationary before the next edge. A camera-follow update may only track
the actual player, never an unvisited vertex. No teleport occurs after
the disclosed initial QA exterior setup.

If a target zone/path isn't ready, no move is issued: the runner allows
up to 105 wall seconds at normal native speed while anchored, with a total
480 wall-second readiness budget. Timeout, lost mesh/surface, identity,
or failed real arrival remains an explicit route-stage block. Inspect
`HOLY_FARM052_SOUTH_{PENDING,PATH_UNATTESTED,EDGE_READY,ARRIVED,ABSENT,END}`;
`OBSERVATION.json` retains attested edge+arrival pairs and the final
blocked edge/last native state separately from crop/weather outcomes.
`southAbsenceQualified=true` requires both the new native seated road
absence marker and the existing exact field tri-false baseline. It
doesn't prove crop output, staffed offscreen production or weather by
itself. There are no jobs, goods, save, settings/zone edits or native
clocks introduced by the observer.

The southern observer's `actor` is the native bare `slot.generation`,
whereas NoGPU control reports a typed `c:slot.generation`. The runner
joins only those two validated formats as the same character. Untyped
console keys, typed native keys, other entity types, malformed numbers,
and different generations remain rejected. It also checks separately
the unchanged real position (including Y), exact plan/site readiness
and a snapshot no more than 150 ticks after the native evidence. Stop
reports now list the specific failed identity, position, clock, road,
readiness or plan gates with both original keys/ticks.

### Optional southern initial-harvest diagnostics

Add `-ObserveNativeArm` to the existing exclusive D-only
`Run-Offscreen.ps1 -RemoteFocus -SouthAuthoredRoad` invocation (the same
`-WaitForNativeRain -NativeFocusQueue` may still be added for the later,
independently gated phase). Normal launch still requires `-LaunchApproved`.
The opt-in explicitly pins the shipped CLI's default world `--seed 0` and
records the native weather scheduler's separate boot line; it never sets
weather, native jobs, speed beyond the existing runner, crops, time, or stock.
The 166 × 600 step cap after initial placement is unchanged.

D logs `051026170` and `052815611` both had native weather seed 1 and
the same initial light-rain interval. The first genuinely harvested at
tick 41730 (0→1 physical wheat, 5→6 harvested, same actor 2.0); the second did
not arm by tick 100201 even though the region announced a second day's rain.
A regional weather announcement is not exact field wetness; a deterministic
weather schedule is not evidence that native terrain activation, staffing or
field state recur at an exact tick. No reliable fixed harvest window was proved.

`HOLY_FARM052_REMOTE_ACTIVE_ARM_OBSERVATION` takes read-only 30-tick native
samples before arming, logs the first sample in each condition and periodic
snapshots (~1800 ticks), and always emits the final true witness if one occurs.
`OBSERVATION.json.activeArmObservation` differentiates no examined native
readiness, missing weather, ready but below wetness 0.4, wet without exact
awake native work, wet with an exact awake worker but idle machine, and wet
staffed without a qualified harvest. Periodic totals end at the recorded
last sample (not a continuous simulation claim). The threshold is diagnostic,
not proof of irrigation or a new barrier to authentic harvest from retained
water. Departure still requires the old strict same-worker/same-machine
physical harvest pair; telemetry never makes a waypoint eligible.

Add `-WallPacedNativeStartup` to that command for the D-only streaming
discriminator. It does not import C's terrain cache or any save. After the
usual explicit exterior spectator setup and its two 300-tick steps, it waits
at most 45 real seconds with simulation speed zero and verifies the native
clock and sole selected actor did not move. The witness runs on native world
ticks, so absence of a log during a pause cannot disprove background readiness.
A single 30-tick native readback probe follows if necessary; a first ready
sample there is evidence of readiness by that probe, **not** of activation
with zero ticks. If still pending, allow at most 120 real seconds at native
speed 1, poll for the exact machine/tri-ready field, and restore speed zero
in the inner cleanup. No additional focus or placement is sent in either
window. If no readiness was witnessed, finish with
`startup-native-readiness-timeout-before-harvest` before any rapid arm search,
road order or wet focus. If ready, the unchanged strict harvest gate and arm
budget still apply. Read `OBSERVATION.json.wallPacedStartup` for start,
paused-end, probe-end and normal-end ticks plus measured wall times.

Southern walking now reads native arrival markers after bounded 100-tick
substeps, with the same 6600-tick per-edge travel cap and 150-tick freshness
limit. The full console check is still taken at 300 ticks and now also on the
first substep with a native arrival. Acceptance requires a native arrival
strictly after the pre-order snapshot, the exact road/edge/typed player and
authored target, and a fresh selected-player console sample matching the
native arrival coordinates. Each accepted edge includes its pre-order tick,
order response ID, native arrival and independent console arrival in the report.
In run `062622799`, edge 19's real native arrival was t9390 and the next
console sample t9556: 166 ticks apart. That old pair remains rejected.

Optional `-ObserveSouthNaturalResolution` is a diagnostic only, and requires
the wall-paced southern test. It starts only after the terminal exact road
399 edge 26 denial at the attested outdoor 23.24 floor, the same healthy
selected player in native Attack/Self preservation, and the known native live
Bonedog `c:64.0` (Wolves) as the sole console threat in radius 100. If that
particular encounter does not recur, it will not substitute another actor.
It passively observes at speed 1 for at most 45 wall seconds (also stops on an
observed 1350-tick span), no new orders, focus, equipment change, saves, or
route progress. Stops on health/identity loss, leaving the endpoint
neighborhood, a different threat or discontinuous samples. A positive
diagnostic needs three increasing-tick observations of the healthy same
actor, outside combat, Idle/Idle, stationary near the exact native endpoint.
It reports the wolf only as seen/not seen in radius 100, not as necessarily
dead or gone from the world. The native route remains terminal regardless.

A later independently approved continuation must first attest a live exact
outdoor native floor and navmesh at the same actor's clean new anchor,
regenerate the intended authored next-edge plan, and require a new native
post-order arrival paired with the console witness. It must not credit edge
26 retroactively or restart its cancelled move. This diagnostic never runs
such a continuation.

### Optional one-shot continuation (implemented, not runtime-qualified)

Add both `-ObserveSouthNaturalResolution -SouthPostCombatContinuation` to
the exclusive D wall-paced south command. Do not combine with
`-WaitForNativeRain` or `-NativeFocusQueue`. After the special edge 26 stop,
the original observer remains terminal. The operator-approved runner may
request one `leb-holy-farm-post-combat begin` ticket (no movement command)
only if the exact passive known encounter calms. The world independently
requires three renewed native calm samples, an exact outdoor anchor and
empty current, follow, actor queue and world command state. It rechecks the
ticket on a native tick and checks the known native wolf is still alive and
resolvable, otherwise fails closed. It does not validate edge 26. The new
branch first plans edge 27; the same independently validated authored
move/arrival logic applies, once per edge. A second combat/critical scope
change, absent native path, or lost actor/medical/physical evidence stops
without retry.

The separate `postCombatContinuation` report cannot claim absence until
it joins the new branch declaration, uninterrupted sampled 300-tick
tri-false window with unchanged exact native wheat/harvested counts, and
all independently matched native and console arrivals (15–25, then 27
through the last separately verified authored endpoint). Do not read this
as fully unloaded production. The old combat receipt stays in the report.
The 0.52 idle predicate is checked through public runtime properties,
but whether a real self-preservation interrupt naturally reaches all of
those clean predicates is not yet a runtime result. Pure join denials:
`pwsh -File Test-PostCombatJoin.ps1` (optional real historical log with
`-HistoricalObservation`).

The first southern arm wait also uses 100-tick substeps (same 99,600-tick
cap; non-southern arm stays at 600). The real first plan in D run
`065959221` was tick 7080 and the next old coarse console observation t7275,
195 ticks later; that exact pair must still be rejected. Finer polling hands
off at the original harvest gate without repeat focus or movement, and
preserves the independent 150-tick plan/actor/position join.
`Test-SouthFirstPlanJoin.ps1 -HistoricalRun <065959221-run>` replays the
untouched stale pair and sanity-checks a synthetic fresh/moved input.
