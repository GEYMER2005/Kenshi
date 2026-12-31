using System.Numerics;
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
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;
const string Mod="SyntheticCityBudget052";
string Id(int id)=>$"{id}-{Mod}.mod";
FcsRecord Row(int n,FcsRecordType type)=>new(){Id=n,StringId=Id(n),Name=$"private synthetic market {n}",RecordType=type};

FcsRecord Commodity(int id,int function){var row=Row(id,FcsRecordType.Item);row.Ints["value"]=100;row.Floats["charges"]=60;row.Ints["item function"]=function;row.Ints["inventory footprint width"]=1;row.Ints["inventory footprint height"]=1;row.Ints["stackable"]=1;row.Bools["trade item"]=true;return row;}
var item=Commodity(1,0);var food=Commodity(15,3);var kit=Commodity(16,1);
var ownerRecord=Row(2,FcsRecordType.Faction);var player=Row(3,FcsRecordType.Faction);player.StringId=FactionData.PlayerId;var town=Row(4,FcsRecordType.Town);town.Ints["type"]=(int)TownType.Village;town.Floats["town radius mult"]=.3f;town.References["faction"]=[new(ownerRecord.StringId,0,0,0)];
var vendor=Row(5,FcsRecordType.VendorList);var raceRecord=Row(6,FcsRecordType.Race);var keeper=Row(7,FcsRecordType.Character);keeper.Bools["is trader"]=true;keeper.References["race"]=[new(raceRecord.StringId,0,0,0)];var sellerTemplate=Row(8,FcsRecordType.SquadTemplate);sellerTemplate.Bools["is trader"]=true;sellerTemplate.References["vendors"]=[new(vendor.StringId,0,0,0)];
var house=Row(9,FcsRecordType.Building);var box=Row(10,FcsRecordType.Building);var storeFn=Row(11,FcsRecordType.BuildingFunctionality);storeFn.Ints["function"]=MachineData.GeneralStorageFunction;var storeRecord=Row(12,FcsRecordType.Building);storeRecord.Bools["has inventory"]=true;storeRecord.Ints["storage size width"]=3;storeRecord.Ints["storage size height"]=3;storeRecord.References["functionality"]=[new(storeFn.StringId,0,0,0)];
var shopperRole=Row(13,FcsRecordType.AiTask);shopperRole.Ints["enum"]=(int)TaskType.Shopping;shopperRole.Ints["classification"]=(int)TaskPriority.NonUrgent;shopperRole.Ints["targeting"]=(int)TaskTargetType.Specific;shopperRole.Ints["ending"]=(int)TaskEndEvent.Nothing;
var shopper=Row(14,FcsRecordType.Character);shopper.References["shopping"]=[new(item.StringId,1,100,0),new(kit.StringId,1,100,0),new(food.StringId,1,100,0)];shopper.References["race"]=[new(raceRecord.StringId,0,0,0)];

