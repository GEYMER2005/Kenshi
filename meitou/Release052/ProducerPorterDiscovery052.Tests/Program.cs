using System.Numerics;
using System.Reflection;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using LivingEconomyBridge.Meitou;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using static LivingEconomyBridge.Meitou.NativeProducerPorterDiscovery052;

const string Lab=@"D:\Kenshi-LEB-Test";
if(args.Length!=1||Path.GetDirectoryName(Path.GetFullPath(args[0]))!=Lab||!Path.GetFileName(args[0]).StartsWith("NativeDiscovery052-Test-",StringComparison.Ordinal)||Path.Exists(args[0]))throw new ArgumentException("Fresh D-only output folder required");
string output=Path.GetFullPath(args[0]),game=Path.Combine(Lab,"game"),baseData=Path.Combine(game,"data","gamedata.base");
foreach(string path in new[]{Lab,game,Path.GetDirectoryName(baseData)!,baseData})if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Redirected physical D source");
using(var check=JsonDocument.Parse(File.ReadAllText(Path.Combine(Lab,"checkpoint","test-file-fingerprints.json"))))
using(var stream=File.OpenRead(baseData))
    if(Convert.ToHexString(SHA256.HashData(stream))!=check.RootElement.GetProperty("steamGameData").GetString())throw new InvalidOperationException("Wrong D source fingerprint");
Directory.CreateDirectory(output);
int checks=0;void Assert(bool yes,string why){if(!yes)throw new InvalidOperationException(why);checks++;}
var install=GameInstall.Open(game);var order=LoadOrder.BaseGame(install);var db=GameDatabase.Load(order);var p=PopulationData.Create(db,[]);
MachineData Data(string id)=>MachineData.From(db,db.Find(id)!)!;
Machine State(MachineData d,int stock=0)=>new(){Site="synthetic-"+d.Id,Data=d,Position=Vector3.Zero,Inputs=d.Inputs.Select(x=>new InputSlot(x)).ToArray(),Output=d.Output is {} o?new OutputSlot(o){Count=stock}:null,
    Farm=d.Farm is null?null:new FarmState(1),Storage=d.IsStorage?new Inventory(d.StorageWidth,d.StorageHeight):null,HasPower=true,Operators=stock>0?1:0};
