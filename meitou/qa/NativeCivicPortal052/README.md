# Exact native civic portal preflight (D QA only)

This is observation only, not a staffing exception, command, or released mechanic. It does not open or unlock a door, change native AI/owner/placements, issue orders, attach a task, touch plant/stock records, or assign jobs. It uses no reflection or path request taken from the game's own queue.

Build against `D:/Kenshi-LEB-Test/client/0.52.0` using the pinned .NET 11 SDK. Manifest entry `LivingEconomyBridge.Qa.NativeCivicPortal052`, API v11 / game 0.52.0, DLL `LebNativeCivicPortal052.dll` in exact `game/mods/LEBCivicPortal052QA`. For a separately authorized copied run only, use the same validated D lab assets/junctions/client as Flour QA, ordinary D run `Flour052-Run-yyyyMMdd-HHmmssfff-(control|active|portal)`, exact `Bridge-QA-FlourInput052` slot, `LEB052_CIVIC_PORTAL_OPT=OBSERVE-OWNED-OPEN-PORTAL`, `LEB052_CIVIC_PORTAL_PRODUCER=<exact completed fed silo key>`, `LEB052_CIVIC_PORTAL_ACTOR=<explicit live generation, e.g. 108.0 only after independent same-run observation>`, and `LEB052_CIVIC_PORTAL_SEED_SHA256=<exact QA slot fingerprint>`. The observer checks only that declared copied slot on activation; authoring did not open a client or save.

The preflight is intentionally narrow: actual existing same-town nonplayer Shop-free eligible citizen `54021-rebirth.mod`, exact home `43.11:10-Newwworld-INGAME` on its live interior floor, exact same United Cities owner of house, unique registered open intact unlocked door and complete active outward manual silo with live recipe/input. No closed, opening, locked, broken, guessed, unrelated or ambiguous portal qualifies; no assumption that common ownership alone makes a door traversable. If fixture or exact actor changes, stop. The goal is the on-mesh local floor closely matching the exact silo position, not proof of achieving its native operator node.

For plan only, dedicated asynchronous `PathService` uses NPC owner, native radius/water cost and same nonanimal road preference, leaving the game's queue untouched. Require exact worker/request ID, unchanged object/surface/door scope, no origin drift, full exact nonprovisional nav result, finite ready points, endpoint residual ≤3, complete exterior, and crossing the plane near the exact native door floor/center. A generic ship-door path cannot pass this specific open portal. A `PATH accepted=true` is a plan, never authorization or actual walk. Observation continues briefly for a naturally moving same-generation actor near the witnessed portal and silo, if the native game sends one; no motion is induced by this module. Actual arrival evidence still does not prove a running production task. No release gate is modified.

Engineering next: only after a positive loaded portal check with separate legal actor/site permit, revalidate every field on the serial commit tick and trigger the existing authorized native task (not teleport or a raw coordinate setter). Require actual live NPC motion out of the doorway and to the silo's native work node, no door state/permission change by the mod, exact TaskSource.Job/row 87, and separate physical 10 wheat to 1 flour observation; otherwise leave the present conservative staff gate in place. If the real actor is behind a closed door or actor proof fails, this observer reports the blocker and never retries by opening, unlocking, rerouting through private property, or replacing the worker.

## One fixed paid, disabled portal control

`Build-Package.ps1` writes only a new D package and prints DLL/manifest/FCS SHA-256. The optional switch of NativeFlourInput052 Run-Isolated.ps1 pins exact tested package bytes and whole virgin 051230656 seed, the prior exact control log and candidate `108.0` (same observed record, squad, native home and known reasons at first-ten). It never constructs an active case. Preflight waits for all 10 actual paid native puts; the control driver requires all five native paid two-unit receipts and exact fed/twin balance, rechecks actual first-ten candidate identity/location, then waits for observer terminal without moving anyone or speeding up game state with a stage override (ordinary bounded native step only). Differences stop; no fallback actor or site. A STOP is a valid diagnostic result, not a preflight pass. `PORTAL.json`/ `portal.log` record diagnostic results; it never creates the paired PASS report. The regular disabled/active sequence remains default.

From this worktree, use the fixed hash-matching sources:

    $lab = 'D:\Kenshi-LEB-Test'
    $old = "$lab\Flour052-Run-20261228-051230656-control\game\mods\LEBNativeFlourObserver052QA"
    ./meitou/qa/NativeFlourInput052/Run-Isolated.ps1 -PortalDiagnostic `
      -PortalPackage "$lab\CivicPortal052-Package-20261228-053458500\LEBCivicPortal052QA" `
      -InputPackage "$lab\FlourInput052-Package-External-050438495\LEBFlourInput052QA" `
      -AutonomyPackage "$lab\CivicAutonomy052-Package-20261228-040226364\LivingEconomyBridge" `
      -ObserverManifest "$old\meitou.json" -ObserverDll "$old\LebNativeFlourObserver052.dll" -PrepareOnly

Only replace PrepareOnly with LaunchApproved during the exclusive QA slot. This authoring step syntax-checked the runner and built/packaged only the portal DLL; it did not execute either runner mode.
