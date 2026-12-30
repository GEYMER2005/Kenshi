using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
namespace LebQa.Warehouse;

internal static class Identity
{
    internal sealed record Key(string WorldLineage,string Town,string TownRecord,string Owner,ZoneCoordinate Zone,
        string Instance,string Record,Vector3 Position,string SavedState, int Width,int Height,Vector3? SavedPosition=null)
    {
        public string NativeKey=>BuildingKey.Of(Zone,Instance);
        public string MachineKey=>"townwork:"+NativeKey;
    }
    internal sealed record Permit(Key Site,string Generation,bool Enabled=false);
    internal sealed record Binding(Permit Permit,Machine Machine,Inventory Grid);
    internal sealed record Answer(Binding? Bound,string Reason);
    internal sealed record Disk(Key Site,string TreeSeal,bool Exact,bool Empty,SaveItem[] Items,string Reason);
    internal sealed record WarmCut(Binding Binding,string TreeSeal,bool ExactEmpty);
    static bool Text(string x)=>!string.IsNullOrWhiteSpace(x);
    static bool Seal(string value)=>value.Length==64&&value.All(char.IsAsciiHexDigit);
    static bool Valid(Key k)=>Text(k.WorldLineage)&&Text(k.Town)&&Text(k.TownRecord)&&Text(k.Owner)&&Text(k.Instance)&&
        Text(k.Record)&&Text(k.SavedState)&&k.Zone.IsInsideGrid&&float.IsFinite(k.Position.X)&&float.IsFinite(k.Position.Y)&&float.IsFinite(k.Position.Z)&&
        WorldLayout.ZoneOf(k.Position.X,k.Position.Z)==k.Zone&&k.Width>0&&k.Height>0&&
        (k.SavedPosition is not {} raw||raw.X==k.Position.X&&raw.Z==k.Position.Z&&float.IsFinite(raw.Y));
    internal static Answer Resolve(World world,Permit permit,string lineage,string generation)
    {
        Answer Fail(string reason)=>new(null,reason);
        if(!permit.Enabled||permit.Generation!=generation||permit.Site.WorldLineage!=lineage||!Text(generation)||!Valid(permit.Site))
            return Fail("disabled-or-stale");
        var k=permit.Site;
        if(world.Settings.Server is not null||world.Players.Seats.Count!=1||
           world.SystemOf<PopulationSystem>()?.Data is not {} p||world.SystemOf<ProductionSystem>() is not {} prod||
           p.Sites.Where(t=>t.InstanceId==k.Town&&t.Town.Id==k.TownRecord).Take(2).ToArray() is not [var town]||
           p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=k.Owner||owner==world.Player.Faction||
           !world.Fixtures.IsRegistered(town.Index)||world.ActiveZones?.Contains(k.Zone)!=true||
           world.LoadedZones?.Contains(k.Zone)!=true||world.RequestedZones?.Contains(k.Zone)!=true||
           world.Walkability.AwaitsMesh(k.Position.X,k.Position.Z)||
           town.Buildings.Where(b=>b.Key==k.NativeKey).Take(2).ToArray() is not [var b]||
           p.Sites.SelectMany(t=>t.Buildings).Count(b=>b.Key==k.NativeKey)!=1||
           k.SavedPosition is {} raw&&(b.Resolved is not {} resolved||resolved.Placement.Position!=raw||resolved.Placement.StateId!=k.SavedState)||
           p.LevelOwnerOf(b,owner)!=owner||world.Fixtures.IsDestroyed(b)||world.Fixtures.IsEmptied(b.Key)||
           world.Squads.All.Any(s=>s.Shop is {} shop&&(shop.Building==k.NativeKey||shop.Containers.Contains(k.NativeKey)||shop.Containers.Contains(k.MachineKey))))
            return Fail("native-town-owner-load-scope-unresolved");
        return ResolveNative(permit,lineage,generation,b,owner,prod.TownGoods(k.MachineKey),
            ProductionSystem.TownWorkOf(world,b),world.Machines,world.Buildings.All,world.Fixtures.All,
            IndependentGrids(world));
    }
    static IEnumerable<Inventory> IndependentGrids(World world)
    {
        var pending=new Stack<Inventory>(world.Squads.All.Select(s=>s.Shop?.Stock).OfType<Inventory>());
        for(int i=0;i<world.Characters.HighWater;i++)
            if(world.Characters.Cold(i)?.Inventory is {} actor)pending.Push(actor);
        var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
        while(pending.TryPop(out var grid))
        {
            if(!seen.Add(grid))continue;
            yield return grid;
            foreach(var item in grid.Items)if(item.Contents is {} inner)pending.Push(inner);
        }
    }
    internal static Answer ResolveNative(Permit permit,string lineage,string generation,TownBuilding b,int owner,
        StealSource? goods, Machine? m,MachineRegistry registry,IEnumerable<BuildSite> builds,
        IEnumerable<Fixture> fixtures,IEnumerable<Inventory> excludedGrids)
    {
        Answer Fail(string reason)=>new(null,reason);
        var k=permit.Site;
        if(!permit.Enabled||generation!=permit.Generation||lineage!=k.WorldLineage||!Text(generation)||!Valid(k))
            return Fail("disabled-or-stale");
        if(b.RuntimeKey is not null||b.Key!=k.NativeKey||b.InstanceId!=k.Instance||b.Zone!=k.Zone||
           b.BuildingId!=k.Record||b.Position!=k.Position||b.Destroyed||b.LevelDestroyed||b.IsShop||b.CanHouse||
           b.HasInterior||b.InsideOf is not null||(b.OwnerFactionId is {} declared&&declared!=k.Owner)||
           owner<0||goods is not {} g||g.Owner!=owner||g.Id!=k.MachineKey||g.Building!=k.NativeKey||
           g.RecordId!=k.Record||g.Position!=k.Position||g.StandsIn is not null)
            return Fail("authored-owner-placement-mismatch");
        if(m is null||!ReferenceEquals(registry.Find(k.MachineKey),m)||m.Site!=k.MachineKey||
           m.Data.Id!=k.Record||m.Position!=k.Position||!m.Data.IsStorage||!m.Data.IsStorageBuilding||
           m.ShopStock||m.Storage is not {} grid||m.Inputs.Length!=0||m.Output is not null||m.Operators!=0||
           grid.Width!=k.Width||grid.Height!=k.Height||m.Data.StorageWidth!=k.Width||m.Data.StorageHeight!=k.Height||
           grid.StackBonusMult!=m.Data.StackBonusMult||grid.Limited!=(m.Data.StorageLimit.Count>0))
            return Fail("missing-or-incompatible-native-machine");
        bool Near(Vector3 p)=>Vector3.Distance(p,k.Position)<=4;
        if(registry.All.Count(x=>x.Site==k.MachineKey||x.Site==k.NativeKey||
            x.Data.Id==k.Record&&Near(x.Position)||ReferenceEquals(x.Storage,grid))!=1||
           builds.Any(s=>s.Id==k.NativeKey||s.Id==k.MachineKey||s.Record==k.Record&&Near(s.Position))||
           fixtures.Any(f=>f.Id==k.NativeKey||f.Building==k.NativeKey||f.RecordId==k.Record&&Near(f.Position)||ReferenceEquals(f.Contents,grid))||
           excludedGrids.Any(g=>ReferenceEquals(g,grid)))
            return Fail("physical-alias-or-counter");
        return new(new(permit,m,grid),"exact-registered-native-grid");
    }
    internal static bool CanReceiveOne(Binding b,ItemInstance item,FcsRecordType type)
        => item.Quantity==1&&b.Machine.Data.Accepts(item.Record,type)&&b.Grid.HasRoomIn("main",item);
    internal static bool SameWarm(Binding old,Binding next)=>old.Permit==next.Permit&&
        ReferenceEquals(old.Machine,next.Machine)&&ReferenceEquals(old.Grid,next.Grid);

