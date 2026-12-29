# Native exterior resource storage exists by record but no inventory registered

Fresh OBSERVE-only run 014006426, fixed scheduler source
c22e162c643104fa3962ac6214c2abe34f577464. ARMED t0; exact town/owner
record matched owner index103, nonplayer.
At t15 and t360 all three placements have unique count1, exact records
2073 quarry, 1863 processor, 2940 warehouse, owner103, undestroyed,
active=true loaded=true awaits=false. Native quarry/refinery TownWork
registered; storage 44.11:18205540-LEBDryWarehouse052QA-INGAME had
machine=null, grid=false, native possible alias list empty on both
samples (also absent t0). Exact one free NPC observed; quarry Operators1
at360, both native source/target counters0. No grid or contact proof.

END1801 no-qualified-native-warehouse, didRegister=false, native quit1816,
no saves/orders/stock staged/transfers, stderr empty. This establishes
the observed exact placement was not auto-registered as a warehouse grid
and no matching fixture alias was seen in this bounded fresh run.
Separate prospective explicitly armed registration-only test may
materialize an official native empty grid after repeated actual alias
absence and exact owner/record; not an existing storage success, no
automatic fallback, no registration in this run.

- WAREHOUSE-OBSERVATION.json 80A277E8DD5F063C13A9315DA4355D9C46424137D3AF1769CA6D9F293E400FE9
- stdout.txt AE62268AC617A213F765851D35DF72667E2E9ADED4B31C890ED21CDC4B5B4B6B
- control.jsonl 8EF6E4399BA4658D819F939831E4C9EBDD850BD6A2C434F5CA3A150580F71B05
