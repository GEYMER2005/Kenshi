# First real quarry-to-processor delivery

Isolated Meitou 0.52, packet 233436817, PINS.json SHA-256
CD63ED11D4F7E4803D1011966863D80AF63889775AAD09843456F0AA771CD30E.
Runtime source: eacbbdf582a5cc4c0305a1de1dd8130c0c73caa5.
All 65 source checks passed before launch.

| Arm | Native events |
| --- | --- |
| 233443811-control | Worker 1.0 produced stone at 5918. At 7119 quarry 1, bag 0, refinery input 0, output 0. Clean quit 7201. |
| 233605404-active | Same worker produced stone at 5228. Both paths accepted at 5230. Native start once. At 5235 picked lot-1 of 1515-gamedata.base: quarry 1->0, bag 0->1, input 0. At 5239 still held the task and had two verified moving frames. At 5556 put exactly the same lot: bag 1->0, refinery input 0->1. Clean quit 5557. |

Both arms passed the native barrier and acceptance contract, had empty stderr,
wrote no saves, and issued no NPC orders. The active final tick was exactly
deposit + 1 and the test observed zero refinery output. This proves one
delivery in the isolated fixture, not a second delivery, autonomous
refining, unloaded operation or general mod compatibility.

Next: prove two independent native quarry outputs, certified transport of
each distinct lot, then observe actual NPC operation, raw consumption and
finished building-material output. Never substitute staged inventory.

Artifact SHA-256 (control, then active):

- PAIR-ARM.json: 32A2208B0208EF33905C1E1BAAA58D9899CB5A1D894842DA13A8D37A7F38671B / A1E5A443A499CD93860EA92705635DB86709D8803B21C6B4BC0B908B5DD9E4CF
- stdout.txt: 2EDB2EAB7E6FDCDF0D9331D462EA125D2B5ED52D2149FF144BD0C9EE0A4D1CC5 / 89B4017A9999945B3C91F7F69E1A53413834ABFDD4384657BCA14E5D4AB64C90
- control.jsonl: F838BA8BE9322E823579E65A525B9E083EC386604F1569A6942FCCD999A9DDB8 / DC5A9CC75CB1009DE2DF06D5E96564FD0513FBD9930C79A847FF94ABC7DEB92A
