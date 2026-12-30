#if MEITOU_RESTOCK_QA
using System.Numerics;
using System.Text.Json;
using System.Security.Cryptography;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Economy;
using Meitou.Data.World;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Production;

namespace Meitou.Simulation.Trading;

public sealed partial class TradeSystem
{
    // Private QA compile only. No public registration, config loader, Harmony,
    // inventory writer, or saved authority. Without a trusted new host calling
    // ConfigureRestockQa before genesis, the native path is entirely vanilla.
    internal sealed record RestockQaScope(string Town,string TownRecord,string Owner,string Home,string Template,
        string[] Catalogue,string[] SourceSites,bool WholePurseAuthorized);
    internal sealed record RestockQaStatus(string Phase,int NativeFills,long SuppressedCycles,string[] Received,long Purse);
    internal enum RestockQaDecision { Vanilla, Wait, Suppress }
    RestockQaScope? _restockQaScope;
    World? _restockQaWorld;
    RestockQaGenesis? _restockQaGenesis;
    RestockQaDelivery? _restockQaDelivery;
    readonly HashSet<string> _restockQaReceived=new(StringComparer.Ordinal);
    long _restockQaSuppressed;
    bool _restockQaEverConfigured;
    sealed record RestockQaGenesis(Squad Seller,Shop Shop,CharacterCold Lead,CharacterId Leader,TownBuilding Home,
        string[] Catalogue,Inventory[] Grids,int Fills);