Assert(NativeContactMethods,"Exact public SDK binding to native WorkMarker and AtWorkplace missing");
var catalogue=db.OfType(FcsRecordType.Building).Select(x=>MachineData.From(db,x)).OfType<MachineData>().ToArray();
var stockCandidates=catalogue.Where(d=>d.Output is { } o&&PassiveSku(p.Items.Info(o.Item))&&StockOutput(State(d,1),out _)).ToArray();
var nativeKinds=stockCandidates.Select(x=>x.Farm is not null?"farm":x.Function==MachineData.MineFunction?"mine":"processor").Distinct().Order().ToArray();
Assert(stockCandidates.Length>=8&&nativeKinds.Length>=2,"Diverse native manual passive output missing from actual decoded catalogue");
var edges=(from source in stockCandidates from target in catalogue where source.Id!=target.Id&&InputDemand(State(target),source.Output!.Value.Item,out _,out _,out _) select (source.Id,target.Id,source.Output!.Value.Item)).Distinct().ToArray();
Assert(edges.Length>=10&&edges.Select(x=>x.Item3).Distinct().Count()>=3,"Native multiple actual recipe SKUs not recognized");
Console.WriteLine($"Actual FCS: buildings={catalogue.Length}, passive output candidates={stockCandidates.Length}, classes={string.Join(",",nativeKinds)}, eligible distinct recipe edges={edges.Length}, SKUs={edges.Select(x=>x.Item3).Distinct().Count()}");
var quarry=Data("2073-gamedata.base");var processor=Data("1863-gamedata.base");var flour=Data("1930-gamedata.base");var warehouse=Data("2940-gamedata.base");
var mine=State(quarry,1);Assert(StockOutput(mine,out var stone)&&stone==quarry.Output!.Value.Item,"Actual native stone output");
mine.Output!.Count=0;Assert(!StockOutput(mine,out _),"Recipe-only no actual stock refused");mine.Output.Count=1;mine.Operators=0;Assert(!StockOutput(mine,out _),"No actual operator refused");
var mill=State(processor);Assert(InputDemand(mill,stone,out var ix,out var room,out var rate)&&ix==0&&room==20&&rate==2,"Actual native stone recipe input");
mill.Inputs[0].Count=mill.Inputs[0].Recipe.Capacity;Assert(!InputDemand(mill,stone,out _,out _,out _),"Recipe-only full machine has no actual demand");
mill.Inputs[0].Count=0;mill.Inputs[0].Level=.5f;Assert(!InputDemand(mill,stone,out _,out _,out _),"Fractional input stays outside strict whole-one candidate");
var flourState=State(flour);Assert(InputDemand(flourState,flour.Inputs[0].Item,out _,out _,out var wheatRate)&&wheatRate==10,"Actual native flour different ingredient/rate");
var mat=p.Items.Info(processor.Output!.Value.Item)!;var store=State(warehouse);
Assert(PassiveSku(mat)&&WarehouseRoom(store,mat),"Real decoded native warehouse compatible capacity");
Assert(!WarehouseRoom(store,p.Items.Info(stone)!),"Wrong resource storage SKU refused");
store.Storage!.Items.Add(new ItemInstance{Record=mat.Id,Type=mat.Type,Quantity=1,Width=mat.Width,Height=mat.Height,Section="main",X=0,Y=0});
Assert(!WarehouseRoom(store,mat),"No exact free cell refused (no invented stack merge)");
var odd=processor with{Inputs=[processor.Inputs[0],processor.Inputs[0]]};
Assert(!InputDemand(State(odd),stone,out _,out _,out _),"Duplicate native input identity refused");
Assert(!SameCatalogue(processor,processor with{Output=new("foreign",4)}),"Changed live recipe refused");
Assert(!PassiveSku(mat with{TradeItem=false})&&!PassiveSku(mat with{Function=3})&&!PassiveSku(mat with{Charges=5}),"Food/multi-charge/nonpassive goods refused");

