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
 P("two physical stacks transferred",ExactCargoTransfer.Try(s,d,mod,tag,2)==ExactCargoTransfer.Result.Moved&&Tagged(s)==0&&Tagged(d)==2);
 P("unrelated same record and same label kept",s.Items.Count==2&&s.Items.Any(x=>x.TagOf(mod)=="another-order"));
 P("duplicate handoff refused",ExactCargoTransfer.Try(s,d,mod,tag,2)==ExactCargoTransfer.Result.InsufficientTagged);
 var a=new Inventory(2,1);var b=new Inventory(1,1);a.Items.AddRange([I("a",0,tag),I("a",1,tag)]);
 P("partial room leaves both source and destination unchanged",ExactCargoTransfer.Try(a,b,mod,tag,2)==ExactCargoTransfer.Result.CannotFit&&Tagged(a)==2&&Tagged(b)==0);
 P("source/destination alias refused",ExactCargoTransfer.Try(a,a,mod,tag,1)==ExactCargoTransfer.Result.NotEligible);
 var conflict=new Inventory(2,1);conflict.Items.AddRange([I("a",0,tag),I("other-mod-item",1,tag)]);
 P("tag alone cannot transfer different variants",ExactCargoTransfer.Try(conflict,new Inventory(2,1),mod,tag,2)==ExactCargoTransfer.Result.NotEligible);
 var pack=new ItemInstance{Record="pack",Name="Pack",Quantity=1,Width=1,Height=1,Section="backpack_attach",Contents=new Inventory(3,1)};
 var backpackOwner=new Inventory(2,1);backpackOwner.Items.Add(pack);
 var satchel=backpackOwner.Backpack?.Contents??throw new InvalidOperationException("native worn grid missing");
 var original=I("a",0,tag);original.Quantity=2;satchel.Items.Add(original);
 var unrelated=I("other",1);satchel.Items.Add(unrelated);
 var buyer=new Inventory(3,1);var ordinary=I("b",2);buyer.Items.Add(ordinary);
 bool sawNativeChange=false;
 var rejected=ExactCargoTransfer.Try(backpackOwner,buyer,mod,tag,2,()=>{
    sawNativeChange=!satchel.Items.Contains(original)&&Tagged(buyer)==2;return false;
 });
 P("fault reaches post-write with worn source removed",sawNativeChange&&rejected==ExactCargoTransfer.Result.Diverged);
 P("rollback preserves worn backpack grid and original entries",ReferenceEquals(backpackOwner.Backpack?.Contents,satchel)&&
    satchel.Items.SequenceEqual([original,unrelated])&&original.Quantity==2&&original.TagOf(mod)==tag&&buyer.Items.SequenceEqual([ordinary]));
 var partial=ExactCargoTransfer.Try(backpackOwner,buyer,mod,tag,1,()=>throw new InvalidOperationException("test fault"));
 P("rollback restores a partially depleted worn stack after exception",partial==ExactCargoTransfer.Result.Diverged&&
    original.Quantity==2&&satchel.Items.SequenceEqual([original,unrelated])&&buyer.Items.SequenceEqual([ordinary]));
 P("clean native worn handoff still succeeds",ExactCargoTransfer.Try(backpackOwner,buyer,mod,tag,2)==ExactCargoTransfer.Result.Moved&&
    !satchel.Items.Contains(original)&&Tagged(buyer)==2&&buyer.Items.Contains(ordinary));
 P("aliased worn grid rejected",ExactCargoTransfer.Try(backpackOwner,satchel,mod,tag,1)==ExactCargoTransfer.Result.NotEligible);
 var depot=new Inventory(3,1);var depotUnit=I("pickup",0);depotUnit.Quantity=2;
 depot.Items.Add(depotUnit);
 var porter=new Inventory(1,1);var cargoPack=new ItemInstance{Record="pack",Name="Pack",Quantity=1,Width=1,Height=1,Section="backpack_attach",Contents=new Inventory(1,1)};
 var blocker=I("blocker",0);porter.Items.AddRange([blocker,cargoPack]);
 var wornGrid=porter.Backpack?.Contents??throw new InvalidOperationException("receiver worn grid missing");
 var tx=InventoryGridTransaction.Prepare(depot,porter)??throw new InvalidOperationException("pickup transaction missing");
 bool picked=false,failedSecond=false;
 var finished=tx.Commit((f,to)=>{
    var before=f.Items.Single();
    var marked=before.Copy().WithQuantity(1);marked.SetTag(mod,tag);
    var worn=to.Backpack?.Contents??throw new InvalidOperationException("receiver scratch worn grid missing");
    if(!worn.Add(marked))throw new InvalidOperationException("first native insertion should succeed");
    before.Quantity--;
    picked=ReferenceEquals(worn,wornGrid)&&Tagged(worn)==1&&depotUnit.Quantity==1;
    var oversized=new ItemInstance{Record="cannot-fit",Quantity=1,Width=2,Height=1,Section="main"};
    failedSecond=!worn.Add(oversized);
    return !failedSecond;
 });
 P("native second insert rejects after first pickup reaches worn grid",!finished&&picked&&failedSecond);
 P("pickup rollback restores source and worn receiver identities and counts",depot.Items.SequenceEqual([depotUnit])&&depotUnit.Quantity==2&&
    ReferenceEquals(porter.Backpack?.Contents,wornGrid)&&wornGrid.Items.Count==0&&porter.Items.SequenceEqual([blocker,cargoPack]));
}
