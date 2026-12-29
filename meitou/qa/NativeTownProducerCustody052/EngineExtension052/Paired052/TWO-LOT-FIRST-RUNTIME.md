# First two-lot protocol runtime: control passed, active rejected

Reviewed packet 235239928, PINS 2A2349A9E1EF7BC494989F833DB820C7BF1FCCFF409AD7E47F64B710581C0326.
Runner 8aca80d956812b658789de1d366354f8df04f4ca, native engine DA80DD1E0EE30975BB1CC7450E806D00A1AD412279D9A812D5FF561341E49EEB.
First unbatched control ran to 31108 then hit its 1440s wall budget; no active arm launched.

Fresh batched control 002006054: MINED 6549, CONTROL 36000
actor 1.0, quarry 7, targetCount/targetLevel/output all 0, npcOrders 0, native quit 36001.

Active 002118197: native quarry 5228, old-protocol PICKUP 5235, DRY2 WALK at 5239
(two actual frames), old-protocol PUT 5555, target input 0->1. Old DRY_CARRY052 END
at 5555 despite active-two; neither DRY2 MINED nor PICKUP/PUT/END emitted.
Source inspection shows the old receipt and terminal path remained reachable
while new two-lot observer and receipt router were not called. This is a wiring
failure, not proof of two lots or finished output. No automatic retry of this
partial world. The runner was still stepping with no correct terminal; exact
owned D child was explicitly stopped after last acknowledged tick 13123.
Active exit is deliberately marked forced, not a clean native acceptance.
Both arms had empty stderr and no created save files.

Artifacts:
- control stdout 51A15C1D08FAE4D343245C72E7B44BEAA05211364CF8AFD1A8DD9254F3427FD0
- control journal 46529DDB432A82AE437B206F62A0FD49790047A583E2DD5E7E72A10D5B2B8327
- active stdout ABCE28C5698A9C50BAC880ACFCC6B78912C7A5A1107F20F93EF737F0A91CD40C
- active journal C10FB2492883C84831537226F48B71502351A92D1C92AC55EAEC97114FC75865
- active failure record 702E31BDBD9E989675BA156B01820885A9162413CD0AD59275B2B81C60A8EB84

Fix the two-lot Commit routing; reject legacy unpaired END before another tick.
