from pathlib import Path
import hashlib,sys
source=Path(sys.argv[1]).read_bytes()
assert hashlib.sha256(source).hexdigest()=="d3669c325cf1afec2d6e8f0c6282b68d66e3001872f7da9e73fbb5f6089a9021"
old=b"            if (rules is not null && purse is not null && purse != owner)\n                world.SystemOf<TradeSystem>()?.TopUpShopper(world, purse, rules);"
new=b"""#if LEB_CITY_BUDGET_QA
            // Explicit QA-owned native budget priority: same native quote, no price/stock/purse writes.
            // NoItem leaves this discretionary list row pending and lets the native shopper try the next function.
            if (CityBudgetQa.Defer(world, market, buyer, building, stock, owner, site, unit, price, purse, player, shared, counter))
                return NpcSale.NoItem;
#endif
"""+old
assert source.count(old)==1
Path(sys.argv[2]).write_bytes(source.replace(old,new))
