using System.Numerics;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Simulation.Saving;
using System.Security.Cryptography;
using System.Text;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Player;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

const string Mod="SyntheticRuntimeFactoryAuthority052",Owner="living-economy-bridge";
var goal=(TaskType)38101;var task=(TaskType)38102;
string Id(int id)=>$"{id}-{Mod}.mod";
FcsRecord Row(int n,FcsRecordType type)=>new(){Id=n,StringId=Id(n),Name=$"private native city fixture {n}",RecordType=type};
var stone=Row(1,FcsRecordType.Item);stone.Ints["inventory footprint width"]=1;stone.Ints["inventory footprint height"]=1;stone.Ints["stackable"]=1;stone.Bools["trade item"]=true;
var fn=Row(2,FcsRecordType.BuildingFunctionality);fn.Ints["function"]=MachineData.MineFunction;fn.Ints["max operators"]=1;fn.Ints["stat used"]=(int)StatsEnumerated.Labouring;fn.References["produces"]=[new(Id(1),1,0,0)];
var quarry=Row(3,FcsRecordType.Building);quarry.Ints["max operators"]=1;quarry.Floats["output rate"]=2;quarry.References["functionality"]=[new(Id(2),0,0,0)];
var faction=Row(4,FcsRecordType.Faction);faction.Ints["fundamental type"]=3;var player=Row(5,FcsRecordType.Faction);player.StringId=FactionData.PlayerId;
var town=Row(6,FcsRecordType.Town);town.Ints["type"]=(int)TownType.Town;town.References["faction"]=[new(Id(4),0,0,0)];
var work=Row(7,FcsRecordType.AiTask);work.Ints["enum"]=(int)TaskType.AutoLabouringMines;work.Ints["classification"]=(int)TaskPriority.NonUrgent;work.Ints["targeting"]=(int)TaskTargetType.Specific;work.Ints["ending"]=(int)TaskEndEvent.Nothing;
var wp=Row(8,FcsRecordType.AiPackage);wp.References["Leader AI Goals"]=[new(Id(7),0,24,100)];var worker=Row(9,FcsRecordType.Character);var wt=Row(10,FcsRecordType.SquadTemplate);wt.References["AI packages"]=[new(Id(8),0,0,0)];var blank=Row(11,FcsRecordType.SquadTemplate);
var foreign=Row(12,FcsRecordType.Faction);foreign.Ints["fundamental type"]=4;
var engineer=Row(13,FcsRecordType.AiTask);engineer.Ints["enum"]=(int)goal;engineer.Ints["classification"]=(int)TaskPriority.NonUrgent;engineer.Ints["targeting"]=(int)TaskTargetType.Specific;engineer.Ints["ending"]=(int)TaskEndEvent.Nothing;
var ep=Row(14,FcsRecordType.AiPackage);ep.References["Leader AI Goals"]=[new(Id(13),0,24,100)];var et=Row(15,FcsRecordType.SquadTemplate);et.References["AI packages"]=[new(Id(14),0,0,0)];var ec=Row(16,FcsRecordType.Character);
var product=Row(17,FcsRecordType.Item);product.Ints["inventory footprint width"]=1;product.Ints["inventory footprint height"]=1;
var mf=Row(18,FcsRecordType.BuildingFunctionality);mf.Ints["function"]=MachineData.MineFunction;mf.Ints["max operators"]=1;mf.Ints["stat used"]=(int)StatsEnumerated.Labouring;mf.References["produces"]=[new(Id(17),1,0,0)];
var factory=Row(19,FcsRecordType.Building);factory.Ints["max operators"]=1;factory.Floats["output rate"]=2;factory.References["functionality"]=[new(Id(18),0,0,0)];factory.References["construction"]=[new(Id(1),1,0,0)];factory.Floats["build speed mult"]=1;factory.Filenames["destroyed mesh"]="private-synthetic-ruin.mesh";
var raceRecord=Row(20,FcsRecordType.Race);foreach(var rec in new[]{worker,ec}){rec.References["race"]=[new(Id(20),0,0,0)];rec.Ints["NPC class"]=(int)FundamentalType.Civilian;}wt.References["faction"]=[new(Id(4),0,0,0)];wt.References["leader"]=[new(Id(9),1,0,0)];et.References["faction"]=[new(Id(4),0,0,0)];et.References["leader"]=[new(Id(16),1,0,0)];blank.References["faction"]=[new(Id(4),0,0,0)];blank.References["leader"]=[new(Id(9),1,0,0)];
var file=new FcsFile{FileType=FcsFileType.V16,NextId=21,Author="private synthetic",Description="native stock miner, exact native construction primitive and city expansion site"};file.Records.AddRange([stone,fn,quarry,faction,player,town,work,wp,worker,wt,blank,foreign,engineer,ep,et,ec,product,mf,factory,raceRecord]);
if(args.Length is <1 or >2||File.Exists(args[0]))throw new ArgumentException("Fresh scratch FCS only");FcsWriter.WriteFile(file,args[0]);var load=new LoadOrder();load.Entries.Add(new(Mod+".mod",args[0]));var db=GameDatabase.Load(load);
int checks=0;void Check(bool q,string label){if(!q)throw new Exception(label);Console.WriteLine("PASS "+label);checks++;}
bool enabled=typeof(AiSystem).Assembly.GetType("Meitou.Simulation.Ai.RuntimeWorkplace")!=null;
foreach(string mode in new[]{"positive","repair","foreign","paused","no-producer"})Run(mode);
Console.WriteLine($"PASS {checks} detached native runtime workplace checks enabled={enabled}");

