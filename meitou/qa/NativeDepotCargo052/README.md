# Authored private depot physical-custody QA, Meitou 0.52.0

This probe never spawns, gives, reconstructs, or copies cargo. It tests one
engine trade and one engine container deposit in a copied QA game, with the
player observer explicitly acting as a temporary test carrier. It does not
test autonomous NPC logistics, production, or retail integration.

## Build and stage

`Build-Package.ps1 -ClientDirectory <exact versions/0.52.0>
-Dotnet <established .NET 11 SDK executable> -NewPackageRoot
<new %LOCALAPPDATA%/Kenshi-DepotCargo052-Package-*>`

Use only data mod `LEBAuthoredDepot052QA.mod` **V2** and code mod
`LEBDepotCargo052QA.mod` in a separated vanilla shell/client/profile.
Take the full sole allowed donor
`%LOCALAPPDATA%/Kenshi-DepotDiscovery052-Run-20261228-032246843/profile/save/Bridge-QA-DepotDiscovery052`
from the live empty cold PASS. Reject reparse points, copy (never open for
write or move) to a virgin run under
`%LOCALAPPDATA%/Kenshi-DepotCargo052-Run-*/profile/save/Bridge-QA-AuthoredDepot052-Warm`.
Hash the complete copy against the donor and verify donor unchanged afterward.
The warm probe independently requires exact `quick.save` SHA-256
`23E65CABD49184E6DB17DD14839DAF60DBA0565BB543C9CAC5EF02BD170DFE43`.
The original slot has one native player character, record
`1533661-rebirth.mod`, and no persisted LastingIds pool. Warm and cold bind
the same exact sole player record; no lasting ID is minted to make this work.

## Warm, then cold

Set common environment `KENSHI_PATH` to isolated vanilla shell,
`MEITOU_DATA_DIR` to this run's exact profile, and:

- `LEB052_DEPOT_CARGO_PHASE=warm`
- `LEB052_DEPOT_CARGO_ACTOR=1533661-rebirth.mod`
- `LEB052_DEPOT_CARGO_SKU=1913-gamedata.base` (wheat)
- `LEB052_DEPOT_CARGO_VENDOR=43.11:12-Newwworld-INGAME` (earlier native cold
  sale witnessed separately; current stock is revalidated).

Cold-load the **warm** input slot headless. Select exactly the sole QA
observer and use normal QA movement to meet the exact seller within 45 world
units, both in that vendor's native building interior. The probe requires the
empty intended grid and no existing copy of this SKU in the carrier. It
opens one native trade, validates an extant exact plain stock row at current
price, issues one buy, and requires one delivered native trade receipt,
vendor stock -1, bag +1 with unchanged item variant, and conserved money
between purchaser and seller. It will refuse instead of supplying test
items. It logs `DEPOT_CARGO052_BUY` and `DEPOT_CARGO052_ROUTE` on success.

Move the actual QA actor to the logged point inside the separate new QA
depot. Require exact native interior, physical distance <=26, vertical
difference <=10, active/loaded/requested, correct native current faction
owner and layout, no live/stored home/shop aliases, and no lock bypass.
The probe submits the one ordinary `PutInMachine` command, which the
native ProductionSystem routes through ContainerAccess/PutInContainer for
this exact registered fixture. Only the exact `phase=warm pass=True`
proves a completed transfer: carrier 1→0, depot 0→1 with same plain variant,
unchanged payer/seller purses through deposit, and native JSON row digest.
No retries, auto-save, special container writes, or manual inventory moves.
Only after that terminal marker, save once as new
`Bridge-QA-AuthoredDepot052-Cold` and stop cleanly.

Restart same profile, same mod set, exact **cold** slot, and use
`LEB052_DEPOT_CARGO_PHASE=cold` with the same actor/SKU plus values copied
from the actual warm marker `LEB052_DEPOT_CARGO_ROW_SHA256` and
`LEB052_DEPOT_CARGO_BUYER_CATS`. The probe does not respond to buy events
or issue commands in cold. Require exact disk parent sidecar, matching exact
live single plain record and canonical complete row JSON from the warm
receipt, buyer purse unchanged and same carrier with zero cargo for 600
ticks. No container commands or saves in cold; independently hash the
complete cold slot before/after. Only `DEPOT_CARGO052_END phase=cold pass=True`
counts. A pending marker or missing contact may be investigated without
staging goods, relaxing owner checks, or interpreting a refusal as delivery.
