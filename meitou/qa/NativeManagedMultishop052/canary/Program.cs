using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Trading;

const string Mod="SyntheticTwoRestock052";
const int Period=1200;
string Id(int n)=>$"{n}-{Mod}.mod";
FcsRecord Row(int n,FcsRecordType type)=>new(){Id=n,StringId=Id(n),Name=$"private synthetic {n}",RecordType=type};
var player=Row(1,FcsRecordType.Faction);player.StringId="204-gamedata.base";var factionRow=Row(2,FcsRecordType.Faction);
var town=Row(3,FcsRecordType.Town);town.Ints["type"]=2;town.References["faction"]=[new(factionRow.StringId,0,0,0)];
var keeper=Row(4,FcsRecordType.Character);keeper.Bools["is trader"]=true;var team=Row(5,FcsRecordType.SquadTemplate);team.Bools["is trader"]=true;
var sku=Row(6,FcsRecordType.Item);sku.Ints["value"]=100;sku.Ints["inventory footprint width"]=1;sku.Ints["inventory footprint height"]=1;sku.Ints["stackable"]=5;sku.Bools["trade item"]=true;
var list=Row(7,FcsRecordType.VendorList);list.Ints["items count"]=2;list.References["items"]=[new(sku.StringId,100,0,0)];team.References["vendors"]=[new(list.StringId,100,-1,0)];team.Ints["vendors fill total amount"]=2;team.Ints["vendor money"]=10000;team.Floats["vendors refresh time"]=BodySystem.HoursPerTick*(Period+.5f);
var bagData=Row(8,FcsRecordType.Container);bagData.Ints["storage size width"]=8;bagData.Ints["storage size height"]=8;bagData.Ints["inventory footprint width"]=2;bagData.Ints["inventory footprint height"]=2;
var house=Row(9,FcsRecordType.Building);var box=Row(10,FcsRecordType.Building);var depotFunc=Row(11,FcsRecordType.BuildingFunctionality);depotFunc.Ints["function"]=MachineData.GeneralStorageFunction;
var depotRecord=Row(12,FcsRecordType.Building);depotRecord.Bools["has inventory"]=true;depotRecord.References["functionality"]=[new(depotFunc.StringId,0,0,0)];
var boxFn=Row(13,FcsRecordType.BuildingFunctionality);boxFn.Ints["function"]=TownBuildings.ShopFunction;box.References["functionality"]=[new(boxFn.StringId,0,0,0)];
var factionB=Row(18,FcsRecordType.Faction);var townB=Row(19,FcsRecordType.Town);townB.Ints["type"]=2;townB.References["faction"]=[new(factionB.StringId,0,0,0)];
var teamB=Row(20,FcsRecordType.SquadTemplate);teamB.Bools["is trader"]=true;
var skuB=Row(21,FcsRecordType.Item);skuB.Ints["value"]=200;skuB.Ints["inventory footprint width"]=1;skuB.Ints["inventory footprint height"]=1;skuB.Ints["stackable"]=5;skuB.Bools["trade item"]=true;
var listB=Row(22,FcsRecordType.VendorList);listB.Ints["items count"]=2;listB.References["items"]=[new(skuB.StringId,100,0,0)];teamB.References["vendors"]=[new(listB.StringId,100,-1,0)];teamB.Ints["vendors fill total amount"]=2;teamB.Ints["vendor money"]=12000;teamB.Floats["vendors refresh time"]=BodySystem.HoursPerTick*(Period+.5f);
var worker=Row(14,FcsRecordType.Character);var customer=Row(15,FcsRecordType.Character);var raceRecord=Row(16,FcsRecordType.Race);var workerTemplate=Row(17,FcsRecordType.SquadTemplate);
foreach(var ch in new[]{worker,customer,keeper})ch.References["race"]=[new(raceRecord.StringId,0,0,0)];

