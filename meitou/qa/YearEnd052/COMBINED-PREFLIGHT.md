# New Year QA 1.12 - combined native source preflight

Actual local time: 2026-12-31T23:49:47.4314390+03:00

All three independently tested native source experiments were checked against one existing isolated official 0.52 source corpus. Runtime workplace (7 source files), managed restock (TradeSystem.cs) and city budget (NpcTrade.cs) use distinct feature flags and no source path intersection. All original source fingerprints and exact splice anchors match.

## Actual read-only output

PASS RuntimeWorkplace Ai/TownPlaceIndex.cs pinned 2528850B2934A9EE1682CF8FB0E025CBE9EFDA757D6CA38F4D1C07455198DA75 exactAnchors=2
PASS RuntimeWorkplace Ai/AiSystem.cs pinned EFB5E5960131BA5B8B826C1D97D6E2A21468F264145F0F61A97DDF0522E36E0B exactAnchors=5
PASS RuntimeWorkplace Production/ProductionSystem.TownWork.cs pinned AF71AC1DEA6D8EAB6D8EE651F80060065D2D7170B7EE797C33CC05431A4D3F2F exactAnchors=2
PASS RuntimeWorkplace Production/ProductionSystem.cs pinned 9811F093B2E108820BB30F52A62091BAC99CF0068CB4AE42012F8100DE5EC375 exactAnchors=1
PASS RuntimeWorkplace Production/ProductionSystem.Jobs.cs pinned 13490F1F0B7D97CE236C3909A75C6BAD41F161AF4D8E9A7987885F71B7A7F5AE exactAnchors=1
PASS RuntimeWorkplace Player/HeldItemTheft.cs pinned F6FBDE93A4342589EBE71A77B5A10F02ED1A151E9D2AE64A4646C920E38364CB exactAnchors=1
PASS RuntimeWorkplace Trading/BlueprintReading.cs pinned 73362D702A37DC9F1386428AD302A2C346CECFEE9CC8B7C7E45D77A846810A9D exactAnchors=1
PASS ManagedRestock Trading/TradeSystem.cs pinned D7203434F916EF0523BF18A4CC7AE889BE1A201C00D882C9B3C3B5F0472AEC84 exactAnchors=4
PASS CityBudget Trading/NpcTrade.cs pinned D3669C325CF1AFEC2D6E8F0C6282B68D66E3001872F7DA9E73FBB5F6089A9021 exactAnchors=1
PASS 3 distinct feature flags, 9 disjoint source files, 18 exact single-match native anchors. Static preflight only; no combined assembly was compiled or run.

## Next integration gate
1. Compile a separate default-disabled engine from the nine exact replacements; metadata must omit all three QA types and calls.
2. Compile the isolated all-three opt-in engine without other private DryQa flags. Keep the existing stock binaries and individual sealed proof packets immutable.
3. Re-run each independent canary using the same combined engine SHA-256 and then verify a single actual native causal economy chain. Individual worlds and static disjoint splices do not prove behavioral compatibility or one finished mod.
4. Do not mount combined engine on ordinary Kenshi or a user save. The real D native marker/warehouse pair has exclusive CPU until it reaches terminal; combined compile intentionally deferred rather than starving it.

