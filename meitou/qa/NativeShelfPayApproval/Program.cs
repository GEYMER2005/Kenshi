using System;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Bridge=LivingEconomyBridge.ConnectedOrder.NativeShelfBuySelection;
using Fence=LivingEconomyBridge.ConnectedOrder.NativeShelfLegProvenance;
using Pay=LivingEconomyBridge.ConnectedOrder.NativeShelfPayApproval;

var world=new object();var window=new object();var sharedSeat=new object();var ui=new object();var hit=new object();
var session=new Fence.Session(world,window,"save","lineage","shop","counter","owner","depot",11,22,0,9);
var scope=new Fence.Source(session,"sku","untagged exact variant");
var mounted=new Bridge.Mounted(sharedSeat,sharedSeat,new object(),new object(),new object(),new object(),1,true,false);
var token=new InventoryItemToken(3,"sku","backpack_content",4,2,3,1);
var exact=new Bridge.Basis(Bridge.Purpose.ExplicitShelfPurchase,scope,mounted,new CharacterId(0,0),new CharacterId(14,0),token,31,
    true,false,3,4,3,2,1000,200,90,90,3,true,true);
Pay.Live At(long t)=>new(new(exact,t,t),ui,hit);
int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
Pay Gate()=>new(new(true,false));
(Pay.Prompt Prompt,object Dialog,Guid Click) Setup(Pay g,int qty=5){
    Check(g.Observe(At(120)) is null,"no approval before click");
    var id=g.Visible(At(120))??throw new Exception("visible");
    Check(!g.Click(At(120),new object(),id),"foreign hit");
    Check(g.Click(At(120),hit,id)&&!g.Click(At(120),hit,id),"one exact click");
    Check(g.Observe(At(121)) is null,"no approval before picker");
    var picker=g.TakePicker(At(121))??throw new Exception("picker");
    Check(g.QuantityReply(picker,qty)&&!g.QuantityReply(picker,qty),"one real quantity callback");
    Check(g.Observe(At(122)) is null,"picker is not approval");
    if(qty!=5){Check(g.Pending(At(122)) is null,"wrong quantity");return (null!,new object(),id);}
    var p=g.Pending(At(122))??throw new Exception("pending");
    var modal=new object();
    Check(!g.RecordNativeReply(p,At(122),modal,true),"unmounted callback");
    Check(g.BindDisplayed(p,At(122),modal)&&!g.BindDisplayed(p,At(122),new object()),"one actual dialog");
    return (p,modal,id);
}
foreach(var options in new Pay.Options[]{new(),new(false,true),new(true,true)}){
   var off=new Pay(options);Check(off.Observe(At(120)) is null&&off.Visible(At(120)) is null,"disabled or bench exclusive");
}
Setup(Gate(),4);
var ok=Gate();var s=Setup(ok);
Check(!ok.RecordNativeReply(s.Prompt,At(123),new object(),true),"foreign modal");
Check(ok.RecordNativeReply(s.Prompt,At(123),s.Dialog,true)&&!ok.RecordNativeReply(s.Prompt,At(123),s.Dialog,true),"owned Yes once");
var approval=ok.Observe(At(124));
Check(approval is not null&&Pay.Prompt.Quantity==3&&approval.Prompt.SelectionNonce==s.Click&&
    approval.Prompt.Quote.Native.Basis==exact&&approval.Prompt.Question.Contains("90")&&
    approval.Prompt.Question.Contains("не заказываются")&&approval.Answered.Native.WorldTick==123&&
    approval.Verified.Native.WorldTick==124,"fixed approval facts; no changed balances, bag, shelf or depot");
Check(ok.Observe(At(124)) is null&&!ok.RecordNativeReply(s.Prompt,At(124),s.Dialog,true)&&!ok.Click(At(124),hit,s.Click),"receipt/click replay");
var no=Gate();var n=Setup(no);
Check(no.RecordNativeReply(n.Prompt,At(123),n.Dialog,false)&&no.Observe(At(123)) is null,"No terminal");
var dismiss=Gate();var d=Setup(dismiss);dismiss.Dismiss(d.Dialog);
Check(!dismiss.RecordNativeReply(d.Prompt,At(123),d.Dialog,true)&&dismiss.Observe(At(123)) is null,"dismiss terminal");
void Drift(Pay.Live changed,string why){
   var g=Gate();var q=Setup(g);Check(g.RecordNativeReply(q.Prompt,At(123),q.Dialog,true),"prior Yes");
   Check(g.Observe(changed) is null&&g.Observe(At(124)) is null,why);
}
Pay.Live B(Bridge.Basis b)=>At(124) with {Native=new(b,124,124)};
Drift(B(exact with{BuyerCats=999}),"buyer cash");
Drift(B(exact with{SellerCats=201}),"seller cash");
Drift(B(exact with{BuyerUnits=5}),"buyer bag");
Drift(B(exact with{Shelf=2}),"shelf");
Drift(B(exact with{Depot=1}),"warehouse");
Drift(B(exact with{QuotedShelfCats=91,ConfirmedShelfCap=91}),"price");
Drift(B(exact with{FrameRevision=32}),"frame");
Drift(B(exact with{Native=mounted with{NativeWindowSeat=new object()}}),"seat");
Drift(B(exact with{Scope=scope with{Session=session with{Window=new object(),Epoch=10}}}),"reopen");
Drift(At(124) with{Native=new(exact,124,123)},"stale tick");
Drift(At(125),"delayed answer");
var timeout=Gate();var old=Setup(timeout);
Check(!timeout.RecordNativeReply(old.Prompt,At(420),old.Dialog,true)&&timeout.Observe(At(420)) is null,"timeout inclusive");
var close=Gate();var stale=Setup(close);
Check(close.Observe(null) is null&&!close.RecordNativeReply(stale.Prompt,At(123),stale.Dialog,true),"close invalidates callback");

