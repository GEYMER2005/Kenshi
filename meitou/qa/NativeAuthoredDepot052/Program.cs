using System.Numerics;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.World;

const string Mod="LEBAuthoredDepot052QA";
const string Parent="18205201-LEBAuthoredDepot052QA-INGAME", ParentState=Parent+"-S23";
const string BaseParentRecord="4092-TwoStorey.mod", ParentRecord="18205205-LEBAuthoredDepot052QA.mod", LockerRecord="654-gamedata.base";
const string Layout="LEB QA Depot", Owner="defaultEmpireFactionSID", Town="155-rebirth-INGAME", Zone="43.11";
Vector3 plot=new(53500,3,-94800);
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
if(baseData.Find(ParentRecord) is not null)throw new InvalidOperationException("Private shell record collision.");
var shell=(baseData.Find(BaseParentRecord)??throw new InvalidOperationException("Missing vanilla shell source.")).ToFcsRecord();
shell.Id=18205205;
shell.StringId=ParentRecord;
shell.Name="LEB QA Non-Residential Depot Shell";
// Native TownBuildingBuilder excludes linked infrastructure from its resident-housing pool.
// Preserve the vanilla mesh, interior references and stockroom layout in the new record only.
shell.Bools["links together"]=true;
var baseWorld=WorldLevelData.Load(install,order,true);
var previous=baseWorld.BuildingListEntries().ToDictionary(p=>p.Key,StringComparer.Ordinal);
if(previous.Keys.Any(id=>id==Parent||id==Zone+":"+Parent))
    throw new InvalidOperationException("Private instance ID collides with existing level data.");
var vanillaNear=previous.Values.Where(p=>WorldLayout.ZoneOf(p.Position.X,p.Position.Z).ToString()==Zone)
    .Select(p=>Vector2.Distance(new(plot.X,plot.Z),new(p.Position.X,p.Position.Z))).DefaultIfEmpty(0).Min();
if(vanillaNear<180f)throw new InvalidOperationException($"Authored plot too near a native center: {vanillaNear:R}");

Directory.CreateDirectory(levels);
var content=new FcsFile{FileType=(FcsFileType)16,Version=1,Author="LEB QA",Description="Isolated 0.52 empty authored warehouse test only",NextId=18205206};
content.Records.Add(shell);
FcsWriter.WriteFile(content,mod);
var list=Record(FcsRecordType.InstanceCollection,"0-buildinglist");
list.Instances.Add(Instance(Parent,ParentRecord,plot,ParentState));
var parent=BuildingState(ParentState,false);
parent.Strings["interior layout name"]=Layout;
parent.Strings["exterior layout name"]="";
parent.Strings["name"]=Layout;
WriteLevel(Path.Combine(levels,"zone."+Zone+".zone"),list,parent);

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
var terrain=TerrainHeightmap.Open(install);
var homes=TownBuildings.Build(data,world,layouts,terrain.BuildingGroundAt,true);
var found=homes.SelectMany(t=>t.Value.Where(h=>h.Key==native.Key||h.RuntimeKey==native.Key).Select(h=>(Town:t.Key,Home:h))).ToArray();
if(found is not [{ } exact]||exact.Town!=Town)
    throw new InvalidOperationException("Native authored placement does not resolve uniquely inside Sho-Battai: "+string.Join(",",found.Select(f=>f.Town)));
var home=exact.Home;
foreach(var f in home.Fixtures)Console.WriteLine($"native fixture id={f.Id} rec={f.RecordId} pos={f.Position} stock={f.HoldsShopStock} sells={f.SellsToShoppers} function={f.Function} grid={f.StorageWidth}x{f.StorageHeight}");
foreach(var f in home.LayoutBuildings)Console.WriteLine($"native child id={f.Id} rec={f.RecordId} pos={f.Position}");
if(home.OwnerFactionId!=Owner||home.InteriorLayout!=Layout||home.IsShop||home.CanHouse||!home.HasInterior||
   !string.IsNullOrEmpty(home.ResidentsTemplate)||
   home.Fixtures.Where(f=>f.RecordId==LockerRecord).ToArray() is not [{ } fixture]||
   fixture.HoldsShopStock||fixture.SellsToShoppers||fixture.StorageWidth<=0||fixture.StorageHeight<=0||
   home.LayoutBuildings.Where(f=>f.Id==fixture.Id&&f.RecordId==LockerRecord).ToArray() is not [{ } child]||
   Vector3.Distance(fixture.Position,child.Position)>1f)
    throw new InvalidOperationException($"Native layout/home ownership or fixture not as declared: owner={home.OwnerFactionId} layout={home.InteriorLayout} shop={home.IsShop} resident={home.ResidentsTemplate} canHouse={home.CanHouse} hasInterior={home.HasInterior} fixtures={home.Fixtures.Count} children={home.LayoutBuildings.Count}");
var baked=Path.Combine(output,"mods.cfg");
File.WriteAllLines(baked,[Mod+".mod"]);
File.WriteAllText(Path.Combine(output,"AUTHORIZED-QA-ONLY.txt"),"Test data only; never install in ordinary game. No cargo or custody authorized.");
string evidence=FormattableString.Invariant(
    $"AUTHORED_DEPOT052_OFFLINE_PASS town={Town} parent={native.Key} state={ParentState} plot={plot.X:R},{plot.Y:R},{plot.Z:R} nativeCenterClearance={vanillaNear:R} terrain={terrain.BuildingGroundAt(plot.X,plot.Z):R} owner={Owner} parentRecord={ParentRecord} layout={Layout} canHouse=False hasInterior=True locker={fixture.Id} record={LockerRecord} worldXYZ={fixture.Position.X:R},{fixture.Position.Y:R},{fixture.Position.Z:R} noResidents=True noShop=True noAuthoredStartCargo=True liveGridUnproved=True");
Console.WriteLine(evidence);
File.WriteAllText(Path.Combine(output,"OFFLINE-WITNESS.txt"),evidence);