var mod=new FcsFile{FileType=FcsFileType.V16,NextId=23,Author="private synthetic",Description="two exact independent native towns and vendors"};mod.Records.AddRange([player,factionRow,town,keeper,team,sku,list,bagData,house,box,depotFunc,depotRecord,boxFn,worker,customer,raceRecord,workerTemplate,factionB,townB,teamB,skuB,listB]);
if(args.Length!=1||Path.Exists(args[0])||Path.GetDirectoryName(Path.GetFullPath(args[0]))!=Path.GetFullPath(".")||!Path.GetFileName(args[0]).StartsWith("synthetic-restock-multishop-"))throw new ArgumentException("Fresh scratch-only root");
Directory.CreateDirectory(args[0]);string fcs=Path.Combine(args[0],"synthetic.mod");FcsWriter.WriteFile(mod,fcs);
var load=new LoadOrder();load.Entries.Add(new(Mod+".mod",fcs));var db=GameDatabase.Load(load);
var atA=new Vector3(100,150,100);var atB=new Vector3(3100,150,100);
TownBuilding Home(string id,Vector3 position){var zone=WorldLayout.ZoneOf(position.X,position.Z);var key=BuildingKey.Of(zone,id);return new TownBuilding(id,house.StringId,"private physical store",position,0,true,false,[]){Zone=zone,Fixtures=[new TownFixture(key+"/0",box.StringId,false,position,0){Function=TownBuildings.ShopFunction,StorageWidth=8,StorageHeight=8}]};}
TownBuilding Depot(string id,Vector3 position)=>new TownBuilding(id,depotRecord.StringId,"private physical source",position,0,false,false,[]){Zone=WorldLayout.ZoneOf(position.X,position.Z)};
var a=Home("managed-a-INGAME",atA);var b=Home("managed-b-INGAME",atB);var ca=Home("control-a-INGAME",atA+new Vector3(300,0,0));var cb=Home("control-b-INGAME",atB+new Vector3(300,0,0));
var da=Depot("source-a-INGAME",atA+new Vector3(8,0,0));var negativeDepot=Depot("source-a-negative-INGAME",atA+new Vector3(10,0,0));var dbb=Depot("source-b-INGAME",atB+new Vector3(8,0,0));
var overflowHomes=Enumerable.Range(0,14).Select(i=>Home("capacity-control-"+i+"-INGAME",atA+new Vector3(500+i*24,0,180))).ToArray();
TownPlacement[] placements=[new("town-a",town.StringId,atA,null),new("town-b",townB.StringId,atB,null)];
var data=PopulationData.Create(db,placements,buildings:new Dictionary<string,List<TownBuilding>>{{"town-a",[a,ca,da,negativeDepot,..overflowHomes]},{"town-b",[b,cb,dbb]}});
int siteA=data.Sites.Single(x=>x.InstanceId=="town-a").Index,siteB=data.Sites.Single(x=>x.InstanceId=="town-b").Index;int ownerA=data.FactionIndex(factionRow.StringId),ownerB=data.FactionIndex(factionB.StringId);
var race=RaceData.From(db.Find(raceRecord.StringId)!,db);var ground=new OpenGroundWalkability((_,_)=>150);
int checks=0;void Check(bool valid,string desc){if(!valid)throw new Exception(desc);checks++;Console.WriteLine("PASS "+desc);}
int Qty(Inventory g)=>g.Items.Sum(i=>i.Quantity);
string Variant(ItemInstance i)=>JsonSerializer.Serialize(new{i.Record,i.Type,i.ItemFunction,i.Level,Quality=BitConverter.SingleToInt32Bits(i.Quality),Charge=BitConverter.SingleToInt32Bits(i.Charges),MaxCharge=BitConverter.SingleToInt32Bits(i.MaxCharges),i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Mark,i.Death,i.Unique,i.IsLocked,i.Width,i.Height,i.StackLimit});
var trade=new TradeSystem(data,new TradeSettings{CheckEveryTicks=1});var production=new ProductionSystem(db,data.Bodies.Constants,data.BodyOptions,data.Items,null,new ProductionSettings{UnloadedProduction=false});var obs=new StockObserver();
using var w=new World(new WorldSettings{Seed=7,StartHours=12},ground,[new MovementSystem(new PathService(ground,true)),production,trade,new DialogueSystem(data),obs,new ManagedRestockQa.PaymentObserver()]);
w.Player.Faction=data.PlayerFaction;w.Player.Money=20000;w.ActiveZones=[a.Zone,b.Zone];w.LoadedZones=[a.Zone,b.Zone];w.RequestedZones=[a.Zone,b.Zone];
w.Fixtures.RegisterSite(w,data,siteA);w.Fixtures.RegisterSite(w,data,siteB);
Squad Team(CharacterId id)=>w.Squads.Find(w.Characters.Cold(id.Slot)!.SquadId)!;
Inventory Inv(CharacterId id)=>w.Characters.Cold(id.Slot)!.Inventory!;
CharacterId Spawn(string name,Vector3 pos,TownBuilding? home,int id,int site,int owner,string template,bool human=false)
{
    var sq=new Squad{Id=id,TemplateId=template,Faction=human?data.PlayerFaction:owner,Town=site,Money=home!=null?777:555,HomeBuilding=home};
    var c=new CharacterCold{Name=name,RecordId=home!=null?keeper.StringId:human?customer.StringId:worker.StringId,Faction=sq.Faction,SquadId=id,Inventory=new Inventory(),IsPlayer=human,Race=race,Stats=new CharacterStats(),Medical=MedicalState.Create(race,50)};
    var cid=w.Characters.Spawn(new CharacterHot{Alive=true,Health=100,Position=pos,MaxSpeed=30,WalkSpeed=15,Task=(byte)CharacterTask.Idle},c,w.Tick);sq.Members.Add(cid);sq.Leader=cid;w.Squads.Add(sq);w.LastingIds.GetOrGive(cid);return cid;
}
void Tick(int n=1)=>w.RunTicks(n);void ToDue(long due){if(w.Tick>due)throw new Exception("passed expected due");while(w.Tick<=due)Tick();}
var A=Fixture("A",a,ca,da,siteA,ownerA,team.StringId,sku.StringId,10);var B=Fixture("B",b,cb,dbb,siteB,ownerB,teamB.StringId,skuB.StringId,20);
Rig Fixture(string label,TownBuilding home,TownBuilding control,TownBuilding source,int site,int owner,string template,string product,int id)
{
    var s=Spawn(label+" seller",home.Position+new Vector3(0,0,5),home,id,site,owner,template);var c=Spawn(label+" control",control.Position+new Vector3(0,0,5),control,id+1,site,owner,template);
    var p=Spawn(label+" carrier",home.Position+new Vector3(4,0,0),null,id+2,site,owner,workerTemplate.StringId);var hero=Spawn(label+" player buyer",home.Position+new Vector3(-5,0,0),null,id+3,site,owner,workerTemplate.StringId,true);
    var pack=data.Items.Create(bagData.StringId)!;pack.Section="backpack_attach";Inv(p).Items.Add(pack);
    var m=production.TownWork(w,source,owner)!;var grid=m.Storage!;var t1=data.Items.Create(product,1,.25f)!;t1.ModTag=label+"-lot-1";t1.X=0;var t2=data.Items.Create(product,1,.5f)!;t2.ModTag=label+"-lot-2";t2.X=1;grid.Items.Add(t1);grid.Items.Add(t2);
    return new(label,home,control,source,s,c,p,hero,owner,site,w.Fixtures.Find(home.Fixtures[0].Id)!,w.Fixtures.Find(control.Fixtures[0].Id)!,m,t1,t2);
}
Inventory Grid(Rig r)=>r.Counter.Contents!;Inventory Source(Rig r)=>r.Machine.Storage!;Shop ShopOf(Rig r)=>Team(r.Seller).Shop!;
bool Supply(Rig r,ItemInstance item)=>ManagedRestockQa.Deliver(w,data,production,r.Machine,r.Source,r.Home,r.Home.Fixtures[0],r.Counter,r.Carrier,r.Seller,item);
void Open(Rig r){w.Player.Selection.Clear();w.Player.Selection.Add(r.Buyer);w.Commands.Enqueue(new OpenTrade(r.Buyer,r.Seller){Tick=w.Tick});Tick(4);}
void Close(){w.Commands.Enqueue(new CloseTrade{Tick=w.Tick});Tick();}
void Enroll(Rig r)
{
    var s=Team(r.Seller);long purse=s.Money;
    Check(Supply(r,r.Lot1)&&Source(r).Items.Single()==r.Lot2&&Grid(r).Items.Contains(r.Lot1)&&!ManagedRestockQa.Status(w,s).Enrolled&&s.Money==purse,r.Label+" actual physical first supplier receipt alone does not enroll");
    Open(r);var gen=trade.PublishTrade()!.Stock.Single(x=>x.ModTag!=r.Lot1.ModTag);long playerBefore=w.Player.Money;
    w.Commands.Enqueue(new BuyItem(gen.Token,gen.Quantity){Tick=w.Tick});Tick();
    Check(Grid(r).Items.Single()==r.Lot1&&w.Player.Money==playerBefore-gen.UnitPrice*gen.Quantity&&s.Money==purse+gen.UnitPrice*gen.Quantity,r.Label+" native paid genesis removed exact physical counter");
    Pay(r,r.Lot1);
}
void Pay(Rig r,ItemInstance lot)
{
    var seller=Team(r.Seller);var row=trade.PublishTrade()!.Stock.Single();long b0=w.Player.Money,s0=seller.Money;int n=obs.Sales.Count;string variant=Variant(lot);
    Check(row.ModTag==lot.ModTag&&row.Quantity==1&&ManagedRestockQa.ArmEnrollment(w,r.Buyer,r.Seller),r.Label+" exact native paid lot arm");
    w.Commands.Enqueue(new BuyItem(row.Token,1){Tick=w.Tick});Tick();
    Check(ManagedRestockQa.SealEnrollment(w)&&!ManagedRestockQa.SealEnrollment(w)&&Grid(r).Items.Count==0&&w.Player.Money==b0-row.UnitPrice&&seller.Money==s0+row.UnitPrice&&obs.Sales.Count==n+1&&Inv(r.Buyer).Items.Any(x=>Variant(x)==variant),r.Label+" real native paid terminal/shelf/bag/purse and one-use gate");
    Close();
}
var negativeMachine=production.TownWork(w,negativeDepot,ownerA)!;var negativeToken=data.Items.Create(sku.StringId,1,.75f)!;negativeToken.ModTag="foreign-home-negative-lot";negativeMachine.Storage!.Items.Add(negativeToken);
Check(siteA!=siteB&&ownerA!=ownerB&&A.Counter.Id!=B.Counter.Id&&A.Lot1.Record!=B.Lot1.Record,"distinct native town/owner/shop/SKU scope");
Tick();
Check(new[]{A,B}.All(r=>ShopOf(r).Fills==1&&Team(r.ControlSeller).Shop!.Fills==1&&Qty(Grid(r))==2&&Qty(r.ControlCounter.Contents!)==2&&obs.Count(Team(r.Seller).Id)>0&&ShopOf(r).NextRestockTick==Period),"all four actual native genesis before enrollment, same deadline");
Check(!ManagedRestockQa.Deliver(w,data,production,A.Machine,A.Source,B.Home,B.Home.Fixtures[0],B.Counter,A.Carrier,B.Seller,A.Lot1)&&Source(A).Items.Count==2&&Qty(Grid(B))==2,"foreign owner/SKU/source cannot cross-enroll distinct shop");
Enroll(A);Check(!ManagedRestockQa.Status(w,Team(B.Seller)).Enrolled,"A paid lineage cannot activate B");
Enroll(B);Check(ManagedRestockQa.Counts(w).Enrolled==2&&ManagedRestockQa.Counts(w).Nonces==2,"two independently paid managed native shops, two global nonce identities");
var aCash=Team(A.Seller).Money;var bCash=Team(B.Seller).Money;int aGen=obs.Count(Team(A.Seller).Id),bGen=obs.Count(Team(B.Seller).Id);
void BothDue(long deadline,int expectedSkips,int controlFills)
{
    Check(ShopOf(A).NextRestockTick==deadline&&ShopOf(B).NextRestockTick==deadline,"same exact native due before tick "+deadline);ToDue(deadline);
    var sa=ManagedRestockQa.Status(w,Team(A.Seller));var sb=ManagedRestockQa.Status(w,Team(B.Seller));
    Check(sa.Skipped==expectedSkips&&sb.Skipped==expectedSkips&&sa.Due==deadline&&sb.Due==deadline&&sa.Prior==deadline&&sb.Prior==deadline&&ShopOf(A).Fills==1&&ShopOf(B).Fills==1&&ShopOf(A).NextRestockTick==deadline+Period&&ShopOf(B).NextRestockTick==deadline+Period&&obs.Count(Team(A.Seller).Id)==aGen&&obs.Count(Team(B.Seller).Id)==bGen,"two independently indexed native same-tick due guards, original schedule");
    Check(Team(A.ControlSeller).Shop!.Fills==controlFills&&Team(B.ControlSeller).Shop!.Fills==controlFills&&Qty(A.ControlCounter.Contents!)>0&&Qty(B.ControlCounter.Contents!)>0&&obs.Count(Team(A.ControlSeller).Id)>1&&obs.Count(Team(B.ControlSeller).Id)>1,"both unregistered controls actual normal native generated stock");
}
BothDue(Period,1,2);
Check(Grid(A).Items.Count==0&&Grid(B).Items.Count==0&&Team(A.Seller).Money==aCash&&Team(B.Seller).Money==bCash,"simultaneous empty managed due no stock or cats");
Check(!Supply(A,A.Lot1)&&!Supply(B,B.Lot1),"stale consumed physical tokens refused");
string bNonce=B.Lot2.ModTag;B.Lot2.ModTag=A.Lot1.ModTag; // explicit detached collision negative, restore metadata before genuine remaining lot transfer
Check(!Supply(B,B.Lot2)&&Source(B).Items.Single()==B.Lot2&&Grid(B).Items.Count==0,"cross-shop duplicate physical receipt nonce refused before transfer");
B.Lot2.ModTag=bNonce;
Check(Supply(A,A.Lot2)&&Supply(B,B.Lot2)&&Source(A).Items.Count==0&&Source(B).Items.Count==0&&Grid(A).Items.Single()==A.Lot2&&Grid(B).Items.Single()==B.Lot2,"two new distinct actual physical debit/credit in same world");
BothDue(2*Period,2,3);
Check(Grid(A).Items.Single()==A.Lot2&&Grid(B).Items.Single()==B.Lot2&&Team(A.Seller).Money==aCash&&Team(B.Seller).Money==bCash,"both actual supplied goods preserved at simultaneous native due");
Open(A);Pay(A,A.Lot2);Open(B);Pay(B,B.Lot2);aCash=Team(A.Seller).Money;bCash=Team(B.Seller).Money;
BothDue(3*Period,3,4);BothDue(4*Period,4,5);
Check(Grid(A).Items.Count==0&&Grid(B).Items.Count==0&&Team(A.Seller).Money==aCash&&Team(B.Seller).Money==bCash,"two further native empty due intervals after both real paid sales");
var counts=ManagedRestockQa.Counts(w);Check(counts.Enrolled==2&&counts.Nonces==4&&counts.Candidates<=16&&counts.DueHits==8,"bounded world keyed registry exact due hit count, no global suppression");
// Separate same-seller changed generation quarantine while unrelated B remains enrolled.
var original=ShopOf(A);var replaced=Shop.ForBuilding(A.Home,original.Terms)!;replaced.Fills=0;replaced.NextRestockTick=original.NextRestockTick;Team(A.Seller).Shop=replaced;
ToDue(replaced.NextRestockTick);
Check(ManagedRestockQa.Status(w,Team(A.Seller)).Ambiguous==1&&Grid(A).Items.Count==0&&Team(A.Seller).Money==aCash&&replaced.Fills==0&&ManagedRestockQa.Status(w,Team(B.Seller)).Skipped==5&&Grid(B).Items.Count==0&&Team(B.Seller).Money==bCash,"stale same-anchor shop generation quarantined; B unaffected");
// A distinct native durable merchant occupies old A home; old authorization never inherited.
Team(A.Seller).HomeBuilding=null;Team(A.Seller).Shop=null;
var stranger=Spawn("distinct foreign replacement",A.Home.Position+new Vector3(0,0,5),A.Home,50,siteA,ownerA,team.StringId);Tick();
Check(Team(stranger).Shop is {Fills:1}&&Qty(Grid(A))>0&&!ManagedRestockQa.Status(w,Team(stranger)).Enrolled&&obs.Count(Team(stranger).Id)>0&&ManagedRestockQa.Status(w,Team(B.Seller)).Enrolled,"distinct new durable merchant same home native genesis unchanged; B unaffected");
Check(!ManagedRestockQa.Deliver(w,data,production,negativeMachine,negativeDepot,A.Home,A.Home.Fixtures[0],A.Counter,A.Carrier,stranger,negativeToken)&&negativeMachine.Storage!.Items.Single()==negativeToken,"foreign new durable seller at old managed home cannot receive historic enrollment or new QA supply");
var overflow=overflowHomes.Select((h,i)=>Spawn("native capacity control "+i,h.Position+new Vector3(0,0,5),h,60+i,siteA,ownerA,team.StringId)).ToArray();Tick();
Check(ManagedRestockQa.Counts(w).Candidates==16&&ManagedRestockQa.Counts(w).Enrolled==2&&overflow.All(c=>Team(c).Shop is {Fills:1}&&obs.Count(Team(c).Id)>0)&&overflow.Any(c=>ManagedRestockQa.Status(w,Team(c)).Reason=="absent"),"actual native candidate saturation bounded at16, all overflow controls retain native genesis and no managed eviction");
long nextB=ShopOf(B).NextRestockTick;ToDue(nextB);
Check(ManagedRestockQa.Status(w,Team(B.Seller)).Skipped==6&&Grid(B).Items.Count==0&&Team(B.Seller).Money==bCash&&ManagedRestockQa.Counts(w).Candidates==16&&ManagedRestockQa.Counts(w).Enrolled==2,"known B still exact native due preserved under candidate-cap saturation");
Console.WriteLine($"NATIVE_MULTISHOP tick={w.Tick} A={aCash} B={bCash} hits={ManagedRestockQa.Counts(w).DueHits} candidates={ManagedRestockQa.Counts(w).Candidates} Bstock={Grid(B).Items.Count} Bfills={ShopOf(B).Fills} player={w.Player.Money}");
Console.WriteLine($"PASS {checks} actual native independent managed-shop checks; no game.");
sealed record Rig(string Label,TownBuilding Home,TownBuilding Control,TownBuilding Source,CharacterId Seller,CharacterId ControlSeller,CharacterId Carrier,CharacterId Buyer,int Owner,int Site,Fixture Counter,Fixture ControlCounter,Machine Machine,ItemInstance Lot1,ItemInstance Lot2);
sealed class StockObserver:ITickSystem,IItemCreatedObserver,ITradeObserver
{readonly Dictionary<int,int> created=new();public List<TradeSale> Sales{get;}=[];public void Created(World w,in ItemCreated item){if(item.Kind==ItemCreatedKind.ShopStock)created[item.Squad]=created.GetValueOrDefault(item.Squad)+1;}public int Count(int id)=>created.GetValueOrDefault(id);public void Traded(World w,in TradeSale sale)=>Sales.Add(sale);}
