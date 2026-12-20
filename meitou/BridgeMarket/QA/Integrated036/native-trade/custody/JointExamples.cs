using LivingEconomyBridge.Trading;

const string sku="bandage:q1:charge100";
var shelf=new OwnedLot("shelf-1","front",sku,StockOrigin.PhysicalCounter,30,30,0);
var store=new OwnedLot("warehouse-1","store",sku,StockOrigin.PhysicalWarehouse,130,40,20);
var mirror=new OwnedLot("mirror-1","shop.window",sku,StockOrigin.RenderedMirror,1000,1000,0);
void Check(bool v,string n){if(!v)throw new Exception(n);Console.WriteLine("PASS "+n);}
Check(NativeAvailability.TryCount(sku,[shelf,shelf,store,mirror],true,out var a)&&a==new Availability(30,20,true),
 "real eligible stock 30+20 excludes 90 customer-owned and earlier reservation");
var quote=new NativeTradeQuote(Guid.NewGuid(),1,2,"counter",sku,5,50);
Check(NativeSplitAttempt.TryPlan(Guid.NewGuid(),quote,new((int)a.Immediate,(int)a.Warehouse),50,out var order)&&order!.Plan.Immediate==30,
 "native immediate plan uses thirty only");
var next=quote with{Revision=51};
Check(order!.TryCompleteImmediate(new(order.Plan.Attempt,quote,30,true,next),out var prompt)&&prompt.Units==20,
 "twenty asks only after authoritative immediate thirty");
Check(order.TryResolve(prompt,true,next,20,out var intent)&&intent.Units==20&&!order.TryResolve(prompt,true,next,20,out _),
 "one confirmed intent for exactly twenty");
var id=new CustodyOrder("shop","store",sku,6,3,4,2);
Check(WarehouseOrderCustody.TryReserve(id,intent.Units,20,true,out var custody),"reserve verified warehouse exactly once");
CustodyAttestation Move(CustodyMoveKind type,ulong source,ulong receiver,int count)=>
 new(Guid.NewGuid(),id,type,source,receiver,count,PhysicalVerified:true,SourceAccessible:true);
Check(custody!.Apply(Move(CustodyMoveKind.KeeperToPorter,3,4,20),out var d)==CustodyMoveResult.Rejected&&d==0,
 "porter cannot get dispatch without keeper custody");
Check(custody.Apply(Move(CustodyMoveKind.WarehouseToKeeper,0,3,20),out d)==CustodyMoveResult.Applied&&d==0&&custody.Totals.KeeperHeld==20,
 "keeper draws exactly reserved quantity with no delivery charge");
Check(WarehouseOrderCustody.TryRestore(custody.Export(),id,intent.Units,out var reload)&&reload!.Totals.KeeperHeld==20,
 "one reload retains keeper's existing party");
Check(reload!.Apply(Move(CustodyMoveKind.KeeperToPorter,3,4,20),out d)==CustodyMoveResult.Applied&&d==0&&reload.Totals.PorterHeld==20,
 "physical handoff still no customer-charge signal");
var final=Move(CustodyMoveKind.PorterToCustomer,4,2,20);
Check(reload.Apply(final,out d)==CustodyMoveResult.Applied&&d==20&&reload.Totals.Stage==CustodyStage.Delivered,
 "only final delivery yields charge signal for twenty");
Check(reload.Apply(final,out d)==CustodyMoveResult.AlreadyApplied&&d==0&&reload.Totals.Sum==20,
 "delivery replay neither creates new units nor charges twice");