    // Caller independently verifies immutable full slot tree hash and scope.
    internal static Disk ReadDisk(Key k,SaveZone? zone,string treeSeal)
    {
        Disk Fail(string reason)=>new(k,treeSeal,false,false,[],reason);
        if(!Seal(treeSeal)||!Valid(k)||zone is null||zone.Coordinate!=k.Zone||
           zone.File.Records.Where(r=>r.RecordType==FcsRecordType.InstanceCollection&&r.StringId.EndsWith("-buildinglist",StringComparison.Ordinal)).Take(2).ToArray() is not [var list]||
           list.Instances.Where(i=>i.Id==k.Instance).Take(2).ToArray() is not [var placed]||
           placed.Target!=k.Record||placed.Position!=(k.SavedPosition??k.Position) ||
           placed.States.Distinct(StringComparer.Ordinal).Count()!=placed.States.Count||
           zone.File.Records.GroupBy(r=>r.StringId,StringComparer.Ordinal).Any(g=>g.Count()!=1))
            return Fail("wrong-or-ambiguous-zone-instance");
        var states=zone.File.Records.Where(r=>placed.States.Contains(r.StringId)).ToArray();
        if(states.Length!=placed.States.Count||
           states.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var state]||
           state.StringId!=k.SavedState||state.Bools.GetValueOrDefault("destroyed")||
           new[]{state.Strings.GetValueOrDefault("owner faction ID"),state.Strings.GetValueOrDefault("owner faction ID0")}
             .Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray() is not {Length:>0} owners||owners.Any(s=>s!=k.Owner))
            return Fail("wrong-or-ambiguous-building-state-owner");
        var inventories=states.Where(r=>r.RecordType==FcsRecordType.InventoryState).ToArray();
        if(inventories.Length>1)return Fail("ambiguous-inventory");
        if(inventories.Length==0)return new(k,treeSeal,true,true,[],"native-empty-no-inventory-state");
        var inv=inventories[0];
        if(list.Instances.Count(i=>i.States.Contains(inv.StringId))!=1||
           inv.Instances.Select(i=>i.Target).Distinct(StringComparer.Ordinal).Count()!=inv.Instances.Count||
           inv.Instances.Any(i=>zone.File.Records.SingleOrDefault(r=>r.StringId==i.Target) is not {RecordType:FcsRecordType.InventoryItemState,Instances.Count:0}))
            return Fail("aliased-or-unresolved-item");
        var items=SaveInventory.Read(zone.File,inv).ToArray();
        if(items.Length!=inv.Instances.Count||items.Any(i=>i.Section!="backpack_content"||i.Quantity<=0||!Text(i.BaseId)||i.Contents is not null))
            return Fail("nonstorage-or-malformed-item");
        return new(k,treeSeal,true,items.Length==0,items,items.Length==0?"explicit-empty-inventory-state":"nonempty-disk-only");
    }

    internal static WarmCut CaptureWarm(Binding warm,string treeSeal)
        =>new(warm,treeSeal,warm.Permit.Enabled&&Seal(treeSeal)&&warm.Grid.Items.Count==0&&SavedKit.FromInventory(warm.Grid).Count==0);

    internal static bool EmptyCold(Key k,WarmCut warm,Binding cold,Disk disk)
        => warm.ExactEmpty&&warm.Binding.Permit.Site==k&&cold.Permit.Site==k&&cold.Permit.Enabled&&disk.Site==k&&
           warm.TreeSeal==disk.TreeSeal&&warm.Binding.Permit.Generation!=cold.Permit.Generation&&
           !ReferenceEquals(warm.Binding.Machine,cold.Machine)&&!ReferenceEquals(warm.Binding.Grid,cold.Grid)&&
           disk.Exact&&disk.Empty&&disk.Reason=="native-empty-no-inventory-state"&&
           cold.Grid.Items.Count==0&&SavedKit.FromInventory(cold.Grid).Count==0;
}