void Run(string mode){
 bool repair=mode.StartsWith("repair",StringComparison.Ordinal),blocked=mode=="blocked",coldTest=mode=="cold";
 var start=new Vector3(100,200,100);var sourceAt=start+new Vector3(0,0,40);var workerAt=new Vector3(101,200,260);var buildAt=new Vector3(300,200,100);var zone=WorldLayout.ZoneOf(start.X,start.Z);
 var sourceBuilding=new TownBuilding("native-source-INGAME",Id(3),"native stock quarry",sourceAt,0,false,false,[]){Zone=zone,OwnerFactionId=Id(4),Function=MachineData.MineFunction};
 var data=PopulationData.Create(db,[new TownPlacement("city",Id(6),buildAt,null),new TownPlacement("other-city",Id(6),buildAt+new Vector3(3400,0,0),null)],buildings:new Dictionary<string,List<TownBuilding>>{{"city",[sourceBuilding]}});
 int owner=data.FactionIndex(Id(4)),other=data.FactionIndex(Id(12));var ground=new OpenGroundWalkability((x,_)=>blocked&&x>130&&x<270?-1000:200);
 using var paths=new PathService(ground,true);var movement=new MovementSystem(paths);var construction=new ConstructionSystem(data);var prod=new ProductionSystem(data,new ProductionSettings{UnloadedProduction=false});
 var ext=new SimulationExtensions();ext.GoalTypes[goal]=new(Owner,"private voluntary city engineer");ext.TaskOwners[goal]=Owner;ext.GoalTypes[task]=new(Owner,"private native build delegate");ext.TaskOwners[task]=Owner;
 var ai=new AiSystem(data,new AiSettings{ThinkEveryTicks=5,PackageEveryTicks=5}){Extensions=ext};
 var pilot=new Pilot(db,ext,goal,task,Id(13),Owner,construction,prod,ground,sourceBuilding,repair);
 typeof(SimulationExtensions).GetMethod("Made",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[pilot,new SystemFactory(Owner,"private-native-city-build",SystemAnchor.End,_=>pilot)]);
 using var pop=new PopulationSystem(data,new PopulationSettings{CheckEveryTicks=1,Background=false});
 using var w=new World(new WorldSettings{StartHours=12,Seed=11,PublishSnapshots=false},ground,[movement,..(coldTest?new ITickSystem[]{pop}:[]),ai,prod,construction,pilot]);
 w.Player.Faction=data.PlayerFaction;w.ActiveZones=[zone];w.LoadedZones=[zone];w.RequestedZones=[zone];w.Fixtures.RegisterSite(w,data,0);if(coldTest){w.Commands.Enqueue(new FocusCommand(buildAt){Tick=w.Tick});typeof(PopulationSystem).GetMethod("Ask",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(pop,[zone,20000L]);typeof(PopulationSystem).GetMethod("PublishZones",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(pop,[w,null]);}
 var source=prod.TownWork(w,sourceBuilding,owner)!;var output=source.Output!;
 var b=BuildingBuildData.From(db.Find(Id(19))!);
 BuildSite Make(string id,Vector3 at,int f,bool paused,bool completed)=>new(){Id=id,Record=b.Id,Position=at,Owner=f,LevelTown=data.Sites[0].Town,TownBuilt=true,TownSiteIndex=0,Target=b.Target,Rate=b.Rate,Materials=b.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=completed?m.Required:0}).ToArray(),Paused=paused,Complete=completed,Progress=completed?.4f:0};
 var site=Make(w.Buildings.NewId(zone),buildAt,mode.EndsWith("foreign",StringComparison.Ordinal)?other:owner,mode.EndsWith("paused",StringComparison.Ordinal),repair);w.Buildings.Add(site);
 var decoy=Make(w.Buildings.NewId(zone),start+new Vector3(30,0,0),other,false,false);w.Buildings.Add(decoy);
 var localDecoy=Make(w.Buildings.NewId(zone),start+new Vector3(15,0,-20),owner,true,false);w.Buildings.Add(localDecoy);
 var initialProgress=site.Progress;var initialDeliverable=site.Deliverable;
 (CharacterId id,CharacterCold cold,Squad team) Person(int ID,int record,int template,Vector3 at,int money,StatsEnumerated skill){
   var team=new Squad{Id=ID,TemplateId=Id(template),Faction=owner,Town=0,Money=money};var stats=new CharacterStats();stats[skill]=100;
   var race=RaceData.From(db.Find(Id(20))!,db);var c=new CharacterCold{Race=coldTest?race:null,Medical=coldTest?MedicalState.Create(race,50):null,RecordId=Id(record),Faction=owner,SquadId=ID,NpcClass=FundamentalType.Civilian,Inventory=new Inventory(),Stats=stats};var id=w.Characters.Spawn(new CharacterHot{Alive=true,Health=100,Task=(byte)CharacterTask.Idle,Position=at,MaxSpeed=30,WalkSpeed=15},c,w.Tick);team.Members.Add(id);team.Leader=id;w.Squads.Add(team);return(id,c,team);
 }
 var carrier=Person(8,16,15,sourceAt,300,StatsEnumerated.Engineering);var miner=Person(7,9,mode=="no-producer"||repair?11:10,workerAt,100,StatsEnumerated.Labouring);
 Check(carrier.cold.Ai==null&&miner.cold.Ai==null&&miner.team.AssignedWork==null&&miner.team.Ai==null&&output.Count==0&&source.Inputs.Length==0&&site.Materials.Length==1&&site.Materials[0].Item==Id(1)&&site.TownBuilt&&site.TownSiteIndex==0&&thatTown(owner),mode+" virgin stock miner/engineer, actual city-owned registry and required part");bool thatTown(int f)=>data.FactionOfSite(site.TownSiteIndex)==f;
 var stable=w.LastingIds.GetOrGive(carrier.id);pilot.Bind(carrier.id,carrier.cold,site,source,owner);long chosen=-1,post=-1,op=-1,firstOutput=-1;var lastMiner=workerAt;int minerFrames=0;
 for(int i=0;i<20000;i++){
   w.RunTick(false,false);var row=w.Characters.Next[miner.id.Slot];if(Vector3.Distance(row.Position,lastMiner)>.001f)minerFrames++;lastMiner=row.Position;var mind=miner.cold.Ai;
   if(chosen<0&&mind?.Goal?.Task.Type==TaskType.AutoLabouringMines)chosen=w.Tick;
   if(post<0&&mind?.WorkPost?.Key==sourceBuilding.Key)post=w.Tick;
   if(op<0&&mind?.WorkOperate?.Key==sourceBuilding.Key&&source.Operators>0&&miner.cold.Operating)op=w.Tick;
   if(firstOutput<0&&(output.Count>0||pilot.Picked>0)){firstOutput=w.Tick;Console.WriteLine($"NATIVE_QUARRY_OUTPUT mode={mode} t={w.Tick} choice={chosen} post={post} op={op} minerFrames={minerFrames} output={output.Count}");}
   if(coldTest&&site.Deliverable==1&&site.Progress>.25f&&!site.Complete){Check(pilot.Events.Count(e=>e.Kind==ItemUseKind.BuildingMaterial&&e.Site==site.Id)==1&&carrier.cold.Inventory!.Items.Count==0&&pilot.Picked==1&&pilot.NativeDebited,"cold true consumed prefix with one exact receipt, no remaining cargo");Cold(w,data,ground,zone,sourceBuilding,site,decoy,localDecoy,stable,carrier.cold,carrier.team,source,args[1]);return;}
   if(!site.NeedsWork&&pilot.Ends>0)break;if(i>=5000&&(mode!="positive"&&mode!="repair"&&!coldTest))break;
 }
 if(coldTest)throw new Exception("cold checkpoint prefix not reached");bool expected=mode is "positive" or "repair";var used=pilot.Events.Where(e=>e.Kind==ItemUseKind.BuildingMaterial).ToArray();
 Console.WriteLine($"NATIVE_CITY_RESULT mode={mode} t={w.Tick} start={pilot.Starts} pickup={pilot.Picked} motion={pilot.Frames} end={pilot.Ends} aborts={pilot.Aborts} material={used.Length} progress={site.Progress:R} target={site.Target:R} complete={site.Complete} nativeMachine={w.Machines.Find(site.Id)!=null}");
 Check((mode=="no-producer"||repair)?firstOutput<0&&chosen<0&&post<0:chosen>=0&&post>=0&&op>=0&&firstOutput>=0&&minerFrames>=5,mode+" actual stock producer autonomous choice/post/operation/output or absent");
 Check(expected?pilot.Starts==1&&pilot.NativeStarts==1&&pilot.Ends==1&&pilot.Aborts==0&&pilot.Frames>5&&site.Complete&&!site.NeedsWork&&site.Progress==site.Target:pilot.Starts==0&&pilot.Picked==0&&pilot.Frames==0&&site.Progress==initialProgress&&site.Deliverable==initialDeliverable,mode+" native completion or no work");
 Check(mode=="positive"?pilot.Picked==1&&pilot.NativeDebited&&used is [var u]&&u.Site==site.Id&&u.Record==Id(1)&&u.Amount==1&&site.Deliverable==1&&carrier.cold.Inventory!.Items.Count==0:used.Length==0&&pilot.Picked==0&&carrier.cold.Inventory!.Items.Count==0,mode+" exact real part custody, no repair material invented");
 Check(decoy.Progress==0&&decoy.Deliverable==0&&!decoy.Complete&&localDecoy.Progress==0&&localDecoy.Deliverable==0&&!localDecoy.Complete&&carrier.cold.OrderQueue.Count==0&&carrier.cold.Jobs.Count==0&&miner.cold.Jobs.Count==0&&carrier.team.Money==300,mode+" adjacent own paused/foreign untouched, no player order, purse unchanged");
 Check(!ExactComplete(w,data,decoy,owner)&&!ExactComplete(w,data,localDecoy,owner)&&w.Machines.Find(decoy.Id)==null&&w.Machines.Find(localDecoy.Id)==null,mode+" exact completion registration rejects foreign/paused/unfinished controls without machine creation");if(expected){Check(w.Machines.Find(site.Id)==null,mode+" stock NPC TownBuilt goods machine absent (unsupported native runtime factory authority)");ProbeRuntime(w,data,prod,ai,ground,site,sourceBuilding,source,owner,mode);}else Check(!ExactComplete(w,data,site,owner)&&w.Machines.Find(site.Id)==null,mode+" no registration without exact lawful native completion");
}

