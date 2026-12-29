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
var db=GameDatabase.Load(order);
var world=WorldLevelData.Load(install,order,true);
var town=world.Towns().Single(x=>x.InstanceId=="7-Newwworld-INGAME");
if(town.TownId!="18024-Newwworld.mod")throw new Exception("town");
var heights=TerrainHeightmap.Open(install);
var buildings=TownBuildings.Build(db,world,new BuildingLayouts(db,world.Interiors),heights.BuildingGroundAt,true)[town.InstanceId];
var nodes=Bind<Func<GameDatabase,GameRecord,UseNode[]?>>("UseNodes",typeof(UseNode[]));
var ids=Bind<Func<GameDatabase,GameRecord,string[]?>>("UseNodeIds",typeof(string[]));
foreach(var (key,record) in new[]{("24.25:2948-Newwworld-INGAME","1921-gamedata.base"),("24.25:2745-Newwworld-INGAME","40548-small_changes_otto.mod")})
{
    var b=buildings.Single(x=>x.Key==key&&x.BuildingId==record&&x.OwnerFactionId=="1083-gamedata.base");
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
