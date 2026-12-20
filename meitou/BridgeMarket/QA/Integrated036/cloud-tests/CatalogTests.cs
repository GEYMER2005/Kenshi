using System;
using System.Linq;
using System.Collections.Generic;
using LivingEconomyBridge.Meitou;
var epoch=CatalogQuote.NewEpoch();
var q=new CatalogQuote("counter","A",epoch,42,100);
void C(bool pass,string name){if(!pass)throw new Exception(name); Console.WriteLine("PASS "+name);}
C(q.Matches(q),"exact quote");
C(!q.Matches(q with { Item="B" }),"equal stock/revision does not alias SKU");
C(!q.Matches(q with { Item="a" }),"SKU is ordinal");
C(!q.Matches(q with { Counter="Counter" }),"counter is ordinal");
C(!q.Matches(q with { Epoch=CatalogQuote.NewEpoch() }),"cold epoch invalidates");
C(!q.Matches(q with { Revision=41 }),"stale revision invalidates");
C(!q.Matches(q with { UnitPrice=101 }),"changed price invalidates");
C(!(q with { UnitPrice=-1 }).IsValid && !(q with { Epoch=Guid.Empty }).IsValid,"invalid quote");
var claim=new CatalogClaimKey("A",1);
C(claim.Matches(claim) && !claim.Matches(new("B",1)) && !claim.Matches(new("A",0)),"composite claim identity");
var a=new CatalogTransportKey("A",CatalogTransportKind.Order,2);
var b=new CatalogTransportKey("B",CatalogTransportKind.Order,1);
var refill=new CatalogTransportKey("A",CatalogTransportKind.Refill,0);
var s=new CatalogTransportSchedule();
C(!s.TrySelect(new[]{a,b},true,out _) && s.Active is null,"no adoption of untracked cargo");
C(s.TrySelect(new[]{refill,b,a},false,out var owner) && owner==a,"deterministic owner");
C(s.TrySelect(new[]{b},false,out owner) && owner==a,"one non-preemptible owner");
C(!s.TryFinish(b,true) && !s.TryFinish(a,false) && s.TryFinish(a,true),"only accounted exact owner can end");
C(s.TrySelect(new[]{b,refill},false,out owner) && owner==b,"next owner after completion");
var cold=new CatalogTransportSchedule();
C(!cold.TryRestore(a,false,false) && !cold.TryRestore(a,true,true),"no unmatched restore");
C(cold.TryRestore(a,true,false) && cold.Active==a && !cold.TryRestore(b,true,false),"restore exact attributed shipment");


var fixtures=new [] {
    new CatalogTransportKey("B",CatalogTransportKind.Order,2),
    new CatalogTransportKey("B",CatalogTransportKind.Return,1),
    new CatalogTransportKey("A",CatalogTransportKind.Order,3),
    new CatalogTransportKey("A",CatalogTransportKind.Order,1),
    new CatalogTransportKey("C",CatalogTransportKind.Refill,0)
};
IEnumerable<CatalogTransportKey[]> Perms(CatalogTransportKey[] entries)
{
    if(entries.Length==0){yield return [];yield break;}
    for(int i=0;i<entries.Length;i++)
       foreach(var rest in Perms(entries.Where((_,j)=>j!=i).ToArray()))
            yield return [entries[i],..rest];
}
int n=0;
foreach(var perm in Perms(fixtures)){
    var sched=new CatalogTransportSchedule();
    if(!sched.TrySelect(perm,false,out var winner)||winner!=fixtures[3])throw new Exception("order of candidates changed ownership");
    if(sched.TrySelect(perm,true,out _)||sched.Active!=winner)throw new Exception("untracked cargo changed owner");
    if(!sched.TryFinish(winner,true)||sched.Active is not null)throw new Exception("exact owner never finished");
    n++;
}
C(n==120,"120 deterministic candidate permutations and owner-preservation controls");
