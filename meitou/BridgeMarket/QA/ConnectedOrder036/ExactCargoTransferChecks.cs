using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Simulation.Items;
using LivingEconomyBridge.ConnectedOrder;
AssemblyLoadContext.Default.Resolving += (ctx,n)=> {var d=Path.Combine(args[0],n.Name+".dll");return File.Exists(d)?ctx.LoadFromAssemblyPath(d):null;};
Run();
[MethodImpl(MethodImplOptions.NoInlining)]
static void Run(){
 const string mod="test.bridge.lease",tag="order-a-lot";
 static void P(string label,bool condition){if(!condition)throw new InvalidOperationException(label); Console.WriteLine("PASS "+label);}
 static ItemInstance I(string id,int x,string? t=null){
    var a=new ItemInstance{Record=id,Name="Same display title",Quantity=1,Width=1,Height=1,X=x,Section="main"};
    if(t is not null)a.SetTag(mod,t);
    return a;
 }
 static long Tagged(Inventory inv)=>inv.Items.Where(i=>i.TagOf(mod)==tag).Sum(i=>(long)i.Quantity);
 var s=new Inventory(4,1);var d=new Inventory(2,1); s.Items.AddRange([I("a",0,tag),I("a",1,tag),I("a",2),I("a",3,"another-order")]);
 P("preview can fit without moving live stock",ExactCargoTransfer.Preview(s,d,mod,tag,2)==ExactCargoTransfer.Result.Prepared&&Tagged(s)==2&&Tagged(d)==0);
 P("two physical stacks transferred",ExactCargoTransfer.Try(s,d,mod,tag,2)==ExactCargoTransfer.Result.Moved&&Tagged(s)==0&&Tagged(d)==2);
 P("unrelated same record and same label kept",s.Items.Count==2&&s.Items.Any(x=>x.TagOf(mod)=="another-order"));
 P("duplicate handoff refused",ExactCargoTransfer.Try(s,d,mod,tag,2)==ExactCargoTransfer.Result.InsufficientTagged);
 var a=new Inventory(2,1);var b=new Inventory(1,1);a.Items.AddRange([I("a",0,tag),I("a",1,tag)]);
 P("preview insufficient room leaves both inventories untouched",ExactCargoTransfer.Preview(a,b,mod,tag,2)==ExactCargoTransfer.Result.CannotFit&&Tagged(a)==2&&Tagged(b)==0);
 P("partial room leaves both source and destination unchanged",ExactCargoTransfer.Try(a,b,mod,tag,2)==ExactCargoTransfer.Result.CannotFit&&Tagged(a)==2&&Tagged(b)==0);
 P("source/destination alias refused",ExactCargoTransfer.Try(a,a,mod,tag,1)==ExactCargoTransfer.Result.NotEligible);
 var conflict=new Inventory(2,1);conflict.Items.AddRange([I("a",0,tag),I("other-mod-item",1,tag)]);
 P("tag alone cannot transfer different variants",ExactCargoTransfer.Try(conflict,new Inventory(2,1),mod,tag,2)==ExactCargoTransfer.Result.NotEligible);
}
