using Meitou.Simulation.Movement;
using System.Numerics;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Gameplay.Economy;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

// Read-only binder. No fixture strings, SKU IDs, building IDs, actor IDs, or role codes.
sealed class Discovery(GameDatabase db, PopulationData data, ProductionSystem production, SimulationExtensions extensions,AiSystem ai, TaskType roleType,string roleRecord,string roleOwner)
{
    public sealed record Candidate(string Source,string Destination,string Purpose,string Sku,int Owner,CharacterId Producer,CharacterId Porter,int Width,int Height,long Tick,long RegistryVersion);
    sealed record Sample(long Tick,int Count,float[] Inputs,bool Funded,CharacterId Worker,float Progress);
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot state,TownBuilding site);
    static readonly AtWork Contact=typeof(AiSystem).GetMethod("AtWorkplace",BindingFlags.Instance|BindingFlags.NonPublic)!.CreateDelegate<AtWork>();
    readonly Dictionary<Machine,Sample> samples=new(ReferenceEqualityComparer.Instance);
    World? boundWorld;
#if LEB_NPC_WORK_COLD_QA
    internal RawAuthority? Resume {get;set;}
#endif
    bool MatchDefinition(Machine m,MachineData d)=>d.Id==m.Data.Id&&d.Function==m.Data.Function&&d.Functionality==m.Data.Functionality&&d.MaxOperators==m.Data.MaxOperators&&d.IsAutomatic==m.Data.IsAutomatic&&d.Unattended==m.Data.Unattended&&d.Resource==m.Data.Resource&&d.OutputRate==m.Data.OutputRate&&d.PowerOutput==m.Data.PowerOutput&&d.Output==m.Data.Output&&d.Inputs.SequenceEqual(m.Data.Inputs)&&d.StorageLimit.SequenceEqual(m.Data.StorageLimit)&&d.StorageWidth==m.Data.StorageWidth&&d.StorageHeight==m.Data.StorageHeight;
    bool Surface(World w,Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z)&&p.Y>WorldWater.Height&&w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))==true&&w.LoadedZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))==true&&w.RequestedZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))==true&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&w.Walkability.InteriorNear(p,4)==null;
    (TownSite Town,TownBuilding Building,int Owner)? Binding(World w,Machine m)
    {
        if(!ReferenceEquals(w.Machines.Find(m.Site),m)||production.TownGoods(m.Site) is not {} g||g.Owner<0||g.Id!=m.Site||g.RecordId!=m.Data.Id||g.Position!=m.Position||g.StandsIn!=null||!Surface(w,m.Position)||db.Find(g.RecordId) is not {} r||MachineData.From(db,r) is not {} d||!MatchDefinition(m,d))return null;
        var rows=data.Sites.SelectMany(t=>t.Buildings.Where(b=>b.Key==g.Building).Select(b=>(Town:t,Building:b))).Take(2).ToArray();
        if(rows is not [var x]||x.Building.BuildingId!=g.RecordId||x.Building.Position!=m.Position||x.Building.Destroyed||x.Building.InsideOf!=null||data.FactionOfSite(x.Town.Index)!=g.Owner)return null;
        return (x.Town,x.Building,g.Owner);
    }
    IEnumerable<(CharacterId Id,CharacterCold Cold,int Slot)> Actors(World w,int owner)
    {
        for(int i=0;i<w.Characters.HighWater;i++)
        {
            var id=w.Characters.IdOf(i);
            if(id.IsNone||!w.Characters.IsAlive(id)||w.Characters.Cold(i) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,SlaveOwner:<0,SlaveState:0,Ai:{}} c||c.Faction!=owner||c.Guarding||c.Animal!=null||c.NpcClass!=FundamentalType.Civilian||c.Medical is {Dead:true} or {Incapacitated:true}||!c.Carrying.IsNone||!c.CarriedBy.IsNone||c.Jobs.Count!=0||c.OrderQueue.Count!=0||w.Squads.Find(c.SquadId)?.Members.Contains(id)!=true||!Surface(w,w.Characters.Next[i].Position))continue;
            yield return (id,c,i);
        }
    }
    bool UniqueGrid(World w,Inventory grid,int expectedMachines,int expectedFixtures)=>w.Machines.All.Count(m=>ReferenceEquals(m.Storage,grid))==expectedMachines&&w.Fixtures.All.Count(f=>ReferenceEquals(f.Contents,grid))==expectedFixtures&&w.Squads.All.All(s=>!ReferenceEquals(s.Shop?.Stock,grid))&&Enumerable.Range(0,w.Characters.HighWater).All(i=>!ReferenceEquals(w.Characters.Cold(i)?.Inventory,grid)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,grid));
    bool Room(Inventory grid,ItemInfo info)=>grid.Items.Count==0&&grid.FindCell("main",info.Width,info.Height,out _,out _);
    public IReadOnlyList<Candidate> Scan(World w)
    {
        if(!ReferenceEquals(boundWorld,w)){samples.Clear();boundWorld=w;}
        var candidates=new List<Candidate>();
        var next=new Dictionary<Machine,Sample>(ReferenceEqualityComparer.Instance);
        if(!RoleSafety.Owned(db,extensions,roleType,roleRecord,roleOwner)||w.Machines.All.Count>512||w.Characters.HighWater>256){samples.Clear();return [];}
        foreach(var m in w.Machines.All)
        {
            var d=m.Data;var output=m.Output;
            if(output is null||Binding(w,m) is not {} source||!d.IsProducer||d.IsAutomatic||d.Unattended||d.IsConsumer||d.Farm!=null||d.Function==MachineData.RainCollectorFunction||d.IsCrafting||d.IsResearch||d.MaxOperators<1||d.Output!=output.Recipe||m.Inputs.Length!=d.Inputs.Count||d.Inputs.Any(i=>!float.IsFinite(i.Rate)||i.Rate<=0||i.Capacity<i.Rate)||d.Inputs.Select(i=>i.Item).Distinct().Count()!=d.Inputs.Count||m.Inputs.Any(i=>i.Idle||i.Strays.Count!=0)||m.Inputs.Select(i=>i.Recipe).Where((i,n)=>i!=d.Inputs[n]).Any()||data.Items.Info(output.Recipe.Item) is not {Type:FcsRecordType.Item,Function:0,Charges:1,TradeItem:true} info||info.Width<=0||info.Height<=0)continue;
            var inputs=m.Inputs.Select(i=>i.Count+i.Level).ToArray();
            if(!float.IsFinite(output.Progress)||output.Progress<0||output.Count<0||output.Count>output.Recipe.Capacity||inputs.Any(x=>!float.IsFinite(x)||x<0))continue;
            var personnel=Actors(w,source.Owner).ToArray();
            var producers=personnel.Where(a=>a.Cold is {Operating:true,Ai:{Behaviour:AiBehaviour.Work} mind}&&mind.WorkOwner==source.Owner&&mind.WorkOperate?.Key==source.Building.Key&&Contact(ai,w,in w.Characters.Next[a.Slot],source.Building)).Take(2).ToArray();
            var worker=producers is [var one]&&m.Operators==1?one.Id:CharacterId.None;
            bool adjacent=samples.TryGetValue(m,out var before)&&before.Tick==w.Tick-1&&before.Count==0;
            bool exactlyFunded=output.Count==0&&output.Progress==0&&inputs.Select((x,n)=>Math.Abs(x-d.Inputs[n].Rate)<=.0001f).All(x=>x);
            bool progressing=adjacent&&before!.Funded&&inputs.Select((x,n)=>x<=before.Inputs[n]+.0001f).All(x=>x)&&
                (output.Count>0||output.Progress>=before.Progress)&&(before.Worker.IsNone||worker==before.Worker)&&(!worker.IsNone||output.Progress==before.Progress&&inputs.SequenceEqual(before.Inputs));
            var now=new Sample(w.Tick,output.Count,inputs,exactlyFunded||progressing,exactlyFunded?CharacterId.None:worker,output.Progress);next[m]=now;
            // Continuous observed funded batch and final adjacent 0→1; preexisting stock cannot qualify.
            #if LEB_NPC_WORK_COLD_QA
            RawCertificate? restored=null;
            if(Resume!=null)
            {
                restored=Resume.Offer(w,m,production);if(restored==null)continue;
                worker=w.LastingIds.Find(new(restored.Actor));producers=personnel.Where(a=>a.Id==worker&&w.Squads.Find(a.Cold.SquadId)?.AssignedWork==source.Building.Key).Take(2).ToArray();
            }
            if((restored==null&&!progressing)||output.Count!=1||producers is not [var producer]||worker.IsNone||inputs.Where((x,n)=>x>.0015f*d.Inputs[n].Rate+.0001f).Any())continue;
#else
            if(!progressing||output.Count!=1||producers is not [var producer]||worker.IsNone||inputs.Where((x,n)=>x>.0015f*d.Inputs[n].Rate+.0001f).Any())continue;
#endif
            var porters=personnel.Where(a=>a.Id!=producer.Id&&a.Cold.SquadId!=producer.Cold.SquadId&&a.Cold.Inventory is {} inv&&Room(inv,info)&&inv.Backpack==null&&w.Machines.All.All(m=>!ReferenceEquals(m.Storage,inv))&&w.Fixtures.All.All(f=>!ReferenceEquals(f.Contents,inv))&&w.Squads.All.All(s=>!ReferenceEquals(s.Shop?.Stock,inv))&&Enumerable.Range(0,w.Characters.HighWater).Count(i=>ReferenceEquals(w.Characters.Cold(i)?.Inventory,inv))==1&&a.Cold.Ai is {} mind&&mind.Squad.Ai is {Current:{}} board&&w.Characters.Next[a.Slot].Task==(byte)CharacterTask.Idle&&RoleSafety.Admitted(board.RelaxWithLeader.Of(w,AiSystem.RoleOf(w,mind.Squad,a.Id,a.Cold))??board.Roles[(int)AiSystem.RoleOf(w,mind.Squad,a.Id,a.Cold)],mind.RaceGoals,roleType,roleRecord,w.Hour)).Take(2).ToArray();
            if(porters is not [var porter])continue;
            void Add(string dst,string purpose){
#if LEB_NPC_WORK_COLD_QA
                if(restored!=null&&(purpose!="ConsumerInput"||dst!=restored.Target||restored.Sku!=info.Id||restored.Owner!=source.Owner))return;
#endif
                candidates.Add(new(m.Site,dst,purpose,info.Id,source.Owner,producer.Id,porter.Id,info.Width,info.Height,w.Tick,w.Machines.Version));
            }
            foreach(var t in w.Machines.All)
            {
                if(t.Site==m.Site||Binding(w,t) is not {} target||target.Owner!=source.Owner||target.Town.Index!=source.Town.Index||Vector3.Distance(t.Position,m.Position)<8||t.ShopStock)continue;
                if(t.Data.IsStorageBuilding&&t.Storage is {} storage&&storage.Width==t.Data.StorageWidth&&storage.Height==t.Data.StorageHeight&&t.Data.Accepts(info.Id,info.Type)&&UniqueGrid(w,storage,1,0)&&Room(storage,info))Add(t.Site,"Warehouse");
                if(t.Data.IsProducer&&!t.Data.IsAutomatic&&t.Data.Inputs.Count==t.Inputs.Length&&t.Data.Inputs.Count(i=>i.Item==info.Id)==1&&t.Inputs.Count(i=>i.Recipe.Item==info.Id)==1&&t.FillOrder.SingleOrDefault(i=>i.Recipe.Item==info.Id) is {} slot&&slot.Count>=0&&slot.Count<slot.Recipe.Capacity&&slot.Level==0&&slot.Strays.Count==0&&slot.Rate>0&&slot.Recipe==t.Data.Inputs.Single(i=>i.Item==info.Id))Add(t.Site,"ConsumerInput");
            }
            // Native physical fixture, actual shop container references, and a declared vendor assortment.
            // Vendor list is categorical evidence, not authority to restock or proof of customer demand.
            foreach(var seller in w.Squads.All)
            {
                if(seller.Faction!=source.Owner||seller.Town!=source.Town.Index||seller.Shop is not {Building:{ } building,UsesBags:false,VendorAway:false} shop||shop.Terms.Site!=source.Town.Index||shop.Terms.Faction!=source.Owner||db.Find(seller.TemplateId) is not {Type:FcsRecordType.SquadTemplate} template||!SquadTemplate.From(template).Vendors.Any(v=>db.Find(v.Id) is {Type:FcsRecordType.VendorList} list&&VendorList.From(db,list).Entries.Any(e=>e.Id==info.Id&&e.Type==info.Type&&e.Weight>0)))continue;
                var parent=source.Town.Buildings.Where(b=>b.Key==building).Take(2).ToArray();
                if(parent is not [var house]||house.Destroyed||seller.HomeBuilding?.Key!=building||!seller.Members.Any(id=>w.Characters.IsAlive(id)))continue;
                foreach(var f in house.Fixtures.Where(f=>f.SellsToShoppers&&shop.Containers.Count(id=>id==f.Id)==1))
                    if(w.Fixtures.Find(f.Id) is {} live&&live.Owner==source.Owner&&live.Site==source.Town.Index&&live.RecordId==f.RecordId&&live.Building==house.Key&&live.Position==f.Position&&live.Contents is {} grid&&UniqueGrid(w,grid,0,1)&&Room(grid,info)&&w.Squads.All.Count(s=>s.Shop?.Containers.Contains(f.Id)==true)==1&&Surface(w,live.Position))Add(f.Id,"ShopAssortment");
            }
        }
        samples.Clear();foreach(var pair in next)samples.Add(pair.Key,pair.Value);
        // No choosing nearest or first. Any overlap across actual edges fails closed for those rows.
        return candidates.Where(c=>candidates.Count(x=>x.Source==c.Source||x.Destination==c.Destination||x.Porter==c.Porter||x.Producer==c.Producer)==1).ToArray();
    }
}
