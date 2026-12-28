# Separate post-combat continuation experiment (design only)

## Ground truth and scope

D run 064026061 proved a genuine new harvest, then edges 15–25 of authored
road 399-Newwworld (3053→3303). Edge 26 was approved at t10920 and ordered
after the unchanged t10952 snapshot. Bonedog 64 attacked at t11097;
Horseweed defended itself at t11229. The native observer closed at t11250;
the same selected player was alive but in Attack/Self preservation at t11252.
The actor was near the target, but there was no native ARRIVED. The original
run stays terminal, with last accepted 25 and `DidNotAdvance=true` for 26.
The passive diagnostic is not an arrival or a navigation attestation.

Freshly decoded read-only from D's vanilla road data:

|Index|Authored X,Y,Z (not projected floor)|Zone|XZ from source field|
|--:|--|--|--:|
|25|-36890.492,138.47256,-33134.41|23.24|3313|
|26|-37059.773,137.27626,-33761.54|23.24|3960|
|27|-37032.59,135.11006,-34141.684|23.24|4330|
|28|-36819.945,130.35294,-34469.492|24.24|4626|
|35|-34874.867,153.12733,-37611.477|24.23|7877|
|40|-34000.38,195.44153,-41144.37|24.23|11512|

Edge 27 is a new ≈381-unit leg in the same sector, not a bypass or proof
of unload. Its exact live floor/path remains unobserved. The old 26 floor
from the actual plan was (-37059.773,138.47256,-33761.54). Do not treat
authored Y as floor Y. Further travel is permitted only as new attested
legs and can fail before unload.

## Independent opt-in, one use, no old-route changes

1. New D-only mode/lock-preserving runner (no archive, reload, save or TP)
   mounts independent read-only continuation alongside the unchanged route
   observer. Fresh exact active harvest and the original validated route are
   prerequisites. Capture a typed, in-memory stop receipt for road 399
   edge 26 with actor, live world and source machine/field references,
   exact approved target/floor and unambiguous `InCombat` interruption.
   Receipt has no successful arrival, no valid edge 26 processing advance,
   and no terminal state reset. Distinguish true combat from original
   observer's combined ineligible/timeout reason in the receipt. Absent
   receipt, no observer or runner continuation. Original outputs unchanged.
2. Same session only: opt-in passive watch already requires the historical
   sole exact Bonedog encounter and refuses drift. No move, focus, speed
   above 1, attack, heal, stance or gear command. Independently sample
   native eligibility at regular cadence after the combat terminal. Demand
   at least three contiguous cadence samples of the exact selected native
   living actor, live able/awake, healthy/no worsening from pre-interruption,
   no battle/flight/custody/carrying or active movement/self-preservation
   order, and three positions within 3 units of the first stable anchor.
   The native state plus fresh typed console Idle/Idle are both required;
   loss of sight of the wolf is not proof of death or safety. A native
   public idle/no-existing-order check must be verified before wiring any
   movement. If no authoritative check exists, stop at passive diagnosis.
3. Re-check the actual clean anchor vs the attested edge 26 floor within
   original 60 XZ and a narrow same-surface height gate. Exact outdoor
   surface, active/loaded/requested native zone, native ready navmesh,
   plus same game copy and exact original farm machine/owner. Declare
   `POST_COMBAT_BEGIN` with new branch ID, stop tick, three fresh native
   ticks, actor, chosen anchor and `DidNotAdvance=true` for edge 26.
   No alias/name lookup. This is a new baseline, never a recovered ARRIVED.
   Single use: consume ticket before branch declaration, not after result.
4. Only now let branch observer query authored vertex **27**, exact mesh,
   floor, full non-provisional connected native path as in SouthRoad.
   Refusal/no native path leaves read-only terminal diagnostics; no move.
   Use runner's independent typed/fresh console join, exact empty current
   order, and one normal player GoTo for 27 only. Accept only the new native
   ARRIVED after that order, paired to fresh independent console with
   unchanged actor/positions (100 readback, 150 limit), continuously eligible.
   No re-issue if cancelled; second combat, wound, casualty, combat cause
   ambiguity, new threat, movement/order drift, scope/player/stock identity
   loss, or pending mesh kills the branch. No re-placement or recovery loop.
5. If the experiment's launch explicitly includes walk-to-unload, issue no
   newer plan until the prior new branch edge arrives. Same checks for
   authored 28…40, one native move per edge, fixed per-edge/global budgets;
   stop at first new stationary tri-false native source sample and confirm
   original exact machine/field/owner plus unchanged physical stock across a
   bounded absent witness window. Log actual physical quantities, not a
   simulated delta; if counts change unexpectedly decline unchanged-stock
   result, report condition without copying/reverting goods. Native farm
   count can legitimately advance while active, so anchor the unchanged
   claim at absence, not at old combat. This lane performs no remote focus,
   production credit, or pay. Keep `verified original` (15–25), `unconfirmed`
   (26), `verified new` (27 onward), and explicit sampled gap in the report.

## Acceptance and offline tests before launch

Positive scope is only **source unload after a separately attested clean
post-combat continuation** if tri-false and the physical conservation witness
both hold. Without it, report pure navigation or ecology diagnosis. Sector
ready at edge 27 is not proof of farm absent. No fully unloaded staffed
production is implied. Old 064026061 cannot be resumed; it is a log fixture,
not a checkpoint. Negatives: old ARRIVED or terminal receipt reused, actor or
fresh-world changed, dying/injured/flight/current order present, stale/gapped
snapshot, wrong floor/road/branch, not enough settled samples, invalid exact
owner/machine/stock witness, second threat, invalid nav, and cancelled movement.
Use extracted real t11252 as an explicit negative for branch creation before
calm; use synthetic transitions only for validator unit tests, never as live
evidence.
