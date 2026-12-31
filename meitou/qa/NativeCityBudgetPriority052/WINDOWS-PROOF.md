# Windows M21 native city budget priority canary

Scope: detached synthetic Windows SDK run. No game launch, original save/install, user profile, real city state or live release. Original v25 canary/QA gate source unchanged; Run-Windows.ps1 is the new Windows-specific runner. Stock Windows Meitou.Simulation.dll pinned SHA-256 3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4, and exact original NpcTrade.cs native splice source D3669C325CF1AFEC2D6E8F0C6282B68D66E3001872F7DA9E73FBB5F6089A9021. The source root is the existing local D-only official-source lab derivative with conditional DryQa seams. The DryQa flags are not enabled in these builds. Only the exact NpcTrade hook is added under LEB_CITY_BUDGET_QA; default build does not compile CityBudgetQa. No claim that these rebuilt engine binaries are stock official releases; they are test artifacts only.

## Enabled result
Engine and independent canary built successfully, 0 warnings, 0 errors; native test exit 0, exactly 98 assertions. Both actual native shoppers and stock control seek their own authored shopping role. The exact opt-in enrolled authority binds only one buyer/purse/seller/town and exact physical stock, using actual current medical state and native quotes. Actual seller and buyer purses conserve total; per-tick physical stock plus exact receipts conserves units. No generated goods or money during simulation. Rebuilt engine SHA-256 9CE2AFD9C19F060B3E9999E76ED1757F715F347D7563AF622FF5B313BAB19280.

| Arm | Native buyer | Native seller | Observed actual sale |
|---|---:|---:|---|
| vanilla hungry | 60 -> 0 | 1000 -> 1060 | material |
| enrolled hungry | 60 -> 0 | 1000 -> 1060 | food |
| enrolled hungry, no cash | 0 -> 0 | 1000 -> 1000 | none |
| enrolled hungry, no food | 60 -> 60 | 1000 -> 1000 | none |
| enrolled healthy | 60 -> 0 | 1000 -> 1060 | material |
| enrolled injured | 60 -> 0 | 1000 -> 1060 | medkit retained |
| enrolled hungry + injured | 60 -> 0 | 1000 -> 1060 | food |
| enrolled hungry, rich | 180 -> 0 | 1000 -> 1180 | material + medkit + food; Fed=0.5 |

A native NPC purchase may consume from the shop shelf without placing the item into buyer inventory (retained=false). This proves native paid sale/real stock/purse outcomes, not that every specific hungry NPC is physically fed. The rich arm actual retained food is eaten via FeedSystem. This is a narrow personal budget priority gate, NOT city treasury, cross-town trade, general automatic food distribution, cold persistence, runtime Harmony integration or production release.

## Actual enabled trace
```text
NATIVE_BUDGET vanilla-control quote=60 purse=0 seller=1060 shelf=16-SyntheticCityBudget052.mod,15-SyntheticCityBudget052.mod sales=1-SyntheticCityBudget052.mod retained=False hunger=1 fed=0
NATIVE_BUDGET hungry-limited quote=60 purse=0 seller=1060 shelf=1-SyntheticCityBudget052.mod,16-SyntheticCityBudget052.mod sales=15-SyntheticCityBudget052.mod retained=False hunger=1 fed=0
NATIVE_BUDGET_METRICS hungry-limited deferred=178 unpriced=176 passed=1
NATIVE_BUDGET hungry-empty-purse quote=60 purse=0 seller=1000 shelf=1-SyntheticCityBudget052.mod,16-SyntheticCityBudget052.mod,15-SyntheticCityBudget052.mod sales= retained= hunger=1 fed=0
NATIVE_BUDGET_METRICS hungry-empty-purse deferred=178 unpriced=0 passed=1
NATIVE_BUDGET hungry-no-food quote=60 purse=60 seller=1000 shelf=1-SyntheticCityBudget052.mod,16-SyntheticCityBudget052.mod sales= retained= hunger=1 fed=0
NATIVE_BUDGET_METRICS hungry-no-food deferred=178 unpriced=178 passed=0
NATIVE_BUDGET not-hungry quote=60 purse=0 seller=1060 shelf=16-SyntheticCityBudget052.mod,15-SyntheticCityBudget052.mod sales=1-SyntheticCityBudget052.mod retained=False hunger=3 fed=0
NATIVE_BUDGET_METRICS not-hungry deferred=0 unpriced=0 passed=3
NATIVE_BUDGET injured-limited quote=60 purse=0 seller=1060 shelf=1-SyntheticCityBudget052.mod,15-SyntheticCityBudget052.mod sales=16-SyntheticCityBudget052.mod retained=True hunger=3 fed=0
NATIVE_BUDGET_METRICS injured-limited deferred=1 unpriced=0 passed=3
NATIVE_BUDGET hungry-injured-limited quote=60 purse=0 seller=1060 shelf=1-SyntheticCityBudget052.mod,16-SyntheticCityBudget052.mod sales=15-SyntheticCityBudget052.mod retained=False hunger=1 fed=0
NATIVE_BUDGET_METRICS hungry-injured-limited deferred=178 unpriced=176 passed=1
NATIVE_BUDGET hungry-rich quote=60 purse=0 seller=1180 shelf= sales=1-SyntheticCityBudget052.mod,16-SyntheticCityBudget052.mod,15-SyntheticCityBudget052.mod retained=False,True,True hunger=1 fed=0,5
NATIVE_BUDGET_METRICS hungry-rich deferred=0 unpriced=0 passed=3
PASS 98 exact native city budget assertions
```

## Disabled/default-excluded control
Engine and independent canary both build 0 warnings, 0 errors. Native control exit 0, exactly 11 assertions; policy type absent, original unregistered hungry shopper buys material for 60 cats (buyer 0, seller 1060, food + medkit remain). No QA owner gate compiled or registered. Rebuilt default-disabled engine SHA-256 FF8C65A41A9CBE3EC4E961F2F4CDED004780AA629BFCE9AECC6BE2455660EBC7. The Windows runner compared engine binaries to the canary copies by SHA-256 and executed both modes in separate fresh detached directories.
```text
PASS QA seam presence exactly matches requested mode
NATIVE_BUDGET vanilla-control quote=60 purse=0 seller=1060 shelf=16-SyntheticCityBudget052.mod,15-SyntheticCityBudget052.mod sales=1-SyntheticCityBudget052.mod retained=False hunger=1 fed=0
PASS 11 exact native city budget assertions
```

Run-Windows.ps1 overall exit 0. Total 98 enabled + 11 excluded native assertions, four clean builds. Reproduce from source directory with an explicit local .NET11 dotnet.exe and unique fresh RunRoot under D:\Kenshi-LEB-Test. Keep all generated patched source, DLLs, logs, fixture FCS and temporary archives out of Git.