var part=Row(17,FcsRecordType.LocationalDamage);part.Ints["body part type"]=2;raceRecord.References["combat anatomy"]=[new(part.StringId,100,100,0)];
var pack=Row(20,FcsRecordType.AiPackage);pack.References["Leader AI Goals"]=[new(shopperRole.StringId,13,14,100)];var template=Row(21,FcsRecordType.SquadTemplate);template.References["AI packages"]=[new(pack.StringId,0,0,0)];
var mod=new FcsFile{FileType=FcsFileType.V16,NextId=40,Author="private synthetic fixture"};mod.Records.AddRange([item,food,kit,ownerRecord,player,town,vendor,raceRecord,keeper,sellerTemplate,house,box,storeFn,storeRecord,shopperRole,shopper,pack,template,part]);
if(args.Length!=2||File.Exists(args[0]))throw new ArgumentException("Fresh output path and enabled/disabled mode");FcsWriter.WriteFile(mod,args[0]);var load=new LoadOrder();load.Entries.Add(new(Mod+".mod",args[0]));var db=GameDatabase.Load(load);
var type=typeof(NpcTrade).Assembly.GetType("Meitou.Simulation.Trading.CityBudgetQa");bool enabled=args[1]=="enabled";int checks=0;
void Test(string msg,bool condition){if(!condition)throw new Exception(msg);checks++;Console.WriteLine("PASS "+msg);}
Test("QA seam presence exactly matches requested mode",enabled==(type!=null));
void Run(string name,bool enroll,bool hungry,bool missingFood,int units,string[] expected,bool injured=false){
var v=new Vector3(200,200,100);var zone=WorldLayout.ZoneOf(v.X,v.Z);var key=BuildingKey.Of(zone,"synthetic-shop-INGAME");
var f=new TownFixture(key+"/0",box.StringId,false,v,0){Function=TownBuildings.ShopFunction,StorageWidth=3,StorageHeight=3};
var home=new TownBuilding("synthetic-shop-INGAME",house.StringId,"private physical shop",v,0,true,false,[]){Zone=zone,Fixtures=[f]};
var depot=new TownBuilding("synthetic-depot",storeRecord.StringId,"private physical depot",v+new Vector3(30,0,0),0,false,false,[]){Zone=zone};
var data=PopulationData.Create(db,[new TownPlacement("town",town.StringId,v,null)],buildings:new Dictionary<string,List<TownBuilding>>{{"town",new(){home,depot}}});int owner=data.FactionIndex(ownerRecord.StringId);var race=RaceData.From(db.Find(raceRecord.StringId)!,db);var ground=new OpenGroundWalkability((_,_)=>200);using var paths=new PathService(ground,true);var movement=new MovementSystem(paths);var ai=new AiSystem(data,new AiSettings{ThinkEveryTicks=5,PackageEveryTicks=60});var prod=new ProductionSystem(db,data.Bodies.Constants,data.BodyOptions,data.Items,null,new ProductionSettings{UnloadedProduction=false});var trade=new TradeSystem(data);var sales=new Sales();using var w=new World(new WorldSettings{StartHours=12,Seed=9,PublishSnapshots=false},ground,[movement,ai,prod,trade,new DialogueSystem(data),new FeedSystem(data.Items),sales]);w.Player.Faction=data.PlayerFaction;w.Player.Money=5000;w.ActiveZones=[zone];w.LoadedZones=[zone];w.RequestedZones=[zone];
(Squad Team,CharacterId Id,CharacterCold Cold) Spawn(int index,string tpl,string record,Vector3 position,long money){var team=new Squad{Id=index,TemplateId=tpl,Faction=owner,Town=0,Money=money};var c=new CharacterCold{RecordId=record,Race=race,Stats=new CharacterStats(),Medical=MedicalState.Create(race,50),Faction=owner,NpcClass=FundamentalType.Civilian,SquadId=index,Inventory=new Inventory()};var id=w.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=position,MaxSpeed=30,WalkSpeed=15},c,w.Tick);team.Members.Add(id);team.Leader=id;w.Squads.Add(team);if(w.LastingIds.GetOrGive(id).IsNone)throw new Exception("native lasting ID missing");return(team,id,c);}
w.Fixtures.RegisterSite(w,data,0);var counter=w.Fixtures.Find(f.Id)!;var grid=counter.Contents!;var source=prod.TownWork(w,depot,owner)!.Storage!;
var seller=Spawn(10,sellerTemplate.StringId,keeper.StringId,v+new Vector3(0,0,25),1000);seller.Team.HomeBuilding=home;seller.Team.Shop=Shop.ForBuilding(home,new Trader(0,owner));seller.Team.Shop!.NextRestockTick=long.MaxValue;seller.Team.Shop.Fills=1;
var buyer=Spawn(20,template.StringId,shopper.StringId,v+new Vector3(100,0,25),0);buyer.Cold.Medical!.Hunger=hungry?1f:3f; if(injured){var limb=buyer.Cold.Medical.Parts.Single();limb.Flesh=limb.MaxHp*0.4f;Test(name+" native body has treatment need",buyer.Cold.Medical.NeedsAid(race,false));}
var records=missingFood?new[]{item,kit}:new[]{item,kit,food};var initial=records.Select(r=>data.Items.Create(r.StringId)!).ToArray();var market=trade.Market(w);long price=market.StackPrice(initial[0],false,Trader.None,owner);
foreach(var it in initial){Test(name+" native positive equal quote "+it.Record,market.StackPrice(it,false,Trader.None,owner)==price&&price>0);if(!source.Add(it))throw new Exception("source add");}
buyer.Team.Money=price*units;long total=buyer.Team.Money+seller.Team.Money;
for(int j=0;j<initial.Length;j++){var it=initial[j];var tok=new InventoryItemToken(Array.IndexOf(source.All().ToArray(),it),it.Record,it.Section,it.X,it.Y,it.Quantity,it.Quality){Tags=it.Tags};Test(name+" extant physical transfer "+it.Record,InventoryCommands.Transfer(source,tok,grid,"main",j,0)&&grid.Items.Contains(it));}
Test(name+" source empty shop exact initial stock",source.Items.Count==0&&grid.Items.Count==initial.Length&&w.Player.Money==5000);
if(enroll){var method=type!.GetMethod("Enroll")!;var parameters=new object[]{w,data,buyer.Id,buyer.Team,seller.Team,data.Sites[0],home,counter};Test(name+" validated exact enrollment",(bool)method.Invoke(null,parameters)!);Test(name+" duplicate reserve rejected",!(bool)method.Invoke(null,parameters)!);}
bool attempted=false;for(int n=0;n<15000;n++){w.RunTick(false,false);attempted|=buyer.Cold.Ai is {NextBuyTick:>0};if(w.Player.Money!=5000||buyer.Team.Money+seller.Team.Money!=total)throw new Exception("purse invariant");foreach(var it in initial)if(grid.Items.Count(i=>i.Record==it.Record)+sales.Rows.Count(r=>r.Record==it.Record)!=1)throw new Exception("physical stock conservation");if(w.Hour>=14.9)break;}
Console.WriteLine($"NATIVE_BUDGET {name} quote={price} purse={buyer.Team.Money} seller={seller.Team.Money} shelf={string.Join(',',grid.Items.Select(i=>i.Record))} sales={string.Join(',',sales.Rows.Select(r=>r.Record))} retained={string.Join(',',sales.Rows.Select(r=>r.Delivered))} hunger={buyer.Cold.Medical.Hunger} fed={buyer.Cold.Medical.Fed}");
Test(name+" native shopping attempted",attempted||sales.Rows.Count>0);
Test(name+" native sales exact order",sales.Rows.Select(r=>r.Record).SequenceEqual(expected));
Test(name+" native receipts exact actor seller paid and purse",sales.Rows.All(r=>r.Kind==TradeSaleKind.Shopping&&r.Buyer.Character==buyer.Id&&r.Seller.Squad==seller.Team.Id&&r.Price==price)&&buyer.Team.Money==price*(units-expected.Length)&&seller.Team.Money==1000+price*expected.Length);
if(enroll){var m=(int[])type!.GetMethod("Metrics")!.Invoke(null,[w])!;Console.WriteLine($"NATIVE_BUDGET_METRICS {name} deferred={m[0]} unpriced={m[1]} passed={m[2]}");if(hungry&&units<=1&&!missingFood)Test(name+" policy ran and deferred construction",m[0]>0);}
}
Run("vanilla-control",false,true,false,1,[item.StringId]);
if(enabled){
Run("hungry-limited",true,true,false,1,[food.StringId]);
Run("hungry-empty-purse",true,true,false,0,[]);
Run("hungry-no-food",true,true,true,1,[]);
Run("not-hungry",true,false,false,1,[item.StringId]);
Run("injured-limited",true,false,false,1,[kit.StringId],true);
Run("hungry-injured-limited",true,true,false,1,[food.StringId],true);
Run("hungry-rich",true,true,false,3,[item.StringId,kit.StringId,food.StringId]);
}
Console.WriteLine($"PASS {checks} exact native city budget assertions");
sealed class Sales:ITickSystem,ITradeObserver{public List<TradeSale> Rows{get;}=[];public void Traded(World w,in TradeSale sale)=>Rows.Add(sale);}
