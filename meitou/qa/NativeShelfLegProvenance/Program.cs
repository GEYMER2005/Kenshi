using System;
using System.Linq;
using System.Threading.Tasks;
using LivingEconomyBridge.ConnectedOrder;
using Fence=LivingEconomyBridge.ConnectedOrder.NativeShelfLegProvenance;

var f=new Fence();
var world=new object();var window=new object();var dispatch=new object();
var session=new Fence.Session(world,window,"exact-save","lineage","shop","counter","owner","depot",11,22,0,9);
var src=new Fence.Source(session,"sku","exact neutral variant");
var before=new Fence.Stamp(src,100,21,5,3,7,1000,200,false);
var after=new Fence.Stamp(src,100,22,8,0,7,940,260,false);
var row=new Fence.Row(4,"lossless-native-token",21);
var spec=new Fence.Spec(Guid.NewGuid(),3,2,130);
var ev=new Fence.NativeSale(1,true,true,false,11,22,"sku",3,60,100);
var actual=new Fence.Observation(dispatch,row,before,after,ev);
int count=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;}
Fence.Ticket Arm(Fence? box=null)=>(box??f).Arm(spec,before,row,dispatch)??throw new Exception("positive arm");
void Refuses(Fence.Observation x,string why){
   var ticket=Arm();
   Check(!f.Submit(ticket,x),why);
   Check(!f.Submit(ticket,actual)&&f.Take(ticket,after) is null,why+" consumes failed attempt");
}
void Drift(Fence.Stamp fresh,string why){
   var ticket=Arm();
   Check(f.Submit(ticket,actual),why+" setup");
   Check(f.Take(ticket,fresh) is null&&f.Take(ticket,after) is null,why+" consumes stale proof");
}
var unattached=new Fence.Ticket(Guid.NewGuid(),spec,before,row);
Check(!f.Submit(unattached,actual)&&f.Take(unattached,after) is null,"no ticket, no authority");
Check(f.Arm(spec with {Deferred=0},before,row,dispatch) is null,"shelf-only/vanilla no ticket");
Check(f.Arm(spec with {Immediate=0},before,row,dispatch) is null,"warehouse-only is not shelf leg");
Check(f.Arm(spec with {Expires=before.Tick},before,row,dispatch) is null,"expired issue");
Check(f.Arm(spec,before with {Depot=1},row,dispatch) is null,"insufficient depot");
Check(f.Arm(spec,before with {Shelf=4},row,dispatch) is null,"split is not valid while additional shelf units exist");
Check(f.Arm(spec,before with {Held=true},row,dispatch) is null,"held uncertainty");
var good=Arm();
Check(f.Arm(spec,before,row,new object()) is null,"only one active slot");
Check(f.Take(good,after) is null,"cannot consume before native receipt");
var copy=new Fence.Ticket(good.Nonce,good.Spec,good.Selection,good.Row);
Check(!f.Submit(copy,actual),"same nonce is not the same capability");
Check(f.Submit(good,actual)&&!f.Submit(good,actual),"publish once");
Check(f.Take(copy,after) is null,"cloned ticket cannot consume");
var proved=f.Take(good,after with {Tick=101});
Check(proved is not null&&ReferenceEquals(proved.Ticket,good)&&proved.Sale.Paid==60&&proved.After.StockRevision==22,"exact paid proof");
Check(f.Take(good,after) is null&&!f.Submit(good,actual),"one-shot/replay");
Refuses(actual with {NativeDispatch=new object()},"wrong native invocation");
Refuses(actual with {Selected=row with {Token="changed"}},"wrong row token");
Refuses(actual with {Selected=row with {Revision=20}},"stale pre-sale revision");
Refuses(actual with {Before=before with {Tick=130},After=after with {Tick=130},Event=ev with {Tick=130}},"expired sale");
Refuses(actual with {Event=ev with {Buyer=12}},"wrong receipt buyer");
Refuses(actual with {Event=ev with {Seller=21}},"wrong receipt seller");
Refuses(actual with {Event=ev with {EventCount=2}},"two receipts");
Refuses(actual with {Event=ev with {WindowBuy=false}},"not a window purchase");
Refuses(actual with {Event=ev with {Delivered=false}},"not delivered");
Refuses(actual with {Event=ev with {Buyback=true}},"buyback");
Refuses(actual with {Event=ev with {Units=2}},"native partial sale");
Refuses(actual with {After=after with {Shelf=1}},"physical shelf delta");
Refuses(actual with {After=after with {Depot=6}},"warehouse delta before consent");
Refuses(actual with {After=after with {BuyerUnits=7}},"buyer physical inventory delta");
Refuses(actual with {After=after with {BuyerCats=941}},"buyer purse delta");
Refuses(actual with {After=after with {SellerCats=261}},"seller purse delta");
Refuses(actual with {Before=before with {SellerCats=long.MaxValue}},"overflow/drift");
Refuses(actual with {Before=before with {BuyerCats=1010},After=after with {BuyerCats=950}},"wallet drift before dispatch despite balanced native receipt");
Refuses(actual with {Before=before with {Depot=8},After=after with {Depot=8}},"depot drift before dispatch despite unchanged sale deltas");
Refuses(actual with {Before=before with {Shelf=4},After=after with {Shelf=1}},"shelf drift before dispatch despite exact sale delta");
Refuses(actual with {After=after with {Source=src with {Variant="different"}}},"wrong physical variant");
Refuses(actual with {After=after with {Source=src with {Session=session with {Epoch=10}}}},"wrong epoch");
Drift(after with {StockRevision=23},"drift after purchase revision");
Drift(after with {Source=src with {Session=session with {Window=new object()}}},"reopened window");
Drift(after with {Source=src with {Session=session with {World=new object()}}},"different world");
Drift(after with {Source=src with {Session=session with {Depot="foreign"}}},"different source");
Drift(after with {Source=src with {Session=session with {Buyer=12}}},"different stable buyer");
Drift(after with {Tick=130},"expired handoff");
Drift(after with {Held=true},"held handoff uncertainty");
var close=Arm();Check(f.Submit(close,actual),"close setup");f.Clear(session);
Check(f.Take(close,after) is null,"matching native close invalidates");
var other=Arm();Check(f.Submit(other,actual),"wrong close setup");f.Clear(session with {Window=new object()});
Check(f.Take(other,after) is not null,"unrelated window close leaves exact proof");
var race=Arm();Check(f.Submit(race,actual),"one-shot concurrency setup");
Check(Enumerable.Range(0,20).AsParallel().Count(_=>f.Take(race,after) is not null)==1,"one concurrent consumer");
Check(after.Depot==before.Depot&&before.BuyerCats==1000&&before.SellerCats==200,
    "input values immutable; no physical, wallet or consent action");
