using System.Numerics;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Production;
using static LebQa.Warehouse.Identity;

int n=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name); Console.WriteLine("PASS "+name);n++;}
var at=new Vector3(56500,970,-93965);
var z=WorldLayout.ZoneOf(at.X,at.Z);
var key=new Key("world","town","town-record","owner",z,"instance","storage-record",at,"state",6,3);
var p=new Permit(key,"warm",true);
var b=new TownBuilding(key.Instance,key.Record,"scratch",at,0,false,false,[]){Zone=z,OwnerFactionId=key.Owner};
var g=new StealSource(key.MachineKey,103,key.NativeKey,at,key.Record,null);
var data=new MachineData{Id=key.Record,Name="scratch",Function=2,HasInventory=true,StorageWidth=6,StorageHeight=3,StorageLimit=["sku"]};
Machine Make(string site,Vector3 position,Inventory? grid=null)=>new(){Site=site,Data=data,Position=position,Storage=grid??new Inventory(6,3){Limited=true,StackBonusMult=data.StackBonusMult}};
MachineRegistry Registry(params Machine[] machines)
{
    // Only detached test setup; no production method calls or private read by resolver.
    var r=new MachineRegistry();
    var add=typeof(MachineRegistry).GetMethod("Add",BindingFlags.Instance|BindingFlags.NonPublic)!;
    foreach(var m in machines)add.Invoke(r,[m]);
    return r;
}
var m=Make(key.MachineKey,at); var reg=Registry(m);
Answer Run(Permit permit,Machine? machine,MachineRegistry registry,StealSource? goods,TownBuilding? building=null,
    BuildSite[]? sites=null,Fixture[]? fixtures=null,Inventory[]? excluded=null,string gen="warm")
    =>ResolveNative(permit,"world",gen,building??b,103,goods,machine,registry,sites??[],fixtures??[],excluded??[]);