string Seal(string path){using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);foreach(var f in Directory.GetFiles(path,"*",SearchOption.AllDirectories).Order(StringComparer.Ordinal)){h.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(path,f)+"\0"));h.AppendData(SHA256.HashData(File.ReadAllBytes(f)));}return Convert.ToHexString(h.GetHashAndReset());}
void Cold(World warm,PopulationData data,IWalkability ground,ZoneCoordinate zone,TownBuilding sourceBuilding,BuildSite site,BuildSite foreignSite,BuildSite pausedSite,LastingId stable,CharacterCold original,Squad team,Machine source,string archive){
 if(Directory.Exists(archive))throw new Exception("fresh detached cold root only");
 TownPlacement[] placements=[new("city",Id(6),site.Position,null)];var options=new SaveCaptureOptions{Placements=placements,DataFiles=db.Files,Seed=warm.Seed};
 var prepared=SaveCapture.PrepareBase(data,null,options);
 var file=new SaveFile();var list=new FcsRecord{Id=1,StringId=WorldLevelData.BuildingListId,Name="0",RecordType=FcsRecordType.InstanceCollection};file.Records.Add(list);
 var decl=new FcsRecord{Id=2,StringId=sourceBuilding.InstanceId+"-S23",Name="0",RecordType=FcsRecordType.GamestateBuilding};decl.Strings["owner faction ID"]=Id(4);decl.Bools["is complete"]=true;new Hand((int)FcsRecordType.Building,SaveZone.ContainerIdOf(zone),400,2,102).Write(decl,"handle");file.Records.Add(decl);var pos=new FcsInstance{Id=sourceBuilding.InstanceId,Target=sourceBuilding.BuildingId,Position=sourceBuilding.Position,Rotation=Quaternion.Identity};pos.States.Add(decl.StringId);list.Instances.Add(pos);file.Data.NextId=100;prepared.Game.Zones.Add(zone,new SaveZone(zone,file));prepared.Game.UpdateDerived();
 var checkpoint=SaveCapture.Capture(warm,data,new SaveClock((int)(warm.GameHours/24),(int)(warm.GameHours%24),(int)((warm.GameHours%1)*60)),null,options,prepared);checkpoint.Write(archive);string seal=Seal(archive);var disk=SaveGame.Load(archive);
 var ids=SaveLastingIds.Read(disk.LastingIds!)??throw new Exception("native ids absent");var savedActor=disk.Characters.Single(x=>x.Handle==ids.Entries.Single(e=>e.Id==stable.Value).Hand);Check(savedActor.Platoon.Money==team.Money,"cold actual native durable same actor and purse in disk");
 using var paths=new PathService(ground,true);var movement=new MovementSystem(paths);using var pop=new PopulationSystem(data,new PopulationSettings{CheckEveryTicks=1,Background=false});var prod=new ProductionSystem(data,new ProductionSettings{UnloadedProduction=false});var construction=new ConstructionSystem(data);var ext=new SimulationExtensions();ext.GoalTypes[goal]=new(Owner,"private voluntary city engineer");ext.TaskOwners[goal]=Owner;ext.GoalTypes[task]=new(Owner,"private native build delegate");ext.TaskOwners[task]=Owner;var ai=new AiSystem(data,new AiSettings{ThinkEveryTicks=5,PackageEveryTicks=5}){Extensions=ext};
 var pilot=new Pilot(db,ext,goal,task,Id(13),Owner,construction,prod,ground,sourceBuilding,false,true);
 typeof(SimulationExtensions).GetMethod("Made",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[pilot,new SystemFactory(Owner,"private-native-city-build-cold",SystemAnchor.End,_=>pilot)]);
 using var w=new World(new WorldSettings{Seed=warm.Seed,PublishSnapshots=false},ground,[movement,pop,ai,prod,construction,pilot]);SaveLoader.Load(w,disk,data,new SaveLoadOptions{Placements=placements});w.ActiveZones=[zone];w.LoadedZones=[zone];w.RequestedZones=[zone];
 w.Commands.Enqueue(new FocusCommand(site.Position){Tick=w.Tick});for(int i=0;i<480&&w.LastingIds.Find(stable).IsNone;i++)w.RunTick(false,false);
 var actor=w.LastingIds.Find(stable);if(actor.IsNone)throw new Exception("native cold exact NPC not restored");var c=w.Characters.Cold(actor.Slot)!;var nativeTeam=w.Squads.Find(c.SquadId)!;var fresh=w.Buildings.Find(site.Id)??throw new Exception("native cold exact city buildsite not restored");
 Check(!ReferenceEquals(fresh,site)&&fresh.TownBuilt&&fresh.TownSiteIndex==site.TownSiteIndex&&fresh.Owner==site.Owner&&fresh.Record==site.Record&&fresh.Position==site.Position&&fresh.Progress==site.Progress&&fresh.Deliverable==site.Deliverable&&!fresh.Complete,"native cold exact authored buildsite/owner/material/progress restored");
 Check(c.LastingId==stable&&c.RecordId==original.RecordId&&c.Faction==original.Faction&&nativeTeam.TemplateId==team.TemplateId&&nativeTeam.Money==team.Money&&c.Inventory!.All().Count()==0,"native cold exact actor, zero consumed cargo, same purse");
 Console.WriteLine($"NATIVE_CITY_COLD_PREFIX t={w.Tick} stable={stable} progress={fresh.Progress:R} material={fresh.Deliverable} save={seal}");
 var restoredSource=prod.TownWork(w,sourceBuilding,site.Owner)!;pilot.Bind(actor,c,fresh,restoredSource,site.Owner,w.Characters.Next[actor.Slot].Position);
 for(int i=0;i<15000;i++){w.RunTick(false,false);if(fresh.Complete&&pilot.Ends>0)break;}
 Check(fresh.Complete&&fresh.Progress==fresh.Target&&fresh.Deliverable==1&&pilot.Starts==1&&pilot.NativeStarts==1&&pilot.Ends==1&&pilot.Aborts==0&&pilot.Picked==0&&pilot.Events.All(e=>e.Kind!=ItemUseKind.BuildingMaterial)&&c.Inventory!.All().Count()==0,"native cold same NPC selected fresh role, no duplicate pickup/material; native completion");
 Check(w.Buildings.Find(foreignSite.Id) is {Progress:0,Deliverable:0,Complete:false}&&w.Buildings.Find(pausedSite.Id) is {Progress:0,Deliverable:0,Paused:true,Complete:false}&&Seal(archive)==seal,"cold both exact adjacent sites unchanged, sealed checkpoint immutable");
 Console.WriteLine($"NATIVE_CITY_COLD_FINISH t={w.Tick} stable={stable} progress={fresh.Progress:R} starts={pilot.Starts} newMaterials=0 sha={seal}");Check(w.Machines.Find(fresh.Id)==null,"cold completed runtime goods machine not automatically registered");ProbeRuntime(w,data,prod,ai,ground,fresh,sourceBuilding,restoredSource,fresh.Owner,"cold-complete");
}
bool ExactComplete(World w,PopulationData data,BuildSite s,int owner){
 if(w.Settings.Server!=null||w.Walkability is not OpenGroundWalkability||owner<0||w.Players.Of(owner)!=null||!ReferenceEquals(w.Buildings.Find(s.Id),s)||!s.TownBuilt||s.TownSiteIndex<0||s.TownSiteIndex>=data.Sites.Count||data.FactionOfSite(s.TownSiteIndex)!=owner||s.Owner!=owner||s.LevelPlacement!=null||s.Container!=null||s.Hibernated||s.Paused||s.Destroyed||s.Ruined||!s.Complete||s.NeedsWork||s.Progress!=s.Target||s.Target<=0||s.Deliverable!=s.Target||db.Find(s.Record) is not {Type:FcsRecordType.Building} record||w.ActiveZones?.Contains(s.Zone)!=true||w.LoadedZones?.Contains(s.Zone)!=true||w.RequestedZones?.Contains(s.Zone)!=true||w.Walkability.AwaitsMesh(s.Position.X,s.Position.Z)||!w.Walkability.IsOnSurface(s.Position.X,s.Position.Z,s.Position.Y))return false;
 var authored=BuildingBuildData.From(record);return authored.Id==s.Record&&authored.Target==s.Target&&authored.Materials.Count==s.Materials.Length&&authored.Materials.All(m=>s.Materials.Count(x=>x.Item==m.Item&&x.Required==m.Required&&x.Delivered==x.Required)==1)&&data.Sites[s.TownSiteIndex].Buildings.All(b=>b.Key!=s.Id&&b.InstanceId!=s.Id);
}
void ProbeRuntime(World w,PopulationData data,ProductionSystem prod,AiSystem ai,IWalkability ground,BuildSite site,TownBuilding sourceBuilding,Machine source,int owner,string mode){
 Check(ExactComplete(w,data,site,owner),mode+" exact actual native completion and authored material");
 Check(w.Machines.Find(site.Id)==null&&ai.WorkSlots(site.Id)==null,mode+" before registration no runtime machine or workplace");
 var m=prod.Ensure(w,site)??throw new Exception("Ensure refused");var exact=m.Output!;
 Check(ReferenceEquals(m,prod.Ensure(w,site))&&exact.Count==0&&m.Operators==0,mode+" stock native empty exact machine, no seed");
 var adapter=typeof(AiSystem).Assembly.GetType("Meitou.Simulation.Ai.RuntimeWorkplace");
 bool Admit() => adapter?.GetMethod("Admit")?.Invoke(null,[w,data,site]) is true;
 if(enabled){
   site.Paused=true;Check(!Admit(),mode+" paused registration refused");site.Paused=false;
   site.Destroyed=true;Check(!Admit(),mode+" destroyed registration refused");site.Destroyed=false;
   int old=site.Owner;site.Owner=data.FactionIndex(Id(12));Check(!Admit(),mode+" foreign registration refused");site.Owner=old;
   Check(Admit()&&!Admit(),mode+" exact owner registered once, duplicate admission refused");
   Check(prod.TownGoods(w,site.Id) is {} goods&&goods.Owner==owner&&goods.Building==site.Id,mode+" stock native world-aware goods authority exact owner");
 }else Check(!Admit()&&prod.TownGoods(w,site.Id)==null,mode+" default compile disabled no native authority expansion");
 (CharacterId id, CharacterCold cold, Squad team) Worker(int id,int faction,int town,Vector3 start){
   var squad=new Squad{Id=id,TemplateId=Id(10),Faction=faction,Town=town,Money=100,AssignedWork=site.Id};
   var stats=new CharacterStats();stats[StatsEnumerated.Labouring]=100;var race=RaceData.From(db.Find(Id(20))!,db);var c=new CharacterCold{Race=race,Medical=MedicalState.Create(race,50),RecordId=Id(9),Faction=faction,SquadId=id,NpcClass=FundamentalType.Civilian,Inventory=new Inventory(),Stats=stats};var worker=w.Characters.Spawn(new CharacterHot{Alive=true,Health=100,Task=(byte)CharacterTask.Idle,Position=start,MaxSpeed=30,WalkSpeed=15},c,w.Tick);
   squad.Members.Add(worker);squad.Leader=worker;w.Squads.Add(squad);return(worker,c,squad);
 }
 var start=site.Position+new Vector3(180,0,45);var foreign=Worker(78,data.FactionIndex(Id(12)),site.TownSiteIndex,start+new Vector3(0,0,20));var visitor=Worker(79,owner,1,start+new Vector3(0,0,-20));Check(data.Sites.Count==2&&data.FactionOfSite(1)==owner,mode+" distinct actual same-faction foreign-town worker control");
 for(int n=0;n<12;n++)w.RunTick(false,false);
 Check(enabled?ai.WorkSlots(site.Id) is {Held:0,Max:1}&&!ai.HoldWorkSlot(w,site.Id,foreign.id)&&!ai.HoldWorkSlot(w,site.Id,visitor.id):ai.WorkSlots(site.Id)==null&&!ai.HoldWorkSlot(w,site.Id,foreign.id)&&!ai.HoldWorkSlot(w,site.Id,visitor.id),mode+" foreign and other-town cannot reserve actual free runtime workplace slot");
 var worker=Worker(77,owner,site.TownSiteIndex,start);
 long choose=-1,post=-1,operate=-1,output=-1;var prev=start;int motion=0;
 bool IsExact(TownBuilding? b)=>b?.RuntimeKey==site.Id;
 for(int n=0;n<5000;n++){
   w.RunTick(false,false);var row=w.Characters.Next[worker.id.Slot];if(Vector3.Distance(row.Position,prev)>.001f)motion++;prev=row.Position;
   var a=worker.cold.Ai;if(choose<0&&a?.Goal?.Task.Type==TaskType.AutoLabouringMines)choose=w.Tick;
   if(post<0&&IsExact(a?.WorkPost))post=w.Tick;
   if(operate<0&&IsExact(a?.WorkOperate)&&m.Operators>0&&worker.cold.Operating)operate=w.Tick;
   if(output<0&&exact.Count>0)output=w.Tick;
   CheckSilent(!IsExact(foreign.cold.Ai?.WorkPost)&&!IsExact(foreign.cold.Ai?.WorkOperate)&&!IsExact(visitor.cold.Ai?.WorkPost)&&!IsExact(visitor.cold.Ai?.WorkOperate)&&worker.cold.Jobs.Count==0&&worker.cold.OrderQueue.Count==0&&worker.team.Money==100&&foreign.team.Money==100&&visitor.team.Money==100&&w.Machines.Find("townwork:"+site.Id)==null&&ReferenceEquals(w.Machines.Find(site.Id),m));
   if(enabled&&output>=0)break;
 }
 bool pass=enabled?choose>=0&&post>=0&&operate>=0&&output>=0&&motion>5&&exact.Count==1&&ai.WorkSlots(site.Id) is {Held:1,Max:1}:post<0&&operate<0&&output<0&&exact.Count==0&&ai.WorkSlots(site.Id)==null;
 Console.WriteLine($"DIAG goal={worker.cold.Ai?.Goal?.Task.Type} workTown={worker.cold.Ai?.WorkTown} actualPost={worker.cold.Ai?.WorkPost?.Key} actualOperate={worker.cold.Ai?.WorkOperate?.Key} slots={ai.WorkSlots(site.Id)} progress={exact.Progress}");
 Console.WriteLine($"NATIVE_RUNTIME_WORKPLACE mode={mode} enabled={enabled} choose={choose} post={post} operate={operate} outputTick={output} output={exact.Count} motion={motion} owner={site.Owner} town={site.TownSiteIndex} runtime={site.Id} item={exact.Recipe.Item}");
 Check(pass,mode+" native autonomous choose/post/operate/first actual output or default untouched");
 if(enabled){
   int retained=exact.Count;float progress=exact.Progress;site.Paused=true;
   for(int n=0;n<200;n++)w.RunTick(false,false);
   Console.WriteLine($"PAUSE_DIAG retained={retained}/{exact.Count} progress={progress}/{exact.Progress} slots={ai.WorkSlots(site.Id)} post={worker.cold.Ai?.WorkPost?.Key} operate={worker.cold.Ai?.WorkOperate?.Key} opcount={m.Operators} operating={worker.cold.Operating}");
   Check(exact.Count==retained&&exact.Progress==progress&&ai.WorkSlots(site.Id)==null&&!IsExact(worker.cold.Ai?.WorkOperate),mode+" post-admission pause invalidates stale holder and blocks all work");
   site.Paused=false;site.Destroyed=true;
   for(int n=0;n<200;n++)w.RunTick(false,false);
   Check(exact.Count==retained&&exact.Progress==progress&&ai.WorkSlots(site.Id)==null&&!IsExact(worker.cold.Ai?.WorkOperate),mode+" post-admission destruction blocks native work without new stock");
 }
}
void CheckSilent(bool q){if(!q)throw new Exception("cross-faction/alias/purse/work invariant");}

