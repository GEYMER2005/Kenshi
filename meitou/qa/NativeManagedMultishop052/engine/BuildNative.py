from pathlib import Path
import hashlib,sys
source=Path(sys.argv[1]).read_bytes()
assert hashlib.sha256(source).hexdigest()=="d7203434f916ef0523bf18a4cc7ae889be1a201c00d882c9b3c3b5f0472aec84"
old=b"        var usable = OpenBoxes(world, boxes, template, shop.Terms.Faction);\n        bool clearAll = world.ShopRestockClearFix && shop.Fills > 0;"
new=b"""#if LEB_MANAGED_RESTOCK_QA
        // Explicit detached QA only: a witnessed physical supply may suppress this one due fill,
        // before any lock opening, clear, roll, purse reset or view replacement.
        if (ManagedRestockQa.TrySkip(world, _data, squad, shop, template, boxes)) return true;
#endif
"""+old
assert source.count(old)==1
source=source.replace(old,new)
old=b"        if (squad.HomeFilled) return;\n\n        var terms = new Trader(squad.Town, squad.Faction, template.BuyMult, template.BuysStolen, template.BuysIllegal);"
new=b"""        if (squad.HomeFilled) return;
#if LEB_MANAGED_RESTOCK_QA
        // Previously authenticated known seller/home may no longer be a trading shop.
        if (ManagedRestockQa.ProtectHomeFill(world, _data, squad, home)) return;
#endif

        var terms = new Trader(squad.Town, squad.Faction, template.BuyMult, template.BuysStolen, template.BuysIllegal);"""
assert source.count(old)==1
source=source.replace(old,new)
old=b"        if (!HoldsStock(template, FactionRecord(faction))) return;\n\n        var links = ShopFiller.VendorLinks(template, FactionRecord(faction));"
new=b"""        if (!HoldsStock(template, FactionRecord(faction))) return;
#if LEB_MANAGED_RESTOCK_QA
        // No resident here: preserve only a previously authenticated exact physical home anchor.
        if (ManagedRestockQa.ProtectEmptyHome(world, _data, home, site, faction)) return;
#endif

        var links = ShopFiller.VendorLinks(template, FactionRecord(faction));"""
assert source.count(old)==1
source=source.replace(old,new)
old=b"        bool living = Living(world, squad);\n        if (squad.Shop is { } open) SettleView(world, open, squad);"
new=b"""        bool living = Living(world, squad);
        if (squad.Shop is { } open) SettleView(world, open, squad);
#if LEB_MANAGED_RESTOCK_QA
        // Flag a previously managed known seller/home whose generation/template is lost,
        // even if native HomeFilled already prevents an alternate stock fill.
        ManagedRestockQa.NoteShopGeneration(world, _data, squad);
#endif"""
assert source.count(old)==1
Path(sys.argv[2]).write_bytes(source.replace(old,new))
