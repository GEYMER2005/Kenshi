using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class NativeOrderSurvey052 : IMod
{
    const string Name = "Bridge-QA-OrderSurvey052";
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_ORDER_SURVEY_MODE") is not {} mode ||
           mode is not ("fresh" or "copy") ||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw ||
           !Path.IsPathFullyQualified(raw))return;
        try
        {
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            string top=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string? parent=Path.GetDirectoryName(profile);
            if(string.IsNullOrEmpty(top)||parent is null||Path.GetFileName(profile)!="profile"||
               !(Path.GetFileName(parent).StartsWith("Kenshi-OrderSurvey052-Run-",StringComparison.Ordinal)||
                 Path.GetFileName(parent).StartsWith("Kenshi-OrderCold052-Run-",StringComparison.Ordinal))||
               !string.Equals(Path.GetDirectoryName(parent),top,StringComparison.OrdinalIgnoreCase)||
               (File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0||
               (File.GetAttributes(profile)&FileAttributes.ReparsePoint)!=0)return;
            var slot=Path.Combine(profile,"save",Name);
            if(Environment.GetEnvironmentVariable("LEB052_ORDER_SURVEY_SLOT") is {} slotName &&
               slotName=="Bridge-QA-OrderCold052")slot=Path.Combine(profile,"save",slotName);
            if(mode=="copy")
            {
                string save=Path.Combine(slot,"quick.save");
                if(!File.Exists(save)||new[]{Path.Combine(profile,"save"),slot,save}.Any(
                   x=>(File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0))return;
            }
            ctx.AddSystem("leb-native-order-survey-052",_=>new Probe(ctx.Log,mode,slot),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        { ctx.Log("LEB_ORDER_SURVEY052 refused "+ex.GetType().Name); }
    }

    sealed class Probe(Action<string> log,string mode,string slot) : ITickSystem,IWorldReady
    {
        const int ShopLimit=12, DepotLimit=16, LotLimit=16, DetailLimit=16, ActorLimit=4096, MaxVisits=8;
        long next=180;
        int visits;
        bool permitted;
        public void Ready(World w,bool fromSave) => permitted = mode=="fresh"
            ? !fromSave && w.Start.SaveFolder is null
            : fromSave && string.Equals(w.Start.SaveFolder,slot,StringComparison.OrdinalIgnoreCase);

        static object Triple(Vector3 a)=>new {x=a.X,y=a.Y,z=a.Z};
        static string Stable(CharacterCold c)=>c.LastingId.Value.ToString(CultureInfo.InvariantCulture);
        static bool Unmarked(ItemInstance i)=>PlainGoodsIdentity.Eligible(i) &&
            string.IsNullOrEmpty(i.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace));

        public void SlowWorld(World w)
        {
            if(!permitted||visits>=MaxVisits||w.Tick<next||w.Settings.Server is not null||
               w.Players.Seats.Count!=1||w.ActiveZones is not {} active||
               w.SystemOf<PopulationSystem>()?.Data is not {} pop)return;
            visits++;next=w.Tick+300;
            var chars=w.Characters;
            var view=w.SystemOf<TradeSystem>()?.PublishTrade();
            var buyerId=view?.Customer??w.Players.Seats[0].Selection.FirstOrDefault();
            bool Live(CharacterId id,out int i){i=-1;return !id.IsNone&&chars.TryResolveNext(id,out i)&&chars.IsAlive(id);}
            bool Here(Vector3 pt)=>active.Contains(WorldLayout.ZoneOf(pt.X,pt.Z));
            Vector3? buyerPosition=null;
            string? buyerStable=null;
            var missing=new SortedDictionary<string,int>(StringComparer.Ordinal);
            void Miss(string reason)=>missing[reason]=missing.GetValueOrDefault(reason)+1;
            if(Live(buyerId,out var bi)&&chars.Cold(bi) is {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}} buyer &&
               Here(chars.Next[bi].Position))
            {
                buyerPosition=chars.Next[bi].Position;
                if(buyer.LastingId.Value!=0)buyerStable=Stable(buyer);else Miss("selected-player-without-existing-lasting-id");
            }
            else Miss("selected-living-player-unavailable");
            if(w.PerPlayerVendorCats)Miss("per-player-vendor-cats-enabled");
            if(w.Players.Seats[0].Held is not null)Miss("held-item-must-be-cleared");
            var shops=w.Squads.All.Where(s=>s.Shop?.Building is not null).ToArray();
            var stationary = shops.Where(q=>q.Shop is {} shop && pop.Sites.FirstOrDefault(s=>s.Index==shop.Terms.Site) is {} town &&
                 town.InstanceId is {Length:>0}&&pop.Sites.Count(s=>s.InstanceId==town.InstanceId)==1 &&
                 town.Buildings.Any(b=>b.RuntimeKey==shop.Building||b.Key==shop.Building)&&
                 pop.Sites.Count(t=>t.Buildings.Any(b=>b.RuntimeKey==shop.Building||b.Key==shop.Building))==1).ToArray();
            var storage=w.Machines.All.Where(m=>m is {Data.IsStorage:true,ShopStock:false,Storage:{}} &&
                 w.Buildings.Find(m.Site) is {Complete:true,Destroyed:false} site && active.Contains(site.Zone)).ToArray();
            var order=stationary.OrderBy(q=>view?.Trader==q.Leader?0:1)
                .ThenBy(q=>buyerPosition is {} origin&&Live(q.Leader,out int leader)?
                         Vector3.DistanceSquared(origin,chars.Next[leader].Position):float.MaxValue)
                .ThenBy(q=>q.Shop!.Building,StringComparer.Ordinal).Take(ShopLimit);
            int actorSlots=Math.Min(chars.HighWater,ActorLimit);
            int pairs=0, eligibleRows=0, contactRows=0, ready=0, details=0, rowsLeftOut=0, depotsLeftOut=0;
            foreach(var q in order)
            {
                var shop=q.Shop!;
                var business=shop.Building!;
                if(!Live(q.Leader,out var s)||
                   chars.Cold(s) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false} seller||
                   seller.Faction!=q.Faction||!Here(chars.Next[s].Position))
                { Miss("shop-owner-not-active");continue; }
                if(seller.LastingId.Value==0)Miss("shop-owner-without-existing-lasting-id");
                if(shop.Containers.Count==0)Miss("shop-has-no-physical-registered-fixtures");
                string? owner=pop.FactionId(q.Faction);
                if(string.IsNullOrWhiteSpace(owner)){Miss("owner-record-unresolved");continue;}
                var sites=storage.Where(m=>m.Site!=business &&
                    w.Buildings.Find(m.Site) is {} b && b.Owner==q.Faction && b.TownSiteIndex==shop.Terms.Site &&
                    !ReferenceEquals(m.Storage,shop.Stock) &&
                    !shop.Containers.Any(k=>k==m.Site||ReferenceEquals(w.Fixtures.Find(k)?.Contents,m.Storage)))
                    .OrderBy(m=>Vector3.DistanceSquared(chars.Next[s].Position,m.Position))
                    .ThenBy(m=>m.Site,StringComparer.Ordinal).ToArray();
                if(sites.Length==0)Miss("no-distinct-active-same-owner-town-depot");
                depotsLeftOut+=Math.Max(0,sites.Length-DepotLimit);
                foreach(var depot in sites.Take(DepotLimit))
                {
                    pairs++;
                    var authority=new ManagedBusinessStock.Authority("isolated-shop",business,owner,[depot.Site],[]);
                    var catalog=ManagedBusinessStock.Read(w,authority);
                    if(!catalog.Attested||catalog.Stock is not {} stock)
                    { Miss("catalog: "+catalog.Reason);continue; }
                    var rows=stock.Rows.Where(r=>r.Shelf==0&&r.Depot>0&&Unmarked(r.Variant) &&
                        !shop.Stock.Items.Any(x=>x.Record==r.Variant.Record&&x.MaterialId==r.Variant.MaterialId)&&
                        stock.Rows.Count(x=>x.Variant.Record==r.Variant.Record&&x.Variant.MaterialId==r.Variant.MaterialId)==1&&
                        depot.Data.TakesByHand(r.Variant.Record,r.Variant.Type)).ToArray();
                    if(rows.Length==0)Miss("no-exact-depot-only-storable-variant");
                    rowsLeftOut+=Math.Max(rows.Length-LotLimit,0);
                    foreach(var row in rows.Take(LotLimit))
                    {
                        eligibleRows++;
                        var v=row.Variant;
                        int near=0, storedId=0, gated=0, safe=0, canFit=0;
                        Vector3? porterPosition=null;
                        string? porterStable=null;
                        var point=depot.Position;
                        for(int i=0;i<actorSlots;i++)
                        {
                            if(i==s||i==bi||chars.Cold(i) is not {IsPlayer:false,Faction:var faction,Inventory:{} bag} c||
                               faction!=q.Faction)continue;
                            Vector3 pos=chars.Next[i].Position;
                            if(Vector3.DistanceSquared(pos,point)>55*55||MathF.Abs(pos.Y-point.Y)>18||!Here(pos)||
                               !string.Equals(w.Walkability.InteriorNear(pos,8),w.Walkability.InteriorNear(point,8),StringComparison.Ordinal))continue;
                            near++;
                            if(c.LastingId.Value!=0)storedId++;
                            if(c.Medical is not {Dead:false,Incapacitated:false}||c.IsImprisoned||c.InCombat||c.Fleeing||
                               !c.Carrying.IsNone||!c.CarriedBy.IsNone||CarrySystem.Asleep(chars,i)||
                               ReferenceEquals(bag,depot.Storage)||ReferenceEquals(bag.Backpack?.Contents,depot.Storage))continue;
                            gated++;
                            if(!NativeCustodyScan.CanEnterUnguardedPorterInventory(pop,c,v))continue;
                            safe++;
                            if(!bag.Copy().Add(v.WithQuantity(1)))continue;
                            canFit++;
                            if(c.LastingId.Value!=0&&w.LastingIds.Find(c.LastingId) is {} stableActor&&
                               Live(stableActor,out int other)&&other==i&&porterStable is null)
                            {porterStable=Stable(c);porterPosition=pos;}
                        }
                        if(near==0)Miss("no-porter-in-native-depot-contact");
                        if(gated==0&&near>0)Miss("contacted-porters-unavailable");
                        if(safe==0&&gated>0)Miss("contacted-carrier-item-ineligible");
                        if(safe>0&&canFit==0)Miss("no-safe-carrier-with-native-grid-space");
                        if(porterStable is null&&canFit>0)Miss("safe-porter-without-existing-lasting-id");
                        if(porterStable is not null)contactRows++;
                        bool tradeOpen=view?.Trader==q.Leader&&view.Customer==buyerId;
                        var quote=tradeOpen?WarehouseOnlyQuote.Read(w,authority,v,1,1,w.Tick+240,true):null;
                        if(!tradeOpen)Miss("exact-native-window-not-open");
                        if(tradeOpen&&quote is null)Miss("native-warehouse-quote-refused");
                        bool complete=quote is not null&&buyerStable is not null&&seller.LastingId.Value!=0&&
                            porterStable is not null&&!w.PerPlayerVendorCats&&w.Players.Seats[0].Held is null;
                        if(complete)ready++;
                        if(details>=DetailLimit&&!complete)continue;
                        if(details>=DetailLimit+4)continue;
                        details++;
                        log("LEB_ORDER_SURVEY052 pair "+JsonSerializer.Serialize(new{
                            complete, visit=visits, tick=w.Tick, town=shop.Terms.Site, counter=business,
                            depot=depot.Site, owner, record=v.Record, material=v.MaterialId, depotQty=row.Depot,
                            buyer=buyerStable,seller=Stable(seller),porter=porterStable, contact=near, stableInContact=storedId,
                            availableInContact=gated,safeInContact=safe,spaceInContact=canFit,tradeOpen,
                            nativeUnitPrice=quote?.Unit,baseNativePricingOnly=quote?.BaseNativePricingOnly,buyerPosition=buyerPosition is {} bp?Triple(bp):null,
                            sellerPosition=Triple(chars.Next[s].Position), depotPosition=Triple(point),
                            porterPosition=porterPosition is {} pp?Triple(pp):null
                        }));
                    }
                }
            }
            log("LEB_ORDER_SURVEY052 summary "+JsonSerializer.Serialize(new{
                visit=visits,tick=w.Tick,buyer=buyerStable,registeredShops=shops.Length,registeredStationary=stationary.Length,
                activeStorage=storage.Length,pairs,eligibleRows,contactRows,ready,details,missing,
                boundedShopsLeftOut=Math.Max(0,stationary.Length-ShopLimit),depotsLeftOut,rowsLeftOut
            }));
        }
    }
}
