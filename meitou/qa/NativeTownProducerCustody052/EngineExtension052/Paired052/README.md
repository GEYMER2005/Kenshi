# Paired quarry custody test: offline staging only

The independent quarry witness is generated from the exact published vanilla observer source. The build verifies its normalized SHA-256, changes only the admission guards, and verifies that the complete Watch type remains identical. The archived vanilla observer and launch script are not edited.

The generated assembly is restricted to direct physical DryWorkshop052-Paired-*-control and -active D lab runs, with matching LEB052_DRY_MODE and LEB052_DRY_WORKSHOP=OBSERVE-PAIRED-DRY-CARRY. The preflight pins the reviewed rebuilt Simulation DLL, new exact claimed FCS sibling and both unmodified level files, and the original spectator FCS. The source loader still requires the audited D junction targets and game/client fingerprints. This builder only compiles and prints separate observer and engine hashes; it cannot assemble or mount a client.

Smoke build succeeded with the offline 47-check prototype (0 errors/warnings, no execution). That earlier engine DLL is not eligible for paired live intake; compile the observer again against the final reviewed pinned loader package. A control pass must prove independent native quarry stock appeared with no carrying or target deposits. An active pass also needs exact pickup and deposit receipts, genuine held actor and physical movement, clean explicit quit, and verified no further simulation after the accepted first deposit. A single transferred stone is not production at the refinery.

The pair launcher verifies a separately reviewed packet pin before any mount. VerifyOnly validates every byte and cannot enter the shared D lease. LaunchApproved acquires the single D lease, stages clean control then active profiles using the same audited binaries/data, and uses an exact owned loopback connection with a command allowlist. The active phase advances exactly one native step at a time and requires the final returned world tick to equal the post-Commit counter (put tick plus one). The control phase must independently find the same voluntary actor and a still-empty destination and bag at least 1,200 ticks later; no control transfer or goal may be emitted. The paired test fixtures are private and unsaved.

Verification so far: real offline packet assembly and VerifyOnly succeeded for the initial host export; no stage or process was made. Do not mount that initial packet: the final host must emit both the late control cut and a positively held walk marker after two moving frames. Paired evidence tests use synthetic logs and reject wrong token, duplicate put, missing walk, wrong tick, saves, unclean exit or mixed arms. No game acceptance is asserted.

## Passive diagnosis arm

Use an independently reviewed packet whose observer was built with diagnose support, and explicitly select -LaunchApproved -DiagnoseOnly. This runs one fresh read-only arm under the same exclusive D-lab lease, path, process, hash and no-save checks. It does not run control or active. Native step 150 is permitted because no transfer is possible; a diagnostic marker never proves pickup, transport, or refinery output. Synthetic acceptance refuses mixed/action, missing, saved and out-of-bound traces.

## Separate two-lot acceptance prototype (offline)

`TwoLotEvidence.ps1` is not wired into the launch runner or one-lot reader.
`Confirm-DryTwo052Evidence` takes the raw log, explicit arm, observed final
native tick, independently established clean quit and no-save flags, and an
explicit absolute `ControlHorizonTick` for the disabled arm. The surrounding
paired runner must establish the same test data, exact executable/build and
seed per arm, and pin a comparable horizon before evaluating each arm.
A fixture-local actor number need not equal the number in a different
fresh world; each arm binds it independently to the exact native volunteer.

Protocol additions required by this reader: one existing
`WORKSHOP052 OPERATOR` exact binding, one `DRY2_052 CONTROL` native stock
cut at the caller-pinned horizon (disabled only), and one `DRY2_052 OUTPUT`
with `actor,site,raw,product,countBefore,countAfter,levelBefore,levelAfter,
outputBefore,outputAfter`. The output tick is exactly one after the selected
strict WORK sample, and its before-count/level equals that sample. The END
must be the same tick as OUTPUT and final paused observation one tick later.
The current prototype expects one selected scope-bound WALK marker per lot and
one selected adjacent WORK marker, not generic native telemetry. Its
protocol is fail-closed until these exact rows are emitted by a live producer.
`Test-TwoLotEvidence.ps1` exercises synthetic positives and strict denials;
it cannot establish game acceptance or mod readiness.

`TwoLotArmLoop.ps1` is the separate injectable runner core, not a launcher.
An approved pinned D harness must own the lease, client, loopback and
no-save/clean-quit checks before passing its exact command callback.
It steps one native tick, joins the existing native console stdout
`stepped 1 tick(s) to N` barrier, reads newline-complete UTF-8 markers
incrementally, and stops on the first exact control/active outcome.
Missing or delayed stdout, duplicate or wrong-arm terminal evidence,
or a partial line across the barrier fails closed without further ticks.
An active failed END is a legitimate terminal boundary, not a pass.
Outputs are still provisional until the separate evidence reader gets clean
quit and no-save confirmation. Default pair staging/launch is untouched.

### Reviewed longer opt-in wrapper (no packet supplied)

`Run-Pair.ps1 -TwoLot -Packet <exact D packet> -ReviewedPacketPins <sha256>
-VerifyOnly` validates without leasing, staging or starting a client. The
packet is a virgin independent `DryWorkshop052-TwoLotPacket-yyyyMMdd-HHmmssfff`
direct D lab child with the existing three modules and audited native overlay.
Its manually reviewed PINS.json extends original host/observer/simulation SHA
pins with `protocol:"DRY2_052/1"`, integer `nativeTickCap` (18001–36001),
`controlHorizonTick` (exactly cap minus one) and `wallSeconds` (1080–1440).
There is no automatic conversion from a single-lot packet. The later
separately approved launch uses `-LaunchApproved` instead of `-VerifyOnly`.

The same pinned payload is mounted in both separately owned sequential arms.
They use `LEB052_DRY_MODE=control-two|active-two` and the sealed absolute
`LEB052_DRY2_CONTROL_HORIZON` startup value; the host must emit the existing
described DRY2 marks. A host without exact ARMED never reaches stepping, and
missing or conflicting terminal markers cannot succeed. Control must cover
active's complete native horizon. The underlying mutex, staging verification,
owned loopback, and process ownership checks are shared with the old launcher.
No packet or runtime acceptance was created by this patch.
