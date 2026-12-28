using System.Numerics;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using System.Reflection;
using Meitou.Data.World;

const string Mod="LEBAuthoredDepot052QA";
const string Parent="18205201-LEBAuthoredDepot052QA-INGAME", ParentState=Parent+"-S23";
const string BaseParentRecord="4092-TwoStorey.mod", ParentRecord="18205205-LEBAuthoredDepot052QA.mod", LockerRecord="654-gamedata.base";
const string Layout="LEB QA Depot", Owner="defaultEmpireFactionSID", Zone="44.11";
const string Town="18205206-LEBAuthoredDepot052QA-INGAME", TownRecord="18205207-LEBAuthoredDepot052QA.mod", TownState=Town+"-S5e";
const string BaseTownRecord="55651-rebirth.mod", ShoBattai="155-rebirth-INGAME";
Vector3 plot=new(55400,0,-94880);
Vector3 lockerLocal=new(-24.702297f,3.8039932f,-93.36892f);
if(args.Length!=2)throw new ArgumentException("Expected established QA vanilla shell and new QA package path.");
string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
string source=Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[0]));
string output=Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[1]));
if(!string.Equals(source,Path.Combine(local,"Kenshi-LEB-052-QA","qa052","game"),StringComparison.OrdinalIgnoreCase)||
   !string.Equals(Path.GetDirectoryName(output),local,StringComparison.OrdinalIgnoreCase)||
   !Path.GetFileName(output).StartsWith("Kenshi-AuthoredDepot052-Package-",StringComparison.Ordinal)||Directory.Exists(output)||File.Exists(output))
    throw new InvalidOperationException("Use only locked QA paths and an unused package.");
string mod=Path.Combine(output,Mod,Mod+".mod");
string levels=Path.Combine(output,Mod,"leveldata");

FcsRecord Record(FcsRecordType type,string key,int id=0)=>new(){RecordType=type,StringId=key,Id=id,Name="0"};
FcsInstance Instance(string id,string target,Vector3 position,params string[] states)
{
    var i=new FcsInstance{Id=id,Target=target,Position=position,Rotation=Quaternion.Identity};
    i.States.AddRange(states);
    return i;
}
void WriteLevel(string path,params FcsRecord[] records)
{
    var file=new FcsFile{FileType=(FcsFileType)16};
    file.Records.AddRange(records);
    var level=new LevelFile{Format=16,Data=file};
    using var stream=File.Open(path,FileMode.CreateNew);
    level.Write(stream);
}
FcsRecord BuildingState(string key,bool inside)
{
    var r=Record(FcsRecordType.GamestateBuilding,key);
    foreach(var k in new[]{"is complete","is complete0"})r.Bools[k]=true;
    foreach(var k in new[]{"destroyed","foliage","locked0","wants lock0","broken0"})r.Bools[k]=false;
    r.Bools["is inside building"]=inside;
    r.Bools["is outside"]=!inside;
    r.Strings["owner faction ID"]=Owner;
    r.Strings["owner faction ID0"]=Owner;
    return r;
}

