# First real two-lot native refinery output; formal spectator gate failed

Meitou 0.52 isolated pair packet 004441167, PINS
C84F954B920A638C2A4D36180915C18B3AD1B9A49525DF69D9D53A2AF1ECEA4D.
Runtime code ee2c9d15c00209ad1440169d52782d48a4222786.

Control 004535777: MINED 5349. At 36000 quarry stock 7, input/output
0, npcOrders0. Normal explicit quit 36001; accepted PAIR-TWO-ARM.

Active 004746212, same actual actor 1.0, exact quarry to manual refinery:

| Lot | MINED | PICKUP | Held native walk >=2 frames | PUT | Target count |
| --- | ---: | ---: | ---: | ---: | --- |
| 1 | 5229 | 5235 | 5239 | 5547 | 0->1 |
| 2 | 10546 | 10560 | 10564 | 10878 | 1->2 |

Each source independently went 0->1 then 1->0; each same-token pickup
and deposit proved bag 0->1->0. ACCUMULATED t10878 Count2 Level0 output0.
Native worker operated exact machine (row OperateMachinery, Operators1)
and actual Count+Level decreased. At 27732 remaining Level .002031804,
output0; at 27733 Level .0019095832, output1 (580-gamedata.base),
native END pass=true delivered2 output1. Final observed tick 27734,
native quit command acknowledged, stdout normal quitting. No saves
or stderr in either arm. No orders; no duplicate, two-lot receipt
reader independently accepted both arms and exact final ticks.

Important: outer active pair remains pass=false because its unrelated
player spectator anchor test allowed max 5 units per axis. Initial
c:0.0 (56300,972.3,-94020); final same alive/selected idle, no combat
(56297.2,973.3,-94025.7). The Z offset 5.7 fails the predeclared limit.
Do not reinterpret PAIR-ARM or claim the full formal pair passed.
This is direct native two-delivery and output evidence, with separate
formal runner defect/strict anchor rejection under investigation.
No recertification marker was emitted; new mesh recovery not proven.
Release and general mod compatibility remain unverified.

- control PAIR-TWO-ARM 38F17B530C28E823BF4E7F0AFFAF877F1E44EA8E2A0E1D3744ED7E8B02777C65
- control stdout 22C1018B871358EDAEC436CB41F6B44CFF39FCC130DC8F1AC817518FDFA5F1DB
- control journal 39933ABDAC6EF8E716A37E39A45BC5EEF0A99E549AB27F0F5B8C36C87BBFDBC0
- active stdout 29B635646511580F3231C1E3A27BB5025584428F0F94C44333CDB1FF5C8237FE
- active journal 9BEBD017D3699879B3DB5E8CA116C6517D7E160D8D6C82B97B8597F7A6E006DC
- active failure 5D09B3CD377456D689FABB62496911F2B2570507997628028D5629E2D234F6D5