Pay.Approval Accepted(Pay gate)
{
    var t=Setup(gate);
    Check(gate.RecordNativeReply(t.Prompt,At(123),t.Dialog,true),"real typed Yes");
    return gate.Observe(At(124))??throw new Exception("missing serial approval");
}
var auth=Gate(); var verified=Accepted(auth);var native=new Bridge();
var fabricated=new Pay.Approval(verified.Prompt,verified.Answered,verified.Verified);
Check(native.IssueApproved(auth,fabricated,At(124)) is null,"manufactured evidence cannot claim opaque slot");
Check(native.IssueApproved(Gate(),verified,At(124)) is null,"approval belongs to one owner gate");
var intent=native.IssueApproved(auth,verified,At(124))??throw new Exception("issue approved");
Check(intent.SelectionNonce==verified.Prompt.SelectionNonce&&intent.Deadline==126&&
    intent.Selected.QuotedShelfCats==90&&intent.Selected==exact,"preserve original nonce and short dispatch TTL");
Check(new Bridge().IssueApproved(auth,verified,At(124)) is null,"two target gates cannot redeem same approval");
Check(native.TakeForImmediateInputs(intent,At(124).Native) is null,"legacy selector take cannot bypass approval lease");
var item=native.TakeApprovedForImmediateInputs(intent,At(125));
Check(item is {Quantity:3,Seat:0,Tick:125,Equip:false,IntoBag:false}&&item.Item==token&&item.Into==exact.Buyer,"one exact native command materialized, not dispatched");
Check(native.TakeApprovedForImmediateInputs(intent,At(125)) is null&&native.IssueApproved(auth,verified,At(125)) is null,
    "one command and one issue");
void RejectHandoff(Pay.Live changed,string why)
{
    var g=Gate();var x=Accepted(g);var h=new Bridge();
    Check(h.IssueApproved(g,x,changed) is null&&h.IssueApproved(g,x,At(124)) is null,why);
}
RejectHandoff(At(125),"later serial tick cannot mint immediate lease");
RejectHandoff(B(exact with{BuyerCats=999}),"dirty cash before issuance");
RejectHandoff(At(124) with{ExplicitControl=new object()},"foreign pick control before issuance");
RejectHandoff(At(124) with{Frontend=new object()},"foreign UI before issuance");
var c1=Gate();var a1=Accepted(c1);Check(c1.Observe(null) is null&&new Bridge().IssueApproved(c1,a1,At(124)) is null,"closed after Yes");
void RejectTake(Pay.Live after,string why)
{
    var g=Gate();var a=Accepted(g);var h=new Bridge();var i=h.IssueApproved(g,a,At(124))!;
    Check(i is not null&&h.TakeApprovedForImmediateInputs(i,after) is null&&h.TakeApprovedForImmediateInputs(i,At(124)) is null,why);
}
RejectTake(At(126),"dispatch expired independently of original modal");
RejectTake(B(exact with{Depot=1}),"stock drift after issuance");
RejectTake(B(exact with{FrameRevision=32}),"semantic frame drift after issuance");
RejectTake(B(exact with{Scope=scope with{Session=session with{Window=new object(),Epoch=10}}}),"reopened after issuance");
var c2=Gate();var a2=Accepted(c2);var h2=new Bridge();var i2=h2.IssueApproved(c2,a2,At(124))!;
Check(i2 is not null&&c2.Observe(null) is null&&h2.TakeApprovedForImmediateInputs(i2,At(124)) is null,"close poisons issued lease even if old snapshot is replayed");
var c3=Gate();var a3=Accepted(c3);var h3=new Bridge();var i3=h3.IssueApproved(c3,a3,At(124))!;
Check(i3 is not null&&c3.Observe(B(exact with{BuyerCats=999})) is null&&
    h3.TakeApprovedForImmediateInputs(i3,At(124)) is null,"intermediate dirty observation poisons issued lease");


