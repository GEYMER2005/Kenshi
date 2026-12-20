using LivingEconomyBridge.Trading;
using System.Text.Json;

var id=new CustodyOrder("shop:ribs","store-A","bandage:quality-A:charges-100",7,11,22,33);
int count=0;
void Check(bool ok,string name){if(!ok)throw new Exception("FAIL "+name); ++count;Console.WriteLine("PASS "+name);}
WarehouseOrderCustody Reserve(int units=5){if(!WarehouseOrderCustody.TryReserve(id,units,6,true,out var o))throw new Exception("fixture");return o!;}
CustodyAttestation Move(CustodyMoveKind k,ulong f,ulong d,int n)=>new(Guid.NewGuid(),id,k,f,d,n,true,true);
CustodyAttestation Pick(int n)=>Move(CustodyMoveKind.WarehouseToKeeper,0,11,n);
CustodyAttestation Relay(int n)=>Move(CustodyMoveKind.KeeperToPorter,11,22,n);
CustodyAttestation Deliver(int n)=>Move(CustodyMoveKind.PorterToCustomer,22,33,n);
bool Apply(WarehouseOrderCustody o,CustodyAttestation a,int signal=0)=>o.Apply(a,out var d)==CustodyMoveResult.Applied&&d==signal;
bool Reject(WarehouseOrderCustody o,CustodyAttestation a)=>o.Apply(a,out var d)==CustodyMoveResult.Rejected&&d==0;
var o=Reserve();
Check(o.Totals==new CustodyTotals(5,0,0,0,0)&&o.Totals.Stage==CustodyStage.Reserved,"reserves once with physical availability");
Check(!WarehouseOrderCustody.TryReserve(id,5,4,true,out _),"cannot reserve in-flight, unconfirmed or already reserved stock");
Check(!WarehouseOrderCustody.TryReserve(id,1,6,false,out _),"inaccessible warehouse cannot reserve");
Check(!WarehouseOrderCustody.TryReserve(id with{Keeper=22},1,6,true,out _),"actor roles must differ");
Check(!WarehouseOrderCustody.TryReserve(id,10001,10001,true,out _),"order bounded");
Check(Reject(o,Pick(1) with{SourceAccessible=false})&&Reject(o,Pick(1) with{PhysicalVerified=false}),"inaccessible/unknown stock cannot be picked");
Check(Reject(o,Pick(1) with{To=99})&&Reject(o,Pick(1) with{From=99}),"no substitute keeper or warehouse");
Check(Reject(o,Pick(1) with{Identity=id with{Order=8}})&&Reject(o,Pick(1) with{Identity=id with{Warehouse="store-B"}}),"other order or warehouse refused");
Check(Reject(o,Pick(1) with{Identity=id with{Variant="bandage:quality-A:charges-50"}}),"item variant is not base-item alias");
Check(Reject(o,Relay(1))&&Reject(o,Deliver(1)),"porter and customer cannot bypass earlier custody steps");
Check(Reject(o,Pick(6))&&Reject(o,Pick(0)),"zero/excess physical count rejected");
var pick=Pick(3);
Check(Apply(o,pick)&&o.Totals==new CustodyTotals(2,3,0,0,0),"keeper takes only verified 3 of 5");
Check(o.Apply(pick,out var d)==CustodyMoveResult.AlreadyApplied&&d==0,"identical transfer replay cannot mutate or pay");
Check(Reject(o,pick with{Units=1}),"conflicting replay with same ID rejected");
var keeperSave=JsonSerializer.Deserialize<CustodyCheckpoint>(JsonSerializer.Serialize(o.Export()));
Check(WarehouseOrderCustody.TryRestore(keeperSave,id,5,out var a)&&a!.Totals==o.Totals,"keeper-held checkpoint JSON round trip");
o=a!;
Check(Reject(o,Relay(1) with{From=99})&&Reject(o,Relay(4))&&Reject(o,Relay(1) with{PhysicalVerified=false}),"only keeper can hand over available actual amount");
Check(Apply(o,Relay(2))&&o.Totals==new CustodyTotals(2,1,2,0,0),"partial handoff leaves excess with keeper");
Check(Reject(o,Deliver(3))&&Reject(o,Deliver(1) with{To=99})&&Reject(o,Deliver(1) with{From=11}),"cannot overdeliver or substitute customer/porter");
var offered=Deliver(1);
Check(Apply(o,offered,1)&&o.Totals==new CustodyTotals(2,1,1,1,0),"delivery alone emits actual one-unit accounting signal");
var missing=Move(CustodyMoveKind.MissingAtPorter,22,0,1);
Check(Reject(o,missing with{PhysicalVerified=false})&&Reject(o,missing with{SourceAccessible=false}),"absence, unverified theft, or unloaded actor cannot attest a loss");
Check(Apply(o,missing)&&o.Totals==new CustodyTotals(2,1,0,1,1)&&Reject(o,Deliver(1)),"verified missing cargo never paid or delivered");
Check(Apply(o,Pick(2))&&Apply(o,Relay(3))&&o.Totals.Stage==CustodyStage.InProgress,"formerly untouched reservation can progress, not the lost cargo");
var porterSave=o.Export();
Check(WarehouseOrderCustody.TryRestore(porterSave,id,5,out a)&&a!.Totals==o.Totals,"porter-held checkpoint round trip");
o=a!;
Check(o.Apply(offered,out d)==CustodyMoveResult.AlreadyApplied&&d==0,"previous partial delivery after reload cannot re-charge");
Check(Apply(o,Deliver(3),3)&&o.Totals==new CustodyTotals(0,0,0,4,1)&&o.Totals.Stage==CustodyStage.ResolvedWithLoss,"final conservation: four delivered and one lost");
Check(o.Totals.Sum==5&&Reject(o,Pick(1))&&Reject(o,Deliver(1)),"order does not replenish itself after closure or loss");
Check(!WarehouseOrderCustody.TryRestore(porterSave with{Totals=porterSave.Totals with{PorterHeld=99}},id,5,out _),"corrupt totals rejected");
Check(!WarehouseOrderCustody.TryRestore(porterSave with{Events=[..porterSave.Events,porterSave.Events[0]]},id,5,out _),"duplicate transaction in checkpoint rejected");
Check(!WarehouseOrderCustody.TryRestore(porterSave with{Events=[..porterSave.Events.Reverse()]},id,5,out _),"impossible serialization event sequence rejected");
Check(!WarehouseOrderCustody.TryRestore(porterSave,id with{Porter=99},5,out _)&&!WarehouseOrderCustody.TryRestore(porterSave,id,6,out _),"checkpoint cannot change role or reservation authority");
Check(!WarehouseOrderCustody.TryRestore(porterSave with{Version=2},id,5,out _),"unknown storage version rejected");
var finish=Reserve(1);
Check(Apply(finish,Pick(1))&&finish.Totals.Stage==CustodyStage.KeeperHolding&&Apply(finish,Relay(1))&&finish.Totals.Stage==CustodyStage.PorterHolding&&Apply(finish,Deliver(1),1)&&finish.Totals.Stage==CustodyStage.Delivered,"single-stage transitions and completed delivery");
var race=Reserve(1);var token=Pick(1);int wins=0;
Parallel.For(0,32,i=>{if(Apply(race,token))Interlocked.Increment(ref wins);});
Check(wins==1&&race.Totals.KeeperHeld==1,"concurrent replay commits once");
var bounded=new CustodyOrder("shop:ribs","store-A","variant",8,11,22,33);
int cap=WarehouseOrderCustody.MaximumOrder;
if(!WarehouseOrderCustody.TryReserve(bounded,cap,cap,true,out var limit))throw new Exception("fixture");
for(int i=0;i<cap;i++)
 if(!Apply(limit!,Pick(1) with{Identity=bounded}) || !Apply(limit!,Relay(1) with{Identity=bounded}) ||
    !Apply(limit!,Deliver(1) with{Identity=bounded},1))throw new Exception("bounded fixture");
Check(limit!.Export().Events.Length==WarehouseOrderCustody.MaximumEvents&&limit.Totals.Delivered==cap,
    "maximum order can complete in one-unit moves without exhausting journal");
var oversized=limit.Export();
Check(!WarehouseOrderCustody.TryRestore(oversized with{Events=[..oversized.Events,oversized.Events[0]]},bounded,cap,out _),
    "checkpoint cannot exceed journal bound");
Console.WriteLine($"{count} tests passed");
