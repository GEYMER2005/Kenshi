using System;
using System.Linq;
using System.Numerics;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

const int Own=2;
const string Product="1-smoke", Wrong="2-smoke";
static FcsRecord Record(string id,FcsRecordType type)=>new(){StringId=id,Flags=0x10,Name=id,RecordType=type};
var outputItem=Record(Product,FcsRecordType.Item);outputItem.Ints["stackable"]=1;
var wrongItem=Record(Wrong,FcsRecordType.Item);
var function=Record("3-smoke",FcsRecordType.BuildingFunctionality);
function.Ints["function"]=MachineData.MineFunction;
function.Ints["max operators"]=0;
function.Floats["production mult"]=0.05f;
function.References["produces"]=[new FcsReference(Product,1,0,0)];
var producer=Record("4-smoke",FcsRecordType.Building);
producer.References["functionality"]=[new FcsReference(function.StringId,0,0,0)];
var storageFunction=Record("8-smoke",FcsRecordType.BuildingFunctionality);
storageFunction.Ints["function"]=MachineData.ResourceStorageFunction;
FcsRecord Depot(string id,string accepted){
    var r=Record(id,FcsRecordType.Building);
    r.Bools["has inventory"]=true;
    r.References["functionality"]=[new FcsReference(storageFunction.StringId,0,0,0)];
    r.Ints["storage size width"]=4;r.Ints["storage size height"]=4;
    r.References["limit inventory"]=[new FcsReference(accepted,0,0,0)];
    return r;
}
var allowed=Depot("5-smoke",Product);var rejected=Depot("6-smoke",Wrong);
var db=new GameDatabase();var data=new FcsFile();
data.Records.AddRange([outputItem,wrongItem,function,producer,storageFunction,allowed,rejected]);db.Apply(data,"workshop-smoke.mod");
var constants=GameConstants.Default;
var items=new ItemFactory(db,constants);
var walk=new OpenGroundWalkability((_,_)=>10);
var production=new ProductionSystem(db,constants,BodyOptions.Default,items,null);
using var world=new World(new WorldSettings{Seed=73,Threads=1,PublishSnapshots=false},walk,
    [new PlayerSystem(),production]);
world.Player.Faction=Own;
string Build(FcsRecord record,int offset){
    var p=new Vector3(1000+offset,10,2000);
    var id=world.Buildings.NewId(WorldLayout.ZoneOf(p.X,p.Z));
    world.Buildings.Add(new BuildSite{Id=id,Record=record.StringId,Position=p,Owner=Own,Town=1,Materials=[],Complete=true});
    return id;
}
var source=Build(producer,0);var target=Build(allowed,8);var wrongTarget=Build(rejected,16);
var bag=new Inventory();
var race=new RaceData{StringId="7-smoke",Name="Test"};
var cold=new CharacterCold{Name="Test carrier",Race=race,Stats=new CharacterStats(),Medical=MedicalState.Create(race,50),Inventory=bag,IsPlayer=true,Faction=Own};
var squad=new Squad{Id=world.Squads.NextId(),TemplateId="smoke",Faction=Own};
world.Squads.Add(squad);cold.SquadId=squad.Id;
var actor=world.Characters.Spawn(new CharacterHot{Position=new(1000,10,2008),MaxSpeed=30,WalkSpeed=10},cold,0);
squad.Leader=actor;squad.Members.Add(actor);
world.RunTick();
var machine=world.Machines.Find(source)??throw new InvalidOperationException("producer not registered");
var outSlot=machine.Output??throw new InvalidOperationException("output not registered");
var store=world.Machines.Find(target)?.Storage??throw new InvalidOperationException("depot not registered");
var wrongStore=world.Machines.Find(wrongTarget)?.Storage??throw new InvalidOperationException("negative depot not registered");
int Units(Inventory inv)=>inv.All().Where(x=>x.Record==Product).Sum(x=>x.Quantity);
if(world.Machines.Find(wrongTarget)!.Data.TakesByHand(Product, FcsRecordType.Item))
    throw new InvalidOperationException("negative fixture storage does not reject the product");
var wallet=world.Player.Money;var squadWallet=squad.Money;
void Check(bool ok,string message){
    if(!ok)throw new InvalidOperationException(message+"; physical="+(outSlot.Count,Units(bag),Units(store),Units(wrongStore)));
    Console.WriteLine("WORKSHOP_ENGINE_CASE "+message);
}
void Take(){
    world.Commands.Enqueue(new TakeFromMachine(actor,source,Slot:-2,Count:1){Tick=world.Tick});
    world.RunTick();
}
void Put(string depot){
    var x=bag.All().Single(x=>x.Record==Product);
    var token=new InventoryItemToken(-1,x.Record,x.Section,x.X,x.Y,x.Quantity,x.Quality){Tags=x.Tags,ModTag=x.ModTag};
    world.Commands.Enqueue(new PutInMachine(actor,token,depot,Slot:-1,X:-1,Count:1){Tick=world.Tick});
    world.RunTick();
}
Check(machine.Craft is null&&machine.Data.Unattended&&outSlot.Count==0&&Units(bag)==0&&Units(store)==0,"native synthetic workshop starts empty");
for(int i=0;i<6000&&outSlot.Count==0;i++)world.RunTick();
Check(outSlot.Count==1&&Units(bag)==0&&Units(store)==0,"unattended native machine produced one, nothing was seeded");
world.Commands.Enqueue(new SetMachinePower(source,PowerOn:false){Tick=world.Tick});
world.RunTick();
Check(!machine.PowerOn&&outSlot.Count==1,"native power off preserves existing output");
Take();
Check(outSlot.Count==0&&Units(bag)==1&&Units(store)==0,"native output withdrawal moved one physical unit");
Put(wrongTarget);
Check(outSlot.Count==0&&Units(bag)==1&&Units(wrongStore)==0,"wrong physical depot refused without consuming the unit");
Put(target);
Check(outSlot.Count==0&&Units(bag)==0&&Units(store)==1,"native PutInMachine deposited to authorized fixture depot");
Take();
Check(outSlot.Count==0&&Units(bag)==0&&Units(store)==1&&world.Player.Money==wallet&&squad.Money==squadWallet,
      "empty repeat did not produce or move money");
Console.WriteLine("WORKSHOP_ENGINE_END cases=7 syntheticWorld=True actualGameSave=False");