// Official native writer/reader with new ITEM and BUILDING/FUNCTIONALITY records; no placement, no stock, no install.
const string Mod="LEBDiscovery052Test";
string Sid(int i)=>$"{i}-{Mod}.mod";
FcsRecord Clone(string id,int n,string name){var r=db.Find(id)!.ToFcsRecord();r.Id=n;r.StringId=Sid(n);r.Name=name;return r;}
var newOre=Clone(stone,18206100,"Test ore");newOre.References.Remove("ingredients");
var newProduct=Clone(mat.Id,18206101,"Test product");newProduct.References.Remove("ingredients");
var producerBuilding=Clone(quarry.Id,18206102,"Test ore machine");
var producerFunction=Clone(quarry.Functionality!,18206103,"Test ore machine functionality");
producerBuilding.References["functionality"]=[new(Sid(18206103),0,0,0)];
producerFunction.References["produces"]=[new(Sid(18206100),9,0,0)];
var consumerBuilding=Clone(processor.Id,18206104,"Test product machine");
var consumerFunction=Clone(processor.Functionality!,18206105,"Test product machine functionality");
consumerBuilding.References["functionality"]=[new(Sid(18206105),0,0,0)];
consumerFunction.References["produces"]=[new(Sid(18206101),7,0,0)];
consumerFunction.References["consumes"]=[new(Sid(18206100),13,300,0)];
var storageBuilding=Clone(warehouse.Id,18206106,"Test product warehouse");
storageBuilding.References["limit inventory"]=[new(Sid(18206101),0,0,0)];
var storageTask=Clone("5261-gamedata.base",18206107,"Declared test porter storage");storageTask.Ints["enum"]=(int)TaskType.OperateStorage;
var inputTask=Clone("5261-gamedata.base",18206108,"Declared test porter fill");inputTask.Ints["enum"]=(int)TaskType.FillMachine;
const int CustomTaskCode=38011;var customTask=Clone("5261-gamedata.base",18206110,"Explicit custom declared product porter");customTask.Ints["enum"]=CustomTaskCode;customTask.Ints["classification"]=(int)TaskPriority.NonUrgent;customTask.Ints["targeting"]=(int)TaskTargetType.Specific;customTask.Ints["ending"]=(int)TaskEndEvent.Nothing;
var unsafeEnding=Clone("5261-gamedata.base",18206111,"Unsafe custom ending");unsafeEnding.Ints["enum"]=CustomTaskCode;unsafeEnding.Ints["classification"]=(int)TaskPriority.NonUrgent;unsafeEnding.Ints["targeting"]=(int)TaskTargetType.Specific;unsafeEnding.Ints["ending"]=(int)TaskEndEvent.RemoveWholeSquads;
var unsafeTarget=Clone("5261-gamedata.base",18206112,"Unsafe implicit target");unsafeTarget.Ints["enum"]=CustomTaskCode;unsafeTarget.Ints["classification"]=(int)TaskPriority.NonUrgent;unsafeTarget.Ints["targeting"]=(int)TaskTargetType.HomeGate;unsafeTarget.Ints["ending"]=(int)TaskEndEvent.Nothing;
var rolePackage=Clone("42198-rebirth.mod",18206109,"Declared test logistics package");rolePackage.References.Clear();
rolePackage.References["Leader AI Goals"]=[new(Sid(18206107),0,24,100),new(Sid(18206108),0,24,100),new(Sid(18206110),0,24,100)];
var privateFile=new FcsFile{FileType=(FcsFileType)16,Version=1,Author="LEB QA",Description="Detached catalogue test, no placements or stock",NextId=18206113};
privateFile.Records.AddRange([newOre,newProduct,producerBuilding,producerFunction,consumerBuilding,consumerFunction,storageBuilding,storageTask,inputTask,rolePackage,customTask,unsafeEnding,unsafeTarget]);
string modFile=Path.Combine(output,Mod+".mod");FcsWriter.WriteFile(privateFile,modFile);
Assert(FcsReader.ReadFile(modFile).Records.Count==13,"Native FCS writer/readback");
var customOrder=LoadOrder.BaseGame(install);customOrder.Entries.Add(new LoadOrderEntry(Path.GetFileName(modFile),modFile));var custom=GameDatabase.Load(customOrder);
var customPop=PopulationData.Create(custom,[]);
var customProducer=MachineData.From(custom,custom.Find(Sid(18206102))!)!;var customConsumer=MachineData.From(custom,custom.Find(Sid(18206104))!)!;var customStore=MachineData.From(custom,custom.Find(Sid(18206106))!)!;
Assert(StockOutput(State(customProducer,1),out var customSku)&&customSku==Sid(18206100)&&PassiveSku(customPop.Items.Info(customSku)),"Custom native output discovered without SKU names");
Assert(InputDemand(State(customConsumer),customSku,out _,out var customRoom,out var customRate)&&customRoom==13&&customRate==3,"Custom native recipe rate/capacity decoded");
Assert(WarehouseRoom(State(customStore),customPop.Items.Info(Sid(18206101))!),"Custom native warehouse recipe item capacity");
var customRole=new AiDatabase(custom).Package(Sid(18206109))!;var declared=customRole.Goals(AiRole.Leader);
Assert(declared.Count==3&&DeclaredRole(declared,declared,TaskType.OperateStorage,12,null)&&DeclaredRole(declared,declared,TaskType.FillMachine,12,null),"Actual custom native FCS package decodes explicit nonurgent logistics role declarations");
Assert(ParseConfig(System.Text.Encoding.UTF8.GetBytes("{\"Enabled\":true,\"ReadOnly\":true,\"Roles\":[{\"Purpose\":\"ResourceWarehouse\",\"TaskCode\":38011,\"TaskRecord\":\"18206110-LEBDiscovery052Test.mod\",\"OwnerMod\":\"qa-custom-owner\"}]}"),out var parsedRoles)&&parsedRoles is [{TaskCode:38011}],"Explicit read-only nested role config decodes");
Assert(!ParseConfig(System.Text.Encoding.UTF8.GetBytes("{\"Enabled\":true,\"ReadOnly\":false}"),out _)&&
       !ParseConfig(System.Text.Encoding.UTF8.GetBytes("{\"Enabled\":false,\"ReadOnly\":true}"),out _),"Disabled/unsafe config refuses");
