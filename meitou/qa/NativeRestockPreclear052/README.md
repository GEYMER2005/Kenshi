# Prospective exact pre-clear restock authority (QA only)

This is a pure, default-off decision and receipt contract. It does not patch
Meitou, create, delete, move or sell items, handle a live shop or change its
purse. The existing actual SDK audit in ../NativeRestockScope052 verifies
that IStockFillFilter alone deletes physical goods even on empty generated
fill. This independent contract advances that finding into an explicit
native extension design, not a released mechanic.

## Actual source boundaries

In the authorized .52 engine archive:
- Trading/TradeSystem.cs:848-891 StockSquad calls SettleView then retires a
  dead building/bag trader (physical stock remains) or non-trader, separates
  MakeShop (1001) genesis from due Refill (1403). Refill calls
  DailyRestock.Schedule after a successful operation.
- RefillBuilding (1465) tests held/pending and interior conditions,
  but BoxesOf's all flag is discarded, OpenBoxes (1298) unlocks every
  stock container before filtering usable grids. The clear-all fix first
  clears all containers, then PlaceFill (1516) clears usable again.
  Both clear paths must share exactly one immutable preservation plan.
- ItemsGone.NoteCleared (Trading/ItemsGone.cs:48) reports every nonunique
  item to every copy register (lost-blueprint recovery), before RemoveAll.
  An extension must notify **only rows actually removed**, once, using
  native ItemsGone.Note(world,item), not call NoteCleared on retained
  rows nor repair stock by copying it back.
- ShopFiller.Roll (Trading/Shop.cs:283) increments Fills, makes money
  stacks through DrawLists, and may generate VendorPurse. ReportFill
  runs existing filters on regular units then publishes item-created events.
  ShopFiller.Purse derives cats from placed stock value, and
  TradeSystem.SetPurse overwrites Squad.Money and drops player shares.
  SKU-only filtering cannot conserve money. A whole-business purse
  permit is required for a mixed-SKU managed shop; skip native purse
  reset for that exact managed periodic transaction, suppress newly
  minted money stacks, preserve existing physical money not just purse.
  Reject incomplete/nested cash custody, unsupported server split purses,
  or ambiguous authority rather than assume conservation.
- ShopView (20+) is a copy of physical inventory; strips money and owner
  mark and can reset charges when built. Write settles changed quantities
  back to holders; Pending legacy saves are not complete physical evidence.
  Never use view as the authoritative stock grid.
- LoseBuilding/MovedShop (1022-1045) transfers home but carries Fills and
  due counters; counters aren't business identity. ShopSave.Read/OriginalShop
  (178-215) can restore or infer Fills=1, not proof of actual genesis
  receipt or enrollment. Cold generation requires physical rebind, not
  stale runtime references or raw persisted counters.
- Population/ShopVendorRespawn.cs: native server respawn waits 24 hours,
  remembers lasting seller ID, then retires old actor (FormerVendor)
  and supplies replacement or spawns missing shop squad. Seller absence,
  death, ownership transfer, changed durable generation or replacement
  terminates the bridge's previous authority. Do not intercept respawn,
  move goods, copy cats or silently enroll a new actor.
- Native NpcTrade.Buy chooses by item function with actual payer balance,
  debit, physical seller stock and credit, but for ordinary NPC-owned
  stock only ~20% is kept; other paid units leave the economy via
  consumption. Paid consumption may be a valid sale, never evidence of
  physical buyer inventory/transport. Actual settlement of transfer into
  shop and sale to a third party are independent adjacent receipts.

## Minimal engine-supported extension (not available publicly)

1. Use first-fill / managed lifecycle authority already present in
   ConnectedOrder036/RestockAuthority. Record actual vanilla genesis and
   completed lawful physical supply receipt before enrollment; initial
   fills, resident home loot, bags/virtual stock, player shop, unrelated
   business remain vanilla. Require world lineage, exact authored town,
   home, owner, template, durable living current seller and load generation,
   all physical holder grids including non-shopper stock, actual settled
   native windows and native lock/room safety, exact stable SKU and
   explicit whole-shop purse authority. Do not allocate durable IDs from
   read-only observation. No hardcoded record.
2. New native serial preflight within RefillBuilding **before OpenBoxes
   or any clear**, after normal held/pending/interior conditions and
   complete BoxesOf(all). Read-only usable-container classification from
   the same native VendorEntries and HomeStock.Usable; do not unlock.
   Freeze exact row refs and quantities, all-grid identity, native
   tick and fill generation. All generated candidates, including results
   of existing stock filters, must be validated before destructive clear.
   Managed branch must stage the roll without committing Fills until
   preflight completes (native Roll currently increments it). Filter
   manufactured tracked SKU and money before item-created event emission;
   reject unexpected special rows, stale callbacks, or callback faults.
   Do not route a branch that already cleared physical rows to vanilla
   retry. Pure prototype does not implement native staging/locking.
3. On exact generation and scope commit, preserve matching extant SKU
   rows (including multi-grid equal variant) and extant physical cash
   in situ; native unique rows remain native. Remove only native
   would-clear unrelated rows, preserving other grid semantics, notify
   only exact removed rows once. Lock/view/placement use native behavior;
   capacity and placement of unrelated goods remain native (overflow is
   not a tracked delivery). Generated matching SKU/money remain rejected
   even if the shop's matching stock is zero after legitimate sales.
   No SetPurse for this exact managed transaction; unrelated stock refill
   remains native inside authorized business, except this separately
   consented currency policy. Advance native fill counter and next native
   schedule once; independent adjacent receipt required before permit
   revision advance. Never increment by an externally guessed period.
4. Any same-premises stale scope produces quarantine (no managed
   action, no automatic rebind), not permission to block a different
   owner's native shop. For exact still-authorized business, a future
   engine hook may defer managed clear while evidence is incomplete;
   foreign/new owner returns to vanilla after ending old authority,
   preserving no guarantee about later native stock behavior. Existing
   authorization is not transferable by template or home alone. Initial
   native fill remains allowed, but a new seller's initial fill after
   reassignment cannot be claimed as preservation of old custody.
   Never add a global clear, purse, refill, or respawn hook.

## Executable tests and evidence

Run dotnet run --project Audit.csproj -m:1. 38 pure isolated positive and
negative checks: default off; unrelated; exact multi-grid; no duplicate
copy-register notification under double-clear path; sold-out; mismatched
actor/owner/generation/fill; first fill; held/pending/interior; partial grid;
foreign/server; unsafe item/duplicate/cash; tracked generated rejection;
actual in-memory row-reference/variant/quantity/location receipt and
exact purse and physical cash invariants. Input snapshots are synthetic.
No actual stock authority is claimed. Native hook implementation and
preflight roll staging require explicit engine support and review.

Future live QA after such a supported extension: exact before-genesis,
real supplier receipt, adjacent due crossing with full native holder
and currency reconciliation, independent unrelated control and mixed SKU
positive, sold-out negative and respawn/replacement/ownership negative,
cold read-only exact generation rebind. A first actual NPC paid sale
must separately verify same physical SKU seller -1, actual buyer +1 (or
explicitly measured consumption), both purses exact +/- price, and no
restock or foreign intervention. No live result yet.
