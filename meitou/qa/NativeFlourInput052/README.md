# Native paid wheat input for a manual grain silo, QA only

Separate D lab only: `D:\Kenshi-LEB-Test\Flour052-Run-*/profile` with that
same run's audited `game/data` and `game/locale` junctions, plus separate
copied client under `client`. The two junctions must directly target the
verified **physical D lab copy** at `D:\Kenshi-LEB-Test\game\data|locale`
(they never target Steam or another reparse point). Never launch the ordinary installation or profile for this test.
The assembly declines to start outside the exact D scope, on a server, or
without explicit `LEB052_FLOUR_INPUT_OPT=QA-FLOUR-PAID-WHEAT10`.

`Build-Package.ps1 -ClientDirectory <exact Meitou versions/0.52.0>
-Dotnet <established .NET 11 SDK> -NewPackageRoot
<D:\Kenshi-LEB-Test\FlourInput052-Package-*>` builds and stages on D (the
existing SDK assemblies are immutable inputs). Install only the intended
QA probe(s) in the corresponding copied game's mod list.

## Seed, purchase, input

1. Fresh isolated vanilla Citizen Empire start, `LEB052_FLOUR_INPUT_PHASE=seed`.
   Select the sole QA player and bring them onto verified outdoor Sho-Battai
   walkable ground. The probe may stage one pair of new complete native
   town-owned Grain Silos (`1930-gamedata.base`) through the engine's debug
   placement, with clear native plots. It never writes contents, energy,
   warehouse stock, worker jobs, actor stats or outputs. No gates pass
   until both exact native manual no-power single-operator recipes, empty
   wheat inputs/output, and zero job claims are proven. Require
   `FLOUR_INPUT052_SEED_END pass=True`, note exact fed/twin IDs and XYZ.
2. Save once as exact virgin `Bridge-QA-FlourInput052`. Stop and cold-load
   the same isolated seed (or byte-identical full copy into another fresh
   D run); preserve the seed independently. Set `PHASE=warm`,
   `LEB052_FLOUR_INPUT_FED`, `LEB052_FLOUR_INPUT_EMPTY`, and
   `LEB052_FLOUR_INPUT_SEED_SHA256` to its actual uppercase quick.save
   fingerprint. Keep Autonomy allowlisted to the exact fed site. The initial
   `FLOUR_INPUT052_READY` attests both empty native production views and no
   jobs. Initial Ensures create only native views for those empty structures;
   no disk cargo reconstruction. Load the independent read-only flour
   observer at the start; never have the fixture assign a worker.
3. Set `LEB052_FLOUR_INPUT_BUY_PLAN=5x2` and
   `LEB052_CIVIC_LAB_ROOT=D:\Kenshi-LEB-Test`. Under the full-native-batch
   Civic gate, use only the selected QA player on five separate vendor→silo
   trips. The exact native bakery `43.11:12-Newwworld-INGAME` must hold
   ten total before the first purchase. Each trip starts with no wheat
   in the bag and makes just one native buy request for two units at the
   same observed <=40 cats per unit. It requires the exact two-unit
   receipt, physical shelf -2, unchanged variant, both purse deltas and
   exactly two stack-limit-1 native main-grid cells. One bulk ten-unit buy
   was observed fitting only two units at 5×5, so it is not retried.
   After an ambiguous or short purchase stop; preserve already bought
   test cargo and never source replacements.
4. After `FLOUR_INPUT052_PAID trip=N/5`, take that same selected QA actor
   to the exact fed silo's measured XYZ, outdoors, on the native surface,
   within 42 XYZ and 10 vertical. Each of the two paid native single-stack
   units is submitted exactly once and measured before the next input.
   The probe checks unchanged purses, exact cumulative 2/4/6/8/10 input,
   unchanged twin and no jobs on the fed silo before ten. Require
   `FLOUR_INPUT052_TRIP_END trip=N/5` before returning to buy another pair.
   An absent, partial or failed command stops the lane, never retries.
