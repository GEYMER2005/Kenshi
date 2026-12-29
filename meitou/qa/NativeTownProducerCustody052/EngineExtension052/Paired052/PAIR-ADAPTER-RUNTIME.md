# Live dry-workshop result with the native navigation adapter

Tested commit 929766ce9161e5b1c317ea763e7b6a40a5d321a2 on fresh isolated Meitou 0.52 profiles with the same pinned fixture, independent observer and reviewed replacement simulation. Ordinary game and saves were not touched. Neither isolated arm wrote a save.

| Arm | Independent native evidence | Verdict |
| --- | --- | --- |
| Control 060849031 | Civilian 1.0 produced the first raw stone at tick 5798. Control tick 6999: quarry 1, bag 0, refinery input/output 0/0, orders 0. Native quit at 7051; terminal JSON passed. | Control passed. |
| Active 061153373 | Civilian 1.0 began operating the exact quarry at tick 464. Tick 4515: progress 0.8456141. Tick 4905: host reported scope not ready. Tick 7384: native observer again read the quarry (0 units, progress 0.9273519, no longer operating). Progress stayed unchanged at each later observer sample through tick 14584. Host again reported scope not ready at 15348. | No observed first raw stone, qualification, pickup, walk or put. No live child was left; last native stepped reply tick 17357, no terminal JSON or recorded quit. Interrupted/inconclusive, not a clean negative transfer test. |

The active run did not reach the input condition for exercising the adapter correction on native stock. Scope-not-ready includes multiple predicates and does not by itself prove streaming or a schedule decision. The same native stdout records Skimmer #203 attacking the exact quarry volunteer #1 at tick 4763, and the volunteer counterattacking in self-preservation at tick 4905, the tick of the first rejected scope. The native carry scope explicitly requires InCombat:false, Fleeing:false and a non-incapacitated worker. The combat interrupted mining before the first unit; the trace does not establish why the worker did not resume after that interruption. The next controlled step is a read-only diagnosis that distinguishes quarry/target availability from the exact worker's job and operator transitions before the first unit, without staging stock, forcing a job, or replaying the active arm blindly.

SHA-256:
- Paired pin file: 30A7C783261AE5CAC3125921CFF191E4F63B1DD7F3386C72C78A5ADB19A65192
- Bound simulation: 5C78A8F5E7C0F83F54095237B045390AC299B10278D62C9EEA532C1FB7A99F0E
- Control terminal JSON: 07AE31110246CFBEB254E03F387E153E817FED14432206C0D9EE713E10F2A65B
- Control stdout: 702491328DB3AF7633DCD71F2F4B713E20B59F8C203A47B689FE1D994E8980D7
- Active native journal: D6C621856579076685090F444D846BFAEEC792394B442B0EE7BBF83DB639715B
- Active stdout: 18D18791A7417A408CD63396C1D89A33CE33E2C73D9B986B46F94FC37D569931
