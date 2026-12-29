# First native porter role test: resident did not become idle

Isolated fresh CityPorter run 011903249, compiled code DLL
9EE4D576F09DA57CABC5EBDDAC0C6A3FA4E7FFA0AA35A34E7372B86E4EEB809B.
The native custom chooser role was armed, exact quarry stock1
appeared at tick5460 with existingNativeOutput=true, actor1.0.
No OFFER, START, HOLD, NATIVE_END or custody. Terminal at24001,
pass=false, reason=native-resident-not-idle, no assigned actor/nonce,
native chooser only, stockMutation=false. Explicit quit24241,
no saves, NPC orders, movement or transfers, stderr empty.

The dual-role resident was also the native quarry worker. Next isolate
a separate free resident with a native dedicated porter package and
ordinary safety/home/rest roles; keep independent actual mining role,
no forced task or stock, no modification of existing ordinary residents.

- RESULT.json 3C2D2BB2D4815BE3DB17252EC405F14F2EC656E1C0CC01677709FB89353C025F
- stdout.txt CDA0C769C826BF82E04F252A3462395820434A700BC6A76E752216B908EF2D2E
- control.jsonl 430B2F6E5B452902D26659A4B385EEA13C72AEF85B07D639383D4EE9FDAAB275
