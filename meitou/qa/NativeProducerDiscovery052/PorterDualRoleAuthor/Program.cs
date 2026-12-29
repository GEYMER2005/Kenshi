using LebProducerDiscovery052;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using Meitou.Simulation.Population;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;

const string Lab=@"D:\Kenshi-LEB-Test", Zone="44.11";
bool warehouseMode=args.Length==2&&args[1]=="--warehouse";
string Mod=warehouseMode?"LEBWarehousePorter052QA":"LEBCityPorterDual052QA";
const string Stone="1515-gamedata.base", Product="580-gamedata.base";
const string Quarry="2073-gamedata.base", Mill="1863-gamedata.base", House="4092-TwoStorey.mod";
string Sid(int i)=>$"{i}-{Mod}.mod";
string Place(int i)=>$"{i}-{Mod}-INGAME";
string Key(int i)=>$"{Zone}:{Place(i)}";
string State(int i)=>$"{Place(i)}-State";
if(!OperatingSystem.IsWindows()||(args.Length!=1&&!warehouseMode))throw new ArgumentException("Expected one new D-only package.");
var output=Path.GetFullPath(args[0]);
var game=Path.Combine(Lab,"game");
if(Path.GetDirectoryName(output)!=Lab||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(output),
    warehouseMode?@"\AWarehousePorter052-DataOnly-[0-9]{8}-[0-9]{9}\z":@"\ACityPorterDual052-DataOnly-[0-9]{8}-[0-9]{9}\z")||Path.Exists(output))throw new InvalidOperationException("Needs fresh physical D QA output.");
var gd=Path.Combine(game,"data","gamedata.base");
var fp=Path.Combine(Lab,"checkpoint","test-file-fingerprints.json");
foreach(var p in new[]{Lab,game,Path.GetDirectoryName(gd)!,gd,Path.GetDirectoryName(fp)!,fp})
    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Redirected lab input.");
using(var f=JsonDocument.Parse(File.ReadAllText(fp)))
using(var s=File.OpenRead(gd))
    if(Convert.ToHexString(SHA256.HashData(s))!=f.RootElement.GetProperty("steamGameData").GetString())
        throw new InvalidOperationException("Mismatched physically duplicated native base data.");
var install=GameInstall.Open(game);
var order=LoadOrder.BaseGame(install);
var vanilla=GameDatabase.Load(order);
var baseWorld=WorldLevelData.Load(install,order,true);
var heights=TerrainHeightmap.Open(install);
var beforeTowns=baseWorld.Towns().ToDictionary(x=>x.InstanceId);
var beforeBuildings=baseWorld.BuildingListEntries().ToDictionary(x=>x.Key);
if(Enumerable.Range(18205500,16).Any(i=>vanilla.Find(Sid(i))!=null||beforeTowns.ContainsKey(Place(i))||
   beforeBuildings.ContainsKey(Place(i))||beforeBuildings.ContainsKey(Key(i))))throw new InvalidOperationException("QA namespace collision.");
Vector3 At(float x,float z)=>new(x,heights.BuildingGroundAt(x,z),z);
float Xz(Vector3 a,Vector3 b)=>Vector2.Distance(new(a.X,a.Z),new(b.X,b.Z));
Vector3 centre=At(56300,-94020),a=At(56295,-94085),b=At(56295,-93945),house=At(56390,-94012),house2=At(56195,-94012);
if(warehouseMode){centre=At(56600,-94020);a=At(56595,-94085);b=At(56595,-93945);house=At(56690,-94012);house2=At(56500,-94070);}
Vector3 warehouse=At(56500,-93965);
var points=warehouseMode?new[]{a,b,house,house2,warehouse,centre}:new[]{a,b,house,house2,centre};
var millData=MachineData.From(vanilla,vanilla.Find(Mill)!);
var storageRecord=warehouseMode?vanilla.OfType(FcsRecordType.Building)
    .Where(r=>r.StringId=="2940-gamedata.base"&&MachineData.From(vanilla,r) is {IsStorageBuilding:true,PowerOutput:0,Inputs:[],Output:null} m&&
        millData?.Output is {} product&&m.StorageLimit.Contains(product.Item)&&m.Accepts(product.Item,FcsRecordType.Item)).Single().StringId:"";