bool duplicateRejected=false;try{ParseConfig(System.Text.Encoding.UTF8.GetBytes("{\"Enabled\":true,\"ReadOnly\":true,\"Roles\":[{\"Purpose\":\"ResourceWarehouse\",\"TaskCode\":38011,\"TaskCode\":38012,\"TaskRecord\":\"x\",\"OwnerMod\":\"x\"}]}"),out _);}catch(InvalidDataException){duplicateRejected=true;}
Assert(duplicateRejected,"Duplicate nested role fields refused");
var declaration=new RoleDeclaration(Purpose.ResourceWarehouse,CustomTaskCode,Sid(18206110),"qa-custom-owner");var extensions=new SimulationExtensions();
Assert(ResolveCustomRole(custom,extensions,declaration) is null,"No authored mod declaration without actual loader claim");
extensions.GoalTypes[(TaskType)CustomTaskCode]=new("qa-custom-owner","QA declared custom goal");extensions.TaskOwners[(TaskType)CustomTaskCode]="qa-custom-owner";
var customSpec=ResolveCustomRole(custom,extensions,declaration);
Assert(ResolveCustomRole(custom,extensions,declaration with{TaskRecord=Sid(18206111)}) is null,"Native registered custom task with unsafe ending denied by real resolver");
Assert(ResolveCustomRole(custom,extensions,declaration with{TaskRecord=Sid(18206112)}) is null,"Native registered custom task with implicit target denied by real resolver");
Assert(customSpec is {RegisteredModGoal:true}&&DeclaredRole(declared,declared,customSpec.Task,12,null,customSpec.Record),"Actual custom FCS role and exact native loader claim resolve purpose declaration");
Assert(ResolveCustomRole(custom,extensions,declaration with{OwnerMod="foreign"}) is null&&ResolveCustomRole(custom,extensions,declaration with{TaskRecord=Sid(18206108)}) is null&&
    !ValidDeclarations([declaration,declaration with{Purpose=Purpose.ConsumerInput}]),"Foreign claim, mismatched record and ambiguous declaration refused");
var nativeAi=new AiDatabase(db);var nativePackages=db.OfType(FcsRecordType.AiPackage).Select(x=>nativeAi.Package(x.StringId)).OfType<AiPackage>().ToArray();
var roleRows=nativePackages.SelectMany(x=>x.Roles).SelectMany(x=>x).ToArray();
Console.WriteLine($"Actual vanilla authored packages={nativePackages.Length}, nonurgent fill role rows={roleRows.Count(x=>x.Task.Type==TaskType.FillMachine&&x.Task.Priority==TaskPriority.NonUrgent)}, nonurgent storage role rows={roleRows.Count(x=>x.Task.Type==TaskType.OperateStorage&&x.Task.Priority==TaskPriority.NonUrgent)}");

AiGoal Goal(TaskType type,TaskPriority priority=TaskPriority.NonUrgent,int start=0,int end=24,float weight=1)=>new(new AiTask("synthetic-"+type,"offline native role",type,priority,default,default),start,end,weight);
var work=Goal(TaskType.AutoLabouringMines);var porter=Goal(TaskType.OperateStorage);var fill=Goal(TaskType.FillMachine);
Assert(DeclaredRole([work],[work],TaskType.AutoLabouringMines,12,work),"Actual semantic native producer role");
Assert(DeclaredRole([porter],[porter],RoleTask(Purpose.ResourceWarehouse),12,null)&&DeclaredRole([fill],[fill],RoleTask(Purpose.ConsumerInput),12,null),"Distinct authored nonurgent logistics role intent");
Assert(!DeclaredRole([work],[work,Goal(TaskType.PatrolTown)],TaskType.AutoLabouringMines,12,work)&&
       !DeclaredRole([porter],[porter],RoleTask(Purpose.ResourceWarehouse),12,Goal(TaskType.SelfPreservation,TaskPriority.Urgent))&&
       !DeclaredRole([Goal(TaskType.OperateStorage,TaskPriority.NonUrgent,8,9)],[porter],RoleTask(Purpose.ResourceWarehouse),12,null)&&
       !DeclaredRole([porter,porter],[porter],RoleTask(Purpose.ResourceWarehouse),12,null)&&
       !DeclaredRole([Goal(TaskType.StayInHome)],[Goal(TaskType.StayInHome)],RoleTask(Purpose.ResourceWarehouse),12,null),"Reject security, urgent, closed hours, duplicate role and idle civilian-only takeover");