var install=GameInstall.Open(source);
var order=LoadOrder.BaseGame(install);
var baseData=GameDatabase.Load(order);
if(baseData.Find(ParentRecord) is not null||baseData.Find(TownRecord) is not null)throw new InvalidOperationException("Private shell record collision.");
var shell=(baseData.Find(BaseParentRecord)??throw new InvalidOperationException("Missing vanilla shell source.")).ToFcsRecord();
shell.Id=18205205;
shell.StringId=ParentRecord;
shell.Name="LEB QA Walkable Depot Shell";
// Linked shells bypass resident allocation but also suppress normal interior navigation.
shell.Bools["links together"]=false;
var siteRecord=(baseData.Find(BaseTownRecord)??throw new InvalidOperationException("Missing native town record source.")).ToFcsRecord();
siteRecord.Id=18205207;
siteRecord.StringId=TownRecord;
siteRecord.Name="LEB QA Depot Annex";
foreach(string key in siteRecord.References.Keys.Where(k=>k!="faction").ToArray())siteRecord.References.Remove(key);
siteRecord.Bools["residents override"]=true;
siteRecord.Bools["distant mesh"]=false;
siteRecord.Bools["spawn in town centre"]=false;
siteRecord.Floats["size radius"]=110;
siteRecord.Floats["town radius mult"]=1;
siteRecord.Floats["no-foliage range"]=0;
siteRecord.Ints["nest resident population"]=0;
siteRecord.Ints["num centrepoints"]=0;
var baseWorld=WorldLevelData.Load(install,order,true);
var previousTowns=baseWorld.Towns().ToDictionary(t=>t.InstanceId,StringComparer.Ordinal);
if(previousTowns.ContainsKey(Town))throw new InvalidOperationException("Private town placement collision.");
float townClearance=previousTowns.Values.Min(t=>Vector2.Distance(new(plot.X,plot.Z),new(t.Position.X,t.Position.Z)));
if(townClearance<900f)throw new InvalidOperationException($"Private QA site too near another town centre: {townClearance:R}");
var previous=baseWorld.BuildingListEntries().ToDictionary(p=>p.Key,StringComparer.Ordinal);
if(previous.Keys.Any(id=>id==Parent||id==Zone+":"+Parent))
    throw new InvalidOperationException("Private instance ID collides with existing level data.");
var vanillaNear=previous.Values
    .Select(p=>Vector2.Distance(new(plot.X,plot.Z),new(p.Position.X,p.Position.Z))).DefaultIfEmpty(0).Min();
if(vanillaNear<180f)throw new InvalidOperationException($"Authored plot too near a native center: {vanillaNear:R}");

var terrain=TerrainHeightmap.Open(install);
Directory.CreateDirectory(levels);
var content=new FcsFile{FileType=(FcsFileType)16,Version=1,Author="LEB QA",Description="Isolated 0.52 empty authored warehouse test only",NextId=18205208};
content.Records.Add(shell);
content.Records.Add(siteRecord);
FcsWriter.WriteFile(content,mod);
var list=Record(FcsRecordType.InstanceCollection,"0-buildinglist");
list.Instances.Add(Instance(Parent,ParentRecord,plot,ParentState));
var parent=BuildingState(ParentState,false);
parent.Strings["interior layout name"]=Layout;
parent.Strings["exterior layout name"]="";
parent.Strings["name"]=Layout;
WriteLevel(Path.Combine(levels,"zone."+Zone+".zone"),list,parent);
var townList=Record(FcsRecordType.GamestateTownInstanceList,"0-townlist");
townList.Instances.Add(Instance(Town,TownRecord,new Vector3(plot.X,terrain.BuildingGroundAt(plot.X,plot.Z),plot.Z),TownState));
var newTownState=Record(FcsRecordType.GamestateTown,TownState,18205208);
newTownState.Strings["instance"]=Town;
WriteLevel(Path.Combine(levels,"leveldata.level"),townList,newTownState);

var layout=Record(FcsRecordType.InstanceCollection,ParentRecord+"-"+Layout,18205202);
layout.Name=Layout;
layout.Strings["associated building"]=ParentRecord;
layout.Bools["is exterior"]=false;
const string ChildState="18205203-LEBAuthoredDepot052QA-INGAME";
layout.Instances.Add(Instance("18205204-LEBAuthoredDepot052QA-INGAME",LockerRecord,lockerLocal,ChildState));
var childState=BuildingState(ChildState,true);
WriteLevel(Path.Combine(levels,"interiors.level"),layout,childState);

// Exercise real native loading, not just self-parsing serialized files.
order.Entries.Add(new LoadOrderEntry(Path.GetFileName(mod),mod));
var data=GameDatabase.Load(order);
var world=WorldLevelData.Load(install,order,true);
var after=world.BuildingListEntries().ToDictionary(p=>p.Key,StringComparer.Ordinal);
var afterTowns=world.Towns().ToDictionary(t=>t.InstanceId,StringComparer.Ordinal);
if(afterTowns.Count!=previousTowns.Count+1||previousTowns.Any(p=>!afterTowns.TryGetValue(p.Key,out var a)||a.TownId!=p.Value.TownId||a.Position!=p.Value.Position))
    throw new InvalidOperationException("Layer did not add exactly one new town site without changing existing sites.");
