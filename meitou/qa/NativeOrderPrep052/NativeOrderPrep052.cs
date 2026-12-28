using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using LivingEconomyBridge.ConnectedOrder;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed class NativeOrderPrep052 : IMod
{
    const string Town="155-rebirth-INGAME", Slot="Bridge-QA-OrderCold052";
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_ORDER_PREP")!="fixture-setup-conserved"||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw||!Path.IsPathFullyQualified(raw))return;
        try
        {
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            string? parent=Path.GetDirectoryName(profile);
            string top=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(string.IsNullOrEmpty(top)||parent is null||Path.GetFileName(profile)!="profile"||
               !Path.GetFileName(parent).StartsWith("Kenshi-OrderCold052-Run-",StringComparison.Ordinal)||
               !string.Equals(Path.GetDirectoryName(parent),top,StringComparison.OrdinalIgnoreCase)||
               (File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0||
               (File.GetAttributes(profile)&FileAttributes.ReparsePoint)!=0||
               Directory.Exists(Path.Combine(profile,"save",Slot)))return;
            string save=Path.Combine(profile,"save");
            if(Directory.Exists(save)&&(File.GetAttributes(save)&FileAttributes.ReparsePoint)!=0)return;
            ctx.AddSystem("leb-native-order-prep-052",_=>new Probe(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        { ctx.Log("LEB_ORDER_PREP052 disabled "+ex.GetType().Name); }
    }

    sealed class Probe(Action<string> log) : ITickSystem,IWorldReady
    {
        const int Visits=12, ShopLimit=12, ActorLimit=4096, LotLimit=32;
        const string Marker=PreparedNativeCarriedSettlement.CustodyNamespace;
        readonly Dictionary<string,string[]> compatible = new(StringComparer.Ordinal);
        long next=180;
        int visits;
        bool enabled, terminal;
        public void Ready(World w,bool fromSave) => enabled=!fromSave&&w.Start.SaveFolder is null;

        static Vector2 Flat(Vector3 v)=>new(v.X,v.Z);
        static object Position(Vector3 a)=>new{x=a.X,y=a.Y,z=a.Z};
        static long Count(Inventory g,string record)=>g.All().Where(x=>x.Record==record).Sum(x=>(long)x.Quantity);
        static bool Unmarked(ItemInstance i)=>PlainGoodsIdentity.Eligible(i) && string.IsNullOrEmpty(i.TagOf(Marker));
        static bool CanCarry(CharacterCold c)=>!c.IsPlayer&&!c.InCombat&&!c.Fleeing&&!c.IsImprisoned&&
             c.Medical is {Dead:false,Incapacitated:false}&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&c.OrderQueue.Count==0;
        void Stop(string reason){terminal=true;log("LEB_ORDER_PREP052 FAIL "+reason+"; do not save this scene");}

        public void SlowWorld(World w)
        {
            if(!enabled||terminal||visits>=Visits||w.Tick<next||w.Settings.Server is not null||
               w.Players.Seats.Count!=1||w.PerPlayerVendorCats||w.Players.Seats[0].Held is not null||
               w.Characters.Phase!=TablePhase.SlowWorld||w.ActiveZones is not {} active||
               w.SystemOf<PopulationSystem>()?.Data is not {} pop||
               w.SystemOf<ConstructionSystem>() is not {} build||
               w.SystemOf<ProductionSystem>() is not {} production)return;
            next=w.Tick+300;visits++;
            var town=pop.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray();
            if(town is not [var site]){Stop("exact vanilla town missing or ambiguous");return;}
            int faction=pop.FactionOfSite(site.Index);
            string? owner=pop.FactionId(faction);
            if(faction<0||faction==w.Players.Seats[0].Faction.Index||string.IsNullOrWhiteSpace(owner))
            {Stop("city's native owner unresolved or same as player");return;}
            var chars=w.Characters;
            bool Here(Vector3 v)=>active.Contains(WorldLayout.ZoneOf(v.X,v.Z));
            bool Live(CharacterId id,out int i){i=-1;return !id.IsNone&&chars.TryResolveNext(id,out i)&&chars.IsAlive(id);}
            var buyer=w.Players.Seats[0].Selection.FirstOrDefault();
            if(!Live(buyer,out int bi)||chars.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}}||
               !Here(chars.Next[bi].Position)||Vector2.DistanceSquared(Flat(chars.Next[bi].Position),Flat(site.Position))>2000*2000)
            {log("LEB_ORDER_PREP052 WAIT selected player not active at exact city");return;}
            var stores=w.Squads.All.Where(q=>q.Faction==faction&&q.Shop is {Building:{} key} sh&&sh.Terms.Site==site.Index&&
                site.Buildings.Any(b=>b.Key==key||b.RuntimeKey==key)&&
                pop.Sites.Count(t=>t.Buildings.Any(b=>b.Key==key||b.RuntimeKey==key))==1&&
                Live(q.Leader,out int i)&&chars.Cold(i) is {} ownerActor&&CanCarry(ownerActor)&&Here(chars.Next[i].Position)).
                OrderBy(q=>q.Shop!.Building,StringComparer.Ordinal).Take(ShopLimit).ToArray();
            int potential=0,compatibleLots=0,placements=0;
            var gates=new SortedDictionary<string,int>(StringComparer.Ordinal);
            var geometry=new Dictionary<int,Vector3?>();
            var couriers=new List<(CharacterId Actor,int Slot,CharacterCold Cold,Inventory Bag,Vector3 Position)>();
            var seen=new HashSet<CharacterId>();
            void Hit(string gate)=>gates[gate]=gates.GetValueOrDefault(gate)+1;
            foreach(var group in w.Squads.All.Where(x=>x.Faction==faction).OrderBy(x=>x.Id))
            {
                if(group.Shop is not null){Hit("squad-is-shop");continue;}
                if(group.Ai?.Contract is not null){Hit("squad-has-contract");continue;}
                if(group.PlatoonId>=0&&w.Platoons.Find(group.PlatoonId) is {} map&&
                   (map.Held||map.Campaign is not null||map.ModSpawned))
                {Hit("squad-assigned-to-native-campaign-hold-or-qa-spawn");continue;}
                Hit("squad-same-owner-no-shop-no-contract");
                foreach(var who in group.Members.OrderBy(x=>x.Slot).ThenBy(x=>x.ToString(),StringComparer.Ordinal))
                {
                    if(!Live(who,out int j)){Hit("member-not-live");continue;}
                    if(j>=ActorLimit){Hit("member-outside-actor-bound");continue;}
                    if(chars.Cold(j) is not {} c||c.SquadId!=group.Id||c.Faction!=faction)
                    {Hit("member-owner-or-squad-mismatch");continue;}
                    if(!seen.Add(who)){Hit("member-duplicate");continue;}
                    if(j==bi||c.IsPlayer){Hit("member-is-player");continue;}
                    if(c.Inventory is not {} bag){Hit("member-no-native-inventory");continue;}
                    if(c.InCombat||c.Fleeing){Hit("member-in-combat-or-fleeing");continue;}
                    if(c.IsImprisoned||c.InSomething!=HeldState.None||
                       !c.Carrying.IsNone||!c.CarriedBy.IsNone){Hit("member-held-or-carrying");continue;}
                    if(c.Medical is not {Dead:false,Incapacitated:false}||!float.IsFinite(c.Age)||c.Age<0.9f)
                    {Hit("member-inactive-or-underage");continue;}
                    if(c.OrderQueue.Count!=0||c.Jobs.Count!=0||c.Operating)
                    {Hit("member-has-native-work-or-orders");continue;}
                    if(CarrySystem.Asleep(chars,j)){Hit("member-asleep");continue;}
                    if(c.Running is null ? !c.AmIdle : c.Running.Row.ToString() is not ("RelaxInTownPackage" or "StayInHome" or "Shopping"))
                    {Hit("member-not-idle-or-in-native-civilian-behaviour");continue;}
                    Vector3 pos=chars.Next[j].Position;
                    if(!Here(pos)){Hit("member-zone-inactive");continue;}
                    if(Vector2.DistanceSquared(Flat(pos),Flat(site.Position))>900*900){Hit("member-outside-town-radius");continue;}
                    if(w.Walkability.InteriorNear(pos,8) is not null){Hit("member-indoors");continue;}
                    Hit(group.Leader==who?"eligible-civilian-leader":"eligible-civilian-nonleader");
                    couriers.Add((who,j,c,bag,pos));
                }
            }
            foreach(var supplier in stores)
            foreach(var target in stores)
            {
                if(supplier.Id==target.Id||supplier.Leader==target.Leader||
                   supplier.Shop is not {Building:{} sourceKey} supply||
                   target.Shop is not {Building:{} targetKey} counter||sourceKey==targetKey||
                   counter.Containers.Count is <1 or >1024||
                   w.Squads.All.Count(s=>s.Shop?.Building==sourceKey)!=1||
                   w.Squads.All.Count(s=>s.Shop?.Building==targetKey)!=1||
                   !Live(target.Leader,out var sellerIndex))continue;
                // Exact target native shelf must be present in this world, not inferred empty.
                var shelf=counter.Containers.Select(k=>w.Fixtures.Find(k)).ToArray();
                if(shelf.Any(x=>x?.Contents is null||!Here(x.Position)||
                       (x.Owner>=0&&pop.FactionId(x.Owner)!=owner))||
                   shelf.Select(x=>x!.Contents).Distinct(ReferenceEqualityComparer.Instance).Count()!=shelf.Length)continue;
                var sourceGrids=new[]{supply.Stock}.Concat(supply.Containers.Select(k=>w.Fixtures.Find(k))
                    .Where(x=>x?.Contents is not null&&Here(x.Position)&&(x.Owner<0||pop.FactionId(x.Owner)==owner))
                    .Select(x=>x!.Contents!))
                    .Distinct(ReferenceEqualityComparer.Instance).OfType<Inventory>().Take(16);
                foreach(var source in sourceGrids)
                {
                    if(ReferenceEquals(source,counter.Stock)||shelf.Any(x=>ReferenceEquals(source,x!.Contents)))continue;
                    foreach(var lot in source.Items.Where(i=>i.Quantity>=2&&Unmarked(i)).OrderBy(i=>i.Record,StringComparer.Ordinal).Take(LotLimit))
                    {
                        if(Count(counter.Stock,lot.Record)>0||shelf.Any(x=>Count(x!.Contents!,lot.Record)>0)||
                           pop.Items.Info(lot.Record) is not {TradeItem:true} ||lot.IsFood||lot.ItemFunction!=0||
                           lot.Charges>1||lot.MaxCharges>1)continue;
                        potential++;
                        if(!compatible.TryGetValue(lot.Record,out var shapes))
                        {
                            if(compatible.Count>=32)continue;
                            shapes=pop.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building)
                                .OrderBy(r=>r.StringId,StringComparer.Ordinal)
                                .Select(r=>production.Data(r.StringId)).Where(m=>m is {IsStorage:true}&&m.TakesByHand(lot.Record,lot.Type))
                                .Select(m=>m!.Id).Where(id=>build.Data(id) is not null).Take(12).ToArray();
                            compatible.TryAdd(lot.Record,shapes);
                        }
                        if(shapes.Length==0)continue;
                        compatibleLots++;
                        foreach(var escort in couriers)
                        {
                            var (porter,j,npc,bag,pos)=escort;
                            if(j==sellerIndex||porter==supplier.Leader||ReferenceEquals(bag,source))
                            {Hit("lot-courier-alias-or-counter-owner");continue;}
                            if(Vector2.DistanceSquared(Flat(pos),Flat(chars.Next[sellerIndex].Position))>1200*1200)
                            {Hit("lot-courier-outside-seller-radius");continue;}
                            if(!NativeCustodyScan.CanEnterUnguardedPorterInventory(pop,npc,lot))
                            {Hit("lot-courier-rejected-native-item-guard");continue;}
                            if(!bag.Copy().Add(lot.WithQuantity(2)))
                            {Hit("lot-courier-bag-cannot-fit-exact-quantity");continue;}
                            if(!geometry.TryGetValue(j,out var point))
                            {
                                if(geometry.Count>=ActorLimit){Hit("geometry-actor-bound");continue;}
                                point=Placement(pos);
                                geometry.Add(j,point);
                            }
                            if(point is null){Hit("lot-courier-no-contact-placement");continue;}
                            placements++;
                            Emit("selected exact existing civilian and an unoccupied outdoor contact point");
                            Stage(supplier,targetKey,source,lot,shapes[0],point.Value,porter,j,bi,target.Leader);
                            return;
                        }
                    }
                }
            }
            Emit(stores.Length<2?"supplier/target same-faction fixture pair":potential==0?
                  "extant depot-only passive supplier lot":compatibleLots==0?"native storage definition accepting the lot":
                  couriers.Count==0?"eligible awake outdoor existing civilian":"lot-compatible existing civilian with clear contact-compatible placement");
            if(visits>=Visits)Stop("bounded fixture preparation exhausted");

            void Emit(string note)=>log("LEB_ORDER_PREP052 summary "+JsonSerializer.Serialize(new{visit=visits,tick=w.Tick,
                registeredVerifiedShops=stores.Length,potentialPassiveLots=potential,compatibleLots,
                eligibleCouriers=couriers.Count,geometryUniqueActors=geometry.Count,
                contactPlacementCandidates=placements,gates,missing=note}));

            Vector3? Placement(Vector3 actor)
            {
                Hit("geometry-actor-checked");
                var close=w.Buildings.All.Where(b=>Vector2.DistanceSquared(Flat(b.Position),Flat(actor))<100*100)
                   .Select(b=>Flat(b.Position)).ToArray();
                var visited=new HashSet<Vector2>();
                const int bearings=24;
                foreach(float r in new[]{37f,46f,28f,34f,40f,49f,52f,24f})
                for(int direction=0;direction<bearings;direction++)
                {
                    float angle=direction*(MathF.Tau/bearings);
                    var a=new Vector2(MathF.Cos(angle),MathF.Sin(angle));
                    Hit("geometry-samples");
                    if(!WalkableSpots.Nearest(w.Walkability,Flat(actor)+r*a,out var at,8))
                    {Hit("geometry-no-walkable-snap");continue;}
                    if(!visited.Add(at)){Hit("geometry-duplicate-snapped-point");continue;}
                    if(WalkableSpots.GroundLevel(w.Walkability,at) is not {} y||!float.IsFinite(y))
                    {Hit("geometry-invalid-ground");continue;}
                    if(MathF.Abs(y-actor.Y)>15){Hit("geometry-height-over-conservative-limit");continue;}
                    if(close.Any(b=>Vector2.DistanceSquared(b,at)<40*40))
                    {Hit("geometry-native-building-clearance");continue;}
                    Vector3 put=new(at.X,y,at.Y);
                    // The actual placement is again checked against native 55/18 after creation.
                    if(Vector3.DistanceSquared(put,actor)>54*54)
                    {Hit("geometry-outside-native-contact");continue;}
                    if(!Here(put)){Hit("geometry-point-zone-inactive");continue;}
                    if(w.Walkability.InteriorNear(put,8) is not null){Hit("geometry-point-indoors");continue;}
                    Hit("geometry-clear-contact-point");
                    return put;
                }
                Hit("geometry-no-contact-point-for-actor");
                return null;
            }

            void Stage(Squad sourceTeam,string targetCounter,Inventory source,ItemInstance lot,string model,
                       Vector3 at,CharacterId porter,int porterIndex,int buyerIndex,CharacterId seller)
            {
                // Placement is an explicit QA scene change; if the native witness disagrees,
                // fail the whole one-shot run without staging any inventory.
                var existing=w.Buildings.All.Select(b=>b.Id).ToHashSet(StringComparer.Ordinal);
                build.Inputs(w,[new DebugPlacePlayerBuildings([new PlannedBuilding(model,at,Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
                var added=w.Buildings.All.Where(b=>!existing.Contains(b.Id)).Take(2).ToArray();
                if(added.Length!=1||added[0] is not {Complete:true,Destroyed:false,TownBuilt:true} native||
                   native.Owner!=faction||native.TownSiteIndex!=site.Index||native.Record!=model||!Here(native.Position)||
                   w.Walkability.InteriorNear(native.Position,8) is not null||
                   Vector3.DistanceSquared(chars.Next[porterIndex].Position,native.Position)>55*55||
                   MathF.Abs(chars.Next[porterIndex].Position.Y-native.Position.Y)>18||
                   production.Ensure(w,native) is not {Data.IsStorage:true,ShopStock:false,Storage:{} depot} machine||
                   !machine.Data.TakesByHand(lot.Record,lot.Type)||depot.All().Any()||ReferenceEquals(depot,source))
                {Stop("native owner/site/storage placement did not verify");return;}
                var target=w.Squads.All.Where(s=>s.Shop?.Building==targetCounter&&s.Leader==seller).Take(2).ToArray();
                var rights=new ManagedBusinessStock.Authority("isolated-shop",targetCounter,owner!,[native.Id],[]);
                if(target.Length!=1||!ManagedBusinessStock.Read(w,rights).Attested ||
                   !depot.Copy().Add(lot.WithQuantity(2)))
                {Stop("native authority or destination capacity refused before staging");return;}
                var fixedLot=lot.Copy();
                string record=lot.Record;
                long sourceStart=Count(source,record),depotStart=Count(depot,record);
                long cash=w.Player.Money,sellCats=target[0].Money,supplyCats=sourceTeam.Money;
                int moved=InventoryTransfer.TryMoveUpTo(source,lot,depot,2);
                var actual=ManagedBusinessStock.Read(w,rights);
                if(moved!=2||sourceStart-Count(source,record)!=2||Count(depot,record)-depotStart!=2||
                   !actual.Attested||actual.Stock is not {} stock||
                   stock.Rows.Where(x=>x.Variant.Record==record).ToArray() is not [{Shelf:0,Depot:2} row]||
                   !PlainGoodsIdentity.CanCompare(fixedLot,row.Variant)||
                   Count(target[0].Shop!.Stock,record)!=0||w.Player.Money!=cash||target[0].Money!=sellCats||sourceTeam.Money!=supplyCats)
                {Stop("extant-lot conservation, target shelf or purse check failed");return;}
                ulong buyerStable=w.LastingIds.GetOrGive(buyer).Value;
                ulong sellerStable=w.LastingIds.GetOrGive(seller).Value;
                ulong porterStable=w.LastingIds.GetOrGive(porter).Value;
                if(buyerStable==0||sellerStable==0||porterStable==0||buyerStable==sellerStable||
                   buyerStable==porterStable||sellerStable==porterStable||w.LastingIds.Find(new(buyerStable))!=buyer||
                   w.LastingIds.Find(new(sellerStable))!=seller||w.LastingIds.Find(new(porterStable))!=porter)
                {Stop("native lasting ID allocation did not verify");return;}
                w.Machines.Touch();
                terminal=true;
                log("LEB_ORDER_PREP052 STAGED "+JsonSerializer.Serialize(new{
                    setupOnly=true,supplier=sourceTeam.Shop!.Building,target=targetCounter,record,
                    sourceBefore=sourceStart,sourceAfter=Count(source,record),depotBefore=depotStart,depotAfter=Count(depot,record),
                    targetShelf=0,buyerCats=cash,targetCats=sellCats,supplierCats=supplyCats,
                    actor=porter.ToString(),sellerActor=seller.ToString(),buyerPosition=Position(chars.Next[buyerIndex].Position),
                    porterPosition=Position(chars.Next[porterIndex].Position),depotPosition=Position(native.Position),tick=w.Tick
                }));
                log("LEB_ORDER_PREP052 CONFIG "+JsonSerializer.Serialize(new{
                    Counter=targetCounter,Depot=native.Id,Owner=owner,Record=record,
                    Buyer=buyerStable,Seller=sellerStable,Porter=porterStable,Units=2
                }));
                log("LEB_ORDER_PREP052 READY save-as Bridge-QA-OrderCold052; no native order, payment or reload exercised");
            }
        }
    }
}