(NativeShelfHeadlessYesTransfer Transfer,NativeShelfHeadlessYesTransfer.Mount Mount,
 Bridge Native,Action Normal,TClock Clock) Transfer(bool bench=false)
{
    var gate=Gate(); var shown=Setup(gate);var target=new Bridge();var clock=new TClock(); bool normal=false;
    var bridge=new NativeShelfHeadlessYesTransfer(gate,target,()=>normal,clock);
    var m=new NativeShelfHeadlessYesTransfer.Mount(bench?NativeShelfHeadlessYesTransfer.Route.BenchNoBuy:
        NativeShelfHeadlessYesTransfer.Route.ExplicitHeadlessOnly,shown.Prompt,ui,shown.Dialog,new object(),()=>{});
    Check(bridge.Arm(m)==!bench,"only explicit headless purpose may arm");
    return (bridge,m,target,()=>normal=true,clock);
}
NativeShelfHeadlessYesTransfer.Hit? Enter(NativeShelfHeadlessYesTransfer x,NativeShelfHeadlessYesTransfer.Mount m)=>
    x.EnterButtonA(m.Frontend,m.NativeDialog,m.FaithfulButtonA,"message","ButtonA",m.ExpectedCallback,m.Prompt.Nonce);
void Finish(NativeShelfHeadlessYesTransfer x,NativeShelfHeadlessYesTransfer.Mount m)
{
    var h=Enter(x,m)??throw new Exception("native pointer");
    x.Callback(m.Frontend,null,m.ExpectedCallback,m.Prompt.Nonce);
    x.Leave(h,null,true,null);
}
var pos=Transfer(); Finish(pos.Transfer,pos.Mount);
int reads=0;
Check(pos.Transfer.TakeAtNormalInputs(()=>{reads++;return At(123);}) is null&&reads==0,"paused/direct path cannot sample");
pos.Normal();
var handed=pos.Transfer.TakeAtNormalInputs(()=>At(124));
Check(handed is not null&&handed.SelectionNonce==pos.Mount.Prompt.SelectionNonce&&handed.IssuedTick==124,
    "only next authentic normal sample pins same-tick typed lease");
Check(pos.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"opaque witness is single use");
var benchUi=Transfer(true);benchUi.Normal();
Check(Enter(benchUi.Transfer,benchUi.Mount) is null&&benchUi.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"bench permanently no-buy");
var cross=Transfer();
Check(Enter(cross.Transfer,cross.Mount with{NativeDialog=new object()}) is null,"wrong dialog cannot produce pointer scope");
cross.Normal();Check(cross.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"cross-dialog has no witness");
var noCallback=Transfer();var nc=Enter(noCallback.Transfer,noCallback.Mount)!;
noCallback.Transfer.Leave(nc,null,true,null);noCallback.Normal();
Check(noCallback.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"no callback");
var noHit=Transfer();
noHit.Transfer.Callback(ui,null,noHit.Mount.ExpectedCallback,noHit.Mount.Prompt.Nonce);noHit.Normal();
Check(noHit.Transfer.TakeAtNormalInputs(()=>At(124)) is null&&Enter(noHit.Transfer,noHit.Mount) is null,"callback without hit burns attempt");
var wrongNonce=Transfer();
Check(wrongNonce.Transfer.EnterButtonA(ui,wrongNonce.Mount.NativeDialog,wrongNonce.Mount.FaithfulButtonA,
   "message","ButtonA",wrongNonce.Mount.ExpectedCallback,Guid.NewGuid()) is null&&
   Enter(wrongNonce.Transfer,wrongNonce.Mount) is null,"nonce mismatch closed");
var stillMounted=Transfer();var sm=Enter(stillMounted.Transfer,stillMounted.Mount)!;
stillMounted.Transfer.Callback(ui,stillMounted.Mount.NativeDialog,stillMounted.Mount.ExpectedCallback,stillMounted.Mount.Prompt.Nonce);
stillMounted.Transfer.Leave(sm,null,true,null);stillMounted.Normal();
Check(stillMounted.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"callback before actual removal");
var cancelledUi=Transfer();Finish(cancelledUi.Transfer,cancelledUi.Mount);cancelledUi.Transfer.Cancel(ui,cancelledUi.Mount.NativeDialog);cancelledUi.Normal();
Check(cancelledUi.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"cancel revokes posted witness");
var cl=Transfer();Finish(cl.Transfer,cl.Mount);cl.Transfer.Close();cl.Normal();
Check(cl.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"close revokes posted witness");
var staleUi=Transfer();Finish(staleUi.Transfer,staleUi.Mount);staleUi.Clock.Now=500;staleUi.Normal();
Check(staleUi.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"stale monotonic handoff at exact boundary");
var dirty=Transfer();Finish(dirty.Transfer,dirty.Mount);dirty.Normal();
Check(dirty.Transfer.TakeAtNormalInputs(()=>B(exact with{BuyerCats=999})) is null&&
    dirty.Transfer.TakeAtNormalInputs(()=>At(124)) is null,"dirty fresh reading burns witness, no retry");
var missing=Transfer();Finish(missing.Transfer,missing.Mount);missing.Normal();
Check(missing.Transfer.TakeAtNormalInputs(()=>null) is null&&missing.Transfer.TakeAtNormalInputs(()=>At(124)) is null,
    "first normal boundary without exact sample burns witness");

Console.WriteLine($"PASS {checks} structural assertions; never dispatches.");

sealed class TClock:TimeProvider{internal long Now;public override long TimestampFrequency=>1000;public override long GetTimestamp()=>Now;}
