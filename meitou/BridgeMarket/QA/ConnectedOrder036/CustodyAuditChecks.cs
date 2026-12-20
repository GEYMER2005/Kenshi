using System;
using LivingEconomyBridge.ConnectedOrder;
using static LivingEconomyBridge.ConnectedOrder.CustodyAudit;

static void Test(string name, Outcome expected, Outcome actual){
 if(expected!=actual)throw new Exception($"{name}: {actual} not {expected}");
 Console.WriteLine("PASS "+name);
}
var q=new Order(Guid.NewGuid(),"world-root","lot-example",2,Stage.Keeper,"depot","keeper","porter","buyer");
var d=new Sight("depot",true,0); var k=new Sight("keeper",true,2);
var p=new Sight("porter",true,0); var b=new Sight("buyer",true,0);
Test("complete native witnesses",Outcome.Proceed,Check(q,"world-root",[d,k,p,b]));
Test("missing porter is not absence",Outcome.Wait,Check(q,"world-root",[d,k,new("porter",false,0),b]));
Test("missing keeper is not loss",Outcome.Wait,Check(q,"world-root",[d,new("keeper",false,0),p,b]));
Test("duplicate witness even if empty",Outcome.Quarantine,Check(q,"world-root",[d,d,k,p,b]));
Test("duplicate native units",Outcome.Quarantine,Check(q,"world-root",[d,k,p with {Matching=2},b]));
Test("same SKU but no exact tagged units",Outcome.Quarantine,Check(q,"world-root",[d,k with {Matching=0},p,b]));
Test("new world with reused identities",Outcome.Quarantine,Check(q,"other-world",[d,k,p,b]));
Test("conflicting logical role holders",Outcome.Quarantine,Check(q with {Porter="keeper"},"world-root",[d,k,p,b]));
Test("terminal paid does not restart",Outcome.Terminal,Check(q with {Phase=Stage.Paid},"world-root",[]));
Test("terminal returned does not backfill",Outcome.Terminal,Check(q with {Phase=Stage.Returned},"world-root",[]));
Test("lost requires prior witnessed terminal",Outcome.Terminal,Check(q with {Phase=Stage.ClosedLost},"world-root",[]));
Test("unresolved pending never mutates",Outcome.Wait,Check(q with {Phase=Stage.PendingReconciliation},"world-root",[d,k,p,b]));
