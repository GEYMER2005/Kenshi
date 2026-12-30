using System.Numerics;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Gameplay.Economy;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;
using static LebQa.Caravan.Candidate;

namespace LebQa.Caravan;
internal static class NativeRead
{
    static bool ReadyZone(World w,Vector3 at)
    {
        if(!float.IsFinite(at.X)||!float.IsFinite(at.Y)||!float.IsFinite(at.Z))return false;
        var zone=WorldLayout.ZoneOf(at.X,at.Z);
        return w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
               w.RequestedZones?.Contains(zone)==true&&!w.Walkability.AwaitsMesh(at.X,at.Z);
    }
    static bool Surface(World w,Vector3 at)=>ReadyZone(w,at)&&w.Walkability.IsOnSurface(at.X,at.Z,at.Y);
    static bool Solo(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats;
    internal static Town? TownOf(PopulationData p,int index)
    {
        if(index<0||index>=p.Sites.Count||p.Sites[index] is not {Town.Type:TownType.Town} t||t.Index!=index||
           p.FactionId(p.FactionOfSite(index)) is not {} owner||
           p.Sites.Count(x=>x.InstanceId==t.InstanceId)!=1)return null;
        return new(t.InstanceId,t.Town.Id,owner,index);
    }
    // Read a specified existing native squad only. Call on serial native tick.
    // No spawn, no GetOrGive, no native movement, no stock or scheduler change.
    internal static Frame? Read(World w,int squadId)
    {
        if(!Solo(w)||w.SystemOf<PopulationSystem>() is not {} pop||w.Squads.Find(squadId) is not {} squad||
           squad.Faction<0||pop.Data.IsPlayerFaction(w,squad.Faction)||pop.Data.FactionId(squad.Faction) is not {} owner)return null;
        var c=w.Characters;var members=new List<Member>();
        foreach(var id in squad.Members)
        {
            if(!c.IsAlive(id)||!c.TryResolveNext(id,out var slot)||c.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} cold||
               !Surface(w,c.Next[slot].Position))return null;
            members.Add(new(id,cold,c.Next[slot].Position,true));
        }
        if(members.Where(m=>m.Id==squad.Leader).ToArray() is not [var leader])return null;
        var platoon=squad.PlatoonId>=0?w.Platoons.Find(squad.PlatoonId):null;
        if(w.Platoons.All.Count(p=>p.SquadId==squad.Id)!=(platoon is null?0:1))return null;
        bool wild=platoon is null&&squad.PlatoonId<0&&pop.WildSites.Count(s=>s.Kind==WildKind.Sector&&
            pop.WildStatusOf(s.Index)==SiteStatus.Loaded&&pop.WildSquadsOf(s.Index).Contains(squad.Id))==1;
        var frame=Observe(squad,platoon,members.ToArray(),owner,pop.Data.TownAt(leader.Position),w.Tick,wild);
        if(frame is null)return null;
        var packs=frame.Rows.Select(r=>r.Grid).ToHashSet(ReferenceEqualityComparer.Instance);
        if(w.Machines.All.Any(m=>m.Storage is {} g&&packs.Contains(g))||w.Fixtures.All.Any(f=>f.Contents is {} g&&packs.Contains(g))||
           w.Squads.All.Any(s=>s.Id!=squad.Id&&s.Shop?.Stock is {} g&&packs.Contains(g)))return null;
        for(int i=0;i<c.HighWater;i++)if(c.Cold(i) is {} other&&!members.Any(member=>ReferenceEquals(member.Cold,other))&&
            other.Inventory is {} inv&&(packs.Contains(inv)||inv.All().Any(item=>item.Contents is {} g&&packs.Contains(g))))return null;
        return frame;
    }
    internal static Frame? ReadScoped(World w,Scope scope,int squadId,string lineage,string generation)
    {
        if(!scope.Enabled||lineage!=scope.Lineage||generation!=scope.Generation||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||
           TownOf(p,scope.Origin.Index)!=scope.Origin||TownOf(p,scope.Destination.Index)!=scope.Destination)
            return null;
        return Read(w,squadId);
    }
    internal static RouteProposal? ProposeRoute(World w,Frame origin,Frame departure)
    {
        if(!Solo(w)||w.Tick!=departure.Tick||w.SystemOf<PopulationSystem>()?.Data is not {} p||
           TownOf(p,origin.Geo) is not {} a||TownOf(p,departure.Target) is not {} b)return null;
        return Propose(a,b,origin,departure);
    }
    // A read-only bounded prospect over the *actual* destination's registered
    // machines. Multiple available demands remain alternatives, not authority to
    // choose nearest. No scope/role IDs are synthesized from a guessed town.
    internal static Demand[] DiscoverRecipeDemands(World w,RouteProposal proposal)
    {
        if(!Solo(w)||proposal.Tick!=w.Tick||w.SystemOf<PopulationSystem>()?.Data is not {} p||
           TownOf(p,proposal.Destination.Index)!=proposal.Destination||
           p.Sites[proposal.Destination.Index].Buildings.Count>512||proposal.SkuCandidates.Length>128)return [];
        var candidates=new List<Demand>();
        foreach(var b in p.Sites[proposal.Destination.Index].Buildings)
        {
            if(b.RuntimeKey is not null||ProductionSystem.TownWorkOf(w,b) is not {Inputs.Length:>0} m)continue;
            foreach(string sku in m.Inputs.Select(i=>i.Item).Distinct(StringComparer.Ordinal).Where(proposal.SkuCandidates.Contains))
            {
                // A diagnostic selector for read-only exact native demand only,
                // never a managed consent or admission to Journey.
                var readSelector=new Scope("diagnostic","diagnostic",proposal.CarrierOwner,proposal.Origin,
                    proposal.Destination,ProductionSystem.TownWorkId(b),proposal.Destination.Owner,sku,false,true);
                if(RecipeDemand(w,readSelector) is {} need)candidates.Add(need);
                if(candidates.Count>128)return [];
            }
        }
        return candidates.ToArray();
    }
    internal static Demand? RecipeDemand(World w,Scope scope)
    {
        if(!scope.Enabled||!Solo(w)||w.SystemOf<PopulationSystem>()?.Data is not {} p||
           TownOf(p,scope.Destination.Index)!=scope.Destination||
           !w.Fixtures.IsRegistered(scope.Destination.Index)||
           p.Sites[scope.Destination.Index].Buildings.Where(b=>ProductionSystem.TownWorkId(b)==scope.Recipient).Take(2).ToArray() is not [var building]||
           building.RuntimeKey is not null||p.Sites.SelectMany(t=>t.Buildings).Count(b=>b.Key==building.Key)!=1||
           w.Fixtures.IsDestroyed(building)||!ReadyZone(w,building.Position)||
           p.FactionId(p.LevelOwnerOf(building,p.FactionOfSite(scope.Destination.Index)))!=scope.RecipientOwner||
           w.SystemOf<ProductionSystem>() is not {} prod||ProductionSystem.TownWorkOf(w,building) is not {} machine||
           prod.TownGoods(machine.Site) is not {} goods||p.FactionId(goods.Owner)!=scope.RecipientOwner||
           goods.Building!=building.Key||goods.RecordId!=building.BuildingId||goods.Position!=building.Position||
           machine.Position!=building.Position||machine.Data.Id!=building.BuildingId||
           !ReferenceEquals(w.Machines.Find(scope.Recipient),machine)||p.Db.Find(scope.Sku)?.Type!=FcsRecordType.Item)
            return null;
        return Recipe(scope.Destination,scope.RecipientOwner,scope.Recipient,machine,scope.Sku,w.Tick,w.Machines.Version);
    }
    // Native published Shops authority, existing audited .52 read-only accessor
    // shape; raw TownBuilding.IsShop is unreliable. No fallback or private write.
    static readonly Type? PlacesType=typeof(AiSystem).Assembly.GetType("Meitou.Simulation.Ai.TownPlaces",false,false);
    static readonly MethodInfo? Places=typeof(AiSystem).GetMethod("Places",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly,null,[typeof(int)],null);
    static readonly PropertyInfo? Shops=PlacesType?.GetProperty("Shops",BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly);
    internal static bool ShopAccessorShape=>PlacesType is {IsSealed:true}&&Places is {IsPrivate:true,IsStatic:false,ContainsGenericParameters:false}&&
        Places.ReturnType==PlacesType&&Shops is {CanRead:true}&&Shops.GetMethod is {IsPublic:true,IsStatic:false}&&Shops.PropertyType==typeof(IReadOnlyList<TownBuilding>)&&Shops.GetIndexParameters().Length==0;
    static bool PublishedShop(AiSystem? ai,int town,TownBuilding b)
    {
        if(ai is null||!ShopAccessorShape)return false;
        try{return Places!.Invoke(ai,[town]) is {} index&&index.GetType()==PlacesType&&Shops!.GetValue(index) is IReadOnlyList<TownBuilding> list&&list.Count(x=>ReferenceEquals(x,b))==1;}
        catch(Exception ex)when(ex is TargetException or TargetInvocationException or MemberAccessException or ArgumentException){return false;}
    }
    internal static Demand? ShopDemand(World w,Scope scope,ItemInstance observedLot,int low,int target)
    {
        if(!scope.Enabled||!Solo(w)||observedLot.Record!=scope.Sku||observedLot.Type!=FcsRecordType.Item||
           low<0||target<=low||w.SystemOf<PopulationSystem>()?.Data is not {} p||TownOf(p,scope.Destination.Index)!=scope.Destination||
           !w.Fixtures.IsRegistered(scope.Destination.Index)||
           p.Sites[scope.Destination.Index].Buildings.Where(b=>b.Key==scope.Recipient).Take(2).ToArray() is not [var b]||
           b.RuntimeKey is not null||p.Sites.SelectMany(t=>t.Buildings).Count(x=>x.Key==b.Key)!=1||
           !PublishedShop(w.SystemOf<AiSystem>(),scope.Destination.Index,b)||w.Fixtures.IsDestroyed(b)||!ReadyZone(w,b.Position)||
           p.LevelOwnerOf(b,p.FactionOfSite(scope.Destination.Index)) is not (>=0 and var owner)||p.FactionId(owner)!=scope.RecipientOwner||
           w.Squads.All.Where(s=>s.Shop?.Building==b.Key).Take(2).ToArray() is not [var seller]||seller.Town!=scope.Destination.Index||
           seller.Faction!=owner||seller.Shop is not {UsesBags:false,Fills:>0} shop||seller.TemplateId!=b.ResidentsTemplate||
           !w.Characters.TryResolveNext(seller.Leader,out int slot)||!w.Characters.IsAlive(seller.Leader)||
           w.Characters.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false,FormerVendor:false} lead||
           lead.Faction!=owner||lead.SquadId!=seller.Id||p.Db.Find(scope.Sku)?.Type!=FcsRecordType.Item||
           p.Db.Find(seller.TemplateId) is not {} templateRecord)return null;
        var faction=p.FactionRecord(owner);var fcsFaction=p.Db.Find(faction.Id);
        if(fcsFaction?.GetReferences("forbidden items").Any(r=>r.TargetStringId==scope.Sku)==true||
           TradeCulture.From(p.Db,faction.TradeCulture)?.Forbidden.Contains(scope.Sku)==true)return null;
        // Pure data decoder, not VendorTables.Fetch (which calls PutBack and
        // changes the native shared draw table even on a seemingly read).
        var allowed=ShopFiller.VendorLinks(SquadTemplate.From(templateRecord),fcsFaction)
            .Where(x=>x.V0>0).Any(x=>p.Db.Find(x.Id) is {Type:FcsRecordType.VendorList} list&&
                VendorList.From(p.Db,list).Entries.Any(e=>e.Id==scope.Sku&&e.Type==FcsRecordType.Item&&e.Weight>0));
        if(!allowed)return null;
        var declared=b.Fixtures.Where(f=>f.HoldsShopStock).ToArray();
        if(declared.Length==0||!declared.Select(f=>f.Id).SequenceEqual(shop.Containers)||
           declared.Select(f=>f.Id).Distinct().Count()!=declared.Length)return null;
        var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);long total=0;var room=new List<Inventory>();
        foreach(var d in declared)
        {
            if(w.Fixtures.Find(d.Id) is not {Contents:{} g} f||f.Owner!=owner||f.Building!=b.Key||
               f.RecordId!=d.RecordId||ReferenceEquals(g,shop.Stock)||!grids.Add(g)||!ReadyZone(w,f.Position))return null;
            if(g.Items.Any(i=>i.Quantity<=0||!items.Add(i)))return null;
            total+=g.Items.Where(i=>i.Record==scope.Sku).Sum(i=>(long)i.Quantity);
            if(d.SellsToShoppers&&g.HasRoomIn("main",observedLot))room.Add(g);
        }
        if(total<0||total>low||room.Count!=1)return null;
        // Native HasRoomIn: one-unit fit, not full target capacity. Demand
        // remains a lawful nominated SKU shortage; no sale or delivery.
        return new(scope.Destination,scope.RecipientOwner,b.Key,b.BuildingId,scope.Sku,1,-1,shop,room[0],w.Tick,w.Machines.Version,"shop",observedLot);
    }
}

// Optional caller-owned serial observer, NOT registered by this prototype.
// Filter is strictly pass-through, because stock filter is not pre-clear authority.
internal sealed class NativeEvents:IStockFillFilter,ITradeObserver
{
    World? world;Squad? squad;bool confounded;
    internal void Arm(World actual,Frame frame)
    {world=actual;squad=frame.Crew;confounded=!ReferenceEquals(actual.Squads.Find(frame.Crew.Id),frame.Crew);}
    internal bool Confounded(World actual)=>confounded||!ReferenceEquals(actual,world)||squad is null||
        !ReferenceEquals(actual.Squads.Find(squad.Id),squad);
    public void Filter(World actual,in StockFill fill,List<ItemInstance> units)
    {if(ReferenceEquals(actual,world)&&squad is {} s&&fill.Squad==s.Id)confounded=true;}
    public void Traded(World actual,in TradeSale sale)
    {if(ReferenceEquals(actual,world)&&squad is {} s&&(sale.Seller.Squad==s.Id||sale.Buyer.Squad==s.Id))confounded=true;}
}
