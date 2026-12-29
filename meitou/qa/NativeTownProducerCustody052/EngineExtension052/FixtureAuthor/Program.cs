using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;

const string Lab=@"D:\Kenshi-LEB-Test", Mod="LEBDryWorkshop052QA", Zone="44.11";
const string Stone="1515-gamedata.base", Product="580-gamedata.base";
const string Quarry="2073-gamedata.base", Mill="1863-gamedata.base", House="4092-TwoStorey.mod";
string Sid(int i)=>$"{i}-{Mod}.mod";
string Place(int i)=>$"{i}-{Mod}-INGAME";
string Key(int i)=>$"{Zone}:{Place(i)}";
string State(int i)=>$"{Place(i)}-State";
if(!OperatingSystem.IsWindows()||(args.Length!=1&&(args.Length!=2||args[1]!="--claimed-sibling")))throw new ArgumentException("Expected one new D-only package.");
bool claimed=args.Length==2;
var output=Path.GetFullPath(args[0]);
var game=Path.Combine(Lab,"game");
if(Path.GetDirectoryName(output)!=Lab||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(output),
    claimed?@"\ADryWorkshop052-ClaimedSibling-[0-9]{8}-[0-9]{9}\z":@"\ADryWorkshop052-Package-[0-9]{8}-[0-9]{9}\z")||Path.Exists(output))throw new InvalidOperationException("Needs fresh physical D QA output.");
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
if(Enumerable.Range(18205330,12).Any(i=>vanilla.Find(Sid(i))!=null||beforeTowns.ContainsKey(Place(i))||
   beforeBuildings.ContainsKey(Place(i))||beforeBuildings.ContainsKey(Key(i))))throw new InvalidOperationException("QA namespace collision.");
