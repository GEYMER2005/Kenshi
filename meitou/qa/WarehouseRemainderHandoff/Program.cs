using System;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
using Shelf=LivingEconomyBridge.ConnectedOrder.NativeShelfLegProvenance;
using Flow=LivingEconomyBridge.ConnectedOrder.WarehouseRemainderHandoff;

var world=new object();var window=new object();var dispatch=new object();var modal=new object();
var session=new Shelf.Session(world,window,"exact-save","lineage","shop","counter","owner","depot",11,22,0,9);
var src=new Shelf.Source(session,"sku","exact neutral variant");
var before=new Shelf.Stamp(src,100,21,5,3,2,1000,200,false);
var after=new Shelf.Stamp(src,100,22,8,0,2,910,290,false);
var row=new Shelf.Row(4,"shelf-token",21);
var spec=new Shelf.Spec(Guid.NewGuid(),3,2,190);
var ev=new Shelf.NativeSale(1,true,true,false,11,22,"sku",3,90,100);
var actual=new Shelf.Observation(dispatch,row,before,after,ev);
var quote=new WarehouseConsentBridge.Quote(new("lineage","shop","counter",11,22,0,9),
   Guid.NewGuid(),25,spec.ProposedOrder,"order-tagged quoted variant",2,30,150);
var attested=new Flow.Attestation(after with{Tick=101},101,25,new object(),new object(),new object(),
   src.Variant,60,600,2,true,true,quote);
int count=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;}
(Shelf, Shelf.Ticket) Build(bool witnessed=true,Shelf.Observation? observation=null)
{
   // In-memory structural fixtures only. No simulated invocation, write, or
   // caller-created receipt object. A real host must supply observed native data.
   var f=new Shelf();
   var t=f.Arm(spec,before,row,dispatch)??throw new Exception("setup arm");
   if(witnessed)Check(f.Submit(t,observation??actual),"model: fence establishes exact receipt");
   return (f,t);
}
var (notPaid,waiting)=Build(false);
Check(new Flow().Prepare(notPaid,waiting,attested) is null,"no real typed receipt available");
var risk=new Shelf();var riskTicket=risk.Arm(spec,before,row,dispatch)??throw new Exception("risk setup");
Check(!risk.Submit(riskTicket,actual with{Event=ev with{Units=2}}),"partial native receipt not established");
Check(new Flow().Prepare(risk,riskTicket,attested) is null,"partial/uncertain gives no prompt");
var h=new Flow();var (f,ticket)=Build();
Check(h.Prepare(f,ticket,attested with {NoMatchingNativeShelfRow=false}) is null,"no prompt until native shelf projection vanishes");
var p=h.Prepare(f,ticket,attested)??throw new Exception("prepare");
Check(h.Prepare(f,ticket,attested) is null,"one prompt per shelf leg");
Check(h.Reply(p,p.Dialog,modal,true,attested) is null,"undisplayed prompt has no authority");
Check(h.BindDisplayed(p,modal,attested)&&!h.BindDisplayed(p,new object(),attested),"exact display can bind once");
Check(h.Reply(p,p.Dialog with{},modal,true,attested) is null,"copied dialog is not owned callback");
Check(h.Reply(p,p.Dialog,new object(),true,attested) is null,"other native modal is not accepted");
var fresh=attested with {Live=attested.Live with {Tick=102},MeasuredUiFrameTick=102};
var yes=h.Reply(p,p.Dialog,modal,true,fresh);
Check(yes is not null&&yes.Yes.Issued.Request.Units==2&&yes.Yes.AcceptedAt==102,"exact fresh Yes for two only");
Check(h.Reply(p,p.Dialog,modal,true,fresh) is null&&h.Prepare(f,ticket,fresh) is null,"no reply/prompt replay");
Check(f.Take(ticket,fresh.Live) is null,"shelf receipt genuinely consumed");

