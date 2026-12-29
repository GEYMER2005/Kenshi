# NPC freight read-only watcher

Use the separately documented exact D second-cold protocol. Stage only this mod in
fresh D files and use the exclusive D slot. Warm profile name:
NpcFreightCold052-Run-yyyyMMdd-HHmmssfff-watch/profile. Copy exact archived slot
as Bridge-QA-Freight052; use its pinned quick hash and verify complete tree
externally. Set LEB052_NPC_COLD_OPT=EXACT-QA-NPC-RUM-TWO-READ-ONLY and
LEB052_NPC_COLD_PHASE=watch. Absence of movement within 4500 ticks is a valid
negative. Require NPC_FREIGHT_COLD052_CUT, pause/reconcile XYZ before Save As.

Cold profile name ends in -cold; copy the sole newly saved
Bridge-QA-Freight052-PostMotion slot. Set LEB052_NPC_COLD_PHASE=cold and suffix
inputs QUICK (actual quick.save SHA-256), VARIANT, LIVE, X, Y, Z from exact
CUT (coordinate strings use invariant culture). Require DISK and PASS,
clean quit, unchanged full tree after cold. No movement or save through the
watcher; only the outer procedure may issue the single native Save As.
PASS is native continuity of the prepared NPC cargo, not autonomously acquired
cargo, a working depot, or unload. Game was not launched to verify the watcher.

Offline: dotnet run --project Offline.Tests.csproj (nine geometry/idle/anchor
controls). Build against the audited .52 D managed SDK via
-p:MeitouClientDirectory=D:/Kenshi-LEB-Test/client/0.52.0.

Outer runner: PowerShell 7 `Run-Isolated.ps1 -PrepareOnly` stages both fresh D
profiles without reserving the live lease or invoking the executable.
`-LaunchApproved` instead owns the shared D lease and runs the full staged
workflow. Only speed 0, fixed time steps, once-gated named quicksave and quit
are on its command allowlist. It never gives player or NPC orders. Cold mode
disallows quicksave. Run `Test-Runner.ps1` for actual command-handler mocks.

Package producer: Build-Package.ps1 with the audited D client and an unused
NpcFreightCold052-Package-yyyyMMdd-HHmmssfff directory. It emits the required
numeric API 11 and precise .NET entry and prints all hashes. Rebuilding does
not silently replace the runtime runner's independently pinned package.
The first isolated boot (035429529) rejected an incomplete manifest before
the observer loaded; it did not test any in-world cargo behavior.

Live D 035652870-watch: exact API 11 observer loaded and independently read
the native archive with variant 9BC2625028EBB1FA549683FD6E79C31F2F9CC2B07EBA443B34184133F592EA01.
The child advanced to t4561 and cleanly exited after its bounded stop. No
qualified continuous live actor/cargo and stationary post-motion cut was
emitted; this does not prove that the NPC stood still. No Save As, no second
process, no unload. All archive/copy hashes remained unchanged. stdout.txt
SHA-256 D4007C5036727CDA259D9A261E5B2EA19538CBFF2BB29EE9C2C385346F944C41.

Use -BindingDiagnostic for the separate pinned API-11 diagnostic package.
It records first exact live binding and bounded reason buckets, not only the
final cut. The default pinned package is unchanged. Diagnostics do not
move NPCs or add inventory and cannot authorize a save without the same cut.

Live D 040008149-watch: the verified native courier first bound at t1140.
113 live samples passed exact identity, cargo variant, slots and purse checks;
maximum XZ displacement was zero and logged order queues were empty. The
watcher closed at the motion gate, no second Save As or cold test. This is
continuous loaded custody of a stationary prepared NPC, not progress along
a native route. Do not retry this stationary seed without a valid native
route assignment. stdout.txt SHA-256 8917E085409006A499396B9358884C4718E73152A20765673A023B0BDDFAA902.
## Optional combined route-only profile

Physical read-only module pair is staged under
D:\Kenshi-LEB-Test\NpcAnnex052-ReadOnly-Package-PacedApi11\game\mods. Copy only those two
modules with full hash verification into a fresh exact D run ending in -annex
(same naming prefix as above). The route DLL SHA-256 is
4731960564BE82390FAF088D80AD6A1AF2CE5389CDC0C93864BDD7CFA3EDF9A0.
Set PHASE=annex; keep the same OPT and immutable copied Bridge-QA-Freight052
archive. Exact shell path must be KENSHI_PATH. Allow only fixed native steps
and quit; **no Save As in annex mode**. Existing second-cold runner is not
the annex launcher and retains its separate previous pinned DLL. Combined
package is not in ordinary mod list. See AUTHORED-ROUTE-D.md for known
geometry and limitations; package staging verifies hashes and not combined
live loader compatibility.