if(after.Count!=previous.Count+1||previous.Any(p=>!after.TryGetValue(p.Key,out var a)||
    a.BuildingId!=p.Value.BuildingId||a.Position!=p.Value.Position||a.Rotation!=p.Value.Rotation))
    throw new InvalidOperationException("Layer did not add exactly one placement without altering existing geometry.");
var native=after.Values.Single(p=>p.Key==Parent||p.Key==Zone+":"+Parent);
if(native.BuildingId!=ParentRecord||native.Position!=plot||data.Find(ParentRecord) is null||data.Find(LockerRecord) is null)
    throw new InvalidOperationException("Missing exact native placement or vanilla referenced records.");
var layouts=new BuildingLayouts(data,world.Interiors);
var layoutRecord=layouts.Find(data.Find(ParentRecord)!,Layout,false);
if(layoutRecord is null||layoutRecord.StringId!=layout.StringId||
   layouts.Items(layoutRecord).Select(item=>item.Building.StringId).ToArray() is not [LockerRecord])
    throw new InvalidOperationException("Native layout did not resolve exactly one locker.");
var homes=TownBuildings.Build(data,world,layouts,terrain.BuildingGroundAt,true);
var baseHomes=TownBuildings.Build(baseData,baseWorld,new BuildingLayouts(baseData,baseWorld.Interiors),terrain.BuildingGroundAt,false);
var oldOwnership=baseHomes.SelectMany(t=>t.Value.Select(h=>(h.Key,Town:t.Key))).ToHashSet();
var afterOwnership=homes.SelectMany(t=>t.Value.Select(h=>(h.Key,Town:t.Key))).ToHashSet();
if(!oldOwnership.IsSubsetOf(afterOwnership)||homes.GetValueOrDefault(Town)?.Count!=1)
    throw new InvalidOperationException("Private annex overlaps other native town-assigned buildings.");
var found=homes.SelectMany(t=>t.Value.Where(h=>h.Key==native.Key||h.RuntimeKey==native.Key).Select(h=>(Town:t.Key,Home:h))).ToArray();
if(found is not [{ } exact]||exact.Town!=Town)
    throw new InvalidOperationException("Native authored placement does not resolve uniquely inside isolated QA annex: "+string.Join(",",found.Select(f=>f.Town)));
var home=exact.Home;
foreach(var f in home.Fixtures)Console.WriteLine($"native fixture id={f.Id} rec={f.RecordId} pos={f.Position} stock={f.HoldsShopStock} sells={f.SellsToShoppers} function={f.Function} grid={f.StorageWidth}x{f.StorageHeight}");
foreach(var f in home.LayoutBuildings)Console.WriteLine($"native child id={f.Id} rec={f.RecordId} pos={f.Position}");
if(home.OwnerFactionId!=Owner||home.InteriorLayout!=Layout||home.IsShop||!home.CanHouse||!home.HasInterior||
   !string.IsNullOrEmpty(home.ResidentsTemplate)||
   home.Fixtures.Where(f=>f.RecordId==LockerRecord).ToArray() is not [{ } fixture]||
   fixture.HoldsShopStock||fixture.SellsToShoppers||fixture.StorageWidth<=0||fixture.StorageHeight<=0||
   home.LayoutBuildings.Where(f=>f.Id==fixture.Id&&f.RecordId==LockerRecord).ToArray() is not [{ } child]||
   Vector3.Distance(fixture.Position,child.Position)>1f)
    throw new InvalidOperationException($"Native layout/home ownership or fixture not as declared: owner={home.OwnerFactionId} layout={home.InteriorLayout} shop={home.IsShop} resident={home.ResidentsTemplate} canHouse={home.CanHouse} hasInterior={home.HasInterior} fixtures={home.Fixtures.Count} children={home.LayoutBuildings.Count}");
