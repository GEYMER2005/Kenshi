using System.Numerics;
using Meitou.Data.World;
using LivingEconomyBridge.Qa;
using static LivingEconomyBridge.Qa.NativeRestockAuthority052.NativeShopAuthority;
if(!Shape)throw new Exception("Exact 0.52 native private Places(int) and typed Shops property shape unavailable");
var b=new TownBuilding("43.11:12-Newwworld-INGAME","4028-TwoStorey.mod","Bakery",Vector3.Zero,0,false,false,[]);
var clone=b with{};
if(!UniqueReference([b],b)||UniqueReference([clone],b)||UniqueReference([b,b],b)||UniqueReference([],b)||UniqueReference(null,b))throw new Exception("Native authority must be exact reference once, not structural ID/name/raw false flag");
if(Contains(null,154,b,out _)||Contains(null,-1,b,out _))throw new Exception("No index means no authority");
Console.WriteLine("PASS pinned native Places(int) and Shops shape; reference-positive and clone/duplicate/absent/no-index negatives. No loaded world.");
var fixtures=new[]{new TownFixture("counter","native9",false,Vector3.Zero,0){Function=9,StorageWidth=3,StorageHeight=2},
 new TownFixture("resource","native2",false,Vector3.Zero,0){Function=2,StorageWidth=3,StorageHeight=2},
 new TownFixture("general","native13",false,Vector3.Zero,0){Function=13,StorageWidth=3,StorageHeight=2},
 new TownFixture("no-grid","native9",false,Vector3.Zero,0){Function=9},
 new TownFixture("other","native7",false,Vector3.Zero,0){Function=7,StorageWidth=3,StorageHeight=2}};
if(fixtures.Count(f=>f.HoldsShopStock)!=3||fixtures.Count(f=>f.SellsToShoppers)!=1||!fixtures[0].SellsToShoppers||fixtures[1].SellsToShoppers||fixtures[2].SellsToShoppers)
 throw new Exception("Actual native refill vs shopper fixture semantics mismatch");
Console.WriteLine("PASS actual SDK fixture function 2/9/13 refill only, 9 shopper, no grid/other excluded; no stock or World.");