Vector3 At(float x,float z)=>new(x,heights.BuildingGroundAt(x,z),z);
float Xz(Vector3 a,Vector3 b)=>Vector2.Distance(new(a.X,a.Z),new(b.X,b.Z));
Vector3 centre=At(56300,-94020),a=At(56295,-94085),b=At(56295,-93945),house=At(56390,-94012);
var points=new[]{a,b,house,centre};
float slope=points.Max(q=>new[]{At(q.X+16,q.Z),At(q.X-16,q.Z),At(q.X,q.Z+16),At(q.X,q.Z-16)}.Max(h=>MathF.Abs(h.Y-q.Y)));
float siteClearance=points.Min(p=>beforeBuildings.Values.Min(q=>Xz(p,q.Position)));
float townClearance=beforeTowns.Values.Min(q=>Xz(centre,q.Position));
if(points.Any(p=>!float.IsFinite(p.Y)||WorldLayout.ZoneOf(p.X,p.Z).ToString()!=Zone||Xz(p,centre)>130||
    Xz(p,new(55400,0,-94880))<500)||slope>12||siteClearance<250||townClearance<1200||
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
var town=Clone("55651-rebirth.mod",18205331,"LEB QA Dry Workshop");
Only(town);Link(town,"faction",Sid(18205332));Link(town,"residents",Sid(18205336),1,1);
town.Floats["size radius"]=160; town.Floats["town radius mult"]=1;town.Floats["no-foliage range"]=0;
town.Ints["nest resident population"]=0;town.Ints["num centrepoints"]=0;
town.Bools["residents override"]=true;town.Bools["spawn in town centre"]=false;
town.Bools["is public"]=false;town.Bools["is secret"]=true;town.Bools["distant mesh"]=false;
var faction=Clone("defaultEmpireFactionSID",18205332,"LEB QA Workshop Volunteers");
Only(faction);faction.Ints["roaming population"]=0;faction.Bools["anti slavery"]=true;faction.Bools["offers bounties"]=false;
var worker=Clone("43929-rebirth.mod",18205335,"LEB QA Free Quarry Volunteer");
Only(worker,"clothing");worker.Ints["NPC class"]=4;worker.Ints["slave"]=0;
foreach(var k in new[]{"money min","money max","money item min","money item max"})worker.Ints[k]=0;
worker.Bools["is trader"]=false;
var squad=Clone("43928-rebirth.mod",18205336,"LEB QA Voluntary Quarry Crew");
Only(squad);squad.Strings["layout interior"]="";squad.Strings["layout exterior"]="";Link(squad,"leader",Sid(18205335),1,100);Link(squad,"faction",Sid(18205332));
Link(squad,"building",House);Link(squad,"AI packages",Sid(18205337));
foreach(var k in new[]{"public day","public night","patrol approaches towns","roaming military","is trader"})squad.Bools[k]=false;
squad.Bools["dont multiply"]=true;squad.Ints["building designation"]=0;squad.Ints["vendors fill total amount"]=0;squad.Ints["vendor money"]=0;
var package=Clone("42198-rebirth.mod",18205337,"LEB QA Free Quarry Work");
const string realWork="5261-gamedata.base",stayHome="1136-gamedata.base";
var goals=package.References["Leader AI Goals"].Where(r=>r.TargetStringId is realWork or stayHome).ToList();
if(goals.Count!=2||vanilla.Find(realWork)?.GetInt("enum")!=189||vanilla.Find(stayHome)?.GetInt("enum")!=43)
    throw new InvalidOperationException("Native work/rest rows changed.");
Only(package);package.References.Add("Leader AI Goals",goals);
var modDir=Path.Combine(output,Mod);
var levels=Path.Combine(modDir,"leveldata");
Directory.CreateDirectory(levels);
var mod=Path.Combine(modDir,Mod+".mod");
var dbFile=new FcsFile{FileType=(FcsFileType)16,Version=1,Author="LEB QA",Description="Private data-only dry workshop, no stock",NextId=18205339};
dbFile.Records.AddRange([town,faction,worker,squad,package]);
var originalTuple=goals.Single(r=>r.TargetStringId==realWork);
int[]? borrowedTuple=null;
if(claimed)
{
    const string baseline=@"D:\Kenshi-LEB-Test\DryWorkshop052-Package-20261229-043121753\LEBDryWorkshop052QA";
    string Hash(string file)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
    var original=Path.Combine(baseline,Mod+".mod");
    if((File.GetAttributes(Path.GetDirectoryName(baseline)!)&FileAttributes.ReparsePoint)!=0||
       (File.GetAttributes(baseline)&FileAttributes.ReparsePoint)!=0||
       (File.GetAttributes(original)&FileAttributes.ReparsePoint)!=0||
       Hash(original)!="163155B8748300BD0DEC7045B111EF82B7A947438E5E45644CD3D82A238C4342")
       throw new InvalidOperationException("Original physical QA FCS overlay is not the pinned input.");
    var check=Path.Combine(output,"base-equivalence.check");
    FcsWriter.WriteFile(dbFile,check);
    if(Hash(check)!=Hash(original))throw new InvalidOperationException("Unchanged subset does not recreate exact baseline byte-for-byte.");
    File.Delete(check);
    var goal=Clone(realWork,18205339,"LEB QA Claimed Dry Carry");
    goal.Ints["enum"]=37201;
    if(goal.References.Count!=0)throw new InvalidOperationException("Native task template carries extra linked duties.");
    dbFile.Records.Add(goal);
    dbFile.NextId=18205340;
    borrowedTuple=[originalTuple.Value0,originalTuple.Value1,originalTuple.Value2];
    Link(package,"Leader AI Goals",goal.StringId,borrowedTuple[0],borrowedTuple[1],borrowedTuple[2]);
}
FcsWriter.WriteFile(dbFile,mod);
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
    foreach(var k in new[]{"owner faction ID","owner faction ID0"})s.Strings[k]=Sid(18205332);
    return s;
}
var list=R(FcsRecordType.InstanceCollection,"0-buildinglist");
foreach(var i in new[]{I(18205333,Quarry,a with {Y=0}),I(18205334,Mill,b with {Y=0}),I(18205338,House,house with {Y=0})})
    list.Instances.Add(i);
