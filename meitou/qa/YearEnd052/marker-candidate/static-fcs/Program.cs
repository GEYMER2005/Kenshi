using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;
using Meitou.Simulation.Movement;
const string Lab=@"D:\Kenshi-LEB-Test", Key="44.11:18205504-LEBWarehousePorter052QA-INGAME";
var game=Path.Combine(Lab,"game");
var mod=Path.Combine(Lab,"WarehouseProductCustody052-TwoLotPacket-20261230-032316336","mods","LEBWarehousePorter052QA","LEBWarehousePorter052QA.mod");
if(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(mod)))!="D211DE1CE1B3F49F645D6FDE17EFD30495FD017A92E8FBE1F98392EE3E48DB5A")throw new Exception("wrong prior fixture");
var install=GameInstall.Open(game);var order=LoadOrder.BaseGame(install);order.Entries.Add(new LoadOrderEntry(Path.GetFileName(mod),mod));
var db=GameDatabase.Load(order);var level=WorldLevelData.Load(install,order,true);var heights=TerrainHeightmap.Open(install);
var buildings=TownBuildings.Build(db,level,new BuildingLayouts(db,level.Interiors),heights.BuildingGroundAt,true);
var target=buildings.Values.SelectMany(x=>x).Single(b=>b.Key==Key);
var pop=PopulationData.Create(db,level.Towns(),buildings:buildings);var ai=new AiSystem(pop);
using var scratch=new World(new WorldSettings(),new OpenGroundWalkability((x,z)=>heights.BuildingGroundAt(x,z)));
// Read exact stock use node count to distinguish native one-marker choice from map-dependent choice.
var registry=typeof(AiSystem).Assembly.GetType("Meitou.Simulation.Locks.FixtureRegistry")!;
var use=registry.GetMethod("UseNodes",BindingFlags.NonPublic|BindingFlags.Static)!;
var nodes=(Array?)use.Invoke(null,[db,db.Find(target.BuildingId)!]);
Console.WriteLine($"target={target.Key} record={target.BuildingId} centre={target.Position} yaw={target.Yaw} nativeUseNodes={nodes?.Length}");
if(nodes is null||nodes.Length==0)throw new Exception("no authored work node");
var markerMethod=typeof(AiSystem).GetMethod("WorkMarker",BindingFlags.Instance|BindingFlags.NonPublic)!;
foreach(var origin in new[]{new Vector3(56612.773f,949.93225f,-94104.266f),new Vector3(56638.21f,948.414f,-94088.875f)})
{
 var marker=(Vector3)markerMethod.Invoke(ai,[scratch,target,origin])!;
 Console.WriteLine($"native WorkMarker open-ground oracle only origin={origin} marker={marker} distance={Vector3.Distance(origin,marker)} sameAsCentre={marker==target.Position}");
 foreach(var placed in nodes.Cast<object>().Select(n=>target.Position+Vector3.Transform((Vector3)n.GetType().GetProperty("At")!.GetValue(n)!,Matrix4x4.CreateRotationY(target.Yaw))).OrderBy(p=>Vector3.Distance(origin,p))) Console.WriteLine($"candidate {placed} distance={Vector3.Distance(origin,placed)}");
}
Console.WriteLine("Detached actual FCS/native authored nodes ranked on an intentionally open-ground oracle only; live nav walkability can reject nodes. No FloorNear, live path, stock mutation, or world ticks.");