using System;
using LebProducerDiscovery052;
using static LebProducerDiscovery052.CityPorterLedger;
int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
var l=new CityPorterLedger();
var src=new object();var dst=new object();var slotId=new object();
Discovery.Pair Cut(long tick,string town="town",string owner="owner",string source="site-a",string recipient="site-b",
    string item="component",int slot=0,int stock=2,float level=0,int room=3,long version=9)
{
    var scope=new Discovery.Scope(town,owner,source,recipient);
    var slotData=new Discovery.Input(slotId,slot,item,1,6,0,0,level,room,true,true);
    return Discovery.Find(scope,[new(src,town,owner,source,"same-native-model",true,new(item,stock,10),[]),
      new(dst,town,owner,recipient,"same-native-model",true,null,[slotData])],tick,version)!;
}
Permit p=new("town","owner","civilian","native-package","porter-goal",true);
Actor A(long tick,string gen="4.3")=>new(gen,"town","owner","civilian","native-package",tick,true,true,true,true,true,true,false,false,false);
NativeStart Start(Offer o,long tick)=>new(o.Ledger,o.Nonce,o.Generation,o.Goal,tick,true,true);
NativeEnd End(Offer o,long tick)=>new(o.Ledger,o.Nonce,o.Generation,o.Goal,tick,true,true,true);
Check(l.TryOffer(Cut(1),p,A(1) with{Captive=true},1,20) is null,"captivity");
Check(l.TryOffer(Cut(1),p,A(1) with{Free=false},1,20) is null,"not free");
Check(l.TryOffer(Cut(1),p,A(1) with{Owner="outsider"},1,20) is null,"actor owner");
Check(l.TryOffer(Cut(1,owner:"outsider"),p,A(1),1,20) is null,"demand owner");
Check(l.TryOffer(Cut(1),p with{ExplicitlyAdmitted=false},A(1),1,20) is null,"no role permit");
Check(l.TryOffer(Cut(1),p,A(1) with{Package="foreign"},1,20) is null,"foreign package");
Check(l.TryOffer(Cut(1),p,A(1) with{HasConflictingDuty=true},1,20) is null,"conflict");
Check(l.TryOffer(Cut(0),p,A(1),1,20) is null,"stale discovery");
Check(l.TryOffer(Cut(1),p,A(0),1,20) is null,"stale actor");
Check(l.TryOffer(Cut(1),p,A(1),1,601) is null,"bounded lifetime");
var o=l.TryOffer(Cut(2),p,A(2),2,8)!;
Check(o is not null&&l.Snapshot(2).Count==1,"single vacancy");
Check(l.TryOffer(Cut(2,source:"alternate"),p,A(2,"5.1"),2,8) is null,"alternate donor same physical slot");
Check(l.TryOffer(Cut(2,item:"alternate-sku"),p,A(2,"5.1"),2,8) is null,"alternate recipe same physical slot");
Check(l.TryOffer(Cut(2,recipient:"other-site"),p,A(2),2,8) is null,"one generation one offer");
Check(l.TryOffer(Cut(2,recipient:"other-site"),p,A(2,"5.1"),2,8) is {} other&&l.CancelUnaccepted(other,2),"same native model distinct site not aliased");
Check(l.CanBeginNativeStart(o!,A(3),Cut(3),3)&&l.Snapshot(3)[0].Phase==Phase.Offered,"preflight is not acceptance");
Check(!l.CanBeginNativeStart(o!,A(3) with{Captive=true},Cut(3),3),"preflight rejects captive");
Check(!l.TryAccept(o!,A(3),Cut(3,stock:3),Start(o!,3),3),"changed native stock cut");
Check(!l.TryAccept(o!,A(3),Cut(3,version:10),Start(o!,3),3),"registry revision");
Check(!l.TryAccept(o!,A(3),Cut(3),Start(o!,3) with{NativeChooserAccepted=false},3),"unaccepted chooser");
Check(!l.TryAccept(o!,A(3,"9.1"),Cut(3),Start(o!,3),3),"wrong generation");
Check(!l.TryAccept(o!,A(3),Cut(3),Start(o!,3) with{Goal="other-goal"},3),"wrong goal");
Check(l.TryAccept(o!,A(3),Cut(3),Start(o!,3),3),"exact observed receipt");
Check(!l.TryAccept(o!,A(3),Cut(3),Start(o!,3),3),"no second acceptance");
Check(!l.CancelUnaccepted(o!,3),"accepted cannot cancel");
Check(l.Snapshot(10)[0].Phase==Phase.ExpiredAwaitingEnd,"accepted expiry keeps fence");
Check(l.TryOffer(Cut(10),p,A(10,"9.1"),10,8) is null,"cannot reassign expired accepted");
Check(!l.TryRelease(o!,End(o!,10) with{NoUnsettledCustody=false},10),"unsettled custody");
Check(!l.TryRelease(o!,End(o!,10) with{Generation="9.1"},10),"wrong actor end");
Check(!l.TryRelease(o!,End(o!,9),10),"stale end");
Check(l.TryRelease(o!,End(o!,10),10),"actual end and no custody");
Check(!l.TryRelease(o!,End(o!,10),10),"release replay");
var q=l.TryOffer(Cut(11,level:.4f),p,A(11),11,2)!;
Check(q is not null&&l.Snapshot(13).Count==0,"unaccepted expires; fractional demand planning only");
Check(!l.TryAccept(q!,A(13),Cut(13,level:.4f),Start(q!,13),13),"late acceptance");
Check(l.TryOffer(Cut(12),p,A(12),12,2) is null,"clock rollback");
var z=l.TryOffer(Cut(13),p,A(13),13,10)!;
var otherLedger=new CityPorterLedger();
Check(!otherLedger.TryAccept(z,A(13),Cut(13),Start(z,13),13),"foreign ledger epoch");
Check(z.Nonce!=q!.Nonce&&z.Nonce!=o!.Nonce,"nonrepeating serial nonce");
Console.WriteLine($"PASS {checks} offline city porter ledger cases; no game, inventory, tasks or transfer.");


