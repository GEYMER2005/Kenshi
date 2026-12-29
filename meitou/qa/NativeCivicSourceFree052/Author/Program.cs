using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

const string Lab=@"D:\Kenshi-LEB-Test", Mod="LEBCivicSourceFree052QA", Zone="44.11";
const string House="4092-TwoStorey.mod",Silo="1930-gamedata.base";
string Id(int i)=>$"{i}-{Mod}.mod";
string Place(int i)=>$"{i}-{Mod}-INGAME";
string Key(int i)=>$"{Zone}:{Place(i)}";
string State(int i)=>Place(i)+"-State";
if(!OperatingSystem.IsWindows()||args.Length!=1)throw new ArgumentException("One exact D package expected");
var output=Path.GetFullPath(args[0]);var game=Path.Combine(Lab,"game");var gd=Path.Combine(game,"data","gamedata.base");var fp=Path.Combine(Lab,"checkpoint","test-file-fingerprints.json");
if(Path.GetDirectoryName(output)!=Lab||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(output),@"\ACivicSourceFree052-Package-[0-9]{8}-[0-9]{9}\z")||Path.Exists(output))throw new InvalidOperationException("Fresh physical D output expected");
foreach(var p in new[]{Lab,game,Path.GetDirectoryName(gd)!,gd,Path.GetDirectoryName(fp)!,fp})if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Redirected lab input");
string Sha(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
using(var f=JsonDocument.Parse(File.ReadAllText(fp)))if(Sha(gd)!=f.RootElement.GetProperty("steamGameData").GetString())throw new InvalidOperationException("Wrong native base data");
var install=GameInstall.Open(game);var order=LoadOrder.BaseGame(install);var vanilla=GameDatabase.Load(order);var baseWorld=WorldLevelData.Load(install,order,true);var terrain=TerrainHeightmap.Open(install);
var beforeTowns=baseWorld.Towns().ToDictionary(x=>x.InstanceId);var beforeBuildings=baseWorld.BuildingListEntries().ToDictionary(x=>x.Key);
if(Enumerable.Range(18205700,20).Any(i=>vanilla.Find(Id(i))!=null||beforeTowns.ContainsKey(Place(i))||beforeBuildings.ContainsKey(Key(i))))throw new InvalidOperationException("Namespace collision");
Vector3 At(float x,float z)=>new(x,terrain.BuildingGroundAt(x,z),z);
float Xz(Vector3 a,Vector3 b)=>Vector2.Distance(new(a.X,a.Z),new(b.X,b.Z));
var centre=At(56600,-94020);var machine=At(56595,-93945);var residence=At(56690,-94012);var points=new[]{centre,machine,residence};
float clearance=points.Min(p=>beforeBuildings.Values.Min(q=>Xz(p,q.Position)));float townClearance=beforeTowns.Values.Min(q=>Xz(centre,q.Position));
float slope=points.Max(q=>new[]{At(q.X+16,q.Z),At(q.X-16,q.Z),At(q.X,q.Z+16),At(q.X,q.Z-16)}.Max(h=>MathF.Abs(h.Y-q.Y)));
if(points.Any(p=>!float.IsFinite(p.Y)||WorldLayout.ZoneOf(p.X,p.Z).ToString()!=Zone||Xz(p,centre)>130)||Xz(machine,residence)<90||clearance<250||townClearance<1200||slope>12)throw new InvalidOperationException("Unsafe local authored geometry");
FcsRecord Clone(string from,int n,string name){var r=(vanilla.Find(from)??throw new InvalidOperationException("Native record missing")).ToFcsRecord();r.Id=n;r.StringId=Id(n);r.Name=name;return r;}
void Only(FcsRecord r,params string[] keys){foreach(var k in r.References.Keys.Where(k=>!keys.Contains(k,StringComparer.Ordinal)).ToArray())r.References.Remove(k);}
void Link(FcsRecord r,string list,string target,int v0=0,int v1=0,int v2=0){if(!r.References.TryGetValue(list,out var links)){links=[];r.References.Add(list,links);}links.Add(new(target,v0,v1,v2));}
var town=Clone("55651-rebirth.mod",18205701,"LEB QA Source-Free Civic Mill");Only(town);Link(town,"faction",Id(18205702));Link(town,"residents",Id(18205705),1,1);
town.Floats["size radius"]=160;town.Floats["town radius mult"]=1;town.Floats["no-foliage range"]=0;town.Ints["nest resident population"]=0;town.Ints["num centrepoints"]=0;town.Bools["residents override"]=true;town.Bools["spawn in town centre"]=false;town.Bools["is public"]=false;town.Bools["is secret"]=true;town.Bools["distant mesh"]=false;
var faction=Clone("defaultEmpireFactionSID",18205702,"LEB QA Independent Free Civilian Mill");Only(faction);faction.Ints["roaming population"]=0;faction.Bools["anti slavery"]=true;faction.Bools["offers bounties"]=false;
var worker=Clone("43929-rebirth.mod",18205704,"LEB QA Free Mill Volunteer");Only(worker,"clothing");worker.Ints["NPC class"]=4;worker.Ints["slave"]=0;foreach(var k in new[]{"money min","money max","money item min","money item max"})worker.Ints[k]=0;worker.Bools["is trader"]=false;
var squad=Clone("43928-rebirth.mod",18205705,"LEB QA Voluntary Mill Resident");Only(squad);squad.Strings["layout interior"]="";squad.Strings["layout exterior"]="";Link(squad,"leader",Id(18205704),1,100);Link(squad,"faction",Id(18205702));Link(squad,"building",House);Link(squad,"AI packages",Id(18205706));foreach(var k in new[]{"public day","public night","patrol approaches towns","roaming military","is trader"})squad.Bools[k]=false;squad.Bools["dont multiply"]=true;squad.Ints["building designation"]=0;squad.Ints["vendors fill total amount"]=0;squad.Ints["vendor money"]=0;
var package=Clone("42198-rebirth.mod",18205706,"LEB QA Free Native Work and Home");const string work="5261-gamedata.base",home="1136-gamedata.base";
var goals=package.References["Leader AI Goals"].Where(g=>g.TargetStringId is work or home).ToList();if(goals.Count!=2||vanilla.Find(work)?.GetInt("enum")!=189||vanilla.Find(home)?.GetInt("enum")!=43)throw new InvalidOperationException("Native role rows changed");Only(package);package.References.Add("Leader AI Goals",goals);
var start=Clone("1533659-rebirth.mod",18205708,"LEB QA Source-Free Flour Scout");if(start.Bools["force start pos"]||start.References["squad"].Single().TargetStringId!="1533660-rebirth.mod")throw new InvalidOperationException("Wrong native spectator template");Only(start,"squad");Link(start,"town",Id(18205701));start.Bools["force start pos"]=false;start.Ints.Remove("start pos X");start.Ints.Remove("start pos Z");start.Ints["money"]=750; // unchanged authentic Empire Citizen purse, not goods or income; no actual commerce in this package.
var modDir=Path.Combine(output,Mod);var levels=Path.Combine(modDir,"leveldata");Directory.CreateDirectory(levels);var mod=Path.Combine(modDir,Mod+".mod");var dbFile=new FcsFile{FileType=(FcsFileType)16,Author="LEB QA",Description="Private source-free grain mill; no item or job staging",Version=1,NextId=18205709};dbFile.Records.AddRange([town,faction,worker,squad,package,start]);FcsWriter.WriteFile(dbFile,mod);
FcsRecord R(FcsRecordType type,string id)=>new(){RecordType=type,StringId=id,Name="0"};
FcsInstance I(int i,string target,Vector3 pos){var instance=new FcsInstance{Id=Place(i),Target=target,Position=pos,Rotation=Quaternion.Identity};instance.States.Add(State(i));return instance;}
FcsRecord BuildingState(int i){var s=R(FcsRecordType.GamestateBuilding,State(i));foreach(var k in new[]{"is complete","is complete0","is outside"})s.Bools[k]=true;foreach(var k in new[]{"destroyed","foliage","locked0","wants lock0","broken0","is inside building"})s.Bools[k]=false;foreach(var k in new[]{"owner faction ID","owner faction ID0"})s.Strings[k]=Id(18205702);return s;}
void Level(string name,params FcsRecord[] records){var f=new FcsFile{FileType=(FcsFileType)16};f.Records.AddRange(records);using var stream=File.Open(Path.Combine(levels,name),FileMode.CreateNew);new LevelFile{Format=16,Data=f}.Write(stream);}
var buildings=R(FcsRecordType.InstanceCollection,"0-buildinglist");buildings.Instances.Add(I(18205703,Silo,machine with{Y=0}));buildings.Instances.Add(I(18205707,House,residence with{Y=0}));Level("zone."+Zone+".zone",buildings,BuildingState(18205703),BuildingState(18205707));
var towns=R(FcsRecordType.GamestateTownInstanceList,"0-townlist");towns.Instances.Add(I(18205700,Id(18205701),centre));var ts=R(FcsRecordType.GamestateTown,State(18205700));ts.Strings["instance"]=Place(18205700);Level("leveldata.level",towns,ts);
if(!FcsReader.ReadFile(mod).Records.Select(r=>r.StringId).ToHashSet().SetEquals(dbFile.Records.Select(r=>r.StringId)))throw new InvalidOperationException("Native FCS record roundtrip mismatch");
order.Entries.Add(new(Path.GetFileName(mod),mod));var merged=GameDatabase.Load(order);var world=WorldLevelData.Load(install,order,true);var afterTowns=world.Towns().ToDictionary(t=>t.InstanceId);var afterBuildings=world.BuildingListEntries().ToDictionary(t=>t.Key);
if(afterTowns.Count!=beforeTowns.Count+1||beforeTowns.Any(x=>!afterTowns.TryGetValue(x.Key,out var n)||n.TownId!=x.Value.TownId||n.Position!=x.Value.Position)||afterBuildings.Count!=beforeBuildings.Count+2||beforeBuildings.Any(x=>!afterBuildings.TryGetValue(x.Key,out var n)||n.BuildingId!=x.Value.BuildingId||n.Position!=x.Value.Position||n.Rotation!=x.Value.Rotation)||!afterTowns.TryGetValue(Place(18205700),out var added)||added.TownId!=Id(18205701)||added.Position!=centre)throw new InvalidOperationException("Existing native placements changed");
var before=TownBuildings.Build(vanilla,baseWorld,new BuildingLayouts(vanilla,baseWorld.Interiors),terrain.BuildingGroundAt,true);var after=TownBuildings.Build(merged,world,new BuildingLayouts(merged,world.Interiors),terrain.BuildingGroundAt,true);
var prior=before.SelectMany(t=>t.Value.Select(q=>(q.Key,Town:t.Key))).ToHashSet();var current=after.SelectMany(t=>t.Value.Select(q=>(q.Key,Town:t.Key))).ToHashSet();if(!prior.IsSubsetOf(current)||!after.TryGetValue(Place(18205700),out var owned)||owned.Count!=2)throw new InvalidOperationException("Owner resolution changed");
TownBuilding Exact(int i,string record,Vector3 at){if(owned.Where(x=>x.Key==Key(i)).ToArray() is not [var b]||current.Count(x=>x.Key==b.Key)!=1||b.BuildingId!=record||b.OwnerFactionId!=Id(18205702)||b.IsShop||Xz(b.Position,at)>.1||Math.Abs(b.Position.Y-at.Y)>5)throw new InvalidOperationException("Wrong native site");return b;}
var mill=Exact(18205703,Silo,machine);var house=Exact(18205707,House,residence);var data=MachineData.From(merged,merged.Find(mill.BuildingId)!);
if(data is not {IsProducer:true,Unattended:false,Farm:null,Craft:null,PowerOutput:0,Output:{Item:"1932-gamedata.base",Capacity:>0}}||data.Inputs is not [{Item:"1913-gamedata.base",Rate:10,Capacity:>=10}]||mill.CanHouse||mill.HasInterior||!house.CanHouse||!house.HasInterior||MachineData.From(merged,merged.Find(house.BuildingId)!) is {Output:{}})throw new InvalidOperationException("Not exact native flour/sole non-source building");
var townData=TownData.From(merged.Find(Id(18205701))!);var ownerData=FactionData.From(merged.Find(Id(18205702))!);var residents=ResidentHomes.Assign(merged,townData,ownerData,owned,"204-gamedata.base");
if(!townData.ResidentsOverride||ResidentHomes.DefaultResident(townData,ownerData)!=null||ResidentHomes.Entries(townData,ownerData) is not [{V0:1} entry]||entry.Id!=Id(18205705)||residents is not [(var h,var team)]||h.Key!=house.Key||team.Leader?.Id!=Id(18205704)||team.Squad.Count!=0||team.Squad2.Count!=0||team.Slaves.Count!=0||team.Prisoners.Count!=0||team.Housemates.Count!=0||team.AiPackages is not [var ai]||ai.Id!=Id(18205706))throw new InvalidOperationException("Native one-resident free role mismatch");
var aiDb=new AiDatabase(merged);var decoded=aiDb.Packages(team);if(decoded is not [var workPackage]||aiDb.Problems!=0||!workPackage.Package.Goals(AiRole.Leader).Select(g=>(int)g.Task.Type).Order().SequenceEqual(new[]{43,189})||workPackage.Package.Goals(AiRole.Leader).Any(g=>g.Weight<=0||g.Start!=0||g.End!=24))throw new InvalidOperationException("Native decoded voluntary work mismatch");
var pop=PopulationData.Create(merged,world.Towns(),buildings:after);var actualTown=pop.Sites.Single(x=>x.InstanceId==Place(18205700));int owner=pop.FactionOfSite(actualTown.Index);
if(owner<0||pop.FactionId(owner)!=Id(18205702)||pop.LevelOwnerOf(mill,owner)!=owner||pop.LevelOwnerOf(house,owner)!=owner||pop.Sites.Count(x=>pop.FactionOfSite(x.Index)==owner)!=1)throw new InvalidOperationException("Native independent owner/town mismatch");
using var scratch=new World(new WorldSettings(),new OpenGroundWalkability((x,z)=>terrain.BuildingGroundAt(x,z)));var production=new ProductionSystem(pop);var m=production.TownWork(scratch,mill,owner);
if(m is not {Inputs:[{Count:0,Level:0,StrayCount:0}],Output:{Count:0,Progress:0},Operators:0}||m.Site!="townwork:"+mill.Key||scratch.Machines.All.Count!=1||scratch.Tick!=0||production.OwnTownMachineOf(scratch,mill.Key,owner)!=m.Site||production.OwnTownMachineOf(scratch,mill.Key,owner+1)!=null)throw new InvalidOperationException("Native empty constructor/ownership mismatch");
var newStart=NewGameStart.From(merged.Find(start.StringId)!);foreach(ulong seed in new ulong[]{0,1,7,23}){var at=PopulationSystem.StartPlace(pop,seed,newStart);if(newStart.ForceStartPos||at.Missing||at.Town?.InstanceId!=Place(18205700)||at.Centre!=new Vector2(centre.X,centre.Z))throw new InvalidOperationException("Native unforced start mismatch");}
var hashes=new[]{mod,Path.Combine(levels,"leveldata.level"),Path.Combine(levels,"zone."+Zone+".zone")}.ToDictionary(x=>Path.GetRelativePath(modDir,x),Sha,StringComparer.Ordinal);
File.WriteAllText(Path.Combine(output,"OFFLINE-FIXTURE.json"),JsonSerializer.Serialize(new{game="0.52.0",town=Place(18205700),owner=Id(18205702),nativeOwner=owner,mill=mill.Key,record=mill.BuildingId,home=house.Key,worker=Id(18205704),squad=team.Id,role=Id(18205706),goals=new[]{43,189},position=new{mill.Position.X,mill.Position.Y,mill.Position.Z},homePosition=new{house.Position.X,house.Position.Y,house.Position.Z},raw=data.Inputs[0].Item,product=data.Output.Value.Item,rate=data.Inputs[0].Rate,initialInput=0,initialOutput=0,sourceCountInTown=0,noAuthoredGoods=true,noNativeJobInjection=true,noForcedPosition=true,runtimeNotVerified=true,clearance,townClearance,slope,hashes},new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine("PASS native source-free single mill/independent owner, one unforced voluntary civilian, actual stock-free native constructor: "+output);
