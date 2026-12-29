# Warehouse entrance diagnostic did not emit

Fresh exact read-only run 013651462 with EntranceDiagnostic package.
Native ARMED t0, no ENTRANCE rows at all (entrance=[]), GRID/GEOMETRY
null, END t1801 no-qualified-native-warehouse pass=false; didRegister
false, stock staged/orders/transfers zero. Explicit native quit1816,
no save or stderr. The missing entrance samples are a diagnostic wiring
or earlier schedule gate issue, not evidence that the actual physical
fixture is absent. Fix diagnostic entrypoint before attempting a new
observation. No automatic registration, no shadow grid.

- WAREHOUSE-OBSERVATION.json B8A49FAD786BBF8CF034B185BEA5CA606DE538F0FDFE34300E5C30146AC5B0AD
- stdout.txt E7D85B3AA18C2F71892CC350011F6820F2D5C4262527D2C20F70F3AAD0D6A98A
- control.jsonl 8EF6E4399BA4658D819F939831E4C9EBDD850BD6A2C434F5CA3A150580F71B05
