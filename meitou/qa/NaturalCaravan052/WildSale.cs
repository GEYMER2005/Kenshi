using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace LebQa.NaturalCaravan052;

internal sealed class WildSale(Action<string> log) : ITickSystem,IWorldReady,ITradeObserver
{
    const string Template="47188-Dialogue.mod", Owner="18000-gamedata.base", Cloth="584-gamedata.base";
    CharacterId buyer=CharacterId.None,seller=CharacterId.None,packer=CharacterId.None;
    int squad=-1,phase,birthSector=-1,preUnits,fill,receipts;
    long next,status,buyFunds,sellFunds,quote;
    bool enabled,finished;
    Vector3 position;
    Shop? shop;
    Inventory? bag;
    string? variant;
    TradeSale? receipt;
    void Note(string code,object value)=>log("WILDSALE052 "+code+" "+JsonSerializer.Serialize(value));
    void End(string why){finished=true;Note("STOP",new{why,phase,receipts,buyWasQueued=phase>=2,pass=false});}

    public void Ready(World w,bool fromSave)
    {
        enabled=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&
                w.Players.Seats.Count==1&&!w.PerPlayerVendorCats;
        if(enabled)Note("ARMED",new{record=Cloth,oneUnit=true,operatorOpensExactNativeWindow=true});
    }

    public void Traded(World w,in TradeSale sale)
    {
        if(!enabled||finished||phase==0)return;
        if(sale.Buyer.Character!=buyer&&sale.Seller.Character!=buyer&&sale.Buyer.Squad!=squad&&sale.Seller.Squad!=squad)return;
        if(phase!=2||++receipts!=1||sale.Kind!=TradeSaleKind.WindowBuy||sale.Buyback||!sale.Delivered||
           sale.Buyer.Character!=buyer||sale.Seller.Character!=seller||sale.Seller.Squad!=squad||
           sale.Record!=Cloth||sale.Units!=1||sale.Price!=quote||sale.Site.Length!=0)
        {End("unexpected-native-sale");return;}
        receipt=sale;
        Note("CALLBACK",new{sale.Tick,sale.Record,sale.Units,sale.Price,squad,buyer=buyer.ToString(),seller=seller.ToString()});
    }

    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static bool Plain(ItemInstance x)=>!x.Unique&&!x.Death&&!x.IsLocked&&!x.LockedOn&&x.Lock is null&&x.Contents is null&&
        x.Mark.Equals(StolenMark.None)&&x.Width>0&&x.Height>0&&float.IsFinite(x.Quality)&&
        x.Charges==0&&x.MaxCharges==0&&x.LimbDamage==0&&x.LimbWear==0&&x.LimbStun==0;
    static string Identity(ItemInstance x)=>JsonSerializer.Serialize(new{x.Record,x.Type,x.MaterialId,x.CompanyId,x.ColourId,
        x.Tags,x.ModTag,x.Level,x.Quality,x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,x.ItemFunction,
        x.Width,x.Height,x.StackLimit,x.Charges,x.MaxCharges});
    static ItemInstance[] ClothIn(Inventory i)=>i.All().Where(x=>x.Record==Cloth).Take(2).ToArray();

    public void SlowWorld(World w)
    {
        if(!enabled||finished||w.Tick<next)return;
        if(w.Tick>35000){End("time-limit");return;}
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
           w.SystemOf<PopulationSystem>() is not {} pop||w.SystemOf<TradeSystem>() is not {} trade)
        {End("unsafe-world");return;}
        var seat=w.Players.Seats[0];
        var selected=seat.Selection.Take(2).ToArray();
        if(selected is not [var customer]||!w.Characters.IsAlive(customer)||
           !w.Characters.TryResolveNext(customer,out int c)||
           w.Characters.Cold(c) is not {IsPlayer:true,Inventory:{} inv} player||
           player.Faction!=seat.Faction.Index||w.Squads.IsIndependent(player.SquadId)||seat.Held is not null)
        {if(phase!=0)End("unsafe-buyer-selection");else next=w.Tick+30;return;}
        if(!buyer.IsNone&&buyer!=customer){End("buyer-changed");return;}
        var view=trade.PublishTrade(w,seat);
        var a=w.Characters.Next[c].Position;

