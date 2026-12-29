using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using static LebProducerDiscovery052.Discovery;

const string root=@"D:\Kenshi-LEB-Test\game";
const string townId="158-rebirth-INGAME", townRecord="964-gamedata.base", owner="1084-gamedata.base";
const string sourceKey="43.29:2175-Newwworld-INGAME", targetKey="43.29:2299-rebirth-INGAME";
const string sourceData="1924-gamedata.base", targetData="40546-small_changes_otto.mod";
static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
var install=GameInstall.Open(root);
var order=LoadOrder.BaseGame(install);
var db=GameDatabase.Load(order);
var world=WorldLevelData.Load(install,order,true);
var town=world.Towns().Single(x=>x.InstanceId==townId);
Require(town.TownId==townRecord,"Wrong exact Eyesocket town record");
var heights=TerrainHeightmap.Open(install);
var towns=TownBuildings.Build(db,world,new BuildingLayouts(db,world.Interiors),heights.BuildingGroundAt,true);
var buildings=towns[townId];
var source=buildings.Single(b=>b.Key==sourceKey);
var target=buildings.Single(b=>b.Key==targetKey);
Require(source.BuildingId==sourceData&&target.BuildingId==targetData&&!source.IsShop&&!target.IsShop,
    "Authored exact well/farm placement or kind differs");
Require(source.OwnerFactionId==owner&&target.OwnerFactionId==owner,"Native owner binding differs");
var well=MachineData.From(db,db.Find(source.BuildingId)!)!;
var farm=MachineData.From(db,db.Find(target.BuildingId)!)!;
if(well.Output is not {} output||string.IsNullOrEmpty(output.Item)||farm.Inputs.Where(x=>x.Item==output.Item&&x.Rate>0)
    .ToArray() is not [var matched])throw new InvalidOperationException("No unique matching authored water recipe section");
Console.WriteLine($"NATIVE STATIC EXACT town={townId}/{townRecord} owner={owner} well={source.Key}/{source.BuildingId} farm={target.Key}/{target.BuildingId} item={output.Item} inputRate={matched.Rate:R} output={farm.Output?.Item}");
var wells=buildings.Where(b=>b.Key!=sourceKey&&b.OwnerFactionId==owner&&b.BuildingId==source.BuildingId).OrderBy(b=>b.Key).ToArray();
var farms=buildings.Where(b=>b.Key!=targetKey&&b.OwnerFactionId==owner&&b.BuildingId==target.BuildingId).OrderBy(b=>b.Key).ToArray();
Console.WriteLine("ACTUAL SAME-RECORD WELL DECOYS "+string.Join(" ",wells.Select(b=>b.Key)));
Console.WriteLine("ACTUAL SAME-RECORD FARM DECOYS "+string.Join(" ",farms.Select(b=>b.Key)));
var alternatives=buildings.Where(b=>b.Key!=sourceKey&&b.Key!=targetKey&&b.OwnerFactionId==owner&&!b.IsShop)
    .Select(b=>(b,Data:db.Find(b.BuildingId) is {} record?MachineData.From(db,record):null))
    .Where(x=>x.Data is not null).ToArray();
var suppliers=alternatives.Where(x=>x.Data!.Output?.Item==output.Item).ToArray();
var recipients=alternatives.Where(x=>x.Data!.Inputs.Any(i=>i.Item==output.Item&&i.Rate>0)).ToArray();
Console.WriteLine("ACTUAL ALTERNATE WATER SUPPLIERS "+string.Join(" ",suppliers.Select(x=>$"{x.b.Key}/{x.b.BuildingId}")));
Console.WriteLine("ACTUAL ALTERNATE WATER RECIPIENTS "+string.Join(" ",recipients.Select(x=>$"{x.b.Key}/{x.b.BuildingId}")));
Console.WriteLine($"NATIVE RESOLVED XYZ source={source.Position} recipient={target.Position}; same-record alternatives are not synthesized");
string Src(string key)=>"townwork:"+key;
var scope=new Scope(townId,owner,Src(source.Key),Src(target.Key));
// Hypothetical normalized data only. No World, production machine, item, actor or staged inventory is created.
var donor=new Endpoint(new object(),townId,owner,scope.Source,source.BuildingId,true,new(output.Item,1,output.Capacity),[]);
int index=Array.IndexOf(farm.Inputs.ToArray(),matched);
var section=new Input(new object(),index,matched.Item,matched.Rate,matched.Capacity,0,0,.25f,matched.Capacity,true,true);
var destination=new Endpoint(new object(),townId,owner,scope.Recipient,target.BuildingId,true,null,[section]);
var altSuppliers=suppliers.Select(x=>donor with{Identity=new object(),Site=Src(x.b.Key),DataId=x.b.BuildingId,
    Product=new(output.Item,1,x.Data!.Output!.Value.Capacity)}).ToArray();
var namedDecoys=altSuppliers.Concat(recipients.Select(x=>destination with{
    Identity=new object(),Site=Src(x.b.Key),DataId=x.b.BuildingId,
    Slots=x.Data!.Inputs.Select((i,k)=>new Input(new object(),k,i.Item,i.Rate,i.Capacity,0,0,.25f,i.Capacity,true,i.Item==output.Item)).ToArray()
})).ToArray();
var alternateScope=scope with {Source=Src("43.29:3456-rebirth-INGAME")};
var alternate=altSuppliers.Single(x=>x.Site==alternateScope.Source);
var second=altSuppliers.Single(x=>x.Site==Src("43.29:3458-rebirth-INGAME"));
Require(alternate.DataId==second.DataId&&LebProducerDiscovery052.Discovery.Find(alternateScope,[destination,..altSuppliers],1,1)?.Source.Identity==alternate.Identity&&
    LebProducerDiscovery052.Discovery.Find(alternateScope,[destination,second],1,1) is null,"Actual same-record alternative-well placement aliased");
var bound=LebProducerDiscovery052.Discovery.Find(scope,[donor,destination,..namedDecoys],1,1);
Require(bound is not null&&ReferenceEquals(bound.Source.Identity,donor.Identity)&&
    ReferenceEquals(bound.Recipient.Identity,destination.Identity)&&bound.Product.Item==output.Item&&bound.Slot.Index==index,
    "Exact authored named pair did not win over existing decoy");
var pair=bound!;
Require(!MatchesDryAssumptions(pair,scope.Source,scope.Recipient,output.Item,matched.Rate),
    "Hypothetical fractional irrigation incorrectly passes dry guards");
Require(LebProducerDiscovery052.Discovery.Find(scope,[destination,..namedDecoys],1,1) is null,
    "Exact donor absent yet real decoy substituted");
Require(LebProducerDiscovery052.Discovery.Find(scope,[donor,..namedDecoys],1,1) is null,
    "Exact recipient absent yet real decoy substituted");
Console.WriteLine($"PASS static native recipe ties at slot={index}; synthetic exact-site/absent-site/fractional refusal with {namedDecoys.Length} actual alternate keys, no runtime or stock proof");
