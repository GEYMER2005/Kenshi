using System;
using CivicChoiceQA;

int n=0;
void Check(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("M19_COST "+s);n++;}
var s=new Scope("world","city","owner","site","native-bill",4,100);
var need=new Need(s,new[]{new NeedLine("iron-like-variant",7,3),new NeedLine("complex-variant",4,1)},200,40,300);
var rows=new[]{new OfferedLine("iron-like-variant",4),new OfferedLine("complex-variant",3)};
Evidence E(string id)=>new(id,id,Status.Proved);
Delivery Offer(Kind kind,string id,long baseCats)=>new(s,kind,id,rows,110,200,150,baseCats,5,5,10,
    E(id+"own"),E(id+"resource"),E(id+"staff"),E(id+"route"),E(id+"native"),id+"source","destination");
var i=Offer(Kind.Import,"import",55);var l=Offer(Kind.Local,"local",75);
Result Choose(Need need,Delivery? ii,Delivery? ll)=>ComparePlan.Choose(need,ii,ll).State;
Check(Choose(need,i,l)==Result.Import,"same deficit cheaper verified import");
Check(Choose(need,i with {LastTick=301},l)==Result.Local,"lower cost but late import loses");
Check(Choose(need,i,l with {BaseCats=20,WorkCats=75})==Result.Import,"include actual local labor");
Check(Choose(need,i with {FreightCats=100},l)==Result.Local,"include freight and existing holds");
Check(Choose(need with {AlreadyCommitted=130},i,l)==Result.NoFeasible,"existing obligations reserve budget");
Check(Choose(need,i with {FirstTick=201},l)==Result.Unattested,"incoherent interval");
Check(Choose(need,i,l with {Staff=E("x") with {Status=Status.Unknown}})==Result.Unattested,"unknown labor is not free");
Check(Choose(need,i,l with {Resources=E("x") with {Status=Status.Unknown}})==Result.Unattested,"unknown inputs or energy");
Check(Choose(need,i with {Expires=100},l)==Result.Unattested,"expired quote cannot choose");
Check(Choose(need,i with {WorkCats=-1},l)==Result.Unattested,"unknown cost encoded negative not allowed");
Check(Choose(need,i with {BaseCats=long.MaxValue},l)==Result.Unattested,"overlarge cost does not overflow");
Check(Choose(need,i with {BaseCats=1_000_000_000_000L},l)==Result.Unattested,"overlarge sum rejected");
Check(Choose(need,i with {SourceIdentity="destination"},l)==Result.Unattested,"source is not the receiving owner grid");
Check(Choose(need,i,l with {DestinationIdentity="wrong"})==Result.Unattested,"options require same exact receiving custody");
Check(Choose(need,i,l with {SourceIdentity=i.SourceIdentity})==Result.Unattested,"different routes cannot reuse stock source");
Check(Choose(need,i with {Scope=s with {Site="nearby"}},l)==Result.Unattested,"nearby site not exact");
Check(Choose(need,i,l with {Scope=s with {NativeBill="different-workshop"}})==Result.Unattested,"exact material bill binding");
Check(Choose(need,i with {Cargo=new[]{new OfferedLine("same-item-wrong-variant",4),rows[1]}},l)==Result.Unattested,"exact item variant required");
Check(Choose(need,i with {Cargo=new[]{rows[0],rows[0]}},l)==Result.Unattested,"duplicate cargo rows rejected");
Check(Choose(need with {Bill=new[]{new NeedLine("one",2,3)}},null,null)==Result.AlreadySupplied,"already physically covered no dispatch");
Check(Choose(need,i,l with {BaseCats=55})==Result.Tie,"identical time and cost abstain");
Check(Choose(need,i,l with {BaseCats=55,LastTick=199})==Result.Local,"equal price use verified upper ETA");
Check(Choose(need,i,null)==Result.Unattested,"one missing comparable option is unknown");
Check(ComparePlan.Choose(need,i,l)==ComparePlan.Choose(need,i,l)&&i.Cargo[0].Units==4,"repeated pure plan neither reserves nor changes quantities");
Console.WriteLine($"PASS {n} structural import-vs-local checks; no game, construction or dispatch.");