        var wild=pop.WildSites.Where(site=>site.Kind==WildKind.Sector&&pop.WildStatusOf(site.Index)==SiteStatus.Loaded)
            .SelectMany(site=>pop.WildSquadsOf(site.Index).Distinct().Select(id=>(id,site:site.Index)))
            .Where(x=>squad<0||x.id==squad)
            .Where(x=>w.Squads.Find(x.id) is {} crew&&crew.TemplateId==Template&&crew.PlatoonId<0&&
                      pop.Data.FactionId(crew.Faction)==Owner&&crew.Shop is { Building:null,UsesBags:true }&&
                      (squad>=0||w.Characters.TryResolveNext(crew.Leader,out int leaderSlot)&&
                         Vector3.Distance(a,w.Characters.Next[leaderSlot].Position)<=16000))
            .Take(2).ToArray();
        if(wild is not [var hit])
        {if(squad>=0||wild.Length>1)End("wild-registry-lost-or-ambiguous");else next=w.Tick+30;return;}
        var merchant=w.Squads.Find(hit.id)!;
        if(!merchant.Members.Contains(merchant.Leader)||!w.Characters.IsAlive(merchant.Leader)||
           !w.Characters.TryResolveNext(merchant.Leader,out int t)||
           w.Characters.Cold(t) is not {IsPlayer:false} npc||npc.SquadId!=hit.id||npc.Faction!=merchant.Faction)
        {if(squad>=0)End("seller-not-live");else next=w.Tick+30;return;}
        var b=w.Characters.Next[t].Position;
        if(!Finite(a)||!Finite(b)||w.ActiveZones?.Contains(WorldLayout.ZoneOf(b.X,b.Z))!=true||
           w.ActiveZones?.Contains(WorldLayout.ZoneOf(a.X,a.Z))!=true)
        {End("seller-or-buyer-zone-not-live");return;}
        if(squad<0)
        {
            if(view is not null){End("window-open-before-discovery");return;}
            squad=hit.id;birthSector=hit.site;buyer=customer;seller=merchant.Leader;shop=merchant.Shop;fill=shop!.Fills;
            position=b;
        }
        if(merchant.Leader!=seller||hit.site!=birthSector||!ReferenceEquals(merchant.Shop,shop)||shop!.Fills!=fill)
        {End("seller-identity-or-refill-changed");return;}
        if(w.Tick>=status&&phase<=1)
        {
            status=w.Tick+150;
            Note("TRACK",new{w.Tick,squad,sector=birthSector,buyer=buyer.ToString(),seller=seller.ToString(),
                x=b.X,y=b.Y,z=b.Z,movementFromDiscovery=Vector3.Distance(position,b),distance=Vector3.Distance(a,b),
                nativeMission=merchant.Ai?.MissionTown,nativeTown=merchant.Town});
        }

        var packs=merchant.Members.Distinct().Where(w.Characters.IsAlive)
            .Select(id=>(id,slot:w.Characters.TryResolveNext(id,out var k)?k:-1))
            .Where(x=>x.slot>=0&&w.Characters.Cold(x.slot) is {IsPlayer:false,Inventory.Backpack.Contents:not null})
            .Select(x=>(x.id,pack:w.Characters.Cold(x.slot)!.Inventory!.Backpack!.Contents!)).ToArray();
        if(packs.Any(x=>ReferenceEquals(x.pack,inv)||ReferenceEquals(x.pack,inv.Backpack?.Contents)||
                        ReferenceEquals(x.pack,shop.Stock))||
           packs.Select(x=>x.pack).Distinct(ReferenceEqualityComparer.Instance).Count()!=packs.Length)
        {End("aliased-pack");return;}
        var rows=packs.SelectMany(x=>ClothIn(x.pack).Select(i=>(x.id,x.pack,item:i))).Take(2).ToArray();
        var buyerRows=ClothIn(inv).Concat(inv.Backpack?.Contents is {} buyBag?ClothIn(buyBag):[]).
            Distinct(ReferenceEqualityComparer.Instance).Cast<ItemInstance>().Take(2).ToArray();