Route observer uses a dedicated async PathService only, with current NPC
radius, water cost, road preference and confirmed native carrier. It never
submits an order, calls the game's route queue, touches inventory, changes
doors, or saves. A missing/masked town, missing mesh, unopened door,
unverified surface or failed route has an independent gate. Bound wall
time/ticks; retain exact terminal state from the run. A PASS would certify
two native complete path queries and a portal observation, not travelled
distance, NPC door permission, or custody. AssetTests/Asset.Tests.csproj
uses the real packaged managed guard on D, no client or SDK process.

Annex readiness is separate from route proof. The outer runner uses 120-tick
chunks spaced by 2.5 seconds of paused wall time only until exact live custody
and native meshes are reported ready. This is not a wall wait alone: fixed
ticks let the simulation consume completed async stream jobs. Readiness is
bounded to 16 chunks (observer cutoff 1800 ticks); after ready, the separate
route budget is 39 chunks (observer cutoff 4500 ticks after readiness), and
both share a 240-second monotonic orchestration budget. Each protocol read is
also independently bounded by its socket timeout. No auto retry. RESTORE
exposes native Saved/Stored/Loaded registries and mesh flags; an absent native
record at the acceptance cap is not death or proof of permanent disappearance.

One-time exact same-profile replay: -UseExactNativeCache with -PrepareOnly
only reads and verifies the 041232014 native input, prior result and logs;
with -LaunchApproved it uses the shared D lease and creates exactly one
separate NpcFreightCold052-CacheReplay-041232014 receipt directory. No cache
or save is copied on this path. Original evidence and both native nav-file
hashes must match before and after clean completion. Abort instead of
substituting any profile or retrying. The engine may update its own other
cache files when actually run. Only live native readiness/query gates can
produce route-plan acceptance; a verified file/hash never grants it.

Exterior-only lane: `Run-Annex.ps1 -ExteriorOnly -PrepareOnly` (or exclusive
operator -LaunchApproved). Separate package NpcAnnexExterior052-Package-Api11,
DLL SHA 1DC89374228170317FC8BEF6CEA396F90748733E956AC46C96F940AD4D5A2AE9.
It cannot reuse the original closed-door cache profile/receipt and never changes
default annex package, native comparison, or cache mode. Fresh profile retains
the same read-only paced dual-zone readiness; missing mesh is a valid negative.
After exact carrier and empty owned authored site, submit only actual carrier
stance → exterior approach (55383.7,988.8585,-94834.414) on live native graph.
Check native full non-provisional response, outdoor endpoints and sampled edge
visibility, ≤1 endpoint residual and continuous actual carrier origin/identity.
Do not request any room/portal leg, open doors, or issue orders to actors.
End receipt exterior-path-query-only is not travel, access, custody or delivery.

The exterior lane also has one exact bounded cache retry from its own clean
native readiness-negative run, 042337627: use -ExteriorOnly
-UseExactExteriorNativeCache and either -PrepareOnly (pure read check) or
-LaunchApproved (D lease and a single virgin distinct exterior cache receipt).
No profile, save or native nav file is copied. The older annex cached mode
still belongs only to 041232014. This changes neither route query nor evidence
criteria. Original two native cache hashes, source slot and evidence are
independently checked before and after the replay.

## Separate naturally open vanilla shop portal diagnostic

Run-Annex.ps1 -BakeryPortal -PrepareOnly stages a fresh vanilla Sho-Battai
copy with exactly one API11 code mod; the operator may use -LaunchApproved
under the shared D lease. No native cache/profile/old receipt is reused and
no V3 data mod is staged. Package NpcBakeryPortal052-Package-Api11,
DLL SHA 136F2843F5417AD39170BD22B1D0A6609611543DE11C85A0194365CEBD596A37.
The bakery is not an authorized warehouse, and the prepared carrier's rum
must remain unchanged. Actual prior native player shop interaction touched
this standing interior position in a separately authorized paid QA run;
that does not certify this NPC can enter.

Require exact vanilla Bakery 43.11:12-Newwworld-INGAME, native owner and
available live bakery vendor, same exact disk/cold rum carrier, independently
standing carrier and exact interior point, only one intact unlocked observed
Open door and one complete read-only native route crossing it. Never open
doors, move actors, offer a purchase, transfer inventory or save. A negative
native room/merchant/door/route gate is valid. Even pass certifies a route
query in a naturally observed condition, not actual walking, entry permission,
autonomous freight, or unloading. No client has run this package yet.