Level("zone."+Zone+".zone",list,Build(18205333),Build(18205334),Build(18205338));
var towns=R(FcsRecordType.GamestateTownInstanceList,"0-townlist");
towns.Instances.Add(I(18205330,Sid(18205331),centre));
var townState=R(FcsRecordType.GamestateTown,State(18205330));
townState.Strings["instance"]=Place(18205330);
Level("leveldata.level",towns,townState);
if(!FcsReader.ReadFile(mod).Records.Select(r=>r.StringId).ToHashSet().SetEquals(dbFile.Records.Select(r=>r.StringId)))
    throw new InvalidOperationException("FCS roundtrip changed data records.");
if(claimed)
{
    // Round-trip the actual sibling, remove exactly the one new reference/
    // task, and prove that every remaining authored byte is the pinned base.
    var roundtrip=FcsReader.ReadFile(mod);
    var pkg=roundtrip.Records.Single(r=>r.StringId==Sid(18205337));
    var row=pkg.References["Leader AI Goals"].Single(r=>r.TargetStringId==Sid(18205339));
    if(borrowedTuple is null||!borrowedTuple.SequenceEqual(new[]{row.Value0,row.Value1,row.Value2}))
        throw new InvalidOperationException("Claimed leader priority tuple changed on disk.");
    var task=roundtrip.Records.Single(r=>r.StringId==Sid(18205339));
    if(task.Ints.GetValueOrDefault("enum")!=37201||task.References.Count!=0)
        throw new InvalidOperationException("Claimed goal is not exact on disk.");
    pkg.References["Leader AI Goals"].Remove(row);
    roundtrip.Records.Remove(task);
    roundtrip.NextId=18205339;
    var stripped=Path.Combine(output,"claim-stripped.check");
    FcsWriter.WriteFile(roundtrip,stripped);
    if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(stripped)))!=
       "163155B8748300BD0DEC7045B111EF82B7A947438E5E45644CD3D82A238C4342")
       throw new InvalidOperationException("Sibling changed other FCS bytes after normalization.");
    File.Delete(stripped);
}
order.Entries.Add(new LoadOrderEntry(Path.GetFileName(mod),mod));
var merged=GameDatabase.Load(order);
var world=WorldLevelData.Load(install,order,true);
var afterTowns=world.Towns().ToDictionary(t=>t.InstanceId);
var afterBuildings=world.BuildingListEntries().ToDictionary(t=>t.Key);
if(afterTowns.Count!=beforeTowns.Count+1||beforeTowns.Any(x=>!afterTowns.TryGetValue(x.Key,out var newer)||
       newer.TownId!=x.Value.TownId||newer.Position!=x.Value.Position)||
   afterBuildings.Count!=beforeBuildings.Count+3||beforeBuildings.Any(x=>!afterBuildings.TryGetValue(x.Key,out var newer)||
       newer.BuildingId!=x.Value.BuildingId||newer.Position!=x.Value.Position||newer.Rotation!=x.Value.Rotation)||
   !afterTowns.TryGetValue(Place(18205330),out var added)||added.TownId!=Sid(18205331)||added.Position!=centre)
    throw new InvalidOperationException("Unexpected change to native map placements.");
var before=TownBuildings.Build(vanilla,baseWorld,new BuildingLayouts(vanilla,baseWorld.Interiors),heights.BuildingGroundAt,true);
var after=TownBuildings.Build(merged,world,new BuildingLayouts(merged,world.Interiors),heights.BuildingGroundAt,true);
var priorOwnership=before.SelectMany(t=>t.Value.Select(h=>(h.Key,Town:t.Key))).ToHashSet();
var resolvedOwnership=after.SelectMany(t=>t.Value.Select(h=>(h.Key,Town:t.Key))).ToHashSet();
if(!priorOwnership.IsSubsetOf(resolvedOwnership)||!after.TryGetValue(Place(18205330),out var resolved)||resolved.Count!=3)
    throw new InvalidOperationException("World owner resolution conflict.");
