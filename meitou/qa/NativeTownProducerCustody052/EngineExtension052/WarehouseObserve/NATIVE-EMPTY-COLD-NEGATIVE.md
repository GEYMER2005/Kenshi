# Empty native warehouse is not restored by ordinary cold load

Warm fresh 015118903: one explicit native town-machine registration, owner 103, 6x3, no duplicate, zero goods.
t60 registration passed; one native quicksave Bridge-QA-DryWarehouseEmpty052 after t166, clean exit.
Cold separate profile 015213670, copied exact slot, ordinary native --load, observer COLD-EMPTY-READONLY.
Disk native SaveGame.Load at t0 confirmed exact authored placement and owner; building state present, InventoryState null, InventoryRecords 0, Items 0.
Native logical machine absent through t1801, terminal pass=false native-cold-grid-not-present. Clean quit t1816.
Source and cold slot content unchanged, exactly 1 save, zero registration on cold, transfers/orders 0.
This is a bounded negative: empty grids are not serialized/restored by the stock path (no nonempty durability proven).
Next: investigate idempotent native empty bootstrap that never overwrites existing/loaded nonempty stock, no duplicate alias. Separate physical delivery and filled save proof.

SHA256:
- cold WAREHOUSE-COLD-OBSERVATION.json 3A9D0E0D41870A1BDCB76AC0470320924C57B3CFDF8BB218927BA970D47D11D9
- cold stdout.txt 63AE55656387245A37E2A6F46A3D52C94BA68C6B7D724AF61210E8E08B5C5319
- warm stdout.txt 16CC7569E9E9587B22753C5626579AD27B401DD4960CEF064FFAB3EA21E3B01B
