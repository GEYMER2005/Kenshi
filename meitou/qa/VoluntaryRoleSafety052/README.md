# Voluntary role safety, stock Meitou v0.52.0 Linux SDK

Source-only standalone guard and FCS canary. No Kenshi base game assets, world, player data, stock, jobs, or process. Not a Windows build and not a Git change. The previous Windows commit 854c1ae remains offline-only pending integration of this guard.

Native source findings (official 0.52 source in `../offline-052/source`):

- `Meitou.Data/Gameplay/Ai/AiData.cs`: `AiTask.From` explicitly decodes priority, targeting, ending; `Specific`=0 has no initial hand, `Nothing`=0 has no ending declaration. Nonzero ending values are described as unknown behaviour; no `AiTask.Ending` use located in `Meitou.Simulation`, so this is a conservative compatibility guard, not a claim that the current SDK removes squads.
- `AiDatabase.Load` resolves inheritance and removes equal type+hand duplicates (Specific and Self are equivalent), but different-hand entries survive. Gate on effective actual live package role, reject any duplicate code across all windows, then require exact nonurgent Specific/Nothing row in its current window. This also avoids a new conflicting row becoming active while a detached offer is valid across an hour boundary.
- `Meitou.Simulation/Ai/TierRungs.cs::AddOwnLists` separately scores `AiMind.RaceGoals` beside package rows. `AiSystem.OwnGoals` includes faction/race goals; `AiDatabase.OwnListLocked` sets target Specific, and `OwnGoals` may merge faction and race weight. Therefore reject any same-code entry in the live actual `cold.Ai.RaceGoals`, even the same FCS record. The package alone is not the full chooser scope. `BoardRequests` is internal and the stock source only files native first-aid requests, not custom goals. The public ask exposes only type/target, not exact AI_TASK record; serial `Start` must independently re-read and validate exact selected record/target/ending/role/current window.
- Loader claim `GoalTypes` and `TaskOwners` both must match actual code mod owner, not merely a semantic role declaration. `RoleSafety.cs` holds the reusable narrow checks. Preserve all existing live geometry, owner, medical, matched actor, queue and stock guards; this sample intentionally performs no native act-out, job or movement.

Regression sample: `Program.cs` uses official FcsWriter/Reader, LoadOrder, GameDatabase, AiDatabase and SimulationExtensions. It creates private FCS task/package/race/faction records from scratch, no game assets or actors. Positive safe role, negative implicit target and ending, own-list and inherited competing urgent, absent/foreign claim, stale role/window and invalid weight. It is not a live candidate or native chooser proof.

Attempted compile using .NET11 and the official isolated Linux 0.52 SDK, restore completed; build execution was stopped by safety gate because it unexpectedly attempted cloud instance metadata access. No compiled DLL or canary execution was verified. Do not retry via an indirect workaround. Resume normal authorized local SDK build on Windows, or a separately reviewed offline sandbox approved for compiler execution. Linux binaries are platform variants of release 0.52, not byte-identical Windows DLLs.

## Completed safe follow-up

After the initial safety stop, the reviewed local-only build used cleared package sources (`NuGet.Config`), pre-restored local framework assets, telemetry opt-out, no restore and no compiler/build servers. Source was checked for network/metadata calls; none. Build succeeded, 0 warnings/errors. Official SDK canary then executed: **PASS 16** including native FCS writer/readback, genuine decode of Specific/Nothing/NonUrgent, rejected RemoveWholeSquads/HomeGate/urgent records, ownership claims, inherited distinct-target urgent same-code conflict before its window, actual native same-hand dedup, native own race/faction lists, absence of role, closed hours and invalid weights, exact selected task safety. No game/world/stock/chooser act-out. The earlier failed shared-server invocation was not retried.

Reproduce from this directory after local restore with cleared package sources:
```
export DOTNET_CLI_HOME=../offline-052/.cli DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 MSBUILDDISABLENODEREUSE=1
../workshop-fixture-check/runtime/sdk11/dotnet build --no-restore --disable-build-servers -p:UseSharedCompilation=false -p:MeitouSdk="$(realpath ../offline-052/sdk/Meitou-0.52.0-linux-x64)"
../workshop-fixture-check/runtime/sdk11/dotnet bin/Debug/net11.0/Safety.dll "$PWD/native-fcs-$(date +%s).mod"
```