Assert(!DeclaredRole([declared.Single(g=>(int)g.Task.Type==CustomTaskCode),Goal((TaskType)CustomTaskCode)],declared,(TaskType)CustomTaskCode,12,null,declaration.TaskRecord),"Competing active record for same custom task code refused");
Console.WriteLine($"Stock chooser actual mappings: native FillMachine={TaskBehaviours.Of(TaskType.FillMachine)}, OperateStorage={TaskBehaviours.Of(TaskType.OperateStorage)} (declarations are not dispatch).");
var candidate=new Candidate("town","owner","source","target",customSku,"1.0","2.0",Purpose.ConsumerInput,customProducer.Id,customConsumer.Id,"Leader","Leader",(int)TaskType.FillMachine,TaskType.FillMachine.ToString(),"synthetic-native-fill-record",null,TaskBehaviours.Of(TaskType.FillMachine)!=AiBehaviour.None,false,1,1,3,0,Vector3.Zero,Vector3.One,Vector3.UnitX,Vector3.UnitZ);
Assert(SelectUnique([candidate],out var amb).Length==1&&amb==0,"Unique detached candidate");
Assert(SelectUnique([candidate,candidate with{Target="target2"}],out amb).Length==0&&amb==2&&
       SelectUnique([candidate,candidate with{Source="source2",Producer="3.0",Porter="4.0"}],out amb).Length==0&&amb==2&&
       SelectUnique([candidate,candidate],out amb).Length==0&&amb==2&&SelectUnique([candidate with{Porter="1.0"}],out _).Length==0,"Reject source/target/actor ambiguity, repeated row and same actor");
