using System;
using LivingEconomyBridge.ConnectedOrder;
using P=LivingEconomyBridge.ConnectedOrder.TwoBusinessPilotIsolation;
var a=new BusinessCustodyEnvelope.Binding("market-A","counter-A","faction","depot-A",21);
var b=new BusinessCustodyEnvelope.Binding("market-B","counter-B","faction","depot-B",22);
var scope=new BusinessCustodyEnvelope.Scope("save-pilot",11,[a,b]);
var buyerPurse=new object();
P.ObservedCounter Native(BusinessCustodyEnvelope.Binding k,ulong porter,string shelf)=>new(
    k.Business,k.Counter,k.Owner,k.Depot,k.Seller,porter,new object(),new object(),
    [new(shelf,new object())],new(k.Depot,new object()),true);
var x=Native(a,31,"shelf-A");var y=Native(b,32,"shelf-B");
int n=0;
void Check(P.Gate expected,P.Gate actual,string name){
   if(actual!=expected)throw new InvalidOperationException(name+": "+actual);
   n++;Console.WriteLine("BUSINESS_PILOT_ISOLATION "+name);
}
Check(P.Gate.Ready,P.Check(scope,buyerPurse,[x,y]),"independent shelves and shops, same legal faction");
Check(P.Gate.Ready,P.Check(scope,buyerPurse,[y,x]),"independent ordering");
Check(P.Gate.InvalidScope,P.Check(scope,buyerPurse,[x,x]),"repeated business");
Check(P.Gate.InvalidScope,P.Check(scope,buyerPurse,[x,y with {Owner="unlicensed"}]),"unlicensed owner");
Check(P.Gate.UnknownNativeSource,P.Check(scope,null,[x,y]),"missing observed purse");
Check(P.Gate.UnknownNativeSource,P.Check(scope,buyerPurse,[x,y with {SourceAttested=false}]),"unknown native source");
Check(P.Gate.SharedRole,P.Check(scope,buyerPurse,[x,y with {Porter=21}]),"cross-business role reuse");
Check(P.Gate.SharedRole,P.Check(scope,buyerPurse,[x,y with {Porter=11}]),"buyer reused as porter");
Check(P.Gate.SharedNativeSite,P.Check(scope,buyerPurse,[x,y with {Shelf=[new(x.Depot,new object())]}]),"same native key in a different role");
Check(P.Gate.SharedNativeObject,P.Check(scope,buyerPurse,[x,y with {Shelf=[new("another-name",x.Warehouse.InventoryReference)]}]),"same inventory under a different key");
Check(P.Gate.SharedNativeObject,P.Check(scope,buyerPurse,[x,y with {NativeShopProjection=x.Shelf[0].InventoryReference}]),"projection aliases a real shelf");
Check(P.Gate.SharedNativeObject,P.Check(scope,buyerPurse,[x,y with {NativeSellerPurse=x.NativeSellerPurse}]),"both shops spend from the same seller purse");
Check(P.Gate.SharedNativeObject,P.Check(scope,buyerPurse,[x,y with {NativeSellerPurse=buyerPurse}]),"native seller shares the purchase purse");
Check(P.Gate.InvalidScope,P.Check(scope,buyerPurse,[x,y with {Warehouse=y.Warehouse with {NativeKey="unknown"}}]),"wrong exact warehouse source");
var shared=b with{Depot=a.Depot};
Check(P.Gate.SharedNativeSite,P.Check(scope with{VerifiedBusinesses=[a,shared]},buyerPurse,[x,Native(shared,32,"shelf-B")]),"licensed shared depot does not prove independence");
Console.WriteLine($"BUSINESS_PILOT_ISOLATION_END pass=True cases={n} structuralOnly=True");