5. The lane succeeds only at `FLOUR_INPUT052_END pass=True` with actual
   `carrier=10->0 siloInput=0->10 twinInput=0 claimsBefore=0`, unchanged
   two purses during deposit and zero flour yet. The independent observer
   and actual Autonomy must prove staffing and the 10-to-1 flour cycle.
   This probe does not claim production, autonomous sourcing, sellability,
   or cold persistence of town-owned machine inventory.

## D-only serial paired runner

`Run-Isolated.ps1 -InputPackage <D LEBFlourInput052QA directory>
-AutonomyPackage <D LivingEconomyBridge directory>
-ObserverManifest <D observer meitou.json>
-ObserverDll <D LebNativeFlourObserver052.dll> -Port 38458 -PrepareOnly`
stages one independent virgin seed shell without launching the game.
Only asset directories are shared with the verified D lab copy via the exact
two approved junctions; all save/profile/config/client/mod files are in the
individual run. No gameplay or QA writes are directed to shared assets. Use `-LaunchApproved` instead for the seed → disabled → active test.
Both phases load the identical full virgin native seed; only the separate
copied profiles' Civic setting differs. The runner verifies the independent
D baseline fingerprints and exact three loaded code mods. It sets `Idle`
priority and inherits/enforces at most two CPUs for the test client only;
it neither enumerates ordinary game processes nor changes their settings.
The test lock is D-lab-specific. The native start is English `Empire Citizen`.

The only staged save is the two **empty** geometry seed; both warm branches
are never saved. Both require the actual native paid-input markers and an
independent read-only empty/input witness. The active branch enrolls only the
exact fed site and matches the actual Civic's worker against the independent
native job/output log. The disabled branch must positively see an eligible
civilian, real paid input sustained with no spontaneous staffing/output, and
an untouched twin. If ordinary player movement fails one segment, it reports
the exact actual XYZ and stops; there is no teleport, placement of goods,
command to an NPC, retrying native commerce, or silent movement fallback.
Keep all D test evidence outside normal gameplay.

### Native purchase diagnostic

`FLOUR_INPUT052_BUY_QUOTE`, `FLOUR_INPUT052_BUY_CALLBACK` and
`FLOUR_INPUT052_BUY_SETTLE` report the exact requested amount/window quote,
actual native callback kind/quantity/cost and delivery flags, physical
shelf and split buyer variant before/after, and both native purses. The
window purse fields are diagnostic; they are not substitutes for the
strict physical shelf, pack and seller/buyer purse reconciliation. Native
0.52's trade puts as much as fits, may recompute a smaller price, removes
that actual amount from the building shop stock, debits/pays, and only then
reports the callback. A partial reported sale is not deferred settlement:
the probe stops and never makes a second attempt, overrides stack data, or
tops up the buyer. It waits only boundedly for an observable native holder.

Use `-UseVerifiedSeed` with the launch switch to skip the structural phase
and take fresh full copies of the one proven geometric 041244409 seed.
The runner checks its exact virgin placement log, quick.save hash and
complete file manifest before copying. The paired disabled/active phases
must each perform all five paid trips at the same measured total. Original
seed slots remain unmodified; no trip is ever resumed from a partial save.

### Observer-only preflight (no paid workflow)

Use the hash-pinned diagnostic replacement, not the original Flour Observer.
Run only after the root-owned D test slot is free. One report is the default;
request two to sample one additional native 3000-tick interval.
```powershell
$obs='D:\Kenshi-LEB-Test\FlourObserverDiagnostics052-V3-Package\LEBNativeFlourObserver052QA'
.\Run-Isolated.ps1 -CohortOnly -LaunchApproved -CohortReports 2 -Port 38458 `
   -ObserverManifest "$obs\meitou.json" -ObserverDll "$obs\LebNativeFlourObserver052.dll"
