using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation.Navigation;
using Meitou.Simulation.Population;
const string Lab=@"D:\Kenshi-LEB-Test", Original="WarehousePorter052-DataOnly-20261230-020339389", Prior="WarehouseTwo052-Paired-20261230-022710381-control-two";
const string Start="LEBWarehousePorterStart052QA", Fcs="LEBWarehousePorter052QA", StartId="18205520-LEBWarehousePorterStart052QA.mod";
const int X=57040,Z=-93240;
string Sha(string p)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
void Plain(string p){for(string? q=Path.GetFullPath(p);q is not null;q=Path.GetDirectoryName(q)){if((File.GetAttributes(q)&FileAttributes.ReparsePoint)!=0)throw new IOException("Redirected input "+q);if(q==Lab)break;}}
if(args.Length!=1)throw new ArgumentException("Fresh exact D destination required");var output=Path.GetFullPath(args[0]);
if(Path.GetDirectoryName(output)!=Lab||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(output),@"^WarehouseScout052-DataOnly-[0-9]{8}-[0-9]{9}$")||Path.Exists(output))throw new IOException("Fresh D destination required");
var old=Path.Combine(Lab,Original);var game=Path.Combine(Lab,"game");Plain(old);Plain(game);
var pins=new Dictionary<string,string>{[$"{Fcs}/{Fcs}.mod"]="D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A",[$"{Fcs}/leveldata/leveldata.level"]="0802743A1BA1C4ADCFDE3E76C93C525FF286CE1E9C814D5371D0BFAFB442620C",[$"{Fcs}/leveldata/zone.44.11.zone"]="41E851764A9402137D47F393F96B935D1A1CBEB0B6F72E4A71FA06E63F8AEDE2",[$"{Start}/{Start}.mod"]="21114CF630EFA7914A5B4E9374946820396088940CF1E1AE62B6C5CBC9DA67EA"};
foreach(var (relative,sha) in pins){string p=Path.Combine(old,relative);Plain(p);if(Sha(p)!=sha)throw new IOException("Prior fixture sha mismatch "+relative);}
var gd=Path.Combine(game,"data","gamedata.base");Plain(gd);using(var fp=JsonDocument.Parse(File.ReadAllText(Path.Combine(Lab,"checkpoint","test-file-fingerprints.json"))))if(Sha(gd)!=fp.RootElement.GetProperty("steamGameData").GetString())throw new IOException("Native base mismatch");
var install=GameInstall.Open(game);var order=LoadOrder.BaseGame(install);var vanilla=WorldLevelData.Load(install,order,true);var heights=TerrainHeightmap.Open(install);
var cacheDir=Path.Combine(Lab,Prior,"profile","navmesh");var cache=Path.Combine(cacheDir,"zone.44.11.nav");Plain(cache);
const string CacheSha="366DB6C24330C216E0AF571E6E25AA17C8D22CEEE713E690877C6763BA2A84A1";if(Sha(cache)!=CacheSha)throw new IOException("Prior native zone cache changed");
using var reader=new BinaryReader(File.OpenRead(cache));if(new string(reader.ReadChars(4))!="MNAV"||reader.ReadInt32()!=10||reader.ReadInt32()!=44||reader.ReadInt32()!=11)throw new IOException("cache layout");uint bh=reader.ReadUInt32(),sh=reader.ReadUInt32();var mesh=new NavMeshCache(cacheDir).TryLoad(44,11,bh,sh)??throw new IOException("Native cache decode refused");var nav=NavWorld.Empty.With(mesh);
Vector2[] fixture=[new(56595,-94085),new(56595,-93945),new(56690,-94012),new(56500,-94070),new(56500,-93965)];var p0=new Vector2(X,Z);
float fixtureDistance=fixture.Min(q=>Vector2.Distance(p0,q)),siteDistance=vanilla.BuildingListEntries().Min(q=>Vector2.Distance(p0,new(q.Position.X,q.Position.Z))),townDistance=vanilla.Towns().Min(q=>Vector2.Distance(p0,new(q.Position.X,q.Position.Z)));
var roads=vanilla.Roads().SelectMany(r=>r.Points.Zip(r.Points.Skip(1),(a,b)=>(a:new Vector2(a.X,a.Z),b:new Vector2(b.X,b.Z))));float roadDistance=roads.Min(r=>{var ab=r.b-r.a;return Vector2.Distance(p0,r.a+ab*Math.Clamp(Vector2.Dot(p0-r.a,ab)/Math.Max(.0001f,ab.LengthSquared()),0,1));});
if(WorldLayout.ZoneOf(X,Z).ToString()!="44.11"||fixtureDistance<830||siteDistance<2700||townDistance<3400||roadDistance<750)throw new IOException("Scout separation not attested");
var samples=new List<object>();float min=float.MaxValue,max=float.MinValue;
foreach(var dx in new[]{-24,0,24})foreach(var dz in new[]{-24,0,24}){float terrain=heights.BuildingGroundAt(X+dx,Z+dz);var q=new Vector3(X+dx,terrain,Z+dz);if(!nav.TryFindPolygon(q,2,out var poly,out var snap,null,4)||poly.Polygon>=mesh.InteriorStart||mesh.Areas[poly.Polygon]!=NavArea.Ground||!mesh.Kept[poly.Polygon]||!mesh.Contains(poly.Polygon,q.X,q.Z)||Vector3.Distance(q,snap)>2)throw new IOException("Native ground patch unavailable");min=Math.Min(min,snap.Y);max=Math.Max(max,snap.Y);samples.Add(new{dx,dz,terrain,floor=snap.Y,poly=poly.Polygon,snap=Vector3.Distance(q,snap)});}if(max-min>4)throw new IOException("Native floor patch not flat enough");
var origStart=Path.Combine(old,Start,Start+".mod");var f=FcsReader.ReadFile(origStart);var r=f.Records.Single();if(r.StringId!=StartId||r.RecordType!=FcsRecordType.NewGameStartoff||r.Bools["force start pos"]||r.Ints.ContainsKey("start pos X")||r.Ints.ContainsKey("start pos Z")||r.Ints["money"]!=0)throw new IOException("Prior start schema mismatch");
Directory.CreateDirectory(output);foreach(var (relative,sha) in pins.Where(k=>!k.Key.StartsWith(Start+"/",StringComparison.Ordinal))){var dest=Path.Combine(output,relative);Directory.CreateDirectory(Path.GetDirectoryName(dest)!);File.Copy(Path.Combine(old,relative),dest);if(Sha(dest)!=sha)throw new IOException("Fixture copy mismatch");}
var newStart=Path.Combine(output,Start,Start+".mod");Directory.CreateDirectory(Path.GetDirectoryName(newStart)!);r.Bools["force start pos"]=true;r.Ints["start pos X"]=X;r.Ints["start pos Z"]=Z;FcsWriter.WriteFile(f,newStart);
var decoded=FcsReader.ReadFile(newStart);var changed=decoded.Records.Single();changed.Bools["force start pos"]=false;changed.Ints.Remove("start pos X");changed.Ints.Remove("start pos Z");var reverse=Path.Combine(output,"reverse-temp.mod");FcsWriter.WriteFile(decoded,reverse);if(Sha(reverse)!=pins[$"{Start}/{Start}.mod"])throw new IOException("Not exactly three start field edits");File.Delete(reverse);
order.Entries.Add(new(Fcs+".mod",Path.Combine(output,Fcs,Fcs+".mod")));order.Entries.Add(new(Start+".mod",origStart));var before=WorldLevelData.Load(install,order,true);order.Entries.RemoveAt(order.Entries.Count-1);order.Entries.Add(new(Start+".mod",newStart));var db=GameDatabase.Load(order);var after=WorldLevelData.Load(install,order,true);if(!before.Towns().SequenceEqual(after.Towns())||!before.Buildings().SequenceEqual(after.Buildings()))throw new IOException("Map content changed");var native=NewGameStart.From(db.Find(StartId)!);var pop=PopulationData.Create(db,after.Towns());foreach(ulong seed in new ulong[]{0,1,7,23}){var sp=PopulationSystem.StartPlace(pop,seed,native);if(sp.Missing||sp.Centre!=p0||sp.Town is not null)throw new IOException("Native authored start mismatch");}
var result=new{nativeStart=StartId,x=X,z=Z,zone="44.11",cacheSha=CacheSha,buildingHash=bh,settingsHash=sh,fixtureDistance,siteDistance,townDistance,roadDistance,samples,unchangedFixture=true,reverseByteExact=true,nativeRuntimeNotVerified=true,startSha=Sha(newStart)};File.WriteAllText(Path.Combine(output,"REMOTE-SCOUT.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(result));
