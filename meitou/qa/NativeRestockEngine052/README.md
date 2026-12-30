# Native .52 pre-clear whole-catalogue preservation sibling (QA only)

## Actual baseline (not a suppression run)

Read-only actual native run D RestockAuthority052-Run-20261230-031819439:
- At t61 exact native Shops index reference, owner9, seller17/actor103.0,
  building43.11:12-Newwworld-INGAME, raw IsShop=false, fifteen physical
  function2/9/13 native refill grids, one shopper grid /46, no virtual stock.
- t78605 -> 78606 actual adjacent native periodic refill. Prior due78596,
  Fills1 -> 2, next due157151. Existing wheat17 -> native generated24
  -> physical24, all five previous native wheat row objects missing.
  Shopper wheat5 -> 2. Seller cats12258 -> 12448, player750 unchanged.
  Unrelated shop :14 independently observed, same exact seller and native
  identity, no trade confound. Probe pass-through generated hook wheat0,
  no stock, movement or force commands. Clean native quit.
- RESULT SHA256 97E88D1B4A3BD31990CD09A016F0AB69CE5471BC33FE7B406D3674DCE6AD65F8
  stdout SHA256 FC5FA84F89AD84434E3A6E6DF615F02590D8F2739C45B9C596ECDBAE71DFD3B3
  control SHA256 1DE7F2DB08EBCBBC190730D730394807AA09DDB9AD53450F6B095C8649F0C168

This directly witnesses native manufactured inventory, destructive existing
row replacement and purse change. It is not evidence that the new sibling
is active, nor a physically managed shop enrollment.

## Native extension design and scope

Exact source TradeSystem.cs SHA D7203434F916EF0523BF18A4CC7AE889BE1A201C00D882C9B3C3B5F0472AEC84.
Build-Offline.ps1 reads only official isolated stock .52 source, validates
SDK and exact source hash, splices private sibling in separate new D build.
Native class partial, active code compiled only under MEITOU_RESTOCK_QA.
Default build has NO RestockQa methods (verified actual PE metadata).
No runtime caller, IMod hook, Harmony, config loader, actual inventory
writer, game/client replacement, or mount. No public registration. Even
enabled engine does nothing without internal ConfigureRestockQa on an
explicitly approved fresh D-only test profile and environment; configure
is one-shot and in-memory only, with no cold enrollment.

First safe branch manages an explicitly complete native vendor catalogue,
not mixed partial SKUs. Exact native owner consent includes WHOLE business
purse and explicit source warehouse sites; no global restock policy.
Native catalogue is read from actual vendor links and allowed positive ITEM
entries, native forbidden trade culture, refuses ambiguous zero-weight
fallback/unsupported item types. Never call VendorTables.Fetch, which
mutates native shared draw table. Actual mixed catalogue requires real
same-owner receipt for every permitted SKU; no automatic enrollment from
one wheat transfer. Existing native first fill remains vanilla, after
successful native Refill + Schedule actual Fills0 ->1 + real positive
physical stock is witnessed, exact same native home/seller/shop/grid refs.
First-fill counter alone, old save, seller/template replacement or
cold world cannot authorize. Scope belongs to current native generation
only; no saved private permit or automatic rebind.

Trusted separately reviewed native transport code can call internal
BeginPickup/PickupObserved/BeginDeposit/DepositObserved only after an
actual lawful source/carrier/contact authorization. This hook has no
pickup/drop writer. Source must be approved same-owner exact native
TownWork storage, no alias into shop or another fixture/machine. Carrier
is real other living free, uninjured same-owner actor without order queue,
not stationary seller; native source work contact and exterior surface,
native deposit must be at exact physical own fixture in correct native
building, strict native reach and unlocked fixture. No door/lock change.
Actual one native object and immutable intrinsic variant, exact source
one row removed, actual same carried bag object added, later same bag
item removed and exact native shop grid object added, all other rows
unchanged and same-tick receipts, same seller purse. No interleaved
target stock change, duplicate/merge/replacement, bulk, stale identity or
paid foreign transaction. Movement/contact of real native transport and
upstream real production/stock receipt must independently be verified by
that trusted host; existing source physical stock does not prove its
production. No host transport currently integrated, no enrollment from
detached tests. If unlocked native actual contact is never reached or a
complete catalogue is not physically supplied, no managed mode.

Once EVERY exact catalogue SKU has actual verified internal physical
supply receipt in same native genesis generation, the hook runs ONLY
at that exact periodic RefillBuilding before OpenBoxes, ClearBoxes, Roll,
ReportFill, ItemsGone and SetPurse. Complete original physical native
grid identity/owner/order, no virtual/counter/fixture/machine/actor grid
alias, same actual native seller and template, all loaded, no held item,
unsettled/active window or interior conflict. Same authorized business
but incomplete/stale evidence waits without clear; replacement/retired
actor revokes before native branch, no transfer of old authority to new
owner. Incomplete initial/partial catalogue never suppresses native.
An enrolled exact due cycle returns true without touching ANY physical
rows or purse or locks, so native outer Refill calls ordinary DailyRestock
.Schedule exactly once. Native Fills does NOT increment: no roll occurred.
Separate bounded QA suppression count and read-only status; not a fake
native filler count. Existing goods and cats untouched; no generated
money, no copy-register false removal. Unrelated shops and other initial/
loot/bag paths remain vanilla. Actual suppression and cash preservation
still require runtime witness. No live mount in this commit.

## Verified artifacts

Build-Offline.ps1 -VerifyOnly exact source splice PASS. Actual disabled
and enabled Meitou.Simulation source builds from official local .52 source,
zero errors/warnings on disabled compile. Enabled detached native test
program 28 PASS (including actual disabled PE no QA methods; actual
enabled IL pre-clear ordering before native opening/clear/roll/purse;
actual outer native schedule before genesis witness; explicit complete
catalogue and source/purse; actual native Inventory same-object receipt,
alias, duplicate, copied token, nonadjacent, concurrent target, bulk and
purse-change refusals). Synthetic detached setup only; no source goods
invented in game, no real native user world touched.

D NativeRestockEngine052-Build-20261230-032605679:
- disabled-Meitou.Simulation.dll F09AC21A7623BDE6886D8B50FEDEF6F9931C360BB8CFA26EB2591B4F647E86E0
- enabled bin/Release/net11.0/Meitou.Simulation.dll
  92BBCD9346214B9261B8D9F0667FEDFFE2BD7CC2540251A4D90440118839E845
- exact patched TradeSystem.cs EE7821F110B2FE33B6CC6A0655EE330D3A5061A99D5495647983479AC4537F4D

Next only when root has authentic lawful native transport into an exact
authorized whole-catalogue shop: separate new isolated QA host/receipt
integration, actual native scope/first fill and independently witnessed
every SKU supply, paired ordinary unrelated control. Cross real due:
same exact rows and purse remain, no ItemCreated for target, unchanged
native Fills, one schedule moves due, unrelated native refill continues.
Repeat sold-out physical legitimate sale/currency receipt, replacement
negative and other owner control. If no eligible catalogue/transport,
bounded negative. Do not mount this engine on ordinary game or claim
release, cold persistence, generic mixed-SKU selective suppression, or
completed economy.
