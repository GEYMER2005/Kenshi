using System;
using BridgeMarket.QA;
using Meitou.Simulation.Items;
using P=BridgeMarket.QA.NativeSplitPreview;

int checks=0;
void Check(bool a,string test){if(!a)throw new InvalidOperationException(test);checks++;}
var s=new P.Scope(new(),new(),new(),new(),new(),new(),new(),11,12,1,"lineage","counter","owner","depot");
P.Sample B(int shelf,long depot,string sku="water",string variant="neutral") {
   var g=new P.Goods(sku,variant);
   var row=new P.NativeRow(new InventoryItemToken(3,sku,"main",4,2,shelf,1),g,1,true,false,true,true,30,30L*shelf);
   return new(s,row,new(g,g,shelf,depot,440),100,100,9,10_000,500,shelf,false,P.Evidence.All);
}
P.Result Go(P.Sample? a,P.Sample? b,int n=5,int bound=4096,long expiry=101)=>P.Read(a,b,n,bound,expiry);
void Reject(P.Sample? a,P.Sample? b,string why,int n=5,int bound=4096,long expiry=101)=>Check(Go(a,b,n,bound,expiry) is {State:P.Status.Unknown,Terms:null},why);
void Cross(P.Sample a,P.Sample b,string why)=>Reject(a,b,why);
void Both(P.Sample b,string why,int n=5)=>Reject(b,b,why,n);
foreach(var (a,b,c,sku,variant) in new[]{(3,2,5,"water","neutral"),(1,1,2,"bandage","grade-a"),(7,25,11,"stone","ore"),(30,20,50,"building","grade-b"),(64,500,91,"silk","white")})
{
   var q=B(a,b,sku,variant);
   var n=Go(q,q,c);
   Check(n is {State:P.Status.Preview,Terms:{}}&&n.Terms.Immediate==a&&n.Terms.Deferred==c-a&&n.Terms.Selected==c&&n.Terms.ObservedShelfCats==30L*a&&n.Terms.ExactGoods==q.Row.Goods,"generic preview "+c);
   Check(P.Describe(n.Terms!).Contains("Покупка не выполняется",StringComparison.Ordinal),"truthful caption");
}
var x=B(3,2);
Check(Go(x,x,1) is {State:P.Status.LeaveNativeUnchanged,Terms:null},"within shelf vanilla only");
Check(Go(x,x,3) is {State:P.Status.LeaveNativeUnchanged,Terms:null},"at shelf vanilla only");
var empty=B(0,6);
Check(Go(empty,empty,4) is {State:P.Status.SeparateWarehousePath,Terms:null},"zero shelf cannot enter mixed");
Reject(x,x,"zero",0);Reject(x,x,"negative",-1);Reject(x,x,"transport boundary",5,4);
Check(Go(x,x,5,5).Terms is not null,"inclusive policy cap");
Reject(x,x,"not enough free",6);Reject(x,x,"max int selection cannot overflow",int.MaxValue,int.MaxValue);
Reject(x,x,"expired",5,4096,100);Reject(null,x,"no old sample");Reject(x,null,"closed");
Cross(x,x with {SampleTick=99},"stale engine sample");
Cross(x,x with {CurrentTick=99,SampleTick=99},"clock reversal");
Cross(x,x with {SemanticGeneration=10},"semantic generation drift");
Cross(x,x with {Physical=x.Physical with {StockGeneration=441}},"stock generation drift");
Cross(x,x with {Physical=x.Physical with {FreeDepotUnits=1}},"depot drift");
Cross(x,x with {Scope=s with {Owner="unrelated"}},"cross-owner");
Cross(x,x with {Scope=s with {SaveLineage="foreign"}},"cross-save");
Cross(x,x with {Scope=s with {Buyer=77}},"cross-buyer");
Cross(x,x with {Scope=s with {Seller=77}},"cross-seller");
Cross(x,x with {Scope=s with {Epoch=2}},"reopen");
Cross(x,x with {Scope=s with {Window=new()}},"window object replaced");
Cross(x,x with {Scope=s with {PhysicalShelf=new()}},"shelf object replaced");
Cross(x,x with {Scope=s with {PhysicalDepot=new()}},"depot object replaced");
Cross(x,x with {Scope=s with {BuyerPurse=new()}},"purse object replaced");
Cross(x,x with {Scope=s with {Seat=new()}},"seat changed");
Cross(x,x with {BuyerCats=9_999},"buyer cash drift");
Cross(x,x with {SellerCats=501},"seller cash drift");
Cross(x,x with {Row=x.Row with {Token=x.Row.Token with {X=5}}},"recycled same index");
Cross(x,x with {Row=x.Row with {ExactNativeWholeCats=91}},"price drift");
Both(x with {Row=x.Row with {Token=x.Row.Token with {Record="unknown"}}},"token wrong record");
Both(x with {Row=x.Row with {Token=x.Row.Token with {Quantity=2}}},"split native stacks");
Both(x with {Row=x.Row with {MatchingRows=2}},"ambiguous native row");
Both(x with {Row=x.Row with {MatchingRows=0}},"missing native row");
Both(x with {Row=x.Row with {Enabled=false}},"disabled native row");
Both(x with {Row=x.Row with {Buyback=true}},"buyback");
Both(x with {Row=x.Row with {ChargeFree=false}},"charged lot");
Both(x with {Row=x.Row with {ChargeAccountingIndependent=false}},"charge evidence unknown");
Both(x with {Row=x.Row with {NativeUnitCats=long.MaxValue}},"multiplication overflow");
Both(x with {Row=x.Row with {ExactNativeWholeCats=0}},"native whole missing");
Both(x with {Row=x.Row with {ExactNativeWholeCats=91}},"nonlinear/rounded price");
Both(x with {BuyerCats=89},"insufficient funds");
Both(x with {SellerCats=long.MaxValue-89},"seller overflow");
Both(x with {VerifiedFits=2},"partial fit");
Both(x with {Held=true},"held");
Both(x with {Scope=s with {PhysicalShelf=s.PhysicalDepot}},"aliased stock");
Both(x with {Scope=s with {BuyerPurse=s.SellerPurse}},"aliased purse");
Both(x with {Physical=x.Physical with {ShelfGoods=new("water","other")}},"physical shelf variant mismatch");
Both(x with {Physical=x.Physical with {DepotGoods=new("water","other")}},"physical depot variant mismatch");
for(int bit=1;bit<=(int)P.Evidence.SerialFresh;bit*=2)Both(x with {Known=P.Evidence.All&~(P.Evidence)bit},"missing independent mask "+bit);
Both(x with {Known=P.Evidence.All|(P.Evidence)1024},"unknown mask");
Console.WriteLine($"PASS {checks} pure structural assertions; no engine calls, operations, native UI or authority");
