# Corrected two-lot protocol reaches custody; navigation stamp changed

Packet 003415130 pin C97DABA9475618B1F2BE281A503B9F5A1A719A6522326F853E79F72A738832F7;
runtime source db50689e4c42482bf0bffba77cd7f37a6b3beef3.
Control 003441667: native MINED 5439, CONTROL 36000 quarryStock=7,
targetCount=targetLevel=output=0, no orders, native quit 36001.

Active 003557871: exact native source 0->1 MINED 5229, two local paths
5230, PICKUP lot-1 5235 stock1->0 bag0->1; held walk with 2 observed
frames 5239. At 5305 the strict stamp refused further action:
wrapper/nav/doors identity unchanged, mesh identity changed; age 76,
originDistance 33.0609 (actual actor walking). Native goal 37201 was held.
DRY2 END pass=false, delivered=0, output=0, no orders, final native
tick 5306 and clean explicit quit. No PUT. Both profiles had zero saves
and empty stderr. The earlier confirmed single-lot result remains valid;
this specific run is not a successful transport or two-lot result.

A safe next patch must not widen the existing freshness gate or re-pick
the same item. If feasible, separately validate both routes on the new
mesh while preserving exact actor/owner/token custody and native contact.
Otherwise stop with held inventory and no transfer.

- control stdout 329ED750D0E48B679A2C7030B9E979304B26BC0257036628B1EF7765A8141F67
- control journal 39933ABDAC6EF8E716A37E39A45BC5EEF0A99E549AB27F0F5B8C36C87BBFDBC0
- active stdout 7EE33AE21D845802D28D3831E7A1775D3587171BA912D9D44384AC05C8FFC810
- active journal 6771B21E2F593A2F79622389142FD3EA408DA4E1426058007A8ECEB3C1E69C35
- active failure C95B2E9DECC6DC813C917681419689995D58240643278DE74F36D5809BFA7CBE
