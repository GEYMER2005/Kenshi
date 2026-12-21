using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Optional independent guards and observers; no stock insertion, transfer, or native payment is registered here.
public sealed class ConnectedOrderMod : IMod
{
    const string Name = "connected-order.json";
    public void Initialize(ModContext ctx)
    {
        string custody = Path.Combine(ctx.Folder,CustodyPreflight.ConfigName);
        if (File.Exists(custody)) CustodyPreflight.Register(ctx,custody);
        string periodic=Path.Combine(ctx.Folder,ManagedPeriodicRestockRuntime.ConfigName);
        if(File.Exists(periodic))ManagedPeriodicRestockRuntime.Register(ctx,periodic);
        else if(Environment.GetEnvironmentVariable("LEB_E360_EXISTING_DUE_QA")=="1"&&
                Environment.GetEnvironmentVariable("LEB_E360_EXACT_HAND_QA")=="1"&&
                Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="m02_e360_passive_shop_pair_v2"&&
                RetailScope.Normalize(Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE")) is {} qaSave)
        {
            if(LivingEconomyBridge.Qa.E360ArchivedLoadProofCandidate.Open(qaSave,ctx.Log) is {} proof&&
               ManagedPeriodicRestockRuntime.RegisterE360Qa(ctx,qaSave,proof.WitnessedOriginalA))
            {
                proof.Mount(ctx);
                if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_GENERIC_E360")=="read-only-native-sector-cold-e360-v1")
                    new global::GenericColdE360Mod().Initialize(ctx);
            }
            else ctx.Log("CONNECTED_PERIODIC_QA not-armed");
        }
        string file = Path.Combine(ctx.Folder, Name);
        string observe=Path.Combine(ctx.Folder,"connected-order-observe.json");
        string cat=Path.Combine(ctx.Folder,CatalogRuntime.ConfigName);
        if(File.Exists(cat))
        {
            if(File.Exists(file)||File.Exists(observe)){ctx.LogError("CONNECTED_WAREHOUSE disabled: choose exactly one candidate configuration");return;}
            CatalogRuntime.Register(ctx,cat);
            return;
        }
        if(File.Exists(observe))
        {
            if(File.Exists(file)){ctx.LogError("CONNECTED_ORDER disabled: conflicting retail and observation configurations");return;}
            TryObserve(ctx,observe);
            return;
        }
        if (!File.Exists(file)) { ctx.Log("CONNECTED_ORDER disabled: exact scope not configured"); return; }
        try
        {
            if (new FileInfo(file).Length is <=0 or >8192) throw new InvalidDataException("configuration length");
            using var json=JsonDocument.Parse(File.ReadAllBytes(file),new JsonDocumentOptions { MaxDepth=4 });
            if (json.RootElement.ValueKind!=JsonValueKind.Object ||
                json.RootElement.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(x=>x.Count()!=1))
                throw new InvalidDataException("configuration shape");
            var cfg=json.RootElement.Deserialize<RetailScope>(new JsonSerializerOptions {UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
            if(cfg is null||!cfg.Valid())throw new InvalidDataException("invalid exact scope");
            ctx.AddSystem("connected-order-scope",_=>new RetailReadiness(cfg,ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        { ctx.LogError("CONNECTED_ORDER disabled: "+ex.GetType().Name); }
    }
    static void TryObserve(ModContext ctx,string file)
    {
        try
        {
            if(new FileInfo(file).Length is <=0 or >4096)throw new InvalidDataException("configuration length");
            using var json=JsonDocument.Parse(File.ReadAllBytes(file),new JsonDocumentOptions { MaxDepth=3 });
            if(json.RootElement.ValueKind!=JsonValueKind.Object||
               json.RootElement.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(x=>x.Count()!=1))
                throw new InvalidDataException("configuration shape");
            var cfg=json.RootElement.Deserialize<ObservationScope>(new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
            if(cfg is not {Schema:1}||RetailScope.Normalize(cfg.SaveFolder) is not {} save)
                throw new InvalidDataException("observation scope");
            ctx.AddSystem("connected-order-world-observation",_=>new WorldObservation(save,ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {ctx.LogError("CONNECTED_ORDER observation disabled: "+ex.GetType().Name);}
    }

}

internal sealed record RetailScope(int Schema,string SaveFolder,int TownSite,string OwnerFactionId,
    string ShopBuilding,string DepotSite,string DepotRecord,string Item,ulong Seller,ulong Keeper,ulong Porter)
{
    internal static string? Normalize(string? path)
    {
        if(string.IsNullOrWhiteSpace(path)||!Path.IsPathFullyQualified(path))return null;
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    internal bool Valid()
    {
        return Schema==1 && Normalize(SaveFolder) is not null && TownSite>=0 &&
          new[]{OwnerFactionId,ShopBuilding,DepotSite,DepotRecord,Item}.All(x=>x is {Length:>0 and <=200}&&x==x.Trim()&&!x.Any(char.IsControl)) &&
          !string.Equals(ShopBuilding,DepotSite,StringComparison.Ordinal)&&Seller!=0&&Keeper!=0&&Porter!=0&&Seller!=Keeper&&Seller!=Porter&&Keeper!=Porter;
    }
}

internal sealed class RetailReadiness(RetailScope cfg,Action<string> log):ITickSystem
{
    string? last;
    void State(long tick,string value)
    { if(!string.Equals(last,value,StringComparison.Ordinal)){last=value;log($"CONNECTED_ORDER tick={tick} {value}");} }
    static bool Role(World w,ulong stable,int owner,bool needsQueueFree,out CharacterId actor)
    {
        actor=w.LastingIds.Find(new LastingId(stable));
        return !actor.IsNone&&w.Characters.TryResolveNext(actor,out var i)&&w.Characters.IsAlive(actor)&&
            w.Characters.Cold(i) is {IsPlayer:false,InCombat:false,Fleeing:false,InSomething:HeldState.None,Inventory:{}} c&&
            c.LastingId.Value==stable&&c.Faction==owner&&
            w.ActiveZones?.Contains(Meitou.Data.World.WorldLayout.ZoneOf(w.Characters.Next[i].Position.X,w.Characters.Next[i].Position.Z))==true&&
            !c.IsImprisoned&&c.Medical is {Dead:false,Incapacitated:false}&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&
            !CarrySystem.Asleep(w.Characters,i)&&(!needsQueueFree||c.OrderQueue.Count==0&&c.Running is null);
    }
    static bool CountLot(Inventory inventory,string sku,HashSet<string> variants,out long units)
    {
        units=0;
        foreach(var x in inventory.Items)
        {
            if(x.Record!=sku)continue;
            if(x.Quantity<=0||x.Contents is not null||x.LockedOn||
               !float.IsFinite(x.Quality)||!float.IsFinite(x.Charges))return false;
            variants.Add(FormattableString.Invariant($"{x.MaterialId}|{x.ColourId}|{x.Quality:R}|{x.Charges:R}|{x.MaxCharges}|{x.Rotated}"));
            units+=x.Quantity;
        }
        return true;
    }
    public void SlowWorld(World w)
    {
        if(w.Tick<300||w.Tick%120!=0)return;
        var cmp=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||
           !string.Equals(RetailScope.Normalize(w.Start.SaveFolder),RetailScope.Normalize(cfg.SaveFolder),cmp))
        {State(w.Tick,"scope-refused save-or-seat");return;}
        if(w.SystemOf<PopulationSystem>() is not {} p||cfg.TownSite>=p.Data.Sites.Count||
            p.Data.FactionIndex(cfg.OwnerFactionId)<0)
        {State(w.Tick,"scope-refused town-or-owner");return;}
        int f=p.Data.FactionIndex(cfg.OwnerFactionId);
        if(p.Data.FactionOfSite(cfg.TownSite)!=f||p.StatusOf(cfg.TownSite).ToString()!="Loaded"||
           w.Buildings.Find(cfg.DepotSite) is not {Complete:true,TownBuilt:true} s||
           s.Owner!=f||s.TownSiteIndex!=cfg.TownSite||s.Record!=cfg.DepotRecord||
           w.ActiveZones?.Contains(s.Zone)!=true||
           w.Machines.Find(cfg.DepotSite) is not {Data.IsStorage:true,Storage:{}} depot)
        {State(w.Tick,"unavailable native-town-or-depot; no hydrate");return;}
        if(!Role(w,cfg.Seller,f,false,out var seller)||!Role(w,cfg.Keeper,f,true,out var keeper)||
           !Role(w,cfg.Porter,f,true,out var porter)||seller==keeper||seller==porter||keeper==porter)
        {State(w.Tick,"unavailable exact live, unassigned roles; no reassignment");return;}
        var vendors=w.Squads.All.Where(x=>x.Leader==seller&&x.Faction==f&&x.Shop?.Building==cfg.ShopBuilding).Take(2).ToArray();
        if(vendors.Length!=1||vendors[0].Shop is not {} shop||shop.Containers.Count==0||shop.Containers.Count>1024)
        {State(w.Tick,"unavailable exact shop or physical containers");return;}
        var variants=new HashSet<string>(StringComparer.Ordinal);
        var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance) {depot.Storage!,shop.Stock};
        long shelf=0;
        foreach(var id in shop.Containers)
        {
            if(w.Fixtures.Find(id)?.Contents is not {} g||!grids.Add(g)||!CountLot(g,cfg.Item,variants,out long units))
            {State(w.Tick,"unknown physical shelf; no quote");return;}
            shelf+=units;
        }
        if(!CountLot(depot.Storage!,cfg.Item,variants,out long stock)||variants.Count>1)
        {State(w.Tick,"unavailable ambiguous physical variant; no quote");return;}
        State(w.Tick,$"scope-observed roles=3 physicalShelf={shelf} physicalDepot={stock} variants={variants.Count} owner={f} stockRights=not-attested actions=0");
    }
}

internal sealed record ObservationScope(int Schema,string SaveFolder);

internal sealed class WorldObservation(string save,Action<string> log):ITradeObserver
{
    bool definitionsRead;
    long next;
    string? last;
    bool ExactWorld(World w)
    {
        var cmp=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        return w.Settings.Server is null&&w.Players.Seats.Count==1&&
               string.Equals(RetailScope.Normalize(w.Start.SaveFolder),save,cmp);
    }
    public void Traded(World w,in TradeSale sale)
    {
        if(!ExactWorld(w)||sale.Kind!=TradeSaleKind.WindowBuy||!sale.Delivered||sale.Buyback||
           sale.Units<=0||sale.Price<0||string.IsNullOrWhiteSpace(sale.Record)||sale.Buyer.Character.IsNone||
           sale.Seller.Character.IsNone||sale.Buyer.Character==sale.Seller.Character)return;
        // A report, not prior permission or a stable lot ID. TradeSale lacks variant
        // details and this observer never reserves, sends orders or assigns stable IDs.
        log($"CONNECTED_NATIVE_RECEIPT tick={sale.Tick} item={sale.Record} units={sale.Units} total={sale.Price} nativeDelivered=True; observation only");
    }
    public void SlowWorld(World w)
    {
        if(w.Tick<900||w.Tick<next||!ExactWorld(w))return;
        next=w.Tick+900;
        try
        {
            if(!definitionsRead&&EconomicDefinitions.Scan(w) is {} data)
            {
                definitionsRead=true;
                log($"CONNECTED_OBSERVE definitions buildings={data.BuildingRecords} machineEntries={data.Recipes.Count} construction={data.Construction.Count}");
            }
            var stores=WorldStockObservation.Scan(w);
            string state=$"counterCount={stores.Count} complete={stores.Count(x=>x.Complete)} distinctRecord={stores.Where(x=>x.Complete).SelectMany(x=>x.Lots).Select(x=>x.Evidence.Record).Distinct().Count()} rights=unattested actions=0";
            if(state!=last){last=state;log("CONNECTED_OBSERVE "+state);}
        }
        catch(Exception ex) when(ex is InvalidOperationException or ArgumentException)
        {log("CONNECTED_OBSERVE read refused: "+ex.GetType().Name);}
    }
}