TownBuilding Exact(int id,string record,Vector3 loc)
{
    if(resolved.Where(x=>x.Key==Key(id)).ToArray() is not [var owned]||
       resolvedOwnership.Count(x=>x.Key==owned.Key)!=1||
       owned.OwnerFactionId!=Sid(18205332)||owned.BuildingId!=record||owned.IsShop||Xz(owned.Position,loc)>.1||
       Math.Abs(owned.Position.Y-loc.Y)>5)
        throw new InvalidOperationException($"Owner/layout mismatch {id}; {string.Join("|",resolved.Select(q=>$"{q.Key}:{q.Position}:{q.OwnerFactionId}:{q.BuildingId}"))}.");
    return owned;
}
var mine=Exact(18205333,Quarry,a);
var mill=Exact(18205334,Mill,b);
var residence=Exact(18205338,House,house);
var source=MachineData.From(merged,merged.Find(mine.BuildingId)!);
var target=MachineData.From(merged,merged.Find(mill.BuildingId)!);
if(source is not { Function:MachineData.MineFunction, Farm:null, Output:{Item:Stone,Capacity:>0} }||source.Inputs.Count!=0||
   target is not { Function:MachineData.RefineryFunction, PowerOutput:0, Farm:null, Output:{Item:Product,Capacity:>0} }||
   target.Inputs is not [{Item:Stone,Rate:>0,Capacity:>0}]||
   mine.CanHouse||mill.CanHouse||!residence.CanHouse||!residence.HasInterior)
    throw new InvalidOperationException($"Wrong physical machine or home roles: mineHouse={mine.CanHouse}, millHouse={mill.CanHouse}, residence={residence.CanHouse}/{residence.HasInterior}.");
var townData=TownData.From(merged.Find(Sid(18205331))!);
var ownerData=FactionData.From(merged.Find(Sid(18205332))!);
var resident=ResidentHomes.Assign(merged,townData,ownerData,resolved,"204-gamedata.base");
if(!townData.ResidentsOverride||ResidentHomes.DefaultResident(townData,ownerData)!=null||
    ResidentHomes.Entries(townData,ownerData) is not [{V0:1} exact]||exact.Id!=Sid(18205336)||
    resident is not [(var homeResult,var voluntary)]||homeResult.Key!=residence.Key||
    voluntary.Leader?.Id!=Sid(18205335)||voluntary.Squad.Count!=0||voluntary.Squad2.Count!=0||
    voluntary.Slaves.Count!=0||voluntary.Prisoners.Count!=0||voluntary.Housemates.Count!=0||
    voluntary.AiPackages is not [var ai]||ai.Id!=Sid(18205337)||
    merged.Find(Sid(18205335)) is not {} nativeWorker||nativeWorker.GetInt("NPC class",-1)!=4||nativeWorker.GetInt("slave",-1)!=0||
    merged.Find(Sid(18205337))!.ToFcsRecord().References.Count!=1)
    throw new InvalidOperationException($"Native voluntary roster not authenticated: {string.Join(",",resident.Select(x=>x.Building.Key+"/"+x.Template.Id))}.");
var aiDb=new AiDatabase(merged);
var decoded=aiDb.Packages(voluntary);
if(decoded is not [var work]||aiDb.Problems!=0||work.Package.Goals(AiRole.Slave).Count!=0||
   !work.Package.Goals(AiRole.Leader).Select(g=>(int)g.Task.Type).Order().SequenceEqual(claimed?new[]{43,189,37201}:new[]{43,189})||
   work.Package.Goals(AiRole.Leader).Any(g=>g.Weight<=0||g.Start!=0||g.End!=24))
    throw new InvalidOperationException("Native decoded AI package added duties or lost the expected work hours.");