        bool contact=Vector3.Distance(a,b)<=45&&MathF.Abs(a.Y-b.Y)<=8&&
            w.Walkability.InteriorNear(a,1f) is null&&w.Walkability.InteriorNear(b,1f) is null;
        if(phase==0)
        {
            if(rows is not [var src]||!Plain(src.item)||src.item.Quantity<2||buyerRows.Length!=0)
            {End("nonunique-extant-pack-row-or-buyer-already-has-cloth");return;}
            packer=src.id;bag=src.pack;variant=Identity(src.item);preUnits=src.item.Quantity;
            buyFunds=seat.Faction.Money;sellFunds=merchant.Money;
            phase=1;
            Note("PACK_BASELINE",new{w.Tick,squad,units=preUnits,packer=packer.ToString(),buyFunds,sellFunds});
        }
        if(phase==1)
        {
            if(rows is not [var src]||src.id!=packer||!ReferenceEquals(src.pack,bag)||!Plain(src.item)||
               Identity(src.item)!=variant||src.item.Quantity!=preUnits||buyerRows.Length!=0||
               buyFunds!=seat.Faction.Money||sellFunds!=merchant.Money)
            {End("physical-baseline-changed");return;}
            if(view is null){next=w.Tick+5;return;}
            if(!contact||view.Customer!=buyer||view.Trader!=seller||view.Held is not null||Vector3.Distance(position,b)<25||
               view.Stock.Where(i=>i.Record==Cloth).Take(2).ToArray() is not [var row]||
               row.Quantity!=preUnits||row.Quality!=src.item.Quality||row.Stolen||row.Buyback||row.Container||
               row.UnitPrice<=0||row.UnitPrice>buyFunds||view.PlayerMoney!=buyFunds||view.ShopMoney!=sellFunds)
            {End("window-contact-stock-price-or-motion-not-exact");return;}
            quote=row.UnitPrice;phase=2;next=w.Tick+1;
            w.Commands.Enqueue(new BuyItem(row.Token,1){Tick=w.Tick+1,Into=buyer});
            Note("QUEUED_ONE",new{w.Tick,squad,quote,record=Cloth});
            return;
        }
        if(phase==2)
        {
            if(receipt is null){End("native-buy-issued-without-matching-receipt");return;}
            if(view is null)
            {phase=3;}
            else if(view.Customer==buyer&&view.Trader==seller)
            {
                phase=3;next=w.Tick+1;
                w.Commands.Enqueue(new CloseTrade{Tick=w.Tick+1});
                return;
            }
            else{End("window-changed-before-close");return;}
        }
        if(view is not null||receipts!=1||receipt is null||rows is not [var remaining]||
           remaining.id!=packer||!ReferenceEquals(remaining.pack,bag)||Identity(remaining.item)!=variant||
           !Plain(remaining.item)||remaining.item.Quantity!=preUnits-1||
           buyerRows is not [var bought]||!Plain(bought)||Identity(bought)!=variant||bought.Quantity!=1||
           buyFunds-seat.Faction.Money!=quote||merchant.Money-sellFunds!=quote)
        {End("after-close-pack-buyer-or-cash-reconciliation-failed");return;}
        finished=true;
        Note("PASS",new{w.Tick,squad,price=quote,oldPack=preUnits,newPack=preUnits-1,buyerCloth=1,receipts,
            buyerCatsBefore=buyFunds,buyerCatsAfter=seat.Faction.Money,sellerCatsBefore=sellFunds,sellerCatsAfter=merchant.Money,
            packer=packer.ToString(),seller=seller.ToString(),buyer=buyer.ToString(),
            shipment=false,townOwnership=false,completedRoute=false,coldContinuity=false});
    }
}