if(warehouseMode&&new[]{a,b,house,house2}.Any(p=>Xz(p,warehouse)<70))throw new InvalidOperationException("Warehouse overlaps another authored structure.");
float slope=points.Max(q=>new[]{At(q.X+16,q.Z),At(q.X-16,q.Z),At(q.X,q.Z+16),At(q.X,q.Z-16)}.Max(h=>MathF.Abs(h.Y-q.Y)));
float siteClearance=points.Min(p=>beforeBuildings.Values.Min(q=>Xz(p,q.Position)));
float townClearance=beforeTowns.Values.Min(q=>Xz(centre,q.Position));
if(points.Any(p=>!float.IsFinite(p.Y)||WorldLayout.ZoneOf(p.X,p.Z).ToString()!=Zone||Xz(p,centre)>130||
    Xz(p,new(55400,0,-94880))<500)||slope>12||siteClearance<250||townClearance<1200||
    Xz(house,house2)<100||Xz(house2,a)<80||Xz(house2,b)<80||
    Xz(a,b) is <130 or >160||Math.Abs(a.Y-b.Y)>16)
    throw new InvalidOperationException($"Unsafe geometry: slope={slope} clearance={siteClearance}/{townClearance}, height={a.Y}/{b.Y}.");
FcsRecord Clone(string from,int id,string name)
{
    var r=(vanilla.Find(from)??throw new InvalidOperationException("Unknown native source")).ToFcsRecord();
    r.Id=id;r.StringId=Sid(id);r.Name=name;return r;
}
void Only(FcsRecord r,params string[] keys)
{
    foreach(var key in r.References.Keys.Where(k=>!keys.Contains(k,StringComparer.Ordinal)).ToArray())r.References.Remove(key);
}
void Link(FcsRecord r,string list,string target,int v0=0,int v1=0,int v2=0)
{
    if(!r.References.TryGetValue(list,out var links)){links=[];r.References.Add(list,links);}
    links.Add(new(target,v0,v1,v2));
}
var town=Clone("55651-rebirth.mod",18205501,"LEB QA City Porter");
Only(town);Link(town,"faction",Sid(18205502));Link(town,"residents",Sid(18205506),1,1);Link(town,"residents",Sid(18205511),1,1);
town.Floats["size radius"]=160; town.Floats["town radius mult"]=1;town.Floats["no-foliage range"]=0;
town.Ints["nest resident population"]=0;town.Ints["num centrepoints"]=0;
town.Bools["residents override"]=true;town.Bools["spawn in town centre"]=false;
town.Bools["is public"]=false;town.Bools["is secret"]=true;town.Bools["distant mesh"]=false;
var faction=Clone("defaultEmpireFactionSID",18205502,"LEB QA City Volunteers");
Only(faction);faction.Ints["roaming population"]=0;faction.Bools["anti slavery"]=true;faction.Bools["offers bounties"]=false;
var worker=Clone("43929-rebirth.mod",18205505,"LEB QA Free Dedicated Porter");
Only(worker,"clothing");worker.Ints["NPC class"]=4;worker.Ints["slave"]=0;
foreach(var k in new[]{"money min","money max","money item min","money item max"})worker.Ints[k]=0;
worker.Bools["is trader"]=false;
var squad=Clone("43928-rebirth.mod",18205506,"LEB QA Free Porter Crew");
Only(squad);squad.Strings["layout interior"]="";squad.Strings["layout exterior"]="";Link(squad,"leader",Sid(18205505),1,100);Link(squad,"faction",Sid(18205502));
Link(squad,"building",House);Link(squad,"AI packages",Sid(18205507));
foreach(var k in new[]{"public day","public night","patrol approaches towns","roaming military","is trader"})squad.Bools[k]=false;
squad.Bools["dont multiply"]=true;squad.Ints["building designation"]=0;squad.Ints["vendors fill total amount"]=0;squad.Ints["vendor money"]=0;
var miner=Clone("43929-rebirth.mod",18205510,"LEB QA Free Separate Miner");
Only(miner,"clothing");miner.Ints["NPC class"]=4;miner.Ints["slave"]=0;
foreach(var k in new[]{"money min","money max","money item min","money item max"})miner.Ints[k]=0;
miner.Bools["is trader"]=false;
var mineSquad=Clone("43928-rebirth.mod",18205511,"LEB QA Free Mining Crew");
Only(mineSquad);mineSquad.Strings["layout interior"]="";mineSquad.Strings["layout exterior"]="";
Link(mineSquad,"leader",Sid(18205510),1,100);Link(mineSquad,"faction",Sid(18205502));
Link(mineSquad,"building",House);Link(mineSquad,"AI packages",Sid(18205512));
foreach(var k in new[]{"public day","public night","patrol approaches towns","roaming military","is trader"})mineSquad.Bools[k]=false;
mineSquad.Bools["dont multiply"]=true;mineSquad.Ints["building designation"]=0;mineSquad.Ints["vendors fill total amount"]=0;mineSquad.Ints["vendor money"]=0;
var originalTemplate=SquadTemplate.From(vanilla.Find("43928-rebirth.mod")!);
var nativeAi=new AiDatabase(vanilla);
var originalAi=nativeAi.Packages(originalTemplate);
if(originalAi is not [var originalPackage]||nativeAi.Problems!=0)throw new InvalidOperationException("Native resident role missing.");
var package=Clone(originalPackage.Package.Id,18205507,"LEB QA Free Dedicated Porter Role");
var miningPackage=Clone(originalPackage.Package.Id,18205512,"LEB QA Free Separate Mining Role");
const string realWork="5261-gamedata.base";
var goals=package.References["Leader AI Goals"];
var originalTuple=goals.Single(r=>r.TargetStringId==realWork);
if(vanilla.Find(realWork)?.GetInt("enum")!=189||
   originalPackage.Package.Goals(AiRole.Leader).All(q=>(int)q.Task.Type!=189)||
   vanilla.Records.Values.Any(r=>r.GetInt("enum",-1)==37211))
    throw new InvalidOperationException("Native work row or private goal enum unavailable.");