// Verify the single-pass identity census against the previous exhaustive count.
var allMembers=Enumerable.Range(0,16384).Select(i=>new CharacterId(i,0)).Concat([new CharacterId(3,0),new CharacterId(3,0),new CharacterId(4,1)]).ToArray();
var neededMembers=Enumerable.Range(0,256).Select(i=>new CharacterId(i,0)).Append(new CharacterId(4,1)).Append(new CharacterId(20000,0)).ToHashSet();
var singleCensus=CountMembership(allMembers,neededMembers,allMembers.Length,out int visited);
Assert(singleCensus is not null&&visited==allMembers.Length&&neededMembers.All(a=>singleCensus.GetValueOrDefault(a)==Math.Min(2,allMembers.Count(b=>b==a))),"Single global census exactly matches prior exhaustive identity count, including recycled generations and duplicates");
Assert(CountMembership(allMembers,neededMembers,allMembers.Length-1,out int cut) is null&&cut==allMembers.Length-1&&CountMembership(allMembers,new HashSet<CharacterId>(),0,out int zero)?.Count==0&&zero==0,"Truncated membership never certifies uniqueness; empty scope makes zero visits");
var rng=new Random(52027); bool equivalent=true; var sw=System.Diagnostics.Stopwatch.StartNew();
for(int trial=0;trial<1000;trial++)
{
    var rows=Enumerable.Range(0,rng.Next(1,129)).Select(i=>{
        int a=rng.Next(256),b=rng.Next(255); if(b>=a)b++;
        int c=rng.Next(256),d=rng.Next(255); if(d>=c)d++;
        return candidate with {Town="town"+rng.Next(3),Source="site"+a,Target="site"+b,Producer="actor"+c,Porter="actor"+d};
    }).ToArray();
    var expected=rows.Where(x=>rows.Count(y=>y.Source==x.Source||y.Target==x.Source||y.Source==x.Target||y.Target==x.Target||y.Producer==x.Producer||y.Porter==x.Producer||y.Producer==x.Porter||y.Porter==x.Porter)==1).OrderBy(x=>x.Town,StringComparer.Ordinal).ThenBy(x=>x.Source,StringComparer.Ordinal).ToArray();
    var actual=SelectUnique(rows,out int rejected);
    equivalent &= actual.SequenceEqual(expected)&&rejected==rows.Length-expected.Length;
}
sw.Stop();
Assert(equivalent,"Indexed candidate conflict filter preserves exhaustive cross-endpoint/cross-actor rejection in 1,000 seeded comparisons");
Console.WriteLine($"Bounded census: {visited} native identity visits vs {allMembers.Length*(long)neededMembers.Count} old repeated comparisons; 1000 equivalence batches elapsedMs={sw.ElapsedMilliseconds} (not game FPS)");
using(var blank=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0)))
using(var other=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0)))
{
    var frame=Discover(blank);Assert(frame.Candidates.Length==0&&frame.Reason=="native-scope-unavailable"&&blank.Machines.Version==0,"No unbound registry writes");
    Assert(!TryRebind(other,frame,candidate,out _)&&!TryRebind(blank,frame with{Tick=frame.Tick+1},candidate,out _),"Foreign and stale world receipt cannot bind");
}
// Native scratch registry actual TownGoods ownership, no stock or actor changes. Use exact prior private authored data only.
const string fixture=@"D:\Kenshi-LEB-Test\WarehousePorter052-DataOnly-20261230-020339389\LEBWarehousePorter052QA";
var fixtureMod=Path.Combine(fixture,"LEBWarehousePorter052QA.mod");
using(var f=File.OpenRead(fixtureMod))Assert(Convert.ToHexString(SHA256.HashData(f))=="D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A","Exact private donor FCS");
var fixtureOrder=LoadOrder.BaseGame(install);fixtureOrder.Entries.Add(new LoadOrderEntry(Path.GetFileName(fixtureMod),fixtureMod));var fixtureDb=GameDatabase.Load(fixtureOrder);
var level=WorldLevelData.Load(install,fixtureOrder,true);var heights=TerrainHeightmap.Open(install);var authored=TownBuildings.Build(fixtureDb,level,new BuildingLayouts(fixtureDb,level.Interiors),heights.BuildingGroundAt,true);
var townPop=PopulationData.Create(fixtureDb,level.Towns(),buildings:authored);var town=townPop.Sites.Single(t=>t.InstanceId=="18205500-LEBWarehousePorter052QA-INGAME");
int owner=townPop.FactionOfSite(town.Index);var depot=town.Buildings.Single(b=>b.BuildingId==warehouse.Id);
using var scratch=new World(new WorldSettings(),new OpenGroundWalkability((x,z)=>heights.BuildingGroundAt(x,z)));
var production=new ProductionSystem(townPop);var nativeStore=production.TownWork(scratch,depot,owner)!;
var goods=production.TownGoods(nativeStore.Site);
Assert(GoodsMatch(goods,nativeStore.Site,depot.Key,depot.BuildingId,owner,depot.Position)&&WarehouseRoom(nativeStore,townPop.Items.Info(mat.Id)!),"Actual native scratch TownGoods exact registered warehouse owner and capacity");
Assert(!GoodsMatch(goods,nativeStore.Site,depot.Key,depot.BuildingId,owner+1,depot.Position)&&
       !GoodsMatch(goods,nativeStore.Site,"other",depot.BuildingId,owner,depot.Position)&&
       !GoodsMatch(null,nativeStore.Site,depot.Key,depot.BuildingId,owner,depot.Position)&&nativeStore.Storage!.Items.Count==0&&scratch.Tick==0,"Foreign/alias/unowned rejected and scratch grid stays empty");

