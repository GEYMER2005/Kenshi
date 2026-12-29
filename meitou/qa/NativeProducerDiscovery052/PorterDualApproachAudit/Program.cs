using Meitou.Content;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Simulation.Locks;
using System.Reflection;
using System.Numerics;
using Meitou.Simulation;
const string Lab=@"D:\Kenshi-LEB-Test";
var install=GameInstall.Open(Path.Combine(Lab,"game"));
var order=LoadOrder.BaseGame(install);
var fixture=Path.Combine(Lab,@"CityPorterDual052-DataOnly-20261230-012200941\LEBCityPorterDual052QA\LEBCityPorterDual052QA.mod");
if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(fixture)))!="70F3224F44DF7D507F57C84C3959DADF03771A0CA9EE9A6418900560CC966D8B")throw new Exception("fixture pin");
order.Entries.Add(new(Path.GetFileName(fixture),fixture));
var db=GameDatabase.Load(order);
var world=WorldLevelData.Load(install,order,true);
var town=world.Towns().Single(x=>x.InstanceId=="18205500-LEBCityPorterDual052QA-INGAME");
if(town.TownId!="18205501-LEBCityPorterDual052QA.mod")throw new Exception("town");
var heights=TerrainHeightmap.Open(install);
var buildings=TownBuildings.Build(db,world,new BuildingLayouts(db,world.Interiors),heights.BuildingGroundAt,true)[town.InstanceId];
var nodes=Bind<Func<GameDatabase,GameRecord,UseNode[]?>>("UseNodes",typeof(UseNode[]));
var ids=Bind<Func<GameDatabase,GameRecord,string[]?>>("UseNodeIds",typeof(string[]));
foreach(var (key,record) in new[]{("44.11:18205503-LEBCityPorterDual052QA-INGAME","2073-gamedata.base"),("44.11:18205504-LEBCityPorterDual052QA-INGAME","1863-gamedata.base")})
{
    var b=buildings.Single(x=>x.Key==key&&x.BuildingId==record&&x.OwnerFactionId=="18205502-LEBCityPorterDual052QA.mod");
    var r=db.Find(record)!;
    var list=nodes(db,r)??[];var names=ids(db,r)??[];
    if(list.Length!=names.Length)throw new Exception("mismatched native node IDs");
    Console.WriteLine($"{key} {record} center={b.Position} yaw={b.Yaw:R} nodes={list.Length}");
    for(int i=0;i<list.Length;i++)
    {
        var worldAt=b.Position+Vector3.Transform(list[i].At,SimRotation.AroundY(b.Yaw));
        Console.WriteLine($" {names[i]} local={list[i].At} transformed={worldAt} centreDistance={Vector3.Distance(b.Position,worldAt):R}");
    }
}
Console.WriteLine("Static native node geometry only; no live actor/surface/marker verdict.");
static T Bind<T>(string name,Type result) where T:Delegate
{
    var m=typeof(FixtureRegistry).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic,null,[typeof(GameDatabase),typeof(GameRecord)],null);
    if(m is null||m.DeclaringType!=typeof(FixtureRegistry)||m.ReturnType!=result)throw new Exception("signature mismatch "+name);
    return m.CreateDelegate<T>();
}