var goal=Clone(realWork,18205509,"LEB QA Explicit City Porter Vacancy");
goal.Ints["enum"]=37211;
if(goal.References.Count!=0)throw new InvalidOperationException("Goal template carries side duties.");
 // The native decoder falls back from Squad2 -> Squad -> Leader. Materialize
 // previously implicit lists at exactly their existing values before appending
 // a leader-only goal; do not make a worker, guard or slave inherit a porter row.
var materialized=new List<string>();
foreach(var key in new[]{"Squad AI Goals","Squad2 AI Goals"})
{
    if(!package.References.TryGetValue(key,out var existing)||existing.Count==0)
    {
        var fallback=key=="Squad AI Goals"?"Leader AI Goals":"Squad AI Goals";
        package.References[key]=package.References[fallback].ToList();
        materialized.Add(key);
    }
}
 // The dedicated porter has no real or pretend labour goal in any authored role.
bool Labour(FcsReference r)=>vanilla.Find(r.TargetStringId)?.GetInt("enum") is 189 or 190;
foreach(var key in package.References.Keys.Where(k=>k.EndsWith("AI Goals",StringComparison.Ordinal)).ToArray())
    package.References[key].RemoveAll(r=>Labour(r));
Link(package,"Leader AI Goals",goal.StringId,originalTuple.Value0,originalTuple.Value1,originalTuple.Value2);
FcsRecord? rawCarryGoal=null;
if(warehouseMode){
    if(vanilla.Records.Values.Any(r=>r.GetInt("enum",-1)==37201))throw new InvalidOperationException("Private raw carry enum already exists.");
    rawCarryGoal=Clone(realWork,18205515,"LEB QA Separate Native Raw Carry");rawCarryGoal.Ints["enum"]=37201;
    if(rawCarryGoal.References.Count!=0)throw new InvalidOperationException("Raw carry template carries side duties.");
    foreach(var key in new[]{"Squad AI Goals","Squad2 AI Goals"}){
        if(!miningPackage.References.TryGetValue(key,out var existing)||existing.Count==0){var fallback=key=="Squad AI Goals"?"Leader AI Goals":"Squad AI Goals";miningPackage.References[key]=miningPackage.References[fallback].ToList();}
    }
    Link(miningPackage,"Leader AI Goals",rawCarryGoal.StringId,originalTuple.Value0,originalTuple.Value1,originalTuple.Value2);
}
var modDir=Path.Combine(output,Mod);
var levels=Path.Combine(modDir,"leveldata");
Directory.CreateDirectory(levels);
var mod=Path.Combine(modDir,Mod+".mod");
var dbFile=new FcsFile{FileType=(FcsFileType)16,Version=1,Author="LEB QA",Description="Independent private city porter role; no stock",NextId=18205514};
dbFile.Records.AddRange([town,faction,worker,squad,package,goal,miner,mineSquad,miningPackage]);if(rawCarryGoal is {} rawGoal){dbFile.Records.Add(rawGoal);dbFile.NextId=18205516;}FcsWriter.WriteFile(dbFile,mod);
FcsRecord R(FcsRecordType type,string id)=>new(){RecordType=type,StringId=id,Name="0"};
FcsInstance I(int id,string target,Vector3 position)
{
    var i=new FcsInstance{Id=Place(id),Target=target,Position=position,Rotation=Quaternion.Identity};
    i.States.Add(State(id));return i;
}
void Level(string name,params FcsRecord[] records)
{
    var file=new FcsFile{FileType=(FcsFileType)16};file.Records.AddRange(records);
    using var stream=File.Open(Path.Combine(levels,name),FileMode.CreateNew);
    new LevelFile{Format=16,Data=file}.Write(stream);
}
FcsRecord Build(int id)
{
    var s=R(FcsRecordType.GamestateBuilding,State(id));
    foreach(var k in new[]{"is complete","is complete0","is outside"})s.Bools[k]=true;
    foreach(var k in new[]{"destroyed","foliage","locked0","wants lock0","broken0","is inside building"})s.Bools[k]=false;
    foreach(var k in new[]{"owner faction ID","owner faction ID0"})s.Strings[k]=Sid(18205502);
    return s;
}
var list=R(FcsRecordType.InstanceCollection,"0-buildinglist");
foreach(var i in new[]{I(18205503,Quarry,a with {Y=0}),I(18205504,Mill,b with {Y=0}),I(18205508,House,house with {Y=0}),I(18205513,House,house2 with {Y=0})})
    list.Instances.Add(i);