var claimRow=candidate with{PorterTaskCode=CustomTaskCode,PorterNativeTask=((TaskType)CustomTaskCode).ToString(),PorterRoleRecord=declaration.TaskRecord,PorterClaimOwner=declaration.OwnerMod,RegisteredModGoal=true,StockChooserImplemented=false};
Assert(NativeVoluntaryPorter052.RunName("VoluntaryPorter052-Run-20261230-032500000")&&!NativeVoluntaryPorter052.RunName("VoluntaryPorter052-Run-20261230-032500000-active")&&!NativeVoluntaryPorter052.RunName("ordinary"),"Exact separate QA run namespace");
var claimActor=new CharacterId(2,0);
var offer=new NativeVoluntaryPorter052.Offer(claimRow,claimActor,9,17,3,"exact-package",AiRole.Leader,100);
Assert(NativeVoluntaryPorter052.OwnedRoles(declaration.OwnerMod,[declaration])&&!NativeVoluntaryPorter052.OwnedRoles("foreign",[declaration])&&!NativeVoluntaryPorter052.OwnedRoles(declaration.OwnerMod,[]),"Own explicit role only");
Assert(NativeVoluntaryPorter052.Matches(offer,claimActor,9,17,3,"exact-package",AiRole.Leader,(TaskType)CustomTaskCode,115,true),"Exact authored candidate immutable offer");
Assert(!NativeVoluntaryPorter052.Matches(offer,new CharacterId(2,1),9,17,3,"exact-package",AiRole.Leader,(TaskType)CustomTaskCode,115,true)&&
       !NativeVoluntaryPorter052.Matches(offer,claimActor,9,17,3,"other-package",AiRole.Leader,(TaskType)CustomTaskCode,115,true)&&
       !NativeVoluntaryPorter052.Matches(offer,claimActor,9,17,3,"exact-package",AiRole.Leader,(TaskType)CustomTaskCode,131,true)&&
       !NativeVoluntaryPorter052.Matches(offer,claimActor,9,17,3,"exact-package",AiRole.Leader,(TaskType)CustomTaskCode,115,false),"Stale, recycled, wrong package and unsafe body offers refused");
var strictHost=new NativeVoluntaryPorter052(_=>{},[declaration]);
using(var emptyWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0)))
{
    strictHost.Ready(emptyWorld,false);strictHost.SlowWorld(emptyWorld);
    var emptySquad=new Squad{Id=17,TemplateId="unbound-test"};
    Assert(!strictHost.Start(emptyWorld,new ModGoalStart(2,claimActor,emptySquad,(TaskType)CustomTaskCode,default))&&
        emptyWorld.Machines.Version==0&&emptyWorld.Characters.HighWater==0,"Actual host Start refuses unbound world/no candidate without mutation");
}
// Stock native chooser lifecycle canary: no act-out at all, actual native Held record and Done.
// This is deliberately separate from the strict production host whose live resolver must not accept synthetic stock.
var nativeProbe=new IdleClaimProbe((TaskType)CustomTaskCode);
var nativeFactory=new SystemFactory(declaration.OwnerMod,"qa-idle-claim-canary",SystemAnchor.End,_=>nativeProbe);
typeof(SimulationExtensions).GetMethod("Made",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[nativeProbe,nativeFactory]);
var chooserAi=new AiSystem(customPop){Extensions=extensions};
using(var chooserWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[chooserAi,nativeProbe]))
{
    var squad=new Squad{Id=21,TemplateId="offline-chooser-canary"};
    var selected=declared.Single(g=>(int)g.Task.Type==CustomTaskCode);
    var mind=new AiMind{Squad=squad,Goal=selected,Behaviour=AiBehaviour.Duty};
    var cold=new CharacterCold{Ai=mind,IsPlayer=false};
    var who=chooserWorld.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=new(100,0,100)},cold,chooserWorld.Tick);
    var duties=typeof(AiSystem).GetProperty("Duties",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)!.GetValue(chooserAi)!;
    var type=duties.GetType();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
    typeof(CharacterTable).GetProperty("Phase",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)!.SetValue(chooserWorld.Characters,TablePhase.Commit);
    Assert(!ModGoals.Holds(chooserWorld,who.Slot,(TaskType)CustomTaskCode)&&nativeProbe.Starts==0,"Native chooser does not hold unstarted goal");
    type.GetMethod("PrepareStartMailbox",flags)!.Invoke(duties,[1]);
    type.GetMethod("Ask",flags)!.Invoke(duties,[mind,who.Slot,-1]);
    type.GetMethod("Step",flags)!.Invoke(duties,[chooserWorld,1]);
    Assert(nativeProbe.Starts==1&&ModGoals.Holds(chooserWorld,who.Slot,(TaskType)CustomTaskCode)&&cold.Running is null&&chooserWorld.Characters.Next[who.Slot].Position==new Vector3(100,0,100),"Stock SDK selected goal serial callback creates actual held record without act-out");
    ModGoals.Done(chooserWorld,who.Slot,(TaskType)CustomTaskCode);
    Assert(!ModGoals.Holds(chooserWorld,who.Slot,(TaskType)CustomTaskCode)&&cold.Running is null&&chooserWorld.Machines.Version==0&&cold.OrderQueue.Count==0&&cold.Jobs.Count==0,"Stock SDK releases actual held record without inventory, order, task or job mutation");
    typeof(CharacterTable).GetProperty("Phase",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)!.SetValue(chooserWorld.Characters,TablePhase.Outside);
}

