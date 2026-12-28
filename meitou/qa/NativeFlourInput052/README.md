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
3. Move only the selected QA player to actual interior contact with the
   exact native Sho-Battai shop `43.11:12-Newwworld-INGAME` and vendor
   (<=45 world units). The probe issues a single buy for ten
   `1913-gamedata.base` from an actual exact stock row at <=40 cats/unit.
   It verifies one delivered purchase of the exact ten, native stock -10,
   exact receipt price and both purses, unchanged other pack items and
   the exact ordinary non-stolen wheat variant. Native wheat is a full 1/1
   no-charge-bar ITEM, not a medical charge or a staged material. Refusal
   or partial trade means no deposit and no retry. If staged contact is
   needed for navigation, report it separately from actual route evidence.
4. After `FLOUR_INPUT052_PAID`, take that same selected QA actor to the
   fed silo's measured XYZ, outdoors, on the actual native surface,
   within 42 XYZ and 10 vertical. Exactly one input command handles one
   actual bag stack. By default any split purchase fails before deposit.
   Only with the real full native batch staffing gate and exact site
   allowlist active may the operator set
   `LEB052_FLOUR_INPUT_MULTI=full-native-batch` plus
   `LEB052_CIVIC_LAB_ROOT=D:\Kenshi-LEB-Test`: this allows serial handoff
   of disjoint exact bought stacks. Each stack is issued once, then its
   measured native bag/input delta must reconcile before the next, with
   no worker claim before cumulative 10. Unexpected or partial native
   deltas stop; no fallback, energy, cargo minting, or retry.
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
