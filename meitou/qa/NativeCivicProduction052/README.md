# Native civic production: virgin seed, disabled control, active Meitou 0.52

QA only. Test code is not part of the production DLL. The only job-writing code
during the acceptance run must be the opt-in `NativeCivicProduction052` system
compiled into the actual `Autonomy` package (root commit 1a1871f or newer).
The probe never creates jobs. The control and active observers never change world
state, stock, jobs, or persisted player data.

## Automated run

In the exclusive game QA slot, use PowerShell 7:

    ./Run-Isolated.ps1 -ClientDirectory <Meitou versions/0.52.0> -Dotnet <.NET 11 SDK executable> -AutonomyPackage <new Autonomy package/LivingEconomyBridge> -LaunchApproved -Port 38445

Build the actual package separately using `meitou/Release052/Build-Release.ps1
-Slice Autonomy`. Do not pass an ordinary installed mod or a price acceptance
probe. The runner stages exactly the three release-package files plus the QA
observer. It only creates `civic-production052.json` in the staged release
directory after disabled control PASS; no normal game or save changes.

1. **Seed**: a new `Гражданин Империи` game in a copied client/profile.
   `LEB052_CIVIC_QA=seed`. Only exact native Sho-Battai `155-rebirth-INGAME`,
   active zone, same NPC owner, and an eligible witnessed existing civilian.
   The probe stages two completed exact hand-crank stone processors
   `1863-gamedata.base` on separate clear plots. QA directly seeds two initial
   stone units into the fed processor and leaves the identical twin empty.
   Records `CIVICQA052_SEED_END` with input 2/0, output 0/0 and jobs 0/0,
   `noAssignment=True`. This is debug station/initial-input preparation only.
   Runner saves to its virgin `Bridge-QA-CivicProduction052` slot and quits.
2. **Control**: cold-load the exact virgin slot with no production config.
   Mode `control`, fed/twin IDs from the seed marker. Read-only observer must
   see an eligible actual citizen and preserve live input 2/0, native output 0/0
   and jobs 0/0 for at least 1800 ticks. If cold native loading drops the input,
   that is a failed baseline, not license to repopulate it. Save bytes must match.
3. **Active**: enable the actual production class in the copied package with
   `Enabled=true`, exact absolute copied `SaveFolder` and
   `Towns=["155-rebirth-INGAME"]`, then cold-load the same unchanged virgin slot
   in mode `active`. Must log one real assignment from the production system to
   the exact fed site. The separate observer must witness that same non-player
   worker executing native `Job:OperateMachinery`, physical input exhausted and
   finished output 1 versus twin 0, with precisely one job for fed and zero for
   the empty twin. Demand another 1800 ticks without duplicate or replacement job,
   extra output or unauthorized work at the empty twin. Do not write a processed
   save in this test. The seed checksum must be unchanged after both runs.

Manual use needs a real `%LOCALAPPDATA%\Kenshi-CivicProduction052-Run-<id>\profile`,
vanilla shell, sole Autonomy package and `LEBCivicProduction052QA` package,
a copied 0.52 client, and exact `MEITOU_DATA_DIR`/ `KENSHI_PATH`. Start in
`seed` mode (new game named above), then use the exact slot for cold `control`
and `active`; in both observer modes set `LEB052_CIVIC_FED` and
`LEB052_CIVIC_EMPTY` to the marker's IDs. Allow the game to settle, pause and
advance bounded steps; the setup is not licensed to teleport actors, create jobs,
add stock during either observer phase, or repair missing inventory state.

A success qualifies actual native automatic staffing and one real local
production batch with a no-input refusal/duplicate control. It does not qualify
autonomous supply, release readiness, paid work, city-wide staffing, an offscreen
staffed job, or persisted post-output machine stock. Initial material staging is
not proof of physical delivery; a missing cold input/output is an explicit failure.
This fixture and runner were compiled or syntax-checked only at authoring time.
### Local staffing control independent of the known native cold-stock gate

Use `-PostLoadFixture` with the same arguments. Save the initial city without
creating either station or any raw input. Both control and active load the
same untouched baseline and stage the same paired NPC stations/input 2/0
inside their own new processes. The fixture never assigns a job. Compare the
verified station IDs in both runs and the actual runtime's assignment log
against the observer. This accepts loaded-world assignment/work only, not
persistent NPC stock, autonomous supply, or an end-to-end cold chain.
