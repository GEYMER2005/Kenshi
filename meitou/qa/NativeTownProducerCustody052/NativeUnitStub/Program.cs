using LivingEconomyBridge.Qa.NativeUnitStub;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation.Items;
using static LivingEconomyBridge.Qa.NativeUnitStub.UnitStub;

const string sku="qa-offline-canary";
ItemInstance TestItem(string id=sku,int size=1)=>new(){Record=id,Type=FcsRecordType.Item,Width=size,Height=1,Quantity=1,MaxCharges=1,Section="main"};
var key=new Binding("qa-civilian","qa-town","qa-owner","qa-quarry","qa-processor",sku,0);
var q=new Request(key,Leg.Take,0,1,true,true);
var bag=new Inventory(1,1);
var recipe=new RecipeInput(sku,1,1);
var scenario=new UnitStub(key,bag,TestItem(),recipe,1,0);
int n=0;
void Check(Receipt r,Reason why,int stock,int held,int input,long revision)
{
    if(r.Reason!=why||r.After.Source!=stock||r.After.Carrier!=held||r.After.Target!=input||r.After.Revision!=revision||
        why!=Reason.Committed&&r.After!=r.Before)throw new InvalidOperationException($"Unexpected SDK scratch transaction: {r}");
    n++;
}
Check(scenario.TryTransferUnit(q with {Key=key with {Owner="foreign"}}),Reason.Unbound,1,0,0,0);
Check(scenario.TryTransferUnit(q with {FreeNonPlayer=false}),Reason.Unbound,1,0,0,0);
Check(scenario.TryTransferUnit(q with {NativeContactFence=0}),Reason.Unbound,1,0,0,0);
Check(scenario.TryTransferUnit(q with {Leg=Leg.Put}),Reason.WrongLeg,1,0,0,0);
Check(scenario.TryTransferUnit(q),Reason.Committed,0,1,0,1);
Check(scenario.TryTransferUnit(q),Reason.Stale,0,1,0,1);
Check(scenario.TryTransferUnit(q with {Revision=1}),Reason.WrongLeg,0,1,0,1);
Check(scenario.TryTransferUnit(q with {Revision=1,Leg=Leg.Put}),Reason.Committed,0,0,1,2);
Check(scenario.TryTransferUnit(q with {Revision=2}),Reason.NoCapacity,0,0,1,2);
if(bag.Items.Count!=0)throw new InvalidOperationException("Caller scratch inventory mutated.");
var full=new Inventory(1,1);
var other=TestItem("unrelated");
if(!full.AddTo("main",other))throw new InvalidOperationException("Bad SDK test setup.");
Check(new UnitStub(key,full,TestItem(),recipe,1,0).TryTransferUnit(q),Reason.NoCapacity,1,0,0,0);
if(full.Items is not [var unchanged]||!ReferenceEquals(unchanged,other)||unchanged.Quantity!=1)
    throw new InvalidOperationException("Refusal mutated caller item.");
Check(new UnitStub(key,bag,TestItem(size:2),recipe,1,0).TryTransferUnit(q),Reason.NoCapacity,1,0,0,0);
Check(new UnitStub(key,bag,TestItem(),recipe,0,0).TryTransferUnit(q),Reason.EmptySource,0,0,0,0);
var unsafeItem=TestItem();unsafeItem.Charges=.5f;
Check(new UnitStub(key,bag,unsafeItem,recipe,1,0).TryTransferUnit(q),Reason.UnsafeVariant,1,0,0,0);
var race=new UnitStub(key,bag,TestItem(),recipe,2,0);
var results=Enumerable.Range(0,32).AsParallel().Select(_=>race.TryTransferUnit(q)).ToArray();
if(results.Count(r=>r.Reason==Reason.Committed)!=1||results.Count(r=>r.Reason==Reason.Stale)!=31)
    throw new InvalidOperationException("Detached compare-and-publish was not exclusive.");
n++;
var partialGrid=new Inventory(1,1);
var pair=TestItem().WithQuantity(2);
if(partialGrid.Add(pair)||partialGrid.Items is not [{Quantity:1}]||pair.Quantity!=1)
    throw new InvalidOperationException("SDK multi-unit partial mutation seam changed.");
n++;
Console.WriteLine($"PASS {n} SDK-backed single-unit detached transaction contract checks. No game client/runtime/engine adapter.");