var strictFactory=new SystemFactory(declaration.OwnerMod,"qa-real-voluntary-refusal",SystemAnchor.End,_=>strictHost);
typeof(SimulationExtensions).GetMethod("Made",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[strictHost,strictFactory]);
var strictAi=new AiSystem(customPop){Extensions=extensions};
using(var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[strictAi,strictHost]))
{
    strictHost.Ready(w,false);
    strictHost.SlowWorld(w);
    // Native selected callback delivered through actual native mailbox but no real stock,
    // owner/placement proof or authored actor roster: real strict host must not hold.
    var squad=new Squad{Id=22,TemplateId="offline-real-refusal"};
    var mind=new AiMind{Squad=squad,Goal=declared.Single(g=>(int)g.Task.Type==CustomTaskCode),Behaviour=AiBehaviour.Duty};
    var cold=new CharacterCold{Ai=mind,IsPlayer=false};
    var who=w.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=new(100,0,100)},cold,w.Tick);
    var duties=typeof(AiSystem).GetProperty("Duties",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)!.GetValue(strictAi)!;
    var flags=BindingFlags.Instance|BindingFlags.NonPublic;var type=duties.GetType();
    var phase=typeof(CharacterTable).GetProperty("Phase",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)!;
    phase.SetValue(w.Characters,TablePhase.Commit);
    type.GetMethod("PrepareStartMailbox",flags)!.Invoke(duties,[1]);
    type.GetMethod("Ask",flags)!.Invoke(duties,[mind,who.Slot,-1]);
    type.GetMethod("Step",flags)!.Invoke(duties,[w,1]);
    Assert(!ModGoals.Holds(w,who.Slot,(TaskType)CustomTaskCode)&&mind.Duty is null&&cold.Running is null&&w.Machines.Version==0&&cold.OrderQueue.Count==0&&cold.Jobs.Count==0,"Actual strict host receives native selected callback but no live candidate, refuses held duty and all mutations");
    phase.SetValue(w.Characters,TablePhase.Outside);
}
Console.WriteLine($"PASS {checks} native SDK/catalog/role/identity/chooser checks; no game launch or production/haul claim.");

sealed class IdleClaimProbe(TaskType type):ITickSystem,IChooserOwner,IModGoal
{
    internal int Starts;
    public void Register(ChooserRegistry chooser)=>chooser.Goal(type,this);
    public float Desire(in ModGoalAsk ask)=>0;
    public bool Start(World w,in ModGoalStart ask){Starts++;return ask.Type==type;}
    public void End(World w,int slot,CharacterId id,TaskType t,ModGoalEnd why){}
}