void NoPrompt(Flow.Attestation changed,string name){
   var (s,k)=Build();Check(new Flow().Prepare(s,k,changed) is null,name);
}
NoPrompt(attested with {NeutralVariant="wrong"},"neutral variant mismatch");
NoPrompt(attested with {Quote=quote with {Units=1}},"remainder units must be two");
NoPrompt(attested with {Quote=quote with {Order=Guid.NewGuid()}},"wrong command proposal");
NoPrompt(attested with {Quote=quote with {Window=quote.Window with {NativeBuyer=99}}},"wrong stable buyer");
NoPrompt(attested with {Quote=quote with {Window=quote.Window with {NativeSeller=99}}},"wrong stable seller");
NoPrompt(attested with {Quote=quote with {Window=quote.Window with {WindowEpoch=10}}},"wrong epoch");
NoPrompt(attested with {Live=attested.Live with {Shelf=1}},"physically not exhausted");
NoPrompt(attested with {Live=attested.Live with {Depot=3}},"not exact depot two");
NoPrompt(attested with {FreeWarehouseUnits=1},"other consignments exhaust free quantity");
NoPrompt(attested with {ExactWarehouseQuote=false},"unattested price/source");
NoPrompt(attested with {QuoteTotal=61},"nonlinear/mismatching exact quote");
NoPrompt(attested with {OutstandingCats=860},"available purse net of liabilities too low");
NoPrompt(attested with {MeasuredUiFrame=26},"stale warehouse UI frame");
NoPrompt(attested with {MeasuredUiFrameTick=100},"stale engine observation");
NoPrompt(attested with {Live=attested.Live with {Source=src with {Session=session with {Owner="foreign"}}}},"wrong owner");
NoPrompt(attested with {Live=attested.Live with {Source=src with {Session=session with {Depot="foreign"}}}},"wrong depot");
NoPrompt(attested with {Live=attested.Live with {Held=true}},"native held-item ambiguity");

void Drift(Flow.Attestation changed,string name){
   var flow=new Flow();var (s,k)=Build();var prompt=flow.Prepare(s,k,attested)??throw new Exception("drift setup");
   Check(flow.BindDisplayed(prompt,modal,attested),name+" display setup");
   Check(flow.Reply(prompt,prompt.Dialog,modal,true,changed) is null&&flow.Reply(prompt,prompt.Dialog,modal,true,fresh) is null,name);
}
Drift(fresh with {PhysicalDepot=new object()},"same depot key but replacement native inventory");
Drift(fresh with {BuyerPurse=new object()},"purse identity changed");
Drift(fresh with {Live=fresh.Live with {BuyerCats=909}},"purse amount changed");
Drift(fresh with {Quote=quote with{UnitPrice=31},QuoteTotal=62},"fresh price changed");
Drift(fresh with {Quote=quote with{Variant="replaced"}},"tagged variant/consent changed");
Drift(fresh with {Quote=quote with{RowToken=Guid.NewGuid()}},"warehouse token changed");
Drift(fresh with {Quote=quote with{RowRevision=26},MeasuredUiFrame=26},"warehouse frame revision changed");
Drift(fresh with {Live=fresh.Live with{StockRevision=23}},"physical revision drift");
Drift(fresh with {Live=fresh.Live with{Tick=150},MeasuredUiFrameTick=150},"expired quote");
var noFlow=new Flow();var (nf,nt)=Build();var np=noFlow.Prepare(nf,nt,attested)??throw new Exception("no setup");
Check(noFlow.BindDisplayed(np,modal,attested),"No setup displayed");
Check(noFlow.Reply(np,np.Dialog,modal,false,fresh) is null&&noFlow.Reply(np,np.Dialog,modal,true,fresh) is null,"No consumes exact prompt");
var close=new Flow();var (cf,ct)=Build();var cp=close.Prepare(cf,ct,attested)??throw new Exception("close setup");
Check(close.BindDisplayed(cp,modal,attested),"close setup displayed");
close.Clear();Check(close.Reply(cp,cp.Dialog,modal,true,fresh) is null&&close.Prepare(cf,ct,fresh) is null,"close/reopen never reissues");
var race=new Flow();var (rf,rt)=Build();var rp=race.Prepare(rf,rt,attested)??throw new Exception("race setup");
Check(race.BindDisplayed(rp,modal,attested),"race setup displayed");
Check(Enumerable.Range(0,20).AsParallel().Count(_=>race.Reply(rp,rp.Dialog,modal,true,fresh) is not null)==1,
    "one concurrent consent evidence");
Console.WriteLine($"WAREHOUSE_REMAINDER_HANDOFF_CHECKS pass=True assertions={count} runtimeOnly=True game=False order=False");
