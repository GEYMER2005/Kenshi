using System;
using System.IO;
using System.Text.Json;
using LivingEconomyBridge.Meitou;

const string A="209-gamedata.base", B="1914-gamedata.base";
string root=args[0], save=Path.Combine(root,"Bridge-QA-C11");
var c=new ShopCatalogSettings(save,"counter","warehouse",12,13,35,new[]{
    new CatalogItemSettings(A,"Bandage",30,3,20,5),
    new CatalogItemSettings(B,"Water",30,3,20,5)
},true);
var freight=new ScopedProcurementOrder(save,0,0,"supplier",A,2,20,35,3,"warehouse",45,StableCarrier:14,OffscreenApproach:new FreightApproach(-89232,1507,15330,23));
var tests=0;
void Case(string name,bool valid,ShopCatalogSettings? cfg,ScopedProcurementOrder? order,bool marker=true,
           string depot="warehouse",bool extras=false,string markerText="{\"Version\":1}",bool mixedScope=true)
{
    string dir=Path.Combine(root,name); Directory.CreateDirectory(dir);
    void Json(string f,object payload)=>File.WriteAllText(Path.Combine(dir,f),JsonSerializer.Serialize(payload));
    if(cfg is not null)Json("qa-shop-catalog.json",cfg);
    if(order is not null)Json("procurement-order.json",order);
    if(marker)File.WriteAllText(Path.Combine(dir,"qa-catalog-freight.json"),markerText);
    if(extras)Json("auto-haul.json",new object[]{});
    Json("native-depot-load.json",new{SaveFolder=save,Site=depot,BuildingRecord="fixture",FactionRecord="faction",TownSite=244,
         Item=A,AdditionalItems=mixedScope?new[]{B}:null});
    var fault=CatalogFreightGate.Check(dir,out var pair);
    if((fault is null)!=valid || (pair is not null)!=(valid && marker))throw new Exception(name+": "+(fault??"null"));
    if(pair is {} joint && ScopedProcurementOrder.KeyFor(joint.Order)!=ScopedProcurementOrder.KeyFor(order!))
        throw new Exception("legacy freight key changed");
    tests++;Console.WriteLine("PASS "+name);
}
Case("01-valid",true,c,freight);
Case("02-carrier-porter-alias",false,c,freight with{StableCarrier=c.Porter});
Case("03-carrier-seller-alias",false,c,freight with{StableCarrier=c.Seller});
Case("04-dispatch-not-paid",false,c,freight with{DispatchLoadedCargo=true});
Case("05-warehouse-is-counter",false,c,freight with{DestinationSite=c.CounterSite});
Case("06-wrong-path",false,c,freight with{SaveFolder=Path.Combine(root,"Bridge-QA-Other")});
Case("07-SKU-outside-catalog",false,c,freight with{Item="12617-nodes_otto.mod"});
Case("08-broken-depot",false,c,freight,depot:"other");
Case("09-absent-marker",false,c,freight,marker:false);
Case("10-mixed-roles",false,c,freight,extras:true);
Case("11-unknown-marker",false,c,freight,markerText:"{\"Version\":2}");
Case("12-recurring-offline",false,c,freight with{ReorderAt=0,OfflineCoverageTicks=300});
Case("13-marker-without-freight",false,c,null);
Case("14-marker-without-catalog",false,null,freight);
Case("15-legacy-catalog-alone",true,c,null,marker:false);
Case("16-legacy-freight-alone",true,null,freight,marker:false);
Case("17-unscoped-second-SKU",false,c,freight,mixedScope:false);
Case("18-no-explicit-approach",false,c,freight with{OffscreenApproach=null});
Console.WriteLine($"{tests} joint production gate tests passed.");