var typed=new PortableToken(4,"sku",3);
var typedRow=row with {Token="native-typed",ExactNative=typed};
var observedTyped=actual with {Selected=typedRow};
Check(f.Arm(spec,before,typedRow with {ExactNative=null},dispatch) is null,"opaque marker cannot stand in for native typed token");
Check(f.Arm(spec,before,typedRow with {ExactNative=typed with {Quantity=2}},dispatch) is null,"typed quantity mismatch at arm");
Check(f.Arm(spec,before,typedRow with {ExactNative=typed with {Record="other"}},dispatch) is null,"typed record mismatch at arm");
Check(f.Arm(spec,before,typedRow with {ExactNative=typed with {Index=5}},dispatch) is null,"typed index mismatch at arm");
Check(f.Arm(spec,before,typedRow with {Token="string-bypass"},dispatch) is null,"native typed value cannot use text-only mode");
var typedBad=f.Arm(spec,before,typedRow,dispatch)??throw new Exception("typed setup");
var equalClone=typed with {};
Check(equalClone==typed&&!ReferenceEquals(equalClone,typed),"synthetic typed value clone is semantically equal");
Check(!f.Submit(typedBad,observedTyped with {Selected=typedRow with {ExactNative=equalClone}})&&
      !f.Submit(typedBad,observedTyped),"substituted reference rejects and consumes typed receipt attempt");
var typedGood=f.Arm(spec,before,typedRow,dispatch)??throw new Exception("typed success setup");
Check(f.Submit(typedGood,observedTyped)&&f.Take(typedGood,after) is not null,
    "only exact armed opaque typed token can attest receipt");
Console.WriteLine($"NATIVE_SHELF_LEG_CHECKS pass=True assertions={count} runtimeOnly=True game=False");

sealed record PortableToken(int Index,string Record,int Quantity):Fence.IExactRowToken;