var bound=Run(p,m,reg,g).Bound??throw new Exception("native exact binding refused");
Check(ReferenceEquals(bound.Grid,m.Storage),"actual detached SDK registered exact grid");
Check(Run(p with{Enabled=false},m,reg,g).Bound is null,"default off");
Check(Run(p,m,reg,g,gen:"cold").Bound is null,"wrong generation");
Check(Run(p,m,reg,g with{Owner=104}).Bound is null,"wrong native owner");
Check(Run(p,m,reg,g with{Building="fake"}).Bound is null,"wrong native physical key");
Check(Run(p,null,reg,g).Bound is null,"missing machine");
Check(Run(p,Make(key.MachineKey,at),reg,g).Bound is null,"unregistered clone");
Check(Run(p,m,reg,g,b with{OwnerFactionId="foreign"}).Bound is null,"wrong authored owner");
Check(Run(p,m,reg,g,b with{RuntimeKey=key.NativeKey}).Bound is null,"runtime BuildSite stand-in not authored townwork");
Check(Run(p,m,reg,g,b with{Destroyed=true}).Bound is null,"destroyed");
var other=Make("other",at+new Vector3(150,0,0));var m2=Make(key.MachineKey,at);
Check(Run(p,m2,Registry(m2,other),g).Bound is not null,"same data distinct distant site not alias");
var m3=Make(key.MachineKey,at);var alias=Make("duplicate",at);
Check(Run(p,m3,Registry(m3,alias),g).Bound is null,"same physical placement alternate machine");
var m4=Make(key.MachineKey,at);var aliasGrid=Make("other",at+new Vector3(150,0,0),m4.Storage);
Check(Run(p,m4,Registry(m4,aliasGrid),g).Bound is null,"same grid different machine");
Check(Run(p,m,reg,g,sites:[new BuildSite{Id=key.NativeKey,Record=key.Record,Position=at,Owner=103,Materials=[],Complete=true}]).Bound is null,"BuildSite competitor");
Check(Run(p,m,reg,g,fixtures:[new Fixture{Id="f",Building=key.NativeKey,Kind=FixtureKind.Container,RecordId=key.Record,Position=at,Owner=103}]).Bound is null,"fixture competitor");
Check(Run(p,m,reg,g,excluded:[m.Storage!]).Bound is null,"counter window alias");
var bad=Make(key.MachineKey,at,new Inventory(5,3){Limited=true,StackBonusMult=data.StackBonusMult});
Check(Run(p,bad,Registry(bad),g).Bound is null,"wrong physical capacity");
var item=new ItemInstance{Record="sku",Quantity=1,Width=1,Height=1};
Check(CanReceiveOne(bound,item,FcsRecordType.Item),"actual native item limit and empty fit");
Check(!CanReceiveOne(bound,item,FcsRecordType.Armour),"wrong item type");
Check(!CanReceiveOne(bound,new ItemInstance{Record="sku",Quantity=2,Width=1,Height=1},FcsRecordType.Item),"native one-unit capacity not bulk authority");
Check(!CanReceiveOne(bound,new ItemInstance{Record="other",Quantity=1,Width=1,Height=1},FcsRecordType.Item),"wrong SKU");
Check(!CanReceiveOne(bound,new ItemInstance{Record="sku",Quantity=1,Width=10,Height=10},FcsRecordType.Item),"no actual physical room");
var f=new SaveFile();
FcsRecord Rec(FcsRecordType kind,string id)=>new(){Type=(int)kind,StringId=id};
var list=Rec(FcsRecordType.InstanceCollection,"0-buildinglist"); var state=Rec(FcsRecordType.GamestateBuilding,key.SavedState);
state.Strings["owner faction ID"]=key.Owner; var placement=new FcsInstance{Id=key.Instance,Target=key.Record,Position=at};placement.States.Add(state.StringId);
list.Instances.Add(placement);f.Records.Add(list);f.Records.Add(state);
var zone=new SaveZone(z,f);var seal=new string((char)65,64); var cut=CaptureWarm(bound,seal);var disk=ReadDisk(key,zone,seal);
Check(disk.Exact&&disk.Empty&&disk.Reason=="native-empty-no-inventory-state","native exact empty disk state");
Check(!ReadDisk(key, new SaveZone(new ZoneCoordinate(z.X+1,z.Y),f),seal).Exact,"wrong save zone");
state.Strings["owner faction ID0"]="foreign";Check(!ReadDisk(key,zone,seal).Exact,"conflicting disk owner");state.Strings.Remove("owner faction ID0");
placement.Target="wrong";Check(!ReadDisk(key,zone,seal).Exact,"wrong disk record");placement.Target=key.Record;
var cold=Make(key.MachineKey,at);var coldBinding=Run(p with{Generation="cold"},cold,Registry(cold),g,gen:"cold").Bound!;
Check(EmptyCold(key,cut,coldBinding,disk),"independent cold exact empty grid");
Check(!EmptyCold(key,cut,bound,disk),"same generation cannot attest cold");
Check(!EmptyCold(key,cut,coldBinding,disk with{Site=key with{WorldLineage="foreign"}}),"wrong disk lineage");
Check(!EmptyCold(key,cut,coldBinding,disk with{TreeSeal=new string((char)66,64)}),"wrong disk tree seal");
Check(SameWarm(bound,Run(p,m,reg,g).Bound!),"same warm identity");
Check(!SameWarm(bound,coldBinding),"changed cold generation invalid warm identity");
var inv=Rec(FcsRecordType.InventoryState,"i");f.Records.Add(inv);placement.States.Add(inv.StringId);
Check(ReadDisk(key,zone,seal).Exact&&!EmptyCold(key,cut,coldBinding,ReadDisk(key,zone,seal)),"explicit empty inventory not native absent state proof");
var row=Rec(FcsRecordType.InventoryItemState,"row");row.Strings["base data sid"]="sku";row.Strings["section"]="backpack_content";row.Ints["quantity"]=1;
f.Records.Add(row);inv.Instances.Add(new FcsInstance{Id="item",Target="row"});
Check(ReadDisk(key,zone,seal) is {Exact:true,Empty:false,Items.Length:1},"native parser nonempty disk only");
Check(!EmptyCold(key,cut,coldBinding,ReadDisk(key,zone,seal)),"nonempty disk never empty bootstrap");
inv.Instances.Add(new FcsInstance{Id="duplicate",Target="row"});Check(!ReadDisk(key,zone,seal).Exact,"duplicate item alias");
Console.WriteLine($"{n} native SDK detached checks");
