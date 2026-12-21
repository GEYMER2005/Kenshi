using System;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Bridge=LivingEconomyBridge.ConnectedOrder.NativeShelfBuySelection;
using Fence=LivingEconomyBridge.ConnectedOrder.NativeShelfLegProvenance;

var world=new object();var window=new object();var sharedSeat=new object();
var session=new Fence.Session(world,window,"save","lineage","shop","counter","owner","depot",11,22,0,9);
var scope=new Fence.Source(session,"sku","untagged exact variant");
var mounted=new Bridge.Mounted(sharedSeat,sharedSeat,new object(),new object(),new object(),new object(),1,true,false);
var buyer=new CharacterId(0,0);var seller=new CharacterId(14,0);
var token=new InventoryItemToken(3,"sku","backpack_content",4,2,3,1);
var exact=new Bridge.Basis(Bridge.Purpose.ExplicitShelfPurchase,scope,mounted,buyer,seller,token,31,
    true,false,3,4,3,2,1000,200,90,90,3,true,true);
var now=new Bridge.Current(exact,123,123);
int assertions=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);assertions++;}
PassiveQuantityIntent<Bridge.Basis> Select(Bridge.Basis b,int n=5){
    var p=new PassiveQuantityIntent<Bridge.Basis>();
    p.Observe(b,120);
    var offer=p.Visible(b)??throw new Exception("offer");
    Check(p.Pick(offer.Nonce),"clicked exact control");
    p.Observe(b,121);
    var modal=p.TakeOpen(b)??throw new Exception("modal");
    Check(p.Reply(modal,n),"actual callback");
    Check(p.Observe(b,122)==(n==5?5:0),"verified selection");
    return p;
}
var g=new Bridge();
Check(g.Issue(new(),now) is null,"no real typed callback");
Check(g.Issue(Select(exact,4),now) is null,"wrong quantity");
var preview=exact with {Purpose=Bridge.Purpose.PreviewOnly};
Check(g.Issue(Select(preview),now with {Basis=preview}) is null,"passive log never authorizes command");
var sel=Select(exact);
var lease=g.Issue(sel,now)??throw new Exception("issue");
Check(g.Issue(sel,now) is null,"one pending intent");
var cmd=g.TakeForImmediateInputs(lease,now);
Check(cmd is {Quantity:3,Seat:0,Tick:123,Equip:false,IntoBag:false}&&cmd.Into==buyer&&cmd.Item==token,"exact constructed native quantity three");
Check(g.TakeForImmediateInputs(lease,now) is null&&g.Issue(sel,now) is null,"no exact replay");
void RejectIssue(Bridge.Basis wrong,string why){
   var p=Select(wrong);Check(new Bridge().Issue(p,now with {Basis=wrong}) is null,why);
}
RejectIssue(exact with {Native=mounted with {NativeWindowSeat=new object()}},"window not owned by actual solo seat");
RejectIssue(exact with {Native=mounted with {BuyerOwnedBySeat=false}},"buyer not owned by seat");
RejectIssue(exact with {Native=mounted with {Seats=2}},"multi-seat unsupported");
RejectIssue(exact with {Native=mounted with {PerPlayerVendorCats=true}},"per-player vendor wallets unsupported");
RejectIssue(exact with {Held=true},"held uncertainty");
RejectIssue(exact with {FilterFree=false},"arbitrary price filter");
RejectIssue(exact with {NoBuyback=false},"native buyback");
RejectIssue(exact with {VerifiedFits=2},"no space for three");
RejectIssue(exact with {QuotedShelfCats=91},"quote exceeds explicit cap");
RejectIssue(exact with {BuyerCats=89},"insufficient cats");
RejectIssue(exact with {NativeRowUnits=1},"three separate rows not one stack");
RejectIssue(exact with {Depot=1},"warehouse data changed");
void RejectDrift(Bridge.Current changed,string why){
   var h=new Bridge();var ticket=h.Issue(Select(exact),now)??throw new Exception("drift setup");
   Check(h.TakeForImmediateInputs(ticket,changed) is null&&h.TakeForImmediateInputs(ticket,now) is null,why);
}
RejectDrift(now with {SnapshotTick=122},"stale engine frame");
RejectDrift(now with {Basis=exact with {FrameRevision=32}},"different frame revision");
RejectDrift(now with {Basis=exact with {NativeRow=token with{X=5}}},"same row index recycled token");
RejectDrift(now with {Basis=exact with {Scope=scope with {Variant="different"}}},"physical variant drift");
RejectDrift(now with {Basis=exact with {BuyerCats=999}},"buyer purse amount drift");
RejectDrift(now with {Basis=exact with {SellerCats=201}},"seller purse amount drift");
RejectDrift(now with {Basis=exact with {Shelf=2}},"actual shelf drift");
RejectDrift(now with {Basis=exact with {BuyerUnits=5}},"buyer inventory drift");
RejectDrift(now with {Basis=exact with {Native=mounted with {BuyerPurse=new object()}}},"buyer purse identity drift");
RejectDrift(now with {Basis=exact with {Scope=scope with {Session=session with {Window=new object(),Epoch=10}}}},"close and reopen");
RejectDrift(now with {Basis=exact with {Scope=scope with {Session=session with {World=new object()}}}},"different world");
RejectDrift(now with {Basis=exact with {Scope=scope with {Session=session with {Seller=99}}}},"different stable seller");
RejectDrift(now with {WorldTick=125,SnapshotTick=125},"expired across queue/time");
var clear=new Bridge();var c=clear.Issue(Select(exact),now)??throw new Exception("close setup");
clear.Clear();Check(clear.TakeForImmediateInputs(c,now) is null,"explicit native close");
var race=new Bridge();var once=race.Issue(Select(exact),now)??throw new Exception("race setup");
Check(Enumerable.Range(0,20).AsParallel().Count(_=>race.TakeForImmediateInputs(once,now) is not null)==1,
    "one concurrent consumer, no dispatcher attached");
Console.WriteLine($"NATIVE_SHELF_BUY_SELECTION_CHECKS pass=True assertions={assertions} nativeCommandConstructed=True dispatched=False game=False");
