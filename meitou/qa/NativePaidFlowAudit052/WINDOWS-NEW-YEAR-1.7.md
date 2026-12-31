# New Year QA 1.7 - exact native physical sale receipt

Actual local time: 2026-12-31T23:41:22.0856216+03:00

Old audit accepted a substituted same-variant remainder despite exact purse delta. New source pins object and physical cell identity and denies cross-inventory aliases, reused source singleton, nonfinite variant fields and movement between callback/terminal. The prior sealed live package is historical, not re-sealed or mounted.

## Main checkout independent rerun

- NativePaidFlowAudit052.Tests : 
PASS 72 SDK/pure and detached stock native transaction checks; no installed-game launch, no release mount or pressure intake.

- CityFlowV2Audit052.Tests : 
PASS 52 deterministic v2 serialization/lineage/receipt checks. No real save writes, native event mount or pricing mutation.

- Collector.Tests : 
PASS 14 native SDK detached collector/identity/reconciliation checks, no live world.

Actual direct native NpcTrade.Buy in four synthetic native worlds moved 36 cats each with exact stock debit; 3 negative cases produced no callback/payment. A retained good is a new native buyer item and not double-counted. V1 pressure intake is still not durable/idempotent; no production price sink is mounted by this change.
