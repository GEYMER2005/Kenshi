using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using B=LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;
using C=LivingEconomyBridge.ConnectedOrder.CarriedCheckoutEnvelope;
using R=LivingEconomyBridge.ConnectedOrder.BusinessCustodyRecovery;
var bk1=new B.Binding("shop-A","counter-A","faction-A","depot-A",21);
var bk2=new B.Binding("shop-B","counter-B","faction-B","depot-B",31);
var scope=new B.Scope("frame",11,[bk1,bk2]);
B.Row Start(B.Binding b,ulong carrier,int unit)=>new(
    new(Guid.NewGuid(),scope.Lineage,b.Business,b.Counter,b.Owner,b.Seller,scope.Buyer,"native-confirm","plain","variant",2,unit),
    carrier,b.Depot,Guid.NewGuid(),130,230,B.Stage.Accepted,null);
var r1=Start(bk1,71,17);var r2=Start(bk2,81,19);
var empty=new B.Snapshot(1,scope.Lineage,scope.Buyer,0,[]);
var a=B.Next(scope,empty,0,r1)!;var n=B.Next(scope,a,1,r2)!;
C.Snapshot Actual(B.Row r)=>new(C.Version,r.Offer,r.Porter,r.Offer.Order.ToString("N"),0,150,C.Stage.InTransit,null,
    new(r.OriginalDepot,"depot-record",r.Offer.Owner,201));
var aLot=Actual(r1);var bLot=Actual(r2);
var first=B.Next(scope,n,2,r1 with{Phase=B.Stage.InTransit,Physical=aLot})!;
var stale=B.Next(scope,first,3,r2 with{Phase=B.Stage.InTransit,Physical=bLot})!;
var paidA=new C.NativePayment(r1.Offer,r1.Porter,156,100,66,1000,1034);
var expected=B.Next(scope,stale,4,r1 with{Phase=B.Stage.Paid,Physical=C.Close(aLot,paidA,156)!})!;
byte[] Fingerprint(B.Snapshot x)=>SHA256.HashData(B.Encode(scope,x)!);
var fingerprint=Fingerprint(expected);
bool Digest(B.Snapshot x)=>CryptographicOperations.FixedTimeEquals(Fingerprint(x),fingerprint);
var evidence=new R.NativePaidWitness(1,"frame",11,4,5,r1.Offer.Order,71,156,100,66,1000,1034);
int count=0;
void Check(bool ok,string s){if(!ok)throw new InvalidOperationException(s);count++;Console.WriteLine("CLOUD_PAID_RECOVERY_CASE "+s);}
var replay=R.PreviewPaid(scope,stale,evidence,Digest);
Check(replay is {Revision:5},"exact completed digest succeeds");
Check(replay!.Orders.Single(x=>x.Offer.Order==r2.Offer.Order).Physical==bLot,"B untouched after authentic A");
Check(R.PreviewPaid(scope,stale,evidence,_=>false) is null,"no digest no recovery");
Check(R.PreviewPaid(scope,stale,evidence with{SellerAfter=1035},Digest) is null,"wrong amount no recovery");
Check(R.PreviewPaid(scope,stale,evidence with{ActualCarrier=81},Digest) is null,"wrong carrier no recovery");
Check(R.PreviewPaid(scope,stale,evidence with{LogicalTick=157},Digest) is null,"invented completion time no recovery");
Check(R.PreviewPaid(scope,stale,evidence with{BeforeRevision=3,AfterRevision=4},Digest) is null,"wrong previous revision");
Check(R.PreviewPaid(scope,stale,evidence with{Order=r2.Offer.Order,ActualCarrier=81},Digest) is null,"wrong captured order");
Check(R.PreviewPaid(scope,stale,evidence with{Buyer=99},Digest) is null,"wrong native anchor");
Check(R.PreviewPaid(scope,expected,evidence,Digest) is null,"second recovery forbidden from terminal state");
Check(R.PreviewPaid(scope,stale,evidence,_=>throw new InvalidOperationException()) is null,"verification error remains frozen");
Check(stale.Orders.All(o=>o.Phase==B.Stage.InTransit)&&stale.Revision==4,"older bytes not mutated while auditing");
Console.WriteLine($"CLOUD_PAID_RECOVERY_END pass=True cases={count} structuralOnly=True");