if(warehouseMode){list.Instances.Add(I(18205514,storageRecord,warehouse with {Y=0}));Level("zone."+Zone+".zone",list,Build(18205503),Build(18205504),Build(18205508),Build(18205513),Build(18205514));}
else Level("zone."+Zone+".zone",list,Build(18205503),Build(18205504),Build(18205508),Build(18205513));
var towns=R(FcsRecordType.GamestateTownInstanceList,"0-townlist");
towns.Instances.Add(I(18205500,Sid(18205501),centre));
var townState=R(FcsRecordType.GamestateTown,State(18205500));
townState.Strings["instance"]=Place(18205500);
Level("leveldata.level",towns,townState);
if(!FcsReader.ReadFile(mod).Records.Select(r=>r.StringId).ToHashSet().SetEquals(dbFile.Records.Select(r=>r.StringId)))
    throw new InvalidOperationException("FCS roundtrip changed data records.");
var disk=FcsReader.ReadFile(mod);
var diskPackage=disk.Records.Single(r=>r.StringId==package.StringId);
var originalFcs=vanilla.Find(originalPackage.Package.Id)!.ToFcsRecord();
var addedGoal=diskPackage.References["Leader AI Goals"].Single(r=>r.TargetStringId==goal.StringId);
diskPackage.References["Leader AI Goals"].Remove(addedGoal);
foreach(var key in diskPackage.References.Keys)
{
    var expected=originalFcs.References.TryGetValue(key,out var link)?link:
        key=="Squad AI Goals"?originalFcs.References["Leader AI Goals"]:
        key=="Squad2 AI Goals"?(originalFcs.References.TryGetValue("Squad AI Goals",out var prior)&&prior.Count>0?prior:originalFcs.References["Leader AI Goals"]):throw new Exception("extra role");
    if(materialized.Contains(key)&&expected.Count==0)
        expected=key=="Squad AI Goals"?originalFcs.References["Leader AI Goals"]:
            (originalFcs.References.TryGetValue("Squad AI Goals",out var previous)&&previous.Count>0?previous:originalFcs.References["Leader AI Goals"]);
    var preserved=key.EndsWith("AI Goals",StringComparison.Ordinal)?expected.Where(q=>!Labour(q)):expected;
    if(!diskPackage.References[key].SequenceEqual(preserved))throw new InvalidOperationException("Safety role raw links changed "+key);
}
var diskMiner=disk.Records.Single(r=>r.StringId==miningPackage.StringId);
if((!warehouseMode&&(originalFcs.References.Count!=diskMiner.References.Count||originalFcs.References.Any(q=>
   !diskMiner.References.TryGetValue(q.Key,out var actual)||!q.Value.SequenceEqual(actual))))||
   addedGoal.Value0!=originalTuple.Value0||addedGoal.Value1!=originalTuple.Value1||addedGoal.Value2!=originalTuple.Value2||
   disk.Records.Single(r=>r.StringId==goal.StringId).Ints.GetValueOrDefault("enum")!=37211)
   throw new InvalidOperationException("Raw role safety goals/weights/windows changed.");
if(warehouseMode&&(!diskMiner.References.TryGetValue("Leader AI Goals",out var rawRows)||rawRows.Where(x=>x.TargetStringId==rawCarryGoal!.StringId).ToArray() is not [var rawRow]||
    rawRow.Value0!=originalTuple.Value0||rawRow.Value1!=originalTuple.Value1||rawRow.Value2!=originalTuple.Value2||disk.Records.Single(r=>r.StringId==rawCarryGoal!.StringId).Ints.GetValueOrDefault("enum")!=37201))throw new InvalidOperationException("Raw carry authored row not exact.");
