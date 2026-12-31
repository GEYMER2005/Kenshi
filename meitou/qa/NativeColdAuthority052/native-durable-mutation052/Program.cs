using Meitou.Data.Characters;
using Meitou.Data.Save;
using Meitou.Simulation.Saving;
using System.Numerics;
using System.Text.Json;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Kidnap;
using Meitou.Simulation.Trading;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
const string M="SyntheticAutonomousStockMarket052";
string Id(int n)=>$"{n}-{M}.mod";
FcsRecord Row(int n,FcsRecordType type)=>new(){Id=n,StringId=Id(n),Name=$"private stock native supply {n}",RecordType=type};
FcsRecord Item(int n,int width=1,int height=1){var r=Row(n,FcsRecordType.Item);r.Ints["inventory footprint width"]=width;r.Ints["inventory footprint height"]=height;r.Ints["stackable"]=1;r.Bools["trade item"]=true;return r;}
var raw=Item(1);var product=Item(2,2,1);product.Ints["value"]=100;var rawB=Item(19,1,2);
var fn=Row(3,FcsRecordType.BuildingFunctionality);fn.Ints["function"]=MachineData.MineFunction;fn.Ints["max operators"]=1;fn.Ints["stat used"]=(int)StatsEnumerated.Labouring;fn.References["produces"]=[new(raw.StringId,1,0,0)];
var refine=Row(4,FcsRecordType.BuildingFunctionality);refine.Ints["function"]=MachineData.RefineryFunction;refine.Ints["max operators"]=1;refine.Ints["stat used"]=(int)StatsEnumerated.Labouring;refine.References["consumes"]=[new(raw.StringId,1,100,0),new(rawB.StringId,1,100,0)];refine.References["produces"]=[new(product.StringId,1,0,0)];
FcsRecord Building(int n,FcsRecord f){var r=Row(n,FcsRecordType.Building);r.Ints["max operators"]=1;r.Floats["output rate"]=2;r.References["functionality"]=[new(f.StringId,0,0,0)];return r;}
var mine=Building(5,fn);var refinery=Building(6,refine);
var fnB=Row(20,FcsRecordType.BuildingFunctionality);fnB.Ints["function"]=MachineData.MineFunction;fnB.Ints["max operators"]=1;fnB.Ints["stat used"]=(int)StatsEnumerated.Labouring;fnB.References["produces"]=[new(rawB.StringId,1,0,0)];
var mineB=Building(21,fnB);
var faction=Row(7,FcsRecordType.Faction);faction.Ints["fundamental type"]=3;var player=Row(8,FcsRecordType.Faction);player.StringId=FactionData.PlayerId;
var town=Row(9,FcsRecordType.Town);town.Ints["type"]=(int)TownType.Town;town.References["faction"]=[new(faction.StringId,0,0,0)];
var task=Row(10,FcsRecordType.AiTask);task.Ints["enum"]=(int)TaskType.AutoLabouringMines;task.Ints["classification"]=(int)TaskPriority.NonUrgent;task.Ints["targeting"]=(int)TaskTargetType.Specific;task.Ints["ending"]=(int)TaskEndEvent.Nothing;
var package=Row(11,FcsRecordType.AiPackage);package.References["Leader AI Goals"]=[new(task.StringId,0,24,100)];
var worker=Row(12,FcsRecordType.Character);var team=Row(13,FcsRecordType.SquadTemplate);team.References["AI packages"]=[new(package.StringId,0,0,0)];team.References["faction"]=[new(faction.StringId,0,0,0)];team.References["leader"]=[new(worker.StringId,1,0,0)];
var noRole=Row(14,FcsRecordType.SquadTemplate);noRole.References["faction"]=[new(faction.StringId,0,0,0)];noRole.References["leader"]=[new(worker.StringId,1,0,0)];
var logisticsTask=Row(15,FcsRecordType.AiTask);logisticsTask.Ints["enum"]=38011;logisticsTask.Ints["classification"]=(int)TaskPriority.NonUrgent;logisticsTask.Ints["targeting"]=(int)TaskTargetType.Specific;logisticsTask.Ints["ending"]=(int)TaskEndEvent.Nothing;
var logisticsPackage=Row(16,FcsRecordType.AiPackage);logisticsPackage.References["Leader AI Goals"]=[new(logisticsTask.StringId,0,24,100)];
var logisticsActor=Row(17,FcsRecordType.Character);var logisticsTeam=Row(18,FcsRecordType.SquadTemplate);logisticsTeam.References["AI packages"]=[new(logisticsPackage.StringId,0,0,0)];logisticsTeam.References["faction"]=[new(faction.StringId,0,0,0)];logisticsTeam.References["leader"]=[new(logisticsActor.StringId,1,0,0)];
var productTask=Row(22,FcsRecordType.AiTask);productTask.Ints["enum"]=38021;productTask.Ints["classification"]=(int)TaskPriority.NonUrgent;productTask.Ints["targeting"]=(int)TaskTargetType.Specific;productTask.Ints["ending"]=(int)TaskEndEvent.Nothing;
var productPackage=Row(23,FcsRecordType.AiPackage);productPackage.References["Leader AI Goals"]=[new(productTask.StringId,0,24,100)];
var productActor=Row(24,FcsRecordType.Character);var productTeam=Row(25,FcsRecordType.SquadTemplate);productTeam.References["AI packages"]=[new(productPackage.StringId,0,0,0)];productTeam.References["faction"]=[new(faction.StringId,0,0,0)];productTeam.References["leader"]=[new(productActor.StringId,1,0,0)];
var house=Row(26,FcsRecordType.Building);var box=Row(27,FcsRecordType.Building);
var vendor=Row(28,FcsRecordType.VendorList);vendor.References["items"]=[new(product.StringId,100,0,0)];
var sellerActor=Row(29,FcsRecordType.Character);sellerActor.Bools["is trader"]=true;
var sellerTemplate=Row(30,FcsRecordType.SquadTemplate);sellerTemplate.Bools["is trader"]=true;sellerTemplate.Floats["vendors refresh time"]=48;sellerTemplate.References["vendors"]=[new(vendor.StringId,0,0,0)];sellerTemplate.References["faction"]=[new(faction.StringId,0,0,0)];sellerTemplate.References["leader"]=[new(sellerActor.StringId,1,0,0)];
var shoppingTask=Row(31,FcsRecordType.AiTask);shoppingTask.Ints["enum"]=(int)TaskType.Shopping;shoppingTask.Ints["classification"]=(int)TaskPriority.NonUrgent;shoppingTask.Ints["targeting"]=(int)TaskTargetType.Specific;shoppingTask.Ints["ending"]=(int)TaskEndEvent.Nothing;
var shoppingPackage=Row(32,FcsRecordType.AiPackage);shoppingPackage.References["Leader AI Goals"]=[new(shoppingTask.StringId,13,24,100)];
var buyerActor=Row(33,FcsRecordType.Character);buyerActor.References["shopping"]=[new(product.StringId,1,100,0)];
var buyerTemplate=Row(34,FcsRecordType.SquadTemplate);buyerTemplate.References["AI packages"]=[new(shoppingPackage.StringId,0,0,0)];buyerTemplate.References["faction"]=[new(faction.StringId,0,0,0)];buyerTemplate.References["leader"]=[new(buyerActor.StringId,1,0,0)];
var raceRecord=Row(35,FcsRecordType.Race);foreach(var r in new[]{worker,logisticsActor,productActor,sellerActor,buyerActor}){r.References["race"]=[new(raceRecord.StringId,0,0,0)];r.Ints["NPC class"]=(int)FundamentalType.Civilian;}
var mod=new FcsFile{FileType=FcsFileType.V16,NextId=36,Author="private synthetic QA",Description="two native workplaces, native authored row189, no production posts, raw products or storage seeded"};mod.Records.AddRange([raw,rawB,product,fn,fnB,refine,mine,mineB,refinery,faction,player,town,task,package,worker,team,noRole,logisticsTask,logisticsPackage,logisticsActor,logisticsTeam,productTask,productPackage,productActor,productTeam,house,box,vendor,sellerActor,sellerTemplate,shoppingTask,shoppingPackage,buyerActor,buyerTemplate,raceRecord]);
if(args.Length is not (1 or 3))throw new ArgumentException("Fresh FCS or existing FCS + cold archive + expected outcome");if(args.Length==1){if(File.Exists(args[0]))throw new ArgumentException("Fresh FCS only");FcsWriter.WriteFile(mod,args[0]);}else if(!File.Exists(args[0]))throw new ArgumentException("existing FCS required");var load=new LoadOrder();load.Entries.Add(new(M+".mod",args[0]));var db=GameDatabase.Load(load);
Run("cold-after-sale",true,true,true,true,false,false,11,10000);
bool Run(string label,bool enabled,bool secondRole,bool consumerRole,bool productEnabled,bool capacity,bool blocked,ulong seed,long buyerBudget)
{
    var aAt=new Vector3(200,200,100);var bAt=new Vector3(520,200,100);var targetAt=new Vector3(360,200,100);var zone=WorldLayout.ZoneOf(aAt.X,aAt.Z);
    TownBuilding Site(string name,FcsRecord record,Vector3 position)=>new(name,record.StringId,"private native workplace",position,0,false,false,[]){Zone=zone,Function=MachineData.From(db,db.Find(record.StringId)!)!.Function};
    var aSite=Site("fixture-source-A",mine,aAt);var bSite=Site("fixture-source-B",mineB,bAt);var targetSite=Site("fixture-consumer",refinery,targetAt);
    var shopAt=new Vector3(600,200,400);var key=BuildingKey.Of(zone,"fixture-shop-INGAME");
    var declaration=new TownFixture(key+"/0",box.StringId,false,shopAt,0){Function=TownBuildings.ShopFunction,StorageWidth=capacity?1:3,StorageHeight=capacity?1:3};
    var shopSite=new TownBuilding("fixture-shop-INGAME",house.StringId,"private real physical shop",shopAt,0,true,false,[]){Zone=zone,Fixtures=[declaration]};
    var data=PopulationData.Create(db,[new TownPlacement("synthetic-town",town.StringId,targetAt,null)],buildings:new Dictionary<string,List<TownBuilding>>{{"synthetic-town",[aSite,bSite,targetSite,shopSite]}});
    var race=RaceData.From(db.Find(raceRecord.StringId)!,db);
    int townIndex=data.Sites.Single(x=>x.InstanceId=="synthetic-town").Index,owner=data.FactionIndex(faction.StringId);
    var ground=new OpenGroundWalkability((_,z)=>blocked&&z>=300&&z<=320?-1000:200);if(args.Length==3){JournalCold.Mutate(data,db,ground,zone,owner,[aSite,bSite,targetSite],shopSite,declaration,seed,Path.GetFullPath(args[1]),Authority.DirectoryPath(args[0]),args[2]);return true;}using var paths=new PathService(ground,true);var movement=new MovementSystem(paths);var ai=new AiSystem(data,new AiSettings{ThinkEveryTicks=5,PackageEveryTicks=5});var production=new ProductionSystem(data,new ProductionSettings{UnloadedProduction=false});var obs=new Obs();var trade=new TradeSystem(data);var sales=new Sales();var journal=new EconomicJournal();
    const string own="private-generic-logistics";var role=(TaskType)38011;var walk=(TaskType)38012;
    var ext=new SimulationExtensions();ext.GoalTypes[role]=new(own,"private logistics");ext.TaskOwners[role]=own;ext.GoalTypes[walk]=new(own,"private walk");ext.TaskOwners[walk]=own;ai.Extensions=ext;
    var discovery=new Discovery(db,data,production,ext,ai,role,logisticsTask.StringId,own);
    var host=new Chain(db,data,data.Items,ext,role,walk,logisticsTask.StringId,own,production,ai,(ITaskHandler)movement,ground,discovery,2){Enabled=enabled};
    var productRole=(TaskType)38021;var productWalk=(TaskType)38022;
    ext.GoalTypes[productRole]=new(own,"private product logistics");ext.TaskOwners[productRole]=own;ext.GoalTypes[productWalk]=new(own,"private product walk");ext.TaskOwners[productWalk]=own;
    var productDiscovery=new Discovery(db,data,production,ext,ai,productRole,productTask.StringId,own);
    var shopHost=new ShopChain(db,data,data.Items,ext,productRole,productWalk,productTask.StringId,own,production,ai,(ITaskHandler)movement,ground,productDiscovery){Enabled=productEnabled};
    var shopSys=new SystemFactory(own,"private actual product logistics",SystemAnchor.End,_=>shopHost);typeof(SimulationExtensions).GetMethod("Made",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[shopHost,shopSys]);
    var sys=new SystemFactory(own,"private actual generic logistics",SystemAnchor.End,_=>host);typeof(SimulationExtensions).GetMethod("Made",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[host,sys]);
    using var w=new World(new WorldSettings{StartHours=12,Seed=seed,PublishSnapshots=false},ground,[movement,ai,production,trade,new DialogueSystem(data),obs,sales,journal,host,shopHost]);w.Player.Faction=data.PlayerFaction;w.Player.Money=10000;w.ActiveZones=[zone];w.LoadedZones=[zone];w.RequestedZones=[zone];w.Fixtures.RegisterSite(w,data,townIndex);
    var a=production.TownWork(w,aSite,owner)!;var b=production.TownWork(w,bSite,owner)!;var target=production.TownWork(w,targetSite,owner)!;
    (CharacterId Id,CharacterCold Cold,Squad Team) Actor(int squadId,bool enabledRole,Vector3 start,TownBuilding? assigned,bool carrier=false)
    {
        var squad=new Squad{Id=squadId,TemplateId=(carrier?logisticsTeam:enabledRole?team:noRole).StringId,Faction=owner,Town=townIndex,Money=100,AssignedWork=assigned?.Key};
        var stats=new CharacterStats();stats[StatsEnumerated.Labouring]=100;
        var c=new CharacterCold{Race=race,Medical=MedicalState.Create(race,50),RecordId=(carrier?logisticsActor:worker).StringId,Faction=owner,SquadId=squadId,NpcClass=FundamentalType.Civilian,Inventory=new Inventory(),Stats=stats};
        var id=w.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=start,MaxSpeed=30,WalkSpeed=15},c,w.Tick);squad.Members.Add(id);squad.Leader=id;w.Squads.Add(squad);return (id,c,squad);
    }
    var minerA=Actor(7,true,new Vector3(100,200,100),aSite);
    // Separate authored start: the second worker has naturally longer native walk before producing.
    var minerB=Actor(8,secondRole,new Vector3(1050,200,100),bSite);
    var processor=Actor(9,consumerRole,new Vector3(440,200,160),targetSite);
    var carrier=Actor(10,true,new Vector3(100,200,160),null,true);
    var counter=w.Fixtures.Find(declaration.Id)??throw new Exception("native shop fixture missing");var grid=counter.Contents??throw new Exception("native grid missing");
    (CharacterId Id,CharacterCold Cold,Squad Team) Person(int squadId,FcsRecord tmpl,FcsRecord rec,Vector3 position,long money,TownBuilding? home=null)
    {
        var squad=new Squad{Id=squadId,TemplateId=tmpl.StringId,Faction=owner,Town=townIndex,Money=money,HomeBuilding=home};var c=new CharacterCold{Race=race,Stats=new CharacterStats(),Medical=MedicalState.Create(race,50),RecordId=rec.StringId,Faction=owner,SquadId=squadId,NpcClass=FundamentalType.Civilian,Inventory=new Inventory()};
        var id=w.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=position,MaxSpeed=30,WalkSpeed=15},c,w.Tick);squad.Members.Add(id);squad.Leader=id;w.Squads.Add(squad);return (id,c,squad);
    }
    var finishedCarrier=Person(11,productTeam,productActor,new Vector3(360,200,220),100);
    var seller=Person(12,sellerTemplate,sellerActor,shopAt+new Vector3(0,0,25),10000,shopSite);
    seller.Team.Shop=Shop.ForBuilding(shopSite,new Trader(townIndex,owner))??throw new Exception("actual native shop missing");seller.Team.Shop.NextRestockTick=long.MaxValue;seller.Team.Shop.Fills=1;
    var buyer=Person(13,buyerTemplate,buyerActor,shopAt+new Vector3(100,0,25),buyerBudget);
    var actors=new[]{minerA,minerB,processor,carrier,finishedCarrier,seller,buyer};var stable=actors.Select(x=>w.LastingIds.GetOrGive(x.Id)).ToArray();if(stable.Any(x=>x.IsNone))throw new Exception("native ids absent");journal.Bind(w,[a,b,target],stable,actors.Select(x=>x.Cold).ToArray(),grid,declaration.Id,owner);long playerBefore=w.Player.Money;
    if(grid.Items.Count!=0||seller.Team.Shop.Stock.Items.Count!=0)throw new Exception("nonvirgin shop");
    if(actors.Any(p=>p.Cold.Ai!=null||p.Team.Ai!=null||p.Cold.Inventory!.Items.Count!=0)||a.Output!.Count!=0||b.Output!.Count!=0||target.Output!.Count!=0||target.Inputs.Any(i=>i.Count!=0||i.Level!=0))throw new Exception("fixture not virgin");

    var sources=new[]{a,b};var miners=new[]{minerA,minerB};var sites=new[]{aSite,bSite};int[] previousSource=[0,0],previousCarrier=[0,0],previousInput=[0,0],edges=[0,0],picks=[0,0],puts=[0,0];float[] previousProgress=[0,0];var tokens=new ItemInstance?[2];
    long[] post=[-1,-1,-1],op=[-1,-1,-1];int[] moves=[0,0,0];var workerActors=new[]{minerA,minerB,processor};var workerSites=new[]{aSite,bSite,targetSite};var workerMachines=new[]{a,b,target};var last=workerActors.Select(p=>w.Characters.Next[p.Id.Slot].Position).ToArray();
    int finishedEdges=0,previousProduct=0,prevShop=0,prevFinishedBag=0,finishedPicks=0,finishedDeposits=0;float previousProductProgress=0;ItemInstance? productToken=null;string? variant=null;
    int shoppingFrames=0,buyerWalking=0;bool sawTimer=false;var buyerLast=w.Characters.Next[buyer.Id.Slot].Position;
    sales.Read=()=>new Sales.Cut(grid.All().Where(x=>x.Record==product.StringId).Sum(x=>x.Quantity),buyer.Cold.Inventory!.All().Where(x=>x.Record==product.StringId).Sum(x=>x.Quantity),buyer.Team.Money,seller.Team.Money,Sales.StoreContact(w,in w.Characters.Next[buyer.Id.Slot],declaration.Id),buyer.Cold.Ai?.Goal?.Task.Id,buyer.Cold.Ai is {Behaviour:AiBehaviour.Shop,ShopAt:{} at,ShopCounter:{} c}&&ReferenceEquals(at,shopSite)&&c==declaration.Id,buyer.Cold.Ai?.NextBuyTick??0,!buyer.Cold.IsPlayer&&buyer.Cold.RecordId==buyerActor.StringId&&buyer.Cold.Faction==owner&&buyer.Cold.Jobs.Count==0&&buyer.Cold.OrderQueue.Count==0,w.Characters.Next[buyer.Id.Slot].Position);
    for(int t=0;t<6500;t++)
    {
        w.RunTick(false,false);if(host.Fault!=null||shopHost.Fault!=null)throw new Exception(host.Fault??shopHost.Fault);
        for(int i=0;i<workerActors.Length;i++)
        {
            var p=workerActors[i];var mind=p.Cold.Ai;var position=w.Characters.Next[p.Id.Slot].Position;
            if(Vector3.Distance(position,last[i])>.001f)moves[i]++;last[i]=position;
            if(post[i]<0&&mind?.WorkPost?.Key==workerSites[i].Key){post[i]=w.Tick;Console.WriteLine($"NATIVE_POST {label} t={w.Tick} actor={p.Id} site={workerSites[i].Key} goal={mind.Goal?.Task.Type}");}
            if(op[i]<0&&mind?.WorkOperate?.Key==workerSites[i].Key&&p.Cold.Operating&&workerMachines[i].Operators==1){op[i]=w.Tick;Console.WriteLine($"NATIVE_OPERATE {label} t={w.Tick} actor={p.Id} site={workerSites[i].Key} at={position}");}
        }
        for(int i=0;i<2;i++)
        {
            var source=sources[i];string sku=source.Output!.Recipe.Item;int outCount=source.Output.Count,cargo=carrier.Cold.Inventory!.All().Where(x=>x.Record==sku).Sum(x=>x.Quantity);var input=target.Inputs.Single(x=>x.Recipe.Item==sku);
            float used=obs.Events.Where(e=>e.Kind==ItemUseKind.MachineInput&&e.Site==target.Site&&e.Record==sku).Sum(e=>e.Amount);
            if(outCount>previousSource[i])
            {
                if(outCount!=1||previousSource[i]!=0||previousProgress[i]<=0||miners[i].Cold is not {Operating:true,Ai:{Behaviour:AiBehaviour.Work} mm}||mm.Goal?.Task.Type!=TaskType.AutoLabouringMines||mm.WorkOperate?.Key!=sites[i].Key||source.Operators!=1)throw new Exception("unproven autonomous raw production");
                edges[i]++;journal.Production(w,source,miners[i].Id,stable[i],sku,previousSource[i],previousProgress[i],edges[i]);

                Console.WriteLine($"NATIVE_RAW_EDGE {label} t={w.Tick} sku={sku} actor={miners[i].Id} progress={previousProgress[i]:R} source=0->1 lifetimeProduced={edges[i]}");
            }
            if(cargo>previousCarrier[i])
            {
                if(cargo!=1||previousCarrier[i]!=0||previousSource[i]!=1||outCount!=0||carrier.Cold.Inventory.All().SingleOrDefault(x=>x.Record==sku) is not {} token||!ReferenceEquals(token,host.Token))throw new Exception("unproven actual pickup");
                tokens[i]=token;picks[i]++;journal.Pickup(w,source,carrier.Id,stable[3],token,previousSource[i],previousCarrier[i],target.Site,Variant(token));
            }
            if(cargo<previousCarrier[i])
            {
                if(cargo!=0||previousCarrier[i]!=1||tokens[i] is null||tokens[i]!.Quantity!=0||input.Count!=previousInput[i]+1)throw new Exception("unproven actual physical native fill");
                puts[i]++;journal.DepositInput(w,source,target,carrier.Id,stable[3],tokens[i]!,previousInput[i]);
            }
            if(outCount+cargo+input.Count+used!=edges[i])throw new Exception("raw conservation");
            previousSource[i]=outCount;previousCarrier[i]=cargo;previousInput[i]=input.Count;previousProgress[i]=source.Output.Progress;
        }
        journal.CommitUses(w,target,processor.Id,stable[2]);
        if(workerActors.Any(p=>p.Cold.Inventory!.Items.Count!=0)||carrier.Cold.Inventory!.All().Any(i=>i.Record!=raw.StringId&&i.Record!=rawB.StringId)||finishedCarrier.Cold.Inventory!.All().Any(i=>i.Record!=product.StringId)||buyer.Cold.Inventory!.All().Any(i=>i.Record!=product.StringId)||seller.Cold.Inventory!.Items.Count!=0)throw new Exception("unexpected native worker cargo");
        int productCount=target.Output.Count;
        if(productCount>previousProduct)
        {
            if(productCount!=1||previousProduct!=0||previousProductProgress<=0||puts.Any(n=>n!=1)||obs.Events.Count(e=>e.Site==target.Site&&e.Kind==ItemUseKind.MachineInput)!=2||processor.Cold is not {Operating:true,Ai:{Behaviour:AiBehaviour.Work} pm}||pm.Goal?.Task.Type!=TaskType.AutoLabouringMines||pm.WorkOperate?.Key!=targetSite.Key||target.Operators!=1)throw new Exception("unproven downstream output");
            finishedEdges++;journal.Production(w,target,processor.Id,stable[2],product.StringId,previousProduct,previousProductProgress,finishedEdges);Console.WriteLine($"NATIVE_AUTONOMOUS_DOWNSTREAM t={w.Tick} beforeTick={w.Tick-1} actor={processor.Id} post={pm.WorkOperate.Key} priorProgress={previousProductProgress:R} output=1 use=2 residual={string.Join(",",target.Inputs.Select(x=>x.Count+x.Level))}");
        }
        int finishedBag=finishedCarrier.Cold.Inventory!.All().Where(i=>i.Record==product.StringId).Sum(i=>i.Quantity),shopCount=grid.All().Where(i=>i.Record==product.StringId).Sum(i=>i.Quantity),sold=sales.Events.Sum(e=>e.Units);
        if(finishedBag>prevFinishedBag){if(finishedBag!=1||prevFinishedBag!=0||previousProduct!=1||productCount!=0||finishedCarrier.Cold.Inventory.Items.SingleOrDefault() is not {} token||!ReferenceEquals(token,shopHost.Token))throw new Exception("unproven finished product pickup");productToken=token;variant=Variant(token);finishedPicks++;journal.Pickup(w,target,finishedCarrier.Id,stable[4],token,previousProduct,prevFinishedBag,declaration.Id,variant);}
        if(finishedBag<prevFinishedBag){if(finishedBag!=0||prevFinishedBag!=1||shopCount!=prevShop+1||grid.Items.SingleOrDefault() is not {} lot||!ReferenceEquals(lot,productToken)||Variant(lot)!=variant||!ReferenceEquals(lot,shopHost.DepositedToken))throw new Exception("unproven same-object shop deposit");finishedDeposits++;journal.DepositStore(w,target,finishedCarrier.Id,stable[4],lot,prevShop);}
        if(productCount+finishedBag+shopCount+sold!=finishedEdges||grid.Items.Any(i=>i.Record!=product.StringId)||seller.Team.Shop?.Fills!=1||seller.Team.Shop.NextRestockTick!=long.MaxValue||seller.Team.Money!=10000+sales.Events.Sum(e=>e.Price)||buyer.Team.Money!=buyerBudget-sales.Events.Sum(e=>e.Price)||w.Player.Money!=playerBefore||buyer.Cold.Inventory!.All().Sum(i=>i.Quantity)!=sales.Events.Count(e=>e.Delivered)||actors.Take(5).Any(p=>p.Team.Money!=100))throw new Exception("physical finished stock or purse conservation");
        var bm=buyer.Cold.Ai;var br=w.Characters.Next[buyer.Id.Slot];if(bm?.Goal?.Task.Type==TaskType.Shopping&&bm.Behaviour==AiBehaviour.Shop){shoppingFrames++;if(Vector3.Distance(buyerLast,br.Position)>.001f)buyerWalking++;if(bm.NextBuyTick>0&&ReferenceEquals(bm.ShopAt,shopSite)&&bm.ShopCounter==declaration.Id)sawTimer=true;}buyerLast=br.Position;
        previousProduct=productCount;previousProductProgress=target.Output.Progress;prevFinishedBag=finishedBag;prevShop=shopCount;if(sales.Events.Count>0)break;
    }
    bool firstDelivered=enabled;bool secondDelivered=enabled&&secondRole;bool finished=secondDelivered&&consumerRole;bool deposited=finished&&productEnabled&&!capacity&&!blocked;bool bought=deposited&&buyerBudget>0;
    Console.WriteLine($"RESULT {label} t={w.Tick} edges={string.Join(",",edges)} pick={string.Join(",",picks)} put={string.Join(",",puts)} post={string.Join(",",post)} op={string.Join(",",op)} moves={string.Join(",",moves)} source={a.Output.Count},{b.Output.Count} input={string.Join(",",target.Inputs.Select(x=>x.Count+x.Level))} product={target.Output.Count} rawHost={host.Report} productHost={shopHost.Report} replenished={host.NativeReplenished} shop={grid.Items.Count} paid={sales.Events.Count}");
    if(edges[0]!=(firstDelivered?2:1)||edges[1]!=(secondRole?(secondDelivered?2:1):0)||picks[0]!=(firstDelivered?1:0)||picks[1]!=(secondDelivered?1:0)||puts[0]!=picks[0]||puts[1]!=picks[1]||finishedEdges!=(finished?1:0)||host.Starts!=puts.Sum()||host.NativeStarts!=2*puts.Sum()||host.Deposited!=puts.Sum()||host.Ends!=puts.Sum()||host.NativeReplenished!=puts.Sum()||target.Output.Count!=(finished&&!deposited?1:0)||target.Inputs.Any(x=>x.Count+x.Level>.002f)&&finished||!finished&&obs.Events.Count!=0||actors.Any(p=>p.Cold.IsPlayer||p.Cold.Jobs.Count!=0||p.Cold.OrderQueue.Count!=0)||finished&&(post[2]<=host.Receipts.Last().Tick||op[2]<=post[2]||moves[2]<5)||finishedPicks!=(deposited?1:0)||finishedDeposits!=(deposited?1:0)||shopHost.Starts!=(deposited?1:0)||shopHost.Issues!=(deposited?2:0)||shopHost.Ends!=(deposited?1:0)||shopHost.NativeStarts!=(deposited?2:0)||sales.Events.Count!=(bought?1:0)||grid.Items.Count!=(deposited&&!bought?1:0))throw new Exception("unexpected native market chain results "+label);
    if(!bought){if(deposited&&buyerBudget==0&&(!sawTimer||shoppingFrames==0||buyer.Cold.Ai?.Shopping.Pending(ShoppingList.DayOf(w.GameHours),w.Hour,townIndex)==true))throw new Exception("broke native buyer did not visit/exhaust native shopping list");if(capacity&&(grid.Width!=1||grid.Height!=1||grid.Items.Count!=0))throw new Exception("capacity fixture mismatch");Console.WriteLine($"PASS {label} actual stock/price retained nativeShopFrames={shoppingFrames} walked={buyerWalking} timer={sawTimer}");return false;}
    var sale=sales.Events.Single();var callback=sales.Cuts.Single();var actualBuyer=buyer.Cold.Inventory!.All().Where(i=>i.Record==product.StringId).ToArray();
    if(sale.Kind!=TradeSaleKind.Shopping||sale.Units!=1||sale.Price<=0||sale.Record!=product.StringId||sale.Site!=declaration.Id||sale.Buyer.Character!=buyer.Id||sale.Buyer.Squad!=buyer.Team.Id||sale.Buyer.Faction!=owner||!sale.Seller.Character.IsNone||sale.Seller.Squad!=seller.Team.Id||sale.Seller.Faction!=owner||!callback.Contact||!callback.NativeNpc||!callback.NativeShop||callback.Goal!=shoppingTask.StringId||callback.NextBuyTick<=0||callback.NextBuyTick>sale.Tick||callback.Grid!=0||callback.Bag!=(sale.Delivered?1:0)||callback.BuyerMoney!=buyerBudget-sale.Price||callback.SellerMoney!=10000+sale.Price||w.Tick!=sale.Tick+1||!sawTimer||shoppingFrames==0||buyerWalking<5||actualBuyer.Length!=(sale.Delivered?1:0)||sale.Delivered&&(actualBuyer[0].Quantity!=1||ReferenceEquals(actualBuyer[0],productToken)||Variant(actualBuyer[0])!=variant))throw new Exception("native shopping callback mismatch");
    journal.CommitPayment(w,productToken!,sale,callback.Grid,callback.Bag,buyer.Team.Money,seller.Team.Money,buyerBudget,10000,stable[6],stable[5]);
    for(int i=0;i<120;i++)w.RunTick(false,false);
    if(sales.Events.Count!=1||grid.Items.Count!=0||target.Output.Count!=0||a.Output.Count!=1||b.Output.Count!=1||host.Deposited!=2||shopHost.Deposited!=1||obs.Events.Count!=2||buyer.Team.Money!=buyerBudget-sale.Price||seller.Team.Money!=10000+sale.Price||buyer.Cold.Inventory.All().Count(i=>i.Record==product.StringId)!=(sale.Delivered?1:0))throw new Exception("duplicate after native paid output");
    Console.WriteLine($"NATIVE_NPC_PAID seed={seed} t={sale.Tick} buyer={buyer.Id} store={sale.Site} cost={sale.Price} buyer={buyerBudget}->{buyer.Team.Money} seller=10000->{seller.Team.Money} callbackGrid={callback.Grid} delivered={sale.Delivered} buyerWalk={buyerWalking} exactVariantIfKept={sale.Delivered}");
    JournalCold.Run(w,data,db,ground,zone,owner,[aSite,bSite,targetSite],shopSite,declaration,actors.Select(x=>(x.Id,x.Cold,x.Team)).ToArray(),stable,[a,b,target],grid,Path.GetFullPath(args[0])+".native-save",journal);
    Console.WriteLine("PASS "+label);return sale.Delivered;
}
static string Variant(ItemInstance i)=>JsonSerializer.Serialize(new{i.Record,i.Type,i.ItemFunction,i.Level,Quality=BitConverter.SingleToInt32Bits(i.Quality),Charge=BitConverter.SingleToInt32Bits(i.Charges),MaxCharge=BitConverter.SingleToInt32Bits(i.MaxCharges),i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Mark,i.Death,i.Unique,i.IsLocked,i.Width,i.Height,i.StackLimit,Container=i.Contents is not null});
sealed class Obs:ITickSystem,IItemUseObserver
{
    public List<ItemUsed> Events {get;}=[];
    public void ItemUsedUp(World w,in ItemUsed e)=>Events.Add(e);
}
sealed class Sales:ITickSystem,ITradeObserver
{
    public delegate bool AtStore(World w,in CharacterHot row,string id);
    public static readonly AtStore StoreContact=typeof(TownDutySystem).GetMethod("AtStore",BindingFlags.Static|BindingFlags.NonPublic)!.CreateDelegate<AtStore>();
    public sealed record Cut(int Grid,int Bag,long BuyerMoney,long SellerMoney,bool Contact,string? Goal,bool NativeShop,long NextBuyTick,bool NativeNpc,Vector3 Position);
    public Func<Cut>? Read;public List<TradeSale> Events{get;}=[];public List<Cut> Cuts{get;}=[];
    public void Traded(World w,in TradeSale sale){Events.Add(sale);if(Read is {} read)Cuts.Add(read());}
}
