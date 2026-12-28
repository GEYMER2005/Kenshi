using static LivingEconomyBridge.Qa.Custody;
using LivingEconomyBridge.Qa;

var variant=new string('A',64); var save=new string('B',64);
var id=new Id("town","machine","flour","owner","carrier","fixture","same-authorized-owner",Route.QaPlayer,Destination.AuthoredDepot);
var before=new Before(id,1,new Count(1,0,0,0,350,400),true,true,true,true,true,true,true);
var take=new Extract(2,before.Count with {Source=0,Carrier=1},1,true,false,variant,true,true);
var put=new Store(3,take.Count with {Carrier=0,Depot=1},1,true,true,true,true,variant,true,true);
var cold=new Cold(id,save,save,put.Count,put.Count,true,true,true,true,false,variant,variant);
int cases=0;
void Check(bool expected,Before b,Extract e,Store? s,Cold c)
{
    var v=Custody.Assess(b,e,s,c);
    if(v.Pass!=expected)throw new Exception(v.Reason);
    cases++;
}
Check(true,before,take,put,cold);
Check(false,before with {AuthorityObserved=false},take,put,cold);
Check(false,before with {ActualCivicReceipt=false},take,put,cold);
Check(false,before,take with {NativeRefusedOrCrime=true},put,cold);
Check(false,before,take with {ActualCommands=2},put,cold);
Check(false,before,take,put with {NativeOwnerAndAliasExact=false},cold);
Check(false,before,take,put with {Count=put.Count with {OwnerCats=401}},cold);
Check(false,before,take,put,cold with {FirstLive=put.Count with {Depot=0}});
Check(false,before,take,put,cold with {IndependentDisk=put.Count with {Depot=0}});
Check(false,before,take,put,cold with {DiskCanonicalVariant=new string('C',64)});
Check(false,before,take,put,cold with {NoOtherActorOrGridSameSku=false});
Check(false,before,take,put,cold with {ColdHelperReadOnly=false});
Check(false,before,take,put,cold with {AppropriationOrRestore=true});
Check(false,before,take,put,cold with {ReadSaveDigest=new string('D',64)});
var carried=id with {Destination=Destination.StableCarrier,DestinationKey=id.Carrier};
Check(true,before with {Identity=carried},take,null,cold with {Identity=carried,FirstLive=take.Count,IndependentDisk=take.Count});
Check(false,before,take,put,cold with {Identity=id with {Route=Route.NativeNpc}});
Console.WriteLine($"Pure reducer: {cases} cases passed. No native runtime acceptance.");
