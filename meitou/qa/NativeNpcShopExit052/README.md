# Native autonomous shopper purchase + exit (QA/read-only)

This new independent bounded observer watches the actual vanilla bakery
43.11:12-Newwworld-INGAME, town 155-rebirth-INGAME, owner
defaultEmpireFactionSID, exact native resident shop template 56137-rebirth.mod.
Uses the actual existing authored seller grids marked SellsToShoppers and
separate live squad purse. Fresh native Empire Citizen start, no teleport,
camera, movement order, save, payment or inventory command are issued.
The actual NPC's native shopping system is solely responsible for any trade.

Before a native paid event, snapshots only exact naturally eligible, inside,
free adult civilian shoppers with an independently owned NPC squad purse
and a real native shopping target/counter/timer. No record/role is synthesized.
Native Shopping ITradeObserver callback must have an adjacent measured cut,
exact seller squad/actual fixture, buyer cash -price, seller cash +price,
player purse unchanged, physical fixture stock -1 and the actual buyer bag
+1 of the unique purchased variant, or unchanged for native consumed
purchase. A consumed purchase is explicitly negative for retained custody.
After a clean retained sale, observe only that original live actor and the
same retained native item object through consecutive native ticks; no
substitution by SKU after a later trade, no lost/consumed cargo, purses
unchanged. Positive requires two consecutive exact outside native surface
samples at least 15 from the paid position, actual actor still holding item.
The observer reports bounded no-natural-candidate/payment/exit instead of
fabricating a result or forcing the shopper. Exact predicates intentionally
may refuse all candidates. Nothing here proves NPC purchase on every SKU,
autonomous warehouse resupply or production. Synthetic receipt tests are
not runtime evidence. A new sealed package is required for launch.
