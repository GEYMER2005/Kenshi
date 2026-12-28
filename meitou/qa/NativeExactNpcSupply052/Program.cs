using System.Numerics;
using LebQa.NativeExactNpcSupply052;
using static LebQa.NativeExactNpcSupply052.SupplyGuard;

var p=new Permit("copy-session","permit-01","native-paid-01","exact-grain-depot","exact-wheat-mill",0,
    "exact-town","local-civic-faction","exact-wheat","plain-variant","carrier-lasting","17.2","operator-lasting",500);
var f=new Frame(p.Session,p.PermitId,p.PaidReceiptId,p.CarrierStable,p.CarrierLiveGeneration,p.Owner,p.Town,p.SeparateOperator,
    p.Donor,p.Owner,p.Producer,p.Owner,"depot-grid","carrier-grid","mill-input",
    p.Record,p.Variant,null,null,p.Record,p.InputSlot,10,1,0,0,100,200,0,new(50,0,0),new(0,0,0),new(110,0,0),
    null,null,null,true,true,true,true,true,true,true,true);
int passed=0;
void Check(bool ok,string name)
{
    if(!ok) throw new Exception(name);
    passed++;
}
State Start()=>Enroll(p,f,false)??throw new Exception("fixture guard");
Frame At(long tick,float x)=>f with {Tick=tick,CarrierAt=new Vector3(x,0,0)};
Frame Carry(long tick,float x)=>At(tick,x) with {DonorUnits=0,CarrierUnits=1,CarriedRecord=p.Record,CarriedVariant=p.Variant};
Frame Mill(long tick)=>At(tick,105) with {DonorUnits=0,InputUnits=1};
Decision Begin()=>Observe(Start(),At(1,50));
Decision Donor(Decision start)=>Observe(start.State,At(2,25) with {ObservedNativeWalk=start.Action});
Decision ReadyToTake(Decision step)=>Observe(step.State,At(3,5));
TransferReceipt Pickup(Token token)=>new(token,1,p.Record,p.Variant,"depot-grid","carrier-grid");
TransferReceipt Deposit(Token token)=>new(token,1,p.Record,p.Variant,"carrier-grid","mill-input");

Check(Enroll(p,f,true) is null,"spent paid receipt or permit");
Check(Enroll(p,f with {PaidReceiptVerified=false},false) is null,"no minted seed");
Check(Enroll(p,f with {VerifiedPaidReceiptId="other-sale"},false) is null,"exact independent receipt");
Check(Enroll(p,f with {EnrolledPermitId="other-lease"},false) is null,"exact permit");
Check(Enroll(p,f with {DonorNotShopStock=false},false) is null,"no direct shop stock");
Check(Enroll(p,f with {DonorOwner="foreign"},false) is null,"owner mismatch");
Check(Enroll(p,f with {CarrierGridIdentity=f.DonorGridIdentity},false) is null,"no aliased inventories");
Check(Enroll(p,f with {InputSlot=1},false) is null,"exact input slot");
Check(Enroll(p,f with {DonorUnits=2},false) is null,"only one independently pre-staged unit");
Check(Enroll(p,f with {ProducerOff=false},false) is null,"processing disabled until custody receipt");
Check(Enroll(p with {SeparateOperator=p.CarrierStable},f,false) is null,"distinct operator and carrier");

var begun=Begin();
Check(begun.Action is {Kind:ActionKind.WalkToExactDonor,Target:"exact-grain-depot",Ordinal:1},"exact donor route");
Check(Observe(begun.State,At(2,0) with {ObservedNativeWalk=begun.Action}).State.Leg==Leg.Blocked,"no teleport");
Check(Observe(begun.State,At(2,25) with {ObservedNativeWalk=begun.Action! with {Target="some-other-donor"}}).State.Leg==Leg.Blocked,"wrong route command");
var hiddenWalk=Observe(begun.State,At(2,25));
Check(Observe(hiddenWalk.State,At(3,8)).Action is null,"movement without witnessed native route cannot commit");
Check(Observe(begun.State,At(72,40)).State.Leg==Leg.Blocked,"no stale position evidence");
Check(Observe(begun.State,At(2,25) with {ColdOrReload=true}).State.Leg==Leg.Blocked,"no cold resume");
Check(Observe(begun.State,At(2,25) with {CarrierLiveGeneration="17.3"}).State.Leg==Leg.Blocked,"no actor generation replacement");
Check(Observe(begun.State,At(2,25) with {BuyerCats=99}).State.Leg==Leg.Blocked,"no second purchase");
Check(Observe(begun.State,At(2,25),cancel:true).State.Leg==Leg.Blocked,"cancel with no pickup");
var step=Donor(begun);
Check(Observe(step.State,At(3,5) with {CarrierInterior="wrong-floor"}).Action is null,"exact same donor interior");
var taking=ReadyToTake(step);
Check(taking.Action is {Kind:ActionKind.TakeOneAtBoundDonor,Ordinal:2,Target:"exact-grain-depot"},"single exact pickup intent");
Check(Observe(taking.State,At(4,5)).Action is null,"pending pickup never reissued");
Check(Observe(taking.State,Carry(4,5)).State.Leg==Leg.CarrierCustodyUnresolved,"physical change without receipt quarantined");
Check(Observe(taking.State,Carry(4,5),Pickup(taking.Action!) with {TargetIdentity="wrong-grid"}).State.Leg==Leg.CarrierCustodyUnresolved,"bad pickup receipt");
var picked=Observe(taking.State,Carry(4,5),Pickup(taking.Action!));
Check(picked.State.Leg==Leg.Carrying && picked.Action is null,"real pickup receipt and 0/1/0");
Check(Observe(picked.State,Carry(5,5),cancel:true).State.Leg==Leg.CarrierCustodyUnresolved,"cancel after pickup preserves physical custody");
Check(Observe(picked.State,Carry(5,5) with {CarriedVariant="other-wheat"}).State.Leg==Leg.CarrierCustodyUnresolved,"exact variant retained");
var returning=Observe(picked.State,Carry(5,5));
Check(returning.Action is {Kind:ActionKind.WalkToExactProducer,Ordinal:3,Target:"exact-wheat-mill"},"exact return route");
var home1=Observe(returning.State,Carry(6,40) with {ObservedNativeWalk=returning.Action});
var home2=Observe(home1.State,Carry(7,75));
var unloading=Observe(home2.State,Carry(8,105));
Check(unloading.Action is {Kind:ActionKind.PutOneIntoBoundInput,Ordinal:4,Slot:0,Target:"exact-wheat-mill"},"exact input handoff");
Check(Observe(unloading.State,Mill(9)).State.Leg==Leg.CarrierCustodyUnresolved,"unreceipted deposit not proof");
Check(Observe(unloading.State,Mill(9),Deposit(unloading.Action!) with {Units=2}).State.Leg==Leg.CarrierCustodyUnresolved,"duplicate units rejected");
var delivered=Observe(unloading.State,Mill(9),Deposit(unloading.Action!));
Check(delivered.State.Leg==Leg.Delivered&&delivered.Action is null,"single receipt and 0/0/1");
Check(Observe(delivered.State,Mill(10),Deposit(unloading.Action!)).State.Leg==Leg.Delivered,"receipt replay cannot reissue movement");
Console.WriteLine($"PASS {passed} exact NPC transport guard checks; no game, inventory, or money mutated");
