# Windows M19 city construction, repair, native cold continuation

## Scope
Stock Windows Meitou 0.52 SDK, .NET 11.0.101. Source-only v25 detached synthetic canary. No MeitouClient process, actual player-save, ordinary profile, game installation, network service, or live map. The source of Program.cs, Canary.csproj, RoleSafety.cs and NuGet.Config is unchanged versus v25. The runner is additionally Windows-specific.

## Build and independent test
Build exit 0: 0 warnings, 0 errors. Warm and cold native canary exit 0, 42+7 assertions passed. Actual native stock hashes (read-only):

- Meitou.Core.dll 226F90AC3D74529BA88273C6CB3659F141534FFACA21A29D40BDCA6884BB5EAF
- Meitou.Data.dll 48720B3967CB5A3543DBC04CCE9D39757998067787D46FBD1774A863BE96C194
- Meitou.Simulation.dll 3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4
- CoreMathSharp.dll B189661A17C1C35C09800170E784066DADFF778A4156C01E4B05A086BEC3C03D

All 8 warm arms: positive, no-producer, foreign, paused, blocked, repair, repair-foreign, repair-paused. Native miner chooses role/post at t2, operates t185; native TownWork output t195 and genuine one-unit scoped native TakeFrom pickup from stock1->0. Native builder moves 330 actual frames and spends precisely one native BuildingMaterial receipt; completion progress1/1 at t2314. No preseeded AI post or manually assigned player work. Repair fixture starts completed but damaged (0.4/1): same native selected build handler repairs at t1313 with zero material event and no pickup. Foreign/paused/blocked/no-producer controls make no work/material/progress; unrelated adjacent city/foreign sites and purse unchanged.

Cold: actual native PopulationSystem, SaveCapture and disk SaveGame.Write/Load, SaveLoader. Native stable NPC cd48f4f200000001 and original purse, precise city-built site/owner/physical material and progress0.2505557 restored; fresh authorized role completes at t1383 without new pickup or material. Exact immutable native archive SHA-256 equal across local Windows resume. This is native cold test in same canary process, not production signed external replay authority; no claim that stock NPC goods machine auto-registers or begins production after completion (nativeMachine=False).

## Actual sanitized trace
```text
NATIVE_QUARRY_OUTPUT mode=positive t=195 choice=2 post=2 op=185 minerFrames=183 output=1
NATIVE_CITY_PICKUP tick=195 realOutput=1->0 bag=1 record=1-SyntheticCityNativeConstruction052.mod
NATIVE_CITY_RESULT mode=positive t=2314 start=1 pickup=1 motion=330 end=1 aborts=0 material=1 progress=1 target=1 complete=True nativeMachine=False
NATIVE_CITY_RESULT mode=no-producer t=5001 start=0 pickup=0 motion=0 end=0 aborts=0 material=0 progress=0 target=1 complete=False nativeMachine=False
NATIVE_CITY_RESULT mode=foreign t=5001 start=0 pickup=0 motion=0 end=0 aborts=0 material=0 progress=0 target=1 complete=False nativeMachine=False
NATIVE_CITY_RESULT mode=paused t=5001 start=0 pickup=0 motion=0 end=0 aborts=0 material=0 progress=0 target=1 complete=False nativeMachine=False
NATIVE_CITY_RESULT mode=blocked t=5001 start=0 pickup=0 motion=0 end=0 aborts=0 material=0 progress=0 target=1 complete=False nativeMachine=False
NATIVE_CITY_RESULT mode=repair t=1313 start=1 pickup=0 motion=330 end=1 aborts=0 material=0 progress=1 target=1 complete=True nativeMachine=False
NATIVE_CITY_RESULT mode=repair-foreign t=5001 start=0 pickup=0 motion=0 end=0 aborts=0 material=0 progress=0,4 target=1 complete=True nativeMachine=False
NATIVE_CITY_RESULT mode=repair-paused t=5001 start=0 pickup=0 motion=0 end=0 aborts=0 material=0 progress=0,4 target=1 complete=True nativeMachine=False
PASS 42 detached native construction/repair checks
NATIVE_CITY_PICKUP tick=195 realOutput=1->0 bag=1 record=1-SyntheticCityNativeConstruction052.mod
NATIVE_CITY_COLD_PREFIX t=152 stable=cd48f4f200000001 progress=0,2505557 material=1 save=3E5D4A2E8F818362285F10CF703382A4AA2637C2206A7AE57C803EA1F4C75B87
NATIVE_CITY_COLD_FINISH t=1383 stable=cd48f4f200000001 progress=1 starts=1 newMaterials=0 sha=3E5D4A2E8F818362285F10CF703382A4AA2637C2206A7AE57C803EA1F4C75B87
PASS 7 detached native construction/repair checks
```

Reproduce from this source directory with Run-Windows.ps1 and a fresh RunRoot under D:\Kenshi-LEB-Test, using explicit local SDK11 dotnet.exe. Keep all generated FCS, saves, binaries, logs, base64 and archives local; source whitelist: Canary.csproj, NuGet.Config, Program.cs, RoleSafety.cs, README.md, Run-Windows.ps1, WINDOWS-PROOF.md.

## Independent pinned reproduction: Run-Windows.ps1

PASS stock Windows SDK SHA-256 pin, detached native canary build
PASS 42 warm assertions / all 8 arms, exact native construction and warm repair
PASS 7 native cold assertions / stable actor, exact site/material/progress, no double material
PASS sealed native cold archive unchanged before/after resume
LIMIT Not a live game, real map, installed mod or full release; NPC runtime goods machine not present in stock build
