using LivingEconomyBridge.ConnectedOrder;
using static PhysicalHandshake;
var world=new object();var mount=new object();var buyer=new object();var seller=new object();var depot=new object();
var grid=new object();var item=new object();var source=new Source("depot","owner",depot);var place=new Place("main","main",grid,null,source);
var lot=new Lot(0,item,"medicine","cloth","","main",0,0,1,1,false,2,0,0);
Snapshot Snap(long t,Lot? l=null)=>Read(new(world,buyer,seller,mount,t),[new Grid(place,true,[l??lot])])!;
var session=new NativeShelfLegProvenance.Session(world,mount,"save","lineage","biz","counter","owner","depot",1,2,0,4);
var subject=new NativeShelfLegProvenance.Source(session,"product","neutral");
var before=new NativeShelfLegProvenance.Stamp(subject,100,12,0,3,2,90,8,false);
var after=before with {BuyerUnits=3,Shelf=0,BuyerCats=81,SellerCats=17};
var row=new NativeShelfLegProvenance.Row(0,"exact-token",12);
int n=0;
void P(bool v,string name){if(!v)throw new Exception(name);n++;Console.WriteLine("PASS "+name);}
const Policy eq=Policy.SnapshotEqualityOnly;
(NativeShelfLegProvenance F, NativeShelfLegProvenance.Ticket T, NativeShelfLegProvenance.Observation O) Fixture(){
 var f=new NativeShelfLegProvenance();var dispatch=new object();
 var ticket=f.Arm(new(Guid.NewGuid(),3,2,102),before,row,dispatch)!;
 return(f,ticket,new(dispatch,row,before,after,new(1,true,true,false,1,2,"product",3,9,100)));
}
{
var (f,t,o)=Fixture();
P(f.SubmitWithManifest(t,o,Snap(100),depot,5),"model exact native receipt seals proof");
P(f.Take(t,after) is null,"legacy take cannot consume stronger proof");
P(f.Arm(new(Guid.NewGuid(),3,2,110),before with{Tick=103},row,new()) is null,"busy proof blocks another ticket past dispatch deadline");
P(f.TakeComplete(t,after with{Tick=104},Snap(104),depot,eq) is not null,"proof survives dispatch deadline by bounded independent term");
P(f.TakeComplete(t,after with{Tick=104},Snap(104),depot,eq) is null,"strong take is one-shot");
}
{
var (f,t,o)=Fixture();
P(!f.SubmitWithManifest(t,o with{NativeDispatch=new()},Snap(100),depot,5),"fabricated dispatch cannot seal");
}
foreach(var (name,stamp,snapshot,target,policy) in new[]{
("exact expiry",after with{Tick=105},Snap(105),depot,eq),
("old manifest",after with{Tick=104},Snap(100),depot,eq),
("changed identity",after with{Tick=103},Snap(103,lot with{Tags="changed"}),depot,eq),
("busy depot alias",after with{Tick=103},Snap(103),new object(),eq),
("strict ABA",after with{Tick=103},Snap(103),depot,Policy.DetectInterveningWrites)
}){
var (f,t,o)=Fixture();_ = f.SubmitWithManifest(t,o,Snap(100),depot,5);
P(f.TakeComplete(t,stamp,snapshot,target,policy) is null,name);
}
{
var (f,t,o)=Fixture();_ = f.SubmitWithManifest(t,o,Snap(100),depot,5); f.Clear(session);
P(f.TakeComplete(t,after,Snap(100),depot,eq) is null,"close invalidates proof");
}
{
var (f,t,o)=Fixture();P(f.Submit(t,o)&&f.Take(t,after) is not null,"legacy receipt retained");
}
Console.WriteLine($"POST_SALE_PROOF_END cases={n} syntheticFixture=True nativeGame=False");
