# New Year QA 1.1 — return to Windows

The archived v25 source checkpoint was read and 1,805 SHA-256 manifest entries verified. On the existing D-only Windows test client 0.52.0, both detached synthetic canaries were rebuilt against the actual Windows Meitou.Core/Data/Simulation assemblies with local .NET 11.0.101. Build: zero errors and warnings. No game assets, player saves, installed mods, or original profile were modified. The first canary's final string contains the original Linux label; these particular runs occurred on Windows.

## Prior isolated native game result, recovered from 30 December
- Control: tick 36000, source stock8, target input0, product0, warehouse stock0, npcOrders0; clean quit.
- Active two-lot: first native mined lot at tick4835, one genuine delivery; second mined lot tick9619, then `no-strict-native-marker-approach`. No product, no warehouse save, no orders. This is FAIL, not successful delivery of two lots. No rerun or changes to original game.

## New Windows test output
UTC: 2026-12-31T20:28:35.6286586+00:00

PASS native FCS roundtrip
PASS decoded Specific/Nothing/NonUrgent exact private AI task
PASS decoded ending effect denied
PASS decoded implicit target denied
PASS decoded urgent role denied
PASS missing claim denied
PASS foreign TaskOwners denied
PASS same owner both dictionaries and exact safe record required
PASS one actual decoded package role accepted
PASS inherited urgent different-hand same code denied even before window
PASS native duplicate same hand removed by loader, only effective safe row remains
PASS native own race urgent same-code denied
PASS native own faction matching row still denied
PASS own-list and idle alone do not enrol
PASS closed hours and nonfinite weight denied
PASS exact selected record, targeting and ending rechecked at native Start boundary
PASS 16 stock Linux 0.52 ABI/FCS admission checks; no game/world/stock/chooser act-out.

NATIVE_START tick=0 actor=0.0
NATIVE_HELD tick=0 actor=0.0
NATIVE_HELD tick=1 actor=0.0
NATIVE_END tick=2 actor=0.0 reason=Displaced
PASS positive: asks=3 positive=2 starts=1 held=2 ends=1 tick=3 stockVersion=0 npcOrders=0 jobs=0 unchangedPosition=True
PASS own-list-conflict: asks=90 positive=0 starts=0 held=0 ends=0 tick=45 stockVersion=0 npcOrders=0 jobs=0 unchangedPosition=True
PASS package-conflict: asks=90 positive=0 starts=0 held=0 ends=0 tick=45 stockVersion=0 npcOrders=0 jobs=0 unchangedPosition=True
PASS own-faction-same-record: asks=90 positive=0 starts=0 held=0 ends=0 tick=45 stockVersion=0 npcOrders=0 jobs=0 unchangedPosition=True
PASS disabled: asks=45 positive=0 starts=0 held=0 ends=0 tick=45 stockVersion=0 npcOrders=0 jobs=0 unchangedPosition=True
PASS native stock chooser selected callback, held, native end and conflicts; synthetic detached world only.

Native synthetic tests: 16 checks + 5 chooser arms. Next: review strict marker recertification and port guarded native role. Full real Windows release acceptance still 0/30.
