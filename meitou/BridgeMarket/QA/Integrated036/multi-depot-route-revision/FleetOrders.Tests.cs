using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using LivingEconomyBridge.Meitou;

const string single="procurement-order.json", plural="procurement-orders.json";
var root=args[0];
Directory.CreateDirectory(root);
var old=JsonSerializer.Deserialize<ScopedProcurementOrder>(File.ReadAllText(args[1]))!;
var a=old with{ SaveFolder=Path.Combine(root,"Bridge-QA-Fleet"),DestinationSite="Dock-A",StableCarrier=11,Item="1914-gamedata.base" };
var b=a with{DestinationSite="Dock-B",StableCarrier=12};
var other="12617-nodes_otto.mod";
string Folder(string name){string p=Path.Combine(root,name);Directory.CreateDirectory(p);return p;}
void Put<T>(string dir,string name,T value)=>File.WriteAllText(Path.Combine(dir,name),JsonSerializer.Serialize(value));
object Depot(ScopedProcurementOrder row)=>new{row.SaveFolder, Site=row.DestinationSite!, BuildingRecord="building",
  FactionRecord="faction",TownSite=244,row.Item};
void Good(string name,Action<string> setup,Action<ScopedProcurementOrder[]> check)
{
   string p=Folder(name);setup(p);check(ScopedProcurementOrder.ReadOrders(p));Console.WriteLine("PASS "+name);
}
void Check(bool ok,string detail){if(!ok)throw new Exception(detail);}
void Bad(string name,Action<string> setup)
{
   string p=Folder(name);setup(p);
   try{ScopedProcurementOrder.ReadOrders(p);}
   catch(InvalidDataException){Console.WriteLine("PASS "+name);return;}
   throw new Exception(name+" was accepted");
}
void Pair(string p,params ScopedProcurementOrder[] rows){Put(p,plural,rows);Put(p,"native-depot-loads.json",rows.Select(Depot).ToArray());}
Good("no configuration",_=>{},rows=>Check(rows.Length==0,"missing must be inactive"));
Good("legacy key unchanged",p=>Put(p,single,old),rows=>Check(rows.Length==1&&ScopedProcurementOrder.KeyFor(rows[0])=="procurement-order-70E123DB262DB75CB3297D856A6E7548","v6 key changed"));
Good("two scoped routes",p=>Pair(p,b,a),r=>Check(r.Length==2&&r.Select(ScopedProcurementOrder.KeyFor).ToHashSet().SetEquals(new[]{ScopedProcurementOrder.KeyFor(a),ScopedProcurementOrder.KeyFor(b)}),"row wrapper changed keys"));
Bad("duplicate carrier",p=>Pair(p,a,b with{StableCarrier=a.StableCarrier}));
Bad("same physical target different item",p=>Pair(p,a,b with{DestinationSite=a.DestinationSite,Item=other}));
Bad("different save",p=>Pair(p,a,b with{SaveFolder=Path.Combine(root,"Bridge-QA-Other")}));
Bad("no matching depot",p=>{Put(p,plural,new[]{a,b});Put(p,"native-depot-load.json",Depot(a));});
Bad("one bad row refuses whole configuration",p=>Pair(p,a,b with{Units=0}));
Bad("mixed singleton and plural",p=>{Pair(p,a,b);Put(p,single,old);});
Bad("mixed native farm policy",p=>{Pair(p,a,b);Put(p,"auto-haul.json",new[]{1});});
Bad("mixed shop policy",p=>{Pair(p,a,b);Put(p,"qa-shop-porters.json",new[]{1});});
Bad("single row in plural",p=>Pair(p,a));
Bad("five rows in plural",p=>Pair(p,a,b,b with{StableCarrier=13,DestinationSite="C"},b with{StableCarrier=14,DestinationSite="D"},b with{StableCarrier=15,DestinationSite="E"}));
