# V3 exact paid wheat into the native private QA annex

This probe proves at most one paid physical deposit by the temporary player
test carrier. Same-faction ownership does not confer any commercial or custody
permission. A separately named permit opts this isolated actor into exactly one
eligible native 40-cat-or-less purchase and one deposit into the new fixture.
Never stage this in ordinary gameplay or use residential stock.

## Stage

Build with `Build-Package.ps1 -ClientDirectory <versions/0.52.0>
-Dotnet <established .NET 11 SDK> -NewPackageRoot
<new %LOCALAPPDATA%/Kenshi-DepotAnnexCargo052-Package-*>`. Isolated vanilla
load order is just V3 `LEBAuthoredDepot052QA.mod` plus
`LEBDepotAnnexCargo052QA.mod`.

Copy the whole exact completed V3 empty/contact acceptance slot
`%LOCALAPPDATA%/Kenshi-DepotAnnex052-Run-20261228-034331741/profile/save/Bridge-QA-DepotAnnex052`
to a virgin
`%LOCALAPPDATA%/Kenshi-DepotAnnexCargo052-Run-*/profile/save/Bridge-QA-AnnexCargo052-Warm`.
No writes to the original. Warm independently verifies the former's exact
quick.save SHA-256 `7D3241739AB1B5B9D897F79ACC62AEF02D892FCEDB4CFEAA62C874C195C5A304`
and aggregate of relative paths/lengths/file SHA-256
`D76BDC1C7F85A8763347B9442F5E256F9FABA601B7CFCADFBAC6760AA9267C2B`.
Any reparse point or different bytes refuse; no other donor or substitute.

Set isolated `KENSHI_PATH` and `MEITOU_DATA_DIR`. Set
`LEB052_ANNEX_CARGO_PERMIT=QA-ANNEX-18205206-WHEAT-ONE`,
`LEB052_ANNEX_CARGO_ACTOR=1533661-rebirth.mod`,
`LEB052_ANNEX_CARGO_SKU=1913-gamedata.base`,
`LEB052_ANNEX_CARGO_VENDOR=43.11:12-Newwworld-INGAME`,
`LEB052_ANNEX_CARGO_PHASE=warm`.

## Warm then cold

1. Cold boot the warm input archive. Before moving, require
   `ANNEX_CARGO052_BOOT` (live exact empty native annex, exact donor, actor).
   Then bring only the same sole selected QA observer to the actual exact
   Sho-Battai source vendor, valid interior/contact <=45. The probe waits
   for actual contact, observes the extant plain native wheat stack and
   the exact authorized quote, accepts only the native full 1/1 no-charge-bar
   wheat marker fixed by its authored ITEM flags, and issues one engine buy.
   Both native parties' purses change by exactly the quoted amount; source
   stock decreases one, the buyer receives that same plain variant, and the
   unrelated pack stays unchanged. Stop if current stock, price or contact
   cannot be verified; never create or stage substitute goods.
2. On `ANNEX_CARGO052_BUY` and `ANNEX_CARGO052_ROUTE` return with the same
   actual actor. Annex is the exact private new town
   `18205206-LEBAuthoredDepot052QA-INGAME`, fixture
   `44.11:18205201-LEBAuthoredDepot052QA-INGAME/0`; no vendor/home alias is
   eligible. Local ordinary-path exterior is `55383.7,988.8585,-94834.414`,
   proven contact target `55381.297,993.56323,-94973.37`. One native container
   deposit is allowed only with exact on-surface interior contact, exact
   door open and unlocked through ordinary gameplay, and a valid current
   outside→actor native path. Both relevant purses and the unrelated pack
   must remain unchanged, carrier 1→0 and depot 0→1 with identical paid
   variant. Stage no item, owner or lock changes. Separately label debug
   actor arrival if necessary; this probe never counts it as a route.
3. Only after `ANNEX_CARGO052_END phase=warm pass=True`, Save As once to
   virgin `Bridge-QA-AnnexCargo052-Cold` and stop cleanly. Cold boot that
   slot with unchanged actor, permit/SKU, `PHASE=cold`,
   `LEB052_ANNEX_CARGO_ROW_SHA256` and `LEB052_ANNEX_CARGO_BUYER_CATS`
   from the actual warm marker. `phase=cold pass=True` requires the same
   owner/layout/fixture, exact persisted and live variant+quantity digest,
   carrier zero, unchanged buyer purse, and 600-tick stable scope. Cold
   stage never issues movement, trade, door, cargo, reload or save actions.
   Verify the isolated cold slot byte-for-byte before/after. Do not retry
   native transfer or replay from an ambiguous intermediate save.

## Isolated driver

`Run-Isolated.ps1 -ClientDirectory <exact versions/0.52.0>
-IsolatedSourceGame <qa052/game> -DataPackage <V3/LEBAuthoredDepot052QA>
-CargoPackage <LEBDepotAnnexCargo052QA> -Port 38457 -PrepareOnly`
does copy, package and full donor verification only. Use `-LaunchApproved`
instead for an exclusive real run. Each invocation gets its own fresh root;
the operator never reuses a partly exercised slot.

The warm driver waits at the copied proven outdoor anchor for the exact BOOT.
Its only movement command is `order move` on the observed one selected
player. It tests ordered exterior candidates east of town, the previously
attested bridge and vendor exterior points, the vendor interior, then the
reverse outdoor points and the separately attested annex entrance/contact.
The proposed inter-site outdoor coordinates are not assumed reachable:
`arrivals.jsonl` records only actual observed native arrivals. A native
no-path or bounded nonarrival stops that run and reports the failed segment
and actual XYZ. No teleport, command to NPC, price override, door command,
fallback cargo, or fallback purchase/deposit is available. The driver
writes the exact cold Save As only after the actual native purchase and
warm custody PASS. Cold command allowlist disallows movement and Save As;
source donor, copied warm input and complete cold output are all
fingerprinted before/after. Order and route debugging are not evidence of
autonomous carriage. Even on a passing QA custody run, no release access
or commercial authorization is established.