sealed class Pilot(GameDatabase db,SimulationExtensions ext,TaskType role,TaskType buildRow,string roleId,string modOwner,ConstructionSystem construction,ProductionSystem production,IWalkability ground,TownBuilding sourceBuilding,bool repair,bool resume=false):ITickSystem,IChooserOwner,IModGoal,ITaskOwner,ITaskHandler,IItemUseObserver
{
 public int Starts,NativeStarts,Picked,Ends,Frames,Aborts;public bool NativeDebited;public List<ItemUsed> Events{get;}=[];bool offer;CharacterId actor;CharacterCold original=null!;BuildSite site=null!;Machine source=null!;int faction;Vector3 last;ItemInstance? token;
 delegate int NativeTake(ConstructionSystem system,World w,Machine machine,Inventory inv,string record,int limit);
 static readonly NativeTake Take=typeof(ConstructionSystem).GetMethod("TakeFrom",BindingFlags.Instance|BindingFlags.NonPublic)!.CreateDelegate<NativeTake>();
 public void Bind(CharacterId a,CharacterCold c,BuildSite b,Machine m,int f,Vector3? at=null){actor=a;original=c;site=b;source=m;faction=f;last=at??sourceBuilding.Position;}
 public void Register(ChooserRegistry r)=>r.Goal(role,this);public void RegisterTasks(TaskHandlers t)=>t.Register(buildRow,this);
 bool Dry(PathResult p,Vector3 a,Vector3 b){if(!p.Found||p.IsProvisional||p.Unreachable||p.Points.Count<2||p.Points[0]!=a||p.Points[^1]!=b)return false;for(int i=1;i<p.Points.Count;i++){Vector3 x=p.Points[i-1],y=p.Points[i];int n=Math.Max(1,(int)MathF.Ceiling(Vector3.Distance(x,y)/5));for(int j=0;j<=n;j++){Vector3 k=Vector3.Lerp(x,y,(float)j/n);if(!ground.IsOnSurface(k.X,k.Z,k.Y)||ground.AwaitsMesh(k.X,k.Z))return false;}}return true;}
 bool Gate(World w,out int slot){
   slot=-1;if(site==null||!site.NeedsWork||site.Paused||site.Owner!=faction||!site.TownBuilt||!ReferenceEquals(w.Buildings.Find(site.Id),site)||!RoleSafety.Owned(db,ext,role,roleId,modOwner)||ext.TaskOwners.GetValueOrDefault(buildRow)!=modOwner||!w.Characters.TryResolveNext(actor,out slot)||!w.Characters.IsAlive(actor)||w.Characters.Cold(slot)!=original||original.IsPlayer||original.Faction!=faction||original.InCombat||original.Fleeing||original.IsImprisoned||original.SlaveOwner>=0||original.SlaveState!=0||original.Jobs.Count!=0||original.OrderQueue.Count!=0||!original.CarriedBy.IsNone||!original.Carrying.IsNone||original.Ai is not {} mind||mind.Squad.Ai is not {Current:{}} board)return false;
   var r=AiSystem.RoleOf(w,mind.Squad,actor,original);if(!RoleSafety.Admitted(board.RelaxWithLeader.Of(w,r)??board.Roles[(int)r],mind.RaceGoals,role,roleId,w.Hour))return false;
   var at=w.Characters.Next[slot].Position;var z=WorldLayout.ZoneOf(at.X,at.Z);if(w.ActiveZones?.Contains(z)!=true||w.LoadedZones?.Contains(z)!=true||w.RequestedZones?.Contains(z)!=true||!ground.IsOnSurface(at.X,at.Z,at.Y)||ground.InteriorNear(at,4)!=null)return false;
   if(NativeStarts==0){var forward=ground.FindPath(at,site.Position);var back=ground.FindPath(site.Position,at);if(!Dry(forward,at,site.Position)||!Dry(back,site.Position,at))return false;}
   if(repair)return site.Complete&&site.Deliverable==site.Target&&original.Inventory!.Items.Count==0&&(NativeStarts!=0||construction.EngineerWork(w,slot)?.Site==site);
   if(resume)return site.Deliverable==1&&site.Progress>0&&original.Inventory!.All().Count()==0&&(NativeStarts!=0||construction.EngineerWork(w,slot)?.Site==site);
   if(site.Deliverable>0)return site.Deliverable==1&&token!=null&&original.Inventory!.Items.Count==0&&Events.Count(e=>e.Kind==ItemUseKind.BuildingMaterial&&e.Site==site.Id&&e.Record==token.Record&&e.Amount==1)==1;
   if(Picked==1)return token!=null&&original.Inventory!.Items.SingleOrDefault()==token&&(NativeStarts!=0||construction.EngineerWork(w,slot)?.Site==site);
   return original.Inventory!.Items.Count==0&&at==sourceBuilding.Position&&ReferenceEquals(w.Machines.Find(source.Site),source)&&production.TownGoods(source.Site) is {} goods&&goods.Owner==faction&&goods.Building==sourceBuilding.Key&&goods.Position==at&&source.Output is {Count:>0} o&&site.Materials.Single().Item==o.Recipe.Item&&site.Materials.Single().Required-site.Materials.Single().Delivered==1;
 }
 public void Schedule(World w){offer=Gate(w,out _);if(!offer&&site is {NeedsWork:true}&&NativeStarts==1&&Aborts==0&&w.Characters.TryResolveNext(actor,out var sl)&&original.Running is {Source:TaskSource.Goal,Row:var row,Site:var id}&&row==buildRow&&id==site.Id&&ModGoals.Holds(w,sl,role)){TaskStart.End(w,sl,TaskEnd.Stopped);Aborts++;}}
 public float Desire(in ModGoalAsk a)=>offer&&a.Id==actor&&a.Type==role&&a.Targeting==TaskTargetType.Specific&&!a.PlayerSide&&!a.InCombat&&(a.Self.Task==(byte)CharacterTask.Idle||a.Running&&a.RunningRow==buildRow)?1:0;
 public bool Start(World w,in ModGoalStart a){if(Starts!=0||!Gate(w,out var slot)||a.Id!=actor||a.Slot!=slot||!RoleSafety.Selected(original.Ai?.Goal,role,roleId,a.Targeting,w.Hour))return false;Starts++;return true;}
 public void SlowWorld(World w){
   if(Starts==0||!ModGoals.Holds(w,actor.Slot,role))return;
   var at=w.Characters.Next[actor.Slot].Position;var step=Vector3.Distance(at,last);if(step>30*w.TickSeconds+.01f){if(original.Running is {Source:TaskSource.Goal,Row:var row,Site:var id}&&row==buildRow&&id==site.Id){TaskStart.End(w,actor.Slot,TaskEnd.Stopped);Aborts++;}throw new Exception("teleport-sized engineer motion");}if(step>.001f)Frames++;last=at;
   if(NativeStarts!=0)return;
   if(!Gate(w,out var slot)||original.Ai?.Duty?.Task.Id!=roleId)throw new Exception("lost exact native construction scope");
   if(!repair&&!resume){var o=source.Output!;int before=o.Count;string record=o.Recipe.Item;if(!original.Inventory!.HasRoomFor(production.Items.Create(record,1)!))throw new Exception("native one unit won't fit");if(Take(construction,w,source,original.Inventory,record,1)!=1||o.Count!=before-1||original.Inventory.Items.SingleOrDefault() is not {} item||item.Record!=record||item.Quantity!=1)throw new Exception("native exact stock debit failed");token=item;NativeDebited=true;Picked++;Console.WriteLine($"NATIVE_CITY_PICKUP tick={w.Tick} realOutput={before}->{o.Count} bag=1 record={record}");}
   if(!Gate(w,out slot)||construction.EngineerWork(w,slot)?.Site!=site||TaskStart.Start(w,slot,new TaskRequest(CharacterTask.Build,buildRow,TaskSource.Goal){Site=site.Id})!=StartResult.Started)throw new Exception("native exact build denied after pickup");
 }
 public void Start(World w,int s,in TaskRequest r){if(w.Characters.IdOf(s)!=actor||r.Row!=buildRow||r.Task!=CharacterTask.Build||r.Source!=TaskSource.Goal||r.Site!=site.Id||!ModGoals.Holds(w,s,role))throw new Exception("foreign build delegated");NativeStarts++;((ITaskHandler)construction).Start(w,s,r);}
 public void End(World w,int s,CharacterTask t,TaskEnd why)=>((ITaskHandler)construction).End(w,s,t,why);public bool Done(World w,int s,CharacterTask t)=>((ITaskHandler)construction).Done(w,s,t);
 public void End(World w,int s,CharacterId id,TaskType t,ModGoalEnd why){if(id!=actor||t!=role)throw new Exception("foreign native role end");Ends++;}
 public void ItemUsedUp(World w,in ItemUsed e)=>Events.Add(e);
}