var constants=GameConstants.FromDatabase(merged);
var factory=new ItemFactory(merged,constants);
using var scratch=new World(new WorldSettings(),new OpenGroundWalkability((x,z)=>heights.BuildingGroundAt(x,z)));
var production=new ProductionSystem(merged,constants,new BodyOptions(),factory,null);
var qnative=production.TownWork(scratch,mine,1);
var mnative=production.TownWork(scratch,mill,1);
if(qnative is not {Output:{Count:0},Inputs:[],HasEmptyInputs:false,Operators:0}||
   mnative is not {Output:{Count:0},Inputs:[{Count:0,Level:0,StrayCount:0}],HasEmptyInputs:true,Operators:0}||
   qnative.Site!="townwork:"+mine.Key||mnative.Site!="townwork:"+mill.Key||scratch.Tick!=0)
    throw new InvalidOperationException("Stock-free native constructor did not produce virgin exact machines.");
var hashes=new[]{mod,Path.Combine(levels,"leveldata.level"),Path.Combine(levels,"zone."+Zone+".zone")}.ToDictionary(
    x=>Path.GetRelativePath(modDir,x),x=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(x))),StringComparer.Ordinal);
if(claimed&&(hashes[@"leveldata\leveldata.level"]!="CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6"||
   hashes[@"leveldata\zone.44.11.zone"]!="B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F"))
    throw new InvalidOperationException("The level tree differs from the original.");
if(claimed)
{
    const string spectator=@"D:\Kenshi-LEB-Test\DryWorkshop052-Observer-20261229-043236157\LEBDryWorkshopStart052QA\LEBDryWorkshopStart052QA.mod";
    const string startId="18205339-LEBDryWorkshopStart052QA.mod";
    var spectatorDir=Path.GetDirectoryName(spectator)!;
    if(new[]{Path.GetDirectoryName(spectatorDir)!,spectatorDir,spectator}.Any(p=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)||
       Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(spectator)))!="488AF3791119C6649F8C712D3F3F625163562E48193F8C6BB2B2184415C09FF5")
       throw new InvalidOperationException("Expected pinned data-only spectator record.");
    order.Entries.Add(new(Path.GetFileName(spectator),spectator));
    var together=GameDatabase.Load(order);
    if(together.Find(startId) is not {} startRow||
       !startRow.GetReferences("town").Any(r=>r.TargetStringId==Sid(18205331))||
       together.Find(Sid(18205339))?.GetInt("enum")!=37201||
       together.Find(Sid(18205337))?.GetReferences("Leader AI Goals").Count(r=>r.TargetStringId==Sid(18205339))!=1)
       throw new InvalidOperationException("Full namespace lookup failed with shared numeric start/goal ID.");
}
var evidence=new {game="0.52.0",town=Place(18205330),townRecord=Sid(18205331),owner=Sid(18205332),source=mine.Key,target=mill.Key,home=residence.Key,
    coordinates=new[]{mine,mill,residence}.Select(q=>new{q.Key,q.Position.X,q.Position.Y,q.Position.Z}),
    siteClearance,townClearance,slope,worker=Sid(18205335),squad=voluntary.Id,goals=claimed?new[]{189,43,37201}:new[]{189,43},borrowedTuple,claimedSibling=claimed,spectatorNamespaceVerified=claimed,
    sourceRecord=source.Id,targetRecord=target.Id,raw=Stone,targetProduct=Product,targetPower=target.PowerOutput,
    nativeHousingResolver=true,nativeAiDecode=true,scratchNativeMachineTick=0,noAuthoredGoods=true,noNativeJobInjection=true,noStartupOverride=true,runtimeNotVerified=true,hashes};
File.WriteAllText(Path.Combine(output,"OFFLINE-FIXTURE.json"),JsonSerializer.Serialize(evidence,new JsonSerializerOptions{WriteIndented=true}));
Console.WriteLine($"PASS private FCS {evidence.town}, {evidence.owner}; one planned civilian resident {voluntary.Id}; native machine identities/recipes/ownership exact; {output}");