    internal bool ConfigureRestockQa(World world,RestockQaScope scope)
    {
        if(Environment.GetEnvironmentVariable("LEB052_NATIVE_RESTOCK_QA")!="WHOLE-CATALOG-PRESERVE"||
           world.Start.SaveFolder is not null||world.Settings.Server is not null||world.Players.Seats.Count!=1||
           world.PerPlayerVendorCats||_restockQaEverConfigured||_restockQaScope is not null||!ValidScope(scope))return false;
        // Exact fresh isolated D host only, no ordinary game/profile.
        string? profile=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
        string? game=Environment.GetEnvironmentVariable("KENSHI_PATH");
        if(profile is null||game is null||!Path.IsPathFullyQualified(profile)||!Path.IsPathFullyQualified(game))return false;
        profile=Path.GetFullPath(profile);game=Path.GetFullPath(game);
        string? run=Path.GetDirectoryName(profile);
        if(run is null||Path.GetDirectoryName(run)!=@"D:\Kenshi-LEB-Test"||Path.GetFileName(profile)!="profile"||
           Path.GetFullPath(Path.Combine(run,"game"))!=game||!Path.GetFileName(run).StartsWith("RestockNative052-Run-",StringComparison.Ordinal)||
           !new[]{run,profile,game}.All(p=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0))return false;
        _restockQaEverConfigured=true;_restockQaWorld=world;_restockQaScope=scope with{Catalogue=scope.Catalogue.Order(StringComparer.Ordinal).ToArray(),SourceSites=scope.SourceSites.Order(StringComparer.Ordinal).ToArray()};return true;
    }
    static bool ValidScope(RestockQaScope s)=>s.WholePurseAuthorized&&
        new[]{s.Town,s.TownRecord,s.Owner,s.Home,s.Template}.All(x=>!string.IsNullOrWhiteSpace(x))&&
        s.Catalogue.Length is >0 and <=64&&s.Catalogue.All(x=>!string.IsNullOrWhiteSpace(x))&&
        s.Catalogue.Distinct(StringComparer.Ordinal).Count()==s.Catalogue.Length&&s.SourceSites.Length is >0 and <=64&&
        s.SourceSites.All(x=>!string.IsNullOrWhiteSpace(x)&&x.StartsWith("townwork:",StringComparison.Ordinal))&&
        s.SourceSites.Distinct(StringComparer.Ordinal).Count()==s.SourceSites.Length;
    internal static RestockQaDecision RestockQaGate(bool exact,bool enrolled,bool current,bool due,bool closedWindow)
        =>!exact||!enrolled?RestockQaDecision.Vanilla:!current||!due||!closedWindow?RestockQaDecision.Wait:RestockQaDecision.Suppress;
    static bool CompleteCatalogue(RestockQaScope s,IEnumerable<string> actual)
        =>ValidScope(s)&&s.Catalogue.Order(StringComparer.Ordinal).SequenceEqual(actual.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    string[]? NativeCatalogue(SquadTemplate template,int owner)
    {
        var info=_data.FactionRecord(owner);var faction=_data.Db.Find(info.Id);
        if(faction is null)return null;
        HashSet<string> forbidden=new(faction.GetReferences("forbidden items").Select(r=>r.TargetStringId),StringComparer.Ordinal);
        if(TradeCulture.From(_data.Db,info.TradeCulture) is {} culture)forbidden.UnionWith(culture.Forbidden);
        var links=ShopFiller.VendorLinks(template,faction);
        if(links.Count==0||links.Any(x=>x.V0<=0))return null; // no odd native zero-weight fallback
        List<string> ids=[];
        foreach(var link in links)
        {
            if(_data.Db.Find(link.Id) is not {Type:FcsRecordType.VendorList} record)return null;
            foreach(var e in VendorList.From(_data.Db,record).Entries)
            {
                if(e.Weight<=0||e.Type==FcsRecordType.Item&&forbidden.Contains(e.Id))continue;
                if(e.Type!=FcsRecordType.Item||_data.Db.Find(e.Id)?.Type!=FcsRecordType.Item)return null;
                ids.Add(e.Id);
            }
        }
        // Do not call VendorTables.Fetch: native fetch mutates the draw table.
        return ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }
    bool ReadyZone(World w,Vector3 at)
    {
        if(!float.IsFinite(at.X)||!float.IsFinite(at.Y)||!float.IsFinite(at.Z))return false;
        var zone=WorldLayout.ZoneOf(at.X,at.Z);
        return w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
               w.RequestedZones?.Contains(zone)==true&&!w.Walkability.AwaitsMesh(at.X,at.Z);
    }
    bool ExactBusiness(World w,Squad squad,Shop shop,SquadTemplate template,out TownBuilding home,out CharacterCold lead,out string[] catalogue)
    {
        home=null!;lead=null!;catalogue=[];
        if(_restockQaScope is not {} p||!ReferenceEquals(w,_restockQaWorld)||w.Settings.Server is not null||
           w.Players.Seats.Count!=1||w.PerPlayerVendorCats||w.Start.SaveFolder is not null||
           squad.Dead||squad.ShopOwner is not null||!ReferenceEquals(w.Squads.Find(squad.Id),squad)||
           !ReferenceEquals(squad.Shop,shop)||shop.Building!=p.Home||shop.UsesBags||squad.TemplateId!=p.Template||
           template.Id!=p.Template||!template.HasShop||!float.IsFinite(template.VendorsRefreshTime)||template.VendorsRefreshTime<=0||squad.Faction<0||_data.FactionId(squad.Faction)!=p.Owner||
           squad.Town<0||squad.Town>=_data.Sites.Count||_data.Sites[squad.Town] is not {} town||
           town.InstanceId!=p.Town||town.Town.Id!=p.TownRecord||_data.FactionOfSite(town.Index)!=squad.Faction||
           _data.Sites.Count(t=>t.InstanceId==p.Town)!=1||!w.Fixtures.IsRegistered(town.Index)||
           town.Buildings.Where(b=>b.Key==p.Home).Take(2).ToArray() is not [var b]||
           !ReferenceEquals(squad.HomeBuilding,b)||b.ResidentsTemplate!=p.Template||b.RuntimeKey is not null||
           _data.Sites.SelectMany(t=>t.Buildings).Count(b=>b.Key==p.Home)!=1||
           _data.LevelOwnerOf(b,squad.Faction)!=squad.Faction||w.Fixtures.IsDestroyed(b)||w.Fixtures.IsEmptied(b.Key)||
           !ReadyZone(w,b.Position)||!w.Characters.TryResolveNext(squad.Leader,out int slot)||!w.Characters.IsAlive(squad.Leader)||
           w.Characters.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},FormerVendor:false,IsImprisoned:false,SlaveState:0,SlaveOwner:<0} cold||
           cold.Faction!=squad.Faction||cold.SquadId!=squad.Id||!ReadyZone(w,w.Characters.Next[slot].Position)||
           NativeCatalogue(template,squad.Faction) is not {} actual||!CompleteCatalogue(p,actual))return false;
        home=b;lead=cold;catalogue=actual;return true;
    }
    static Inventory[]? ExactGrids(World w,Squad squad,Shop shop,TownBuilding home,List<StockBox> boxes,bool all)
    {
        var declared=home.Fixtures.Where(f=>f.HoldsShopStock).ToArray();
        if(!all||declared.Length==0||!declared.Select(f=>f.Id).SequenceEqual(shop.Containers)||
           declared.Select(f=>f.Id).Distinct().Count()!=declared.Length||boxes.Count!=declared.Length)return null;
        var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
        for(int i=0;i<boxes.Count;i++)
        {
            var box=boxes[i];var d=declared[i];
            if(box.Fixture is not {} f||!ReferenceEquals(w.Fixtures.Find(d.Id),f)||f.Id!=d.Id||f.Building!=home.Key||
               f.Owner!=squad.Faction||f.RecordId!=d.RecordId||!ReferenceEquals(f.Contents,box.Grid)||
               ReferenceEquals(box.Grid,shop.Stock)||!grids.Add(box.Grid)||box.Grid.Items.Any(r=>r.Quantity<=0||!items.Add(r)))return null;
        }
        if(w.Squads.All.Any(s=>!ReferenceEquals(s,squad)&&s.Shop?.Stock is {} stock&&grids.Contains(stock))||
           w.Machines.All.Any(m=>m.Storage is {} storage&&grids.Contains(storage))||
           w.Fixtures.All.Any(f=>f.Contents is {} g&&grids.Contains(g)&&!boxes.Any(b=>ReferenceEquals(b.Fixture,f))))return null;
        for(int i=0;i<w.Characters.HighWater;i++)if(w.Characters.Cold(i)?.Inventory is {} inv&&
            (grids.Contains(inv)||inv.All().Any(item=>item.Contents is {} g&&grids.Contains(g))))return null;
        return boxes.Select(b=>b.Grid).ToArray();
    }
    void RestockQaObserveGenesis(World w,Squad squad,Shop shop,SquadTemplate template,int before)
    {
        if(_restockQaGenesis is not null||before!=0||shop.Fills!=1||!ExactBusiness(w,squad,shop,template,out var home,out var lead,out var catalogue))return;
        var boxes=BoxesOf(w,shop,squad,out bool all);
        if(ExactGrids(w,squad,shop,home,boxes,all) is not {} grids||
           !grids.SelectMany(g=>g.Items).Any(i=>catalogue.Contains(i.Record)&&i.Quantity>0))return;
        _restockQaGenesis=new(squad,shop,lead,squad.Leader,home,catalogue,grids,shop.Fills);
    }
    bool CurrentGenesis(World w,Squad squad,Shop shop,SquadTemplate template,List<StockBox> boxes,bool all)
    {
        if(_restockQaGenesis is not {} g||!ReferenceEquals(g.Seller,squad)||!ReferenceEquals(g.Shop,shop)||
           g.Leader!=squad.Leader||!ExactBusiness(w,squad,shop,template,out var home,out var lead,out var catalogue)||
           !ReferenceEquals(g.Lead,lead)||!ReferenceEquals(g.Home,home)||shop.Fills!=g.Fills||
           !catalogue.SequenceEqual(g.Catalogue)||ExactGrids(w,squad,shop,home,boxes,all) is not {} grids||
           !grids.SequenceEqual(g.Grids,ReferenceEqualityComparer.Instance))return false;
        return true;
    }
    // Before any native unlock, clear, roll, item-created report or purse set.
    // Whole-catalogue scope suppresses the complete periodic roll; native
    // Refill schedules next due normally. No Fills increment (no roll happened).
    RestockQaDecision RestockQaBeforeClear(World w,Squad squad,Shop shop,SquadTemplate template,List<StockBox> boxes,bool all)
    {
        if(_restockQaGenesis is not {} g||!ReferenceEquals(_restockQaWorld,w))return RestockQaDecision.Vanilla;
        if(!ReferenceEquals(g.Seller,squad)||!ReferenceEquals(g.Shop,shop))
        {
            if(shop.Building==g.Home.Key||ReferenceEquals(g.Seller,squad))RestockQaRevoke();
            return RestockQaDecision.Vanilla;
        }
        bool enrolled=g.Catalogue.All(_restockQaReceived.Contains);
        if(!enrolled)return RestockQaDecision.Vanilla;
        // A replaced owner/vendor cannot inherit this grant. Leave that native
        // business alone rather than block it using stale authority.
        if(squad.Faction<0||_data.FactionId(squad.Faction)!=_restockQaScope!.Owner||squad.Leader!=g.Leader||
           !w.Characters.TryResolveNext(g.Leader,out int slot)||!ReferenceEquals(w.Characters.Cold(slot),g.Lead)||
           g.Lead.FormerVendor||g.Lead.Medical is {Dead:true}||squad.HomeBuilding?.Key!=_restockQaScope.Home)
        {RestockQaRevoke();return RestockQaDecision.Vanilla;}
        var decision=RestockQaGate(true,enrolled,CurrentGenesis(w,squad,shop,template,boxes,all),DailyRestock.Due(w,shop),
            !shop.View.Live&&!Shows(w,shop)&&!squad.HomeInteriorShown&&!ContainerOpenIn(w,g.Home.Key));
        if(decision!=RestockQaDecision.Suppress)return decision;
        if(_restockQaSuppressed==long.MaxValue)return RestockQaDecision.Wait;
        _restockQaSuppressed++;
        return RestockQaDecision.Suppress;
    }
    void RestockQaRevoke(){_restockQaGenesis=null;_restockQaDelivery=null;_restockQaReceived.Clear();_restockQaScope=null;_restockQaWorld=null;}

    // Trusted native transport integration only; not a mod public API, not a
    // transfer writer. Caller must independently authorize the live native
    // actor's exact task and path; this still validates physical scope/contact.
    internal RestockQaDelivery? RestockQaBeginPickup(World w,CharacterId carrier,Machine source,Inventory bag,
        Inventory destination,ItemInstance token)
    {
        if(_restockQaGenesis is not {} g||!ReferenceEquals(w,_restockQaWorld)||_restockQaDelivery is not null||
           !g.Catalogue.Contains(token.Record)||_restockQaReceived.Contains(token.Record)||_restockQaScope is not {} scope||!scope.SourceSites.Contains(source.Site)||
           g.Grids.Count(i=>ReferenceEquals(i,destination))!=1||TemplateOf(g.Seller.TemplateId) is not {} template)return null;
        var boxes=BoxesOf(w,g.Shop,g.Seller,out bool all);
        if(!CurrentGenesis(w,g.Seller,g.Shop,template,boxes,all)||!SourceContact(w,g,carrier,source,bag))return null;
        if(source.Storage is not {} grid||ReferenceEquals(grid,bag)||ReferenceEquals(grid,destination))return null;
        return _restockQaDelivery=RestockQaDelivery.Begin(w.Tick,g.Seller.Money,carrier,source,grid,bag,destination,token);
    }
    bool Actor(World w,RestockQaGenesis g,CharacterId id,Inventory bag,out int slot)
    {
        slot=-1;
        if(id==g.Leader||!w.Characters.TryResolveNext(id,out slot)||!w.Characters.IsAlive(id)||w.Characters.Cold(slot) is not
           {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false,SlaveState:0,SlaveOwner:<0,InCombat:false,Fleeing:false,Inventory:{} inv} cold||
           cold.Faction!=g.Seller.Faction||cold.OrderQueue.Count!=0||!cold.Carrying.IsNone||!cold.CarriedBy.IsNone||
           !(ReferenceEquals(inv,bag)||ReferenceEquals(inv.Backpack?.Contents,bag)))return false;
        var row=w.Characters.Next[slot];return ReadyZone(w,row.Position)&&w.Walkability.IsOnSurface(row.Position.X,row.Position.Z,row.Position.Y)&&row.Velocity.LengthSquared()<=1;
    }
    bool SourceContact(World w,RestockQaGenesis g,CharacterId actor,Machine source,Inventory bag)
    {
        if(!Actor(w,g,actor,bag,out int slot)||!ReferenceEquals(w.Machines.Find(source.Site),source)||source.ShopStock||!source.Data.IsStorageBuilding||
           source.Storage is not {} grid||w.Machines.All.Any(m=>!ReferenceEquals(m,source)&&ReferenceEquals(m.Storage,grid))||
           w.Fixtures.All.Any(f=>ReferenceEquals(f.Contents,grid))||g.Grids.Any(x=>ReferenceEquals(x,grid))||
           w.SystemOf<ProductionSystem>()?.TownGoods(source.Site) is not {} goods||goods.Owner!=g.Seller.Faction||
           goods.StandsIn is not null||!ReadyZone(w,source.Position)||_data.Sites.SelectMany(t=>t.Buildings).Where(b=>b.Key==goods.Building).Take(2).ToArray() is not [var building]||
           building.InsideOf is not null||w.Fixtures.IsDestroyed(building)||!ReferenceEquals(ProductionSystem.TownWorkOf(w,building),source)||
           w.Sight.LocationOf(slot)>=0||w.SystemOf<AiSystem>() is not {} ai)return false;
        return ai.AtWorkplace(w,in w.Characters.Next[slot],building);
    }
    bool CounterContact(World w,RestockQaGenesis g,RestockQaDelivery delivery)
    {
        if(!Actor(w,g,delivery.Carrier,delivery.Bag,out int slot)||w.Fixtures.OfBuilding(g.Home.Key)
           .Where(f=>ReferenceEquals(f.Contents,delivery.Destination)).Take(2).ToArray() is not [var fixture]||
           fixture.Owner!=g.Seller.Faction||fixture.Lock is {EffectivelyLocked:true}||!ReadyZone(w,fixture.Position))return false;
        int location=w.Sight.LocationOf(slot);
        return location>=0&&w.Sight.PlaceKey(location)==g.Home.Key&&FixtureRegistry.AtFixture(fixture,w.Characters.Next[slot].Position,true);
    }
    internal bool RestockQaPickupObserved(World w,RestockQaDelivery ticket)
    {
        if(!ReferenceEquals(ticket,_restockQaDelivery)||_restockQaGenesis is not {} g||
           !ReferenceEquals(w,_restockQaWorld)||!SourceContact(w,g,ticket.Carrier,ticket.SourceMachine,ticket.Bag)||
           !ticket.Picked(w.Tick,g.Seller.Money)){_restockQaDelivery=null;return false;}
        return true;
    }
    internal bool RestockQaBeginDeposit(World w,RestockQaDelivery ticket)
    {
        if(!ReferenceEquals(ticket,_restockQaDelivery)||_restockQaGenesis is not {} g||
           !ReferenceEquals(w,_restockQaWorld)||!CounterContact(w,g,ticket)||
           TemplateOf(g.Seller.TemplateId) is not {} template){_restockQaDelivery=null;return false;}
        var boxes=BoxesOf(w,g.Shop,g.Seller,out bool all);
        if(!CurrentGenesis(w,g.Seller,g.Shop,template,boxes,all)||!ticket.BeforePut(w.Tick,g.Seller.Money))
        {_restockQaDelivery=null;return false;}
        return true;
    }
    internal bool RestockQaDepositObserved(World w,RestockQaDelivery ticket)
    {
        if(!ReferenceEquals(ticket,_restockQaDelivery)||_restockQaGenesis is not {} g||
           !ReferenceEquals(w,_restockQaWorld)||!CounterContact(w,g,ticket)||
           TemplateOf(g.Seller.TemplateId) is not {} template){_restockQaDelivery=null;return false;}
        var boxes=BoxesOf(w,g.Shop,g.Seller,out bool all);
        _restockQaDelivery=null;
        if(!CurrentGenesis(w,g.Seller,g.Shop,template,boxes,all)||!ticket.Put(w.Tick,g.Seller.Money))return false;
        return _restockQaReceived.Add(ticket.Token.Record);
    }

    // Immutable detached physical snapshots (not a stock writer).
    internal sealed class RestockQaDelivery
    {
        sealed record Row(ItemInstance Item,int Units,int X,int Y,string Section,string Variant);
        static string Variant(ItemInstance i)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{i.Record,i.Type,i.ItemFunction,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,i.Quality,i.Level,i.Charges,i.MaxCharges,markFaction=i.Mark.Faction,markOwner=i.Mark.Owner.ToString(),markSquad=i.Mark.Squad,i.Unique,i.Death,i.IsLocked})));
        static Row[] Read(Inventory i)=>i.Items.Select(x=>new Row(x,x.Quantity,x.X,x.Y,x.Section,Variant(x))).ToArray();
        static bool Same(Row[] a,Inventory b)=>a.SequenceEqual(Read(b));
        static bool Without(Row[] a,Inventory b,ItemInstance token)=>a.Where(r=>!ReferenceEquals(r.Item,token)).SequenceEqual(Read(b).Where(r=>!ReferenceEquals(r.Item,token)));
        static bool Plain(ItemInstance i)=>i.Quantity==1&&!i.Unique&&!i.Death&&!i.IsLocked&&i.Mark.Faction<0&&i.Mark.Owner.IsNone&&i.Mark.Squad<0&&i.Contents is null;
        readonly Row[] sourceBefore,bagBefore,targetBefore;readonly long pickupTick,purse;
        readonly string variant;
        long depositTick=-1;bool picked,done;
        internal CharacterId Carrier{get;} internal Machine SourceMachine{get;} internal Inventory Source{get;} internal Inventory Bag{get;} internal Inventory Destination{get;} internal ItemInstance Token{get;}
        RestockQaDelivery(long tick,long money,CharacterId actor,Machine m,Inventory source,Inventory bag,Inventory dest,ItemInstance token)
        {pickupTick=tick;purse=money;Carrier=actor;SourceMachine=m;Source=source;Bag=bag;Destination=dest;Token=token;
         sourceBefore=Read(source);bagBefore=Read(bag);targetBefore=Read(dest);variant=Variant(token);}
        internal static RestockQaDelivery? Begin(long tick,long money,CharacterId actor,Machine m,Inventory source,Inventory bag,Inventory dest,ItemInstance token)
            =>tick>=0&&money>=0&&!actor.IsNone&&Plain(token)&&ReferenceEquals(m.Storage,source)&&
              !ReferenceEquals(source,bag)&&!ReferenceEquals(source,dest)&&!ReferenceEquals(bag,dest)&&
              source.Items.Count(x=>ReferenceEquals(x,token))==1&&!bag.Items.Contains(token)&&!dest.Items.Contains(token)&&
              source.Items.Concat(bag.Items).Concat(dest.Items).All(x=>x.Quantity>0&&x.Contents is null)&&
              source.Items.Concat(bag.Items).Concat(dest.Items).Distinct(ReferenceEqualityComparer.Instance).Count()==source.Items.Count+bag.Items.Count+dest.Items.Count
              ?new(tick,money,actor,m,source,bag,dest,token):null;
        bool TokenSame()=>Plain(Token)&&Variant(Token)==variant;
        internal bool Picked(long tick,long money)
        {
            if(picked||done||tick!=pickupTick||money!=purse||!TokenSame()||Source.Items.Contains(Token)||
               Bag.Items.Count(i=>ReferenceEquals(i,Token))!=1||!Without(sourceBefore,Source,Token)||!Without(bagBefore,Bag,Token)||!Same(targetBefore,Destination))
            {done=true;return false;}
            picked=true;return true;
        }
        internal bool BeforePut(long tick,long money)
        {
            if(!picked||done||depositTick>=0||tick<=pickupTick||money!=purse||!TokenSame()||Source.Items.Contains(Token)||
               Bag.Items.Count(i=>ReferenceEquals(i,Token))!=1||!Without(sourceBefore,Source,Token)||!Without(bagBefore,Bag,Token)||!Same(targetBefore,Destination))
            {done=true;return false;}
            depositTick=tick;return true;
        }
        internal bool Put(long tick,long money)
        {
            if(!picked||done||depositTick<0||tick!=depositTick||money!=purse||!TokenSame()||Bag.Items.Contains(Token)||Source.Items.Contains(Token)||
               Destination.Items.Count(i=>ReferenceEquals(i,Token))!=1||!Without(sourceBefore,Source,Token)||!Same(bagBefore,Bag)||!Without(targetBefore,Destination,Token))
            {done=true;return false;}
            done=true;return true;
        }
    }
    internal RestockQaStatus? ReadRestockQaStatus(World w)
    {
        if(!ReferenceEquals(w,_restockQaWorld)||_restockQaScope is null)return null;
        if(_restockQaGenesis is not {} g)return new("await-genuine-genesis",0,0,[],0);
        return new(g.Catalogue.All(_restockQaReceived.Contains)?"whole-catalogue-receipts":"native-genesis-only",
            g.Shop.Fills,_restockQaSuppressed,_restockQaReceived.Order(StringComparer.Ordinal).ToArray(),g.Seller.Money);
    }
    internal static bool RestockQaCatalogueCheck(RestockQaScope s,string[] actual)=>CompleteCatalogue(s,actual);
    internal static bool RestockQaCompiled=>true;
}
#endif