order.Entries.Add(new LoadOrderEntry(Path.GetFileName(mod),mod));
var merged=GameDatabase.Load(order);
var world=WorldLevelData.Load(install,order,true);
var afterTowns=world.Towns().ToDictionary(t=>t.InstanceId);
var afterBuildings=world.BuildingListEntries().ToDictionary(t=>t.Key);
if(afterTowns.Count!=beforeTowns.Count+1||beforeTowns.Any(x=>!afterTowns.TryGetValue(x.Key,out var newer)||
       newer.TownId!=x.Value.TownId||newer.Position!=x.Value.Position)||
   afterBuildings.Count!=beforeBuildings.Count+(warehouseMode?5:4)||beforeBuildings.Any(x=>!afterBuildings.TryGetValue(x.Key,out var newer)||
       newer.BuildingId!=x.Value.BuildingId||newer.Position!=x.Value.Position||newer.Rotation!=x.Value.Rotation)||
   !afterTowns.TryGetValue(Place(18205500),out var added)||added.TownId!=Sid(18205501)||added.Position!=centre)
    throw new InvalidOperationException("Unexpected change to native map placements.");
var before=TownBuildings.Build(vanilla,baseWorld,new BuildingLayouts(vanilla,baseWorld.Interiors),heights.BuildingGroundAt,true);
var after=TownBuildings.Build(merged,world,new BuildingLayouts(merged,world.Interiors),heights.BuildingGroundAt,true);
var priorOwnership=before.SelectMany(t=>t.Value.Select(h=>(h.Key,Town:t.Key))).ToHashSet();
var resolvedOwnership=after.SelectMany(t=>t.Value.Select(h=>(h.Key,Town:t.Key))).ToHashSet();
if(!priorOwnership.IsSubsetOf(resolvedOwnership)||!after.TryGetValue(Place(18205500),out var resolved)||resolved.Count!=(warehouseMode?5:4))
    throw new InvalidOperationException("World owner resolution conflict.");
TownBuilding Exact(int id,string record,Vector3 loc)
{
    if(resolved.Where(x=>x.Key==Key(id)).ToArray() is not [var owned]||
       resolvedOwnership.Count(x=>x.Key==owned.Key)!=1||
       owned.OwnerFactionId!=Sid(18205502)||owned.BuildingId!=record||owned.IsShop||Xz(owned.Position,loc)>.1||
       Math.Abs(owned.Position.Y-loc.Y)>5)
        throw new InvalidOperationException($"Owner/layout mismatch {id}; {string.Join("|",resolved.Select(q=>$"{q.Key}:{q.Position}:{q.OwnerFactionId}:{q.BuildingId}"))}.");
    return owned;
}
var mine=Exact(18205503,Quarry,a);
var mill=Exact(18205504,Mill,b);
var residence=Exact(18205508,House,house);
var residence2=Exact(18205513,House,house2);
var source=MachineData.From(merged,merged.Find(mine.BuildingId)!);
var target=MachineData.From(merged,merged.Find(mill.BuildingId)!);
if(source is not { Function:MachineData.MineFunction, Farm:null, Output:{Item:Stone,Capacity:>0} }||source.Inputs.Count!=0||
   target is not { Function:MachineData.RefineryFunction, PowerOutput:0, Farm:null, Output:{Item:Product,Capacity:>0} }||
   target.Inputs is not [{Item:Stone,Rate:>0,Capacity:>0}]||
   mine.CanHouse||mill.CanHouse||!residence.CanHouse||!residence.HasInterior||!residence2.CanHouse||!residence2.HasInterior)
    throw new InvalidOperationException($"Wrong physical machine or home roles: mineHouse={mine.CanHouse}, millHouse={mill.CanHouse}, residence={residence.CanHouse}/{residence.HasInterior}.");