// Exercise the real resident assignment on the entire exact vanilla city population mix.
var townPlacement=world.Towns().Single(t=>t.InstanceId==Town);
var nativeTown=TownData.From(data.Find(townPlacement.TownId)!);
var faction=FactionData.From(data.Find(Owner)!);
if(!nativeTown.ResidentsOverride||nativeTown.Residents.Count!=0||nativeTown.DefaultResident.Count!=0||
   ResidentHomes.Entries(nativeTown,faction).Count!=0||ResidentHomes.DefaultResident(nativeTown,faction) is not null)
    throw new InvalidOperationException("Private QA site does not fully override inherited native town residents.");
var assigned=ResidentHomes.Assign(data,nativeTown,faction,homes[Town],"204-gamedata.base",null);
if(assigned.Any(a=>a.Item1.Key==home.Key||a.Item1.RuntimeKey==home.RuntimeKey))
    throw new InvalidOperationException("Private-only native layout was nevertheless assigned a resident: "+
        string.Join(",",assigned.Where(a=>a.Item1.Key==home.Key).Select(a=>a.Item2.LayoutInterior)));
if(home.InteriorLayouts.Count!=1||!home.InteriorLayouts.Contains(Layout))
    throw new InvalidOperationException("Private shell exposes other resident layouts: "+string.Join(",",home.InteriorLayouts));
// These are internal native navigation types; verify their own geometry predicates offline only.
var sim=Assembly.Load("Meitou.Simulation");
Type Native(string n)=>sim.GetType("Meitou.Simulation.Navigation."+n,throwOnError:true)!;
var generator=Activator.CreateInstance(Native("ZoneGeometryGatherer"),install,data,world,
    Activator.CreateInstance(Native("CollisionCache"),install),
    Activator.CreateInstance(Native("NavRuntimeBuildings")))!;
if(Native("ZoneGeometryGatherer").GetMethod("IsShellWithInterior")!.Invoke(generator,[data.Find(ParentRecord)]) is not true)
    throw new InvalidOperationException("Native shell rejects interior navigation before bake.");
var interiors=(System.Collections.IEnumerable)Native("ZoneGeometryGatherer").GetMethod("InteriorSites")!.Invoke(generator,[WorldLayout.ZoneOf(plot.X,plot.Z)])!;
var site=interiors.Cast<object>().SingleOrDefault(i=>Native("InteriorSite").GetProperty("Placement")?.GetValue(i) is BuildingPlacement p&&p.Key==native.Key);
if(site is null)throw new InvalidOperationException("Native geometry has no exact interior site.");
var baked=Path.Combine(output,"mods.cfg");
File.WriteAllLines(baked,[Mod+".mod"]);
File.WriteAllText(Path.Combine(output,"AUTHORIZED-QA-ONLY.txt"),"Test data only; never install in ordinary game. No cargo or custody authorized.");
string evidence=FormattableString.Invariant(
    $"AUTHORED_DEPOT052_OFFLINE_PASS town={Town} parent={native.Key} state={ParentState} plot={plot.X:R},{plot.Y:R},{plot.Z:R} nativeCenterClearance={vanillaNear:R} otherTownClearance={townClearance:R} separateFrom={ShoBattai} terrain={terrain.BuildingGroundAt(plot.X,plot.Z):R} owner={Owner} parentRecord={ParentRecord} layout={Layout} canHouse=True nativeHousingAssignment=False registeredNavInterior=True hasInterior=True locker={fixture.Id} record={LockerRecord} worldXYZ={fixture.Position.X:R},{fixture.Position.Y:R},{fixture.Position.Z:R} noResidents=True noShop=True noAuthoredStartCargo=True liveGridUnproved=True");
Console.WriteLine(evidence);
File.WriteAllText(Path.Combine(output,"OFFLINE-WITNESS.txt"),evidence);
