# New Year QA 1.6 - cumulative detached Windows regression

Actual local time: 2026-12-31T23:40:30.8693303+03:00

All ten existing independent test entry points rebuilt and ran twice against the sealed Windows stock 0.52 SDK, .NET 11.0.101. 226 checks, exit 0. No native game client launched, no original saves, no runtime mount. This is a repeatable regression envelope, not unified release acceptance.

| Suite | Checks | Scope/result |
|---|---:|---|
| Freight052.Tests | 14 | PASS quarantine survives restart |
| CivicInput052.Tests | 12 | PASS overflow and infinity refuse |
| CityPrices.Tests | 18 | 18 checks passed |
| CivicAuthoredContact052.Tests | 16 | PASS 16 native SDK source/guard checks; no game world or real actor mutated |
| WarehouseOrderReceiptAudit052.Tests | 13 | PASS 13 installed-SDK modal signature and read-only mailbox controls; no native UI/transaction mounted. |
| NativeEconomySettlement052.Tests | 25 | PASS 25 native SDK detached physical and structural shipment-receipt checks. No loaded game, UI, native write mount or economy event. |
| CityFlowV2Audit052.Tests | 52 | PASS 52 deterministic v2 serialization/lineage/receipt checks. No real save writes, native event mount or pricing mutation. |
| ProducedCustody052.Tests | 16 | Pure reducer: 16 cases passed. No native runtime acceptance. |
| Gate.Tests | 23 | PASS 23 detached route guards |
| Porter.Tests | 37 | PASS 37 offline city porter ledger cases; no game, inventory, tasks or transfer. |

Reproduce with Run-DetachedRegression.ps1 -RunRoot <fresh D-only path> -Dotnet <local .NET11 dotnet.exe>. Pins exact stock SDK DLL hashes, clears package sources, refuses reparse/outsider paths and nonfresh output. Both run logs are kept on D. Test count uses terminal aggregate where present (not double-counting raw PASS lines).