var storage=warehouseMode?Exact(18205514,storageRecord,warehouse):null;
if(storage is {} stored&&(stored.CanHouse||stored.HasInterior||stored.IsShop))throw new InvalidOperationException("Warehouse is not a distinct resource storage.");
var townData=TownData.From(merged.Find(Sid(18205501))!);
var ownerData=FactionData.From(merged.Find(Sid(18205502))!);
var resident=ResidentHomes.Assign(merged,townData,ownerData,resolved,"204-gamedata.base");
var entries=ResidentHomes.Entries(townData,ownerData);
if(!townData.ResidentsOverride||ResidentHomes.DefaultResident(townData,ownerData)!=null||
    entries.Count!=2||entries.Any(x=>x.V0!=1)||!entries.Select(x=>x.Id).ToHashSet().SetEquals([Sid(18205506),Sid(18205511)])||
    resident.Count!=2||resident.Select(x=>x.Building.Key).Distinct().Count()!=2||
    !resident.Select(x=>x.Building.Key).ToHashSet().SetEquals([residence.Key,residence2.Key]))
    throw new InvalidOperationException("Expected two independent native free homes.");
var porterHome=resident.Single(x=>x.Template.Id==Sid(18205506));
var minerHome=resident.Single(x=>x.Template.Id==Sid(18205511));
var voluntary=porterHome.Template;
void VerifyResident(SquadTemplate t,int workerId,int packageId){
    if(t.Leader?.Id!=Sid(workerId)||t.Squad.Count!=0||t.Squad2.Count!=0||t.Slaves.Count!=0||
       t.Prisoners.Count!=0||t.Housemates.Count!=0||t.AiPackages is not [var ai]||ai.Id!=Sid(packageId)||
       merged.Find(Sid(workerId)) is not {} nativeWorker||nativeWorker.GetInt("NPC class",-1)!=4||nativeWorker.GetInt("slave",-1)!=0)
       throw new InvalidOperationException("Native free resident roster not authenticated "+t.Id);
}
VerifyResident(voluntary,18205505,18205507);
VerifyResident(minerHome.Template,18205510,18205512);
var aiDb=new AiDatabase(merged);
var decoded=aiDb.Packages(voluntary);var decodedMiner=aiDb.Packages(minerHome.Template);
if(decoded is not [var work]||decodedMiner is not [var mining]||aiDb.Problems!=0)
    throw new InvalidOperationException("Native decoded AI packages unavailable.");
string Row(AiGoal g)=>$"{(int)g.Task.Type}:{g.Start}:{g.End}:{g.Weight:R}";
foreach(var role in Enum.GetValues<AiRole>())
{
    var baseline=originalPackage.Package.Goals(role);
    var expected=baseline.Where(g=>(int)g.Task.Type is not (189 or 190)).Select(Row).ToArray();
    var actual=work.Package.Goals(role);
    var originalRows=actual.Where(g=>(int)g.Task.Type!=37211).Select(Row).ToArray();
    var porter=actual.Where(g=>(int)g.Task.Type==37211).ToArray();
    var minerRows=mining.Package.Goals(role);
    var raw=minerRows.Where(g=>(int)g.Task.Type==37201).ToArray();
    if(!baseline.Select(Row).SequenceEqual(minerRows.Where(g=>(int)g.Task.Type!=37201).Select(Row))||
       raw.Length!=(warehouseMode&&role==AiRole.Leader?1:0)||raw.Any(g=>g.Weight<=0||g.Start!=0||g.End!=24)||
       !expected.SequenceEqual(originalRows)||porter.Length!=(role==AiRole.Leader?1:0)||
       porter.Any(g=>g.Weight<=0||g.Start!=0||g.End!=24))
        throw new InvalidOperationException($"Native role/priority/window changed {role}: expected {string.Join(",",expected)}, actual {string.Join(",",actual.Select(Row))}.");
}
if(mining.Package.Goals(AiRole.Leader).All(g=>(int)g.Task.Type!=189)||
    work.Package.Goals(AiRole.Leader).Any(g=>(int)g.Task.Type is 189 or 190))
    throw new InvalidOperationException("Dedicated role separation not proven.");