```
`-PrepareOnly` instead of `-LaunchApproved` stages the hashed cold copy but never
starts a client. No InputPackage or AutonomyPackage should be provided. The
runner mounts one observer mod only, allows pause/step/quit only, checks the
virgin pair marker, and verifies both donor and copied save are unchanged. This
is a census, not proof of purchases, production, or an assigned worker.

### Nearby-cohort fresh seed

Use the NearCohort input package and add `-NearCohortSeed` to the regular
paired run, omitting `-UseVerifiedSeed`. It requires an actual awake exterior
civilian matching the native scope near the previously witnessed Sho-Battai
location, twelve bounded approximate plots checked against actual native
navigation and prior clearance guards, and the same exact bridge-to-east-rim
approach as the subsequent ordinary trips. No NPC action is issued. The staged
station remains geometry only; fresh seed evidence never predicts eligibility
after cold reload/paid handoff. No placement/Save As when a required guard fails.

### NPC store credits during transport

Installed .52 `NpcTrade.Buy` credits Squad.Money on the ordinary NPC
store branch before reporting a native event with Seller.Character=None and
the true squad, faction and site. This is separate from the five QA purchases.
A third-party credit counts only for a native delivered non-buyback credited
one-unit NPC purchase of unrelated stock from the exact authored vendor,
resolved live non-player buyer, and matching actual live seller cash at the
callback. The QA purse, 10 wheat, per-purchase seller credit and physical
wheat stock reconciliation remain strict. Unknown or aggregate money changes
still fail; native SquadWages writers are not inferred from amount/timing.
No cross-save authorization is asserted.

### Observer-only SA native day

Use `-CohortOnly -CohortNativeDay` and the manifest/DLL from
`D:\Kenshi-LEB-Test\FlourObserverDiagnostics052-Day-Package\LEBNativeFlourObserver052QA`.
Default short cold census stays pinned to its own V3 package. Day mode binds
the entire original, untouched near-cohort 051230656 seed and copies it into
a new D profile. Only pause, bounded normal steps, and quit are permitted.
It requires 24 elapsed native hours (not wall time, no artificial clock jump),
emits 60/300-tick sustained same-actor samples plus onset/exit and periodic
cohort detail. A 300-tick sampled window is only a likely opportunity at the
actual Civic cadence, not evidence that Civic or any job ran. A zero result
is meaningful for this slot, site and interval only.

### Optional paid full-day disabled evidence; no active handoff

Do not replace an earlier virgin donor with a paid save. To exercise this mode
use `-PaidNativeDayControl`, the External paid-input package
`FlourInput052-Package-External-050438495`, and the PaidDay observer package
`FlourObserverDiagnostics052-PaidDay-Package` (manifest + DLL). Provide ordinary
Autonomy package path for an explicitly disabled exact config. This mode binds
the entire original, untouched near seed 051230656 and never launches active.
PrepareOnly stages but never runs.

After the five strictly witnessed purchases and ten actual puts, requires a
complete native day from boot and at least one post-input continuous sampled
300-tick window with the authored security screen. Raw wheat must remain 10,
with no job/operator/work/flour and blank twin unchanged. The control file ties
exact cost/items, monotonic native time windows, input markers, donor hash and
control log. Compare future active only after it implements the same tested
native-duty guard in an exact isolated policy and emits **its own** unbroken
candidate/snapshot evidence. Pre-existing census hours are targeting evidence,
not a promise NPC identity/availability is deterministic across cold copies.
No auto-promotion, persistent-input claim, portal-route substitution, retry or
NPC changes.

### Screened warm active comparison (manual opt-in, QA build only)

Build Autonomy with `-p:CivicPaidFlourQa=true`, never distribute that package.
Run `-PaidNativeDayActive` only with the separately prepared FlourCivicActiveQa
and ActiveQa observer packages and exact External input package. It hashes
the finished prior control result and original virgin near seed, separately
buys the same ten real wheat for five times 80, and requires the independent
ten/no-work frame before emitting one atomic, local QA receipt. The runtime
separately validates the exact D lab, station, unworked twin, current physical
batch, receipt timing and official native civilian class and non-security AI
duty. No cross-case character identity equality is assumed. The package reads
no player paths or records outside this exact D lab.
Native Civic can bind at most one actual job here in the bounded day; absence
of a qualified claimant or completed native work is a failure, not proof.
Acceptance requires the independent actual worker/operating/output sequence
and exact matched Civic assignment, one flour/twin zero, with clean quit and
unmodified cold donor. This is warm processing of QA-player-purchased input,
not autonomous procurement, cold retention or general release acceptance.
