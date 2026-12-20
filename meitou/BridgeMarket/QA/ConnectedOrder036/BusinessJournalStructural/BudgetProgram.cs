using System;
using System.Linq;
using System.Text;
using B=LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;
var scope=new B.Scope("guarded-lineage",41,[new("A","counterA","townA","depotA",51),new("B","counterB","townB","depotB",61)]);
var empty=new B.Snapshot(1,scope.Lineage,scope.Buyer,0,[]);
B.Row Make(B.Binding a,ulong carrier,int count,long price,Guid id)=>new(
    new(id,scope.Lineage,a.Business,a.Counter,a.Owner,a.Seller,scope.Buyer,"shop-confirm","record","variant",count,price),
    carrier,a.Depot,Guid.NewGuid(),123,223,B.Stage.Accepted,null);
var r1=Make(scope.VerifiedBusinesses[0],71,2,17,Guid.NewGuid());
var r2=Make(scope.VerifiedBusinesses[1],81,2,19,Guid.NewGuid());
int passes=0;
void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);passes++;Console.WriteLine("CLOUD_BUSINESS_CASE "+name);}
Check(!B.CanAffordAdditional(scope,empty,r1,33),"initial exact insufficient");
Check(B.CanAffordAdditional(scope,empty,r1,34),"initial exact enough");
var one=B.Next(scope,empty,0,r1)!;
Check(!B.CanAffordAdditional(scope,one,r2,71),"one shared native purse cannot be reserved twice");
Check(B.CanAffordAdditional(scope,one,r2,72),"exact remaining funds");
Check(!B.CanAffordAdditional(scope,one,r1,1000),"same row cannot be debited or reserved again");
var toVoid=B.Next(scope,one,1,r1 with{Phase=B.Stage.Voided})!;
Check(B.CanAffordAdditional(scope,toVoid,r2,38),"void no longer counts unspent reservation");
var two=B.Next(scope,one,1,r2)!;
var bytes=B.Encode(scope,two)!;
Check(B.Decode(scope,bytes) is {Revision:2,Orders.Length:2},"canonical two live rows");
var whitespace=Encoding.UTF8.GetBytes(" "+Encoding.UTF8.GetString(bytes));
Check(B.Decode(scope,whitespace) is null,"noncanonical bytes refused");
Check(B.Decode(scope with{Lineage="unrelated"},bytes) is null,"unapproved lineage");
Check(B.Next(scope,two,1,r2 with{Phase=B.Stage.Voided}) is null,"old global revision refused");
Check(!B.CanAffordAdditional(scope,one,r2,-1),"negative native purse");
var third=Make(scope.VerifiedBusinesses[1],91,4096,1_000_000,Guid.NewGuid());
Check(B.CanAffordAdditional(scope,one,third,4_096_000_034),"wide-price arithmetic does not wrap");
Check(!B.CanAffordAdditional(scope,one,third,4_096_000_033),"wide-price boundary shortage");
Check(B.CanAffordAdditional(scope,one,third,long.MaxValue),"extreme native purse remains safe");
Console.WriteLine($"CLOUD_BUSINESS_BUDGET_END pass=True cases={passes} structuralOnly=True");