var constants=GameConstants.FromDatabase(merged);
var factory=new ItemFactory(merged,constants);
using var scratch=new World(new WorldSettings(),new OpenGroundWalkability((x,z)=>heights.BuildingGroundAt(x,z)));
var production=new ProductionSystem(merged,constants,new BodyOptions(),factory,null);
object? warehouseNative=null;
if(storage is {} wsite){
    var pd=PopulationData.Create(merged,world.Towns(),buildings:after);
    var site=pd.Sites.Single(x=>x.InstanceId==Place(18205500));int nativeOwner=pd.FactionOfSite(site.Index);
    if(pd.FactionId(nativeOwner)!=Sid(18205502)||new[]{mine,mill,wsite}.Any(x=>pd.LevelOwnerOf(x,nativeOwner)!=nativeOwner))throw new InvalidOperationException("Actual owner mismatch.");
    using var emptyWorld=new World(new WorldSettings(),new OpenGroundWalkability((x,z)=>heights.BuildingGroundAt(x,z)));
    var prod=new ProductionSystem(pd);var nativeSource=prod.TownWork(emptyWorld,mine,nativeOwner);var nativeMill=prod.TownWork(emptyWorld,mill,nativeOwner);var nativeStorage=prod.TownWork(emptyWorld,wsite,nativeOwner);
    if(nativeSource?.Output?.Count!=0||nativeMill?.Output?.Count!=0||nativeMill.Inputs is not [{Count:0,Level:0,StrayCount:0}]||nativeStorage is not {Storage:{Items.Count:0},Inputs:[],Output:null,Operators:0}||
       nativeStorage.Site!="townwork:"+wsite.Key||!ReferenceEquals(emptyWorld.Machines.Find(nativeStorage.Site),nativeStorage)||!ReferenceEquals(prod.TownWork(emptyWorld,wsite,nativeOwner),nativeStorage)||
       prod.OwnTownMachineOf(emptyWorld,wsite.Key,nativeOwner+1)!=null||!nativeStorage.Data.Accepts(nativeMill.Output!.Recipe.Item,FcsRecordType.Item))throw new InvalidOperationException("Native empty resource storage/owner/recipe mismatch.");
    var item=pd.Items.Create(nativeMill.Output.Recipe.Item,1);if(item is null||!nativeStorage.Storage.FindCell("main",item.Width,item.Height,out _,out _)||nativeStorage.Storage.Items.Count!=0)throw new InvalidOperationException("Detached capacity test refused.");
    warehouseNative=new {key=wsite.Key,machine=nativeStorage.Site,record=wsite.BuildingId,nativeOwner,rawCount=0,product=nativeMill.Output.Recipe.Item,width=nativeStorage.Storage.Width,height=nativeStorage.Storage.Height,empty=true,foreignRejected=true,detachedCapacityOnly=true,position=new{wsite.Position.X,wsite.Position.Y,wsite.Position.Z}};
}
var qnative=production.TownWork(scratch,mine,1);
var mnative=production.TownWork(scratch,mill,1);
if(qnative is not {Output:{Count:0},Inputs:[],HasEmptyInputs:false,Operators:0}||
   mnative is not {Output:{Count:0},Inputs:[{Count:0,Level:0,StrayCount:0}],HasEmptyInputs:true,Operators:0}||
   qnative.Site!="townwork:"+mine.Key||mnative.Site!="townwork:"+mill.Key||scratch.Tick!=0)
    throw new InvalidOperationException("Stock-free native constructor did not produce virgin exact machines.");
// Bridge the actual native constructor facts into the pure ledger contract.
// Never fabricate resident generation, stock or chooser receipt for this fixture.
var permit=new CityPorterLedger.Permit(Place(18205500),Sid(18205502),AiRole.Leader.ToString(),
    package.StringId,"37211",true);
var scope=new Discovery.Scope(permit.Town,permit.Owner,qnative.Site,mnative.Site);
var waterOrRaw=qnative.Output!;
var actualOutput=new Discovery.Output(waterOrRaw.Recipe.Item,waterOrRaw.Count,waterOrRaw.Recipe.Capacity);
var actualSlots=mnative.Inputs.Select((x,i)=>new Discovery.Input(x,i,x.Item,x.Rate,x.Recipe.Capacity,x.Count,x.StrayCount,
    x.Level,x.FillRoom,mnative.FillOrder.Any(q=>ReferenceEquals(q,x)),x.Takes(actualOutput.Item))).ToArray();
var ledger=new CityPorterLedger();
var virginDiscovery=Discovery.Find(scope,[
    new(qnative,scope.Town,scope.Owner,qnative.Site,qnative.Data.Id,true,actualOutput,[]),
    new(mnative,scope.Town,scope.Owner,mnative.Site,mnative.Data.Id,true,null,actualSlots)
],scratch.Tick,scratch.Machines.Version);
if(virginDiscovery is not null||ledger.Snapshot(scratch.Tick).Count!=0)
    throw new InvalidOperationException("Empty native source cannot issue discovery/offer.");
string StartMod=warehouseMode?"LEBWarehousePorterStart052QA":"LEBCityPorterDualStart052QA";
string Start=$"18205520-{StartMod}.mod";
const string startTemplate="1533659-rebirth.mod",startSquad="1533660-rebirth.mod",startActor="1533661-rebirth.mod";
var clone=merged.Find(startTemplate)!.ToFcsRecord();
if(merged.Find(Start)!=null||clone.RecordType!=FcsRecordType.NewGameStartoff||clone.Name!="Empire Citizen"||
   clone.Bools["force start pos"]||clone.References["squad"].Single().TargetStringId!=startSquad||
   merged.Find(startSquad)?.GetReferences("squad").Single().TargetStringId!=startActor)
    throw new InvalidOperationException("Invalid independent native spectator template.");
clone.Id=18205520;clone.StringId=Start;clone.Name=warehouseMode?"LEB QA Warehouse Porter Scout":"LEB QA City Porter Dual Scout";
foreach(var k in clone.References.Keys.Where(k=>k!="squad").ToArray())clone.References.Remove(k);
clone.Bools["force start pos"]=false;
clone.Ints.Remove("start pos X");clone.Ints.Remove("start pos Z");clone.Ints["money"]=0;
clone.References.Add("town",[new(Sid(18205501),0,0,0)]);
var startDir=Path.Combine(output,StartMod);Directory.CreateDirectory(startDir);
var startFile=Path.Combine(startDir,StartMod+".mod");
var startFcs=new FcsFile{FileType=(FcsFileType)16,Author="LEB QA",Version=1,Description="Independent porter native spectator only",NextId=18205521};
startFcs.Records.Add(clone);FcsWriter.WriteFile(startFcs,startFile);
order.Entries.Add(new(Path.GetFileName(startFile),startFile));
var together=GameDatabase.Load(order);
var worldWithStart=WorldLevelData.Load(install,order,true);
if(!world.Towns().SequenceEqual(worldWithStart.Towns())||!world.Buildings().SequenceEqual(worldWithStart.Buildings()))
    throw new InvalidOperationException("Start changed fixture/world geometry.");
var nativeStart=NewGameStart.From(together.Find(Start)!);
if(nativeStart.ForceStartPos||nativeStart.Towns is not [{Id:var record}]||record!=Sid(18205501))
    throw new InvalidOperationException("Not a native unforced start.");
var pop=PopulationData.Create(together,worldWithStart.Towns());
foreach(ulong seed in new ulong[]{0,1,7,23}){
    var site=PopulationSystem.StartPlace(pop,seed,nativeStart);
    if(site.Missing||site.Town?.InstanceId!=Place(18205500)||site.Centre!=new Vector2(centre.X,centre.Z))
        throw new InvalidOperationException("Wrong native spectator site.");
}
var hashes=new[]{mod,Path.Combine(levels,"leveldata.level"),Path.Combine(levels,"zone."+Zone+".zone"),startFile}.ToDictionary(
    x=>Path.GetRelativePath(output,x),x=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(x))),StringComparer.Ordinal);
var evidence=new {game="0.52.0",warehouseNative,warehouseMode,town=Place(18205500),townRecord=Sid(18205501),owner=Sid(18205502),source=mine.Key,target=mill.Key,home=porterHome.Building.Key,minerHome=minerHome.Building.Key,minerWorker=Sid(18205510),minerSquad=minerHome.Template.Id,minerPackage=miningPackage.StringId,
    coordinates=new[]{mine,mill,residence,residence2}.Select(q=>new{q.Key,q.Position.X,q.Position.Y,q.Position.Z}),
    siteClearance,townClearance,slope,worker=Sid(18205505),squad=voluntary.Id,
    role="Leader",package=package.StringId,goal=37211,oneVacancyTemplateOnly=true,
    minerNativeGoals=Enum.GetValues<AiRole>().ToDictionary(r=>r.ToString(),r=>mining.Package.Goals(r).Select(Row).ToArray()),
    nativeGoals=Enum.GetValues<AiRole>().ToDictionary(r=>r.ToString(),r=>work.Package.Goals(r).Select(Row).ToArray()),
    sourceRecord=source.Id,targetRecord=target.Id,raw=Stone,targetProduct=Product,targetPower=target.PowerOutput,
    nativeHousingResolver=true,nativeAiDecode=true,scratchNativeMachineTick=0,noAuthoredGoods=true,noNativeJobInjection=true,noStartupOverride=true,
    permit,actualStockDiscoveryIssued=virginDiscovery is not null,actualOfferIssued=false,actualNativeClaimantMounted=false,runtimeNotVerified=true,hashes};
File.WriteAllText(Path.Combine(output,"OFFLINE-FIXTURE.json"),JsonSerializer.Serialize(evidence,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine($"PASS private FCS {evidence.town}, {evidence.owner}; two separate planned free civilian residents {voluntary.Id}/{minerHome.Template.Id}; native machine identities/recipes/ownership exact; {output}");
