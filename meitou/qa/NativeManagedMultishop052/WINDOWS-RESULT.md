# Windows 0.52 managed shop restock proof, New Year QA, 31 December 2026

The v25 independent native-managed-multishop052 source-only experiment was transferred and rebuilt on Windows against the actual isolated D-lab .52 SDK. No live game or original player saves were loaded or mounted. Official prior source `FoodSaveRead052/MeitouClient-0.52.0/src/Meitou.Simulation/Trading/TradeSystem.cs` pinned SHA256 `D7203434F916EF0523BF18A4CC7AE889BE1A201C00D882C9B3C3B5F0472AEC84`; Windows stock Meitou.Simulation.dll `3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4`. Four native source splices require the exact byte-matched stock source and each old anchor exactly once. New seam remains `LEB_MANAGED_RESTOCK_QA` opt-in compile and no runtime registration in ordinary game.

Windows enabled actual engine and detached canary built with .NET 11.0.101, zero warnings/errors. Exact enabled rebuilt DLL SHA256 `F21FAB48808B18558D0E1891B1588A3FCD26245372407294259D68965968959D` equals the actual canary's copied dependency; splice SHA256 `076CAAED0C8519F1C186E4CCB56C3ECAB1350543D44E17BDDD69B49EEDF86417`. Initial test launched from wrong working directory was refused by the unmodified canary's fresh scratch path guard, before fixture creation. Re-ran same DLL bytes from exact isolated canary directory; all 41 native assertions PASS. Windows reproducer corrected to use `Push-Location` guarded by `finally`. No synthetic speed/timer assignment used to skip actual periodic dues; native World.RunTicks and DailyRestock scheduling run normally. Explicit synthetic starting physical lots and the changed-generation/nonce controls are test setup only, not production output or legitimate live supply authority.

Scope is warm detached singleton ordinary FCS catalogues, two independently enrolled native shops and two untreated controls plus capacity/foreign controls. Enrollment requires actual native generated genesis observed, physical source→bag→counter transfer and native exact paid window/shelf writeback; supply alone does not enroll. Native original due cycles 1200/2400/3600/4800/7200: managed shops retain valid goods/purses and remain empty after sale without generated units/cats; unrelated controls refill natively. Distinct foreign merchant at old location retains native genesis, old authority cannot be inherited; same known stale generation quarantined; capacity limit16 preserves ordinary overflow control genesis and known B exact due. This is not a full live NPC production/shipping/market, cold multi-shop durability or release acceptance.

# Actual Windows canary trace

```text
PASS distinct native town/owner/shop/SKU scope
PASS all four actual native genesis before enrollment, same deadline
PASS foreign owner/SKU/source cannot cross-enroll distinct shop
PASS A actual physical first supplier receipt alone does not enroll
PASS A native paid genesis removed exact physical counter
PASS A exact native paid lot arm
PASS A real native paid terminal/shelf/bag/purse and one-use gate
PASS A paid lineage cannot activate B
PASS B actual physical first supplier receipt alone does not enroll
PASS B native paid genesis removed exact physical counter
PASS B exact native paid lot arm
PASS B real native paid terminal/shelf/bag/purse and one-use gate
PASS two independently paid managed native shops, two global nonce identities
PASS same exact native due before tick 1200
PASS two independently indexed native same-tick due guards, original schedule
PASS both unregistered controls actual normal native generated stock
PASS simultaneous empty managed due no stock or cats
PASS stale consumed physical tokens refused
PASS cross-shop duplicate physical receipt nonce refused before transfer
PASS two new distinct actual physical debit/credit in same world
PASS same exact native due before tick 2400
PASS two independently indexed native same-tick due guards, original schedule
PASS both unregistered controls actual normal native generated stock
PASS both actual supplied goods preserved at simultaneous native due
PASS A exact native paid lot arm
PASS A real native paid terminal/shelf/bag/purse and one-use gate
PASS B exact native paid lot arm
PASS B real native paid terminal/shelf/bag/purse and one-use gate
PASS same exact native due before tick 3600
PASS two independently indexed native same-tick due guards, original schedule
PASS both unregistered controls actual normal native generated stock
PASS same exact native due before tick 4800
PASS two independently indexed native same-tick due guards, original schedule
PASS both unregistered controls actual normal native generated stock
PASS two further native empty due intervals after both real paid sales
PASS bounded world keyed registry exact due hit count, no global suppression
PASS stale same-anchor shop generation quarantined; B unaffected
PASS distinct new durable merchant same home native genesis unchanged; B unaffected
PASS foreign new durable seller at old managed home cannot receive historic enrollment or new QA supply
PASS actual native candidate saturation bounded at16, all overflow controls retain native genesis and no managed eviction
PASS known B still exact native due preserved under candidate-cap saturation
NATIVE_MULTISHOP tick=7201 A=8658 B=8712 hits=11 candidates=16 Bstock=0 Bfills=1 player=19280
PASS 41 actual native independent managed-shop checks; no game.

```

Reproduce only in isolated D-lab from this source directory with `pwsh -NoProfile -File Build-Windows.ps1 -Dotnet <local .NET11 dotnet.exe>`; `NuGet.Config` clears sources, source/SDK pins and fresh directories checked. The script creates no original-game files and launches no native game/client. Do not mount engine DLL or synthetic FCS or publish any build/runtime output. Source whitelist only: README/Windows report, two reproduction scripts + config, engine source/Splice Python/project, canary source/project, PE source/project.
## Independent compile-out gates

Disabled official source build, enabled source build, canary build and PE test build all ended with 0 warnings, 0 errors. Disabled actual Windows DLL SHA256 `1BEF91231F3FB9FEA6A8B9612714D368EB6A7C9C69D44965AD9E39F90E82E93A`. The native metadata probe verified both enabled present and disabled absent for the exact QA registry, physical transfer primitive, `TrySkip`, `ProtectHomeFill`, `ProtectEmptyHome` and `NoteShopGeneration`. It did not rely on a boolean flag alone:

```text
PASS PE enabled exact type/primitive/seam absent=False
PASS PE disabled exact type/primitive/seam absent=True
```

Final verified result: **41 actual native Windows checks and 2 independently compiled PE checks PASS**. No release mount or live game.