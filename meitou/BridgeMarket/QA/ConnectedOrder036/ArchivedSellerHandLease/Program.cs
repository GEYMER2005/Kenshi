using LivingEconomyBridge.Qa;
using static LivingEconomyBridge.Qa.QaArchivedSellerLease;
var l=new License("46.16:test-counter","test-guild","test-shop","test-seller",new(1,2,-3,4,-5),
    "/test/isolated", "platoon/test.dat",new string('A',64));
var a=new Archive(l,new(),true,true,true,true);
var b=new Observation(l,new(),new(),new(),new(),new(),new(),new(),1,0,0,true,true,true,true,true);
int n=0;
void P(bool yes,string label){if(!yes)throw new Exception(label);n++;Console.WriteLine("PASS "+label);}
var lease=new QaArchivedSellerLease(l);
P(!lease.Observe(null,null)&&lease.State==Stage.Unknown,"unknown never binds");
P(!lease.Observe(a,b with{OriginalHydration=false})&&lease.State==Stage.Unknown,"late identity cannot bind");
P(!lease.Observe(a with{FullManifest=false},b),"archive SHA alone not enough");
P(!lease.Observe(a with{UniqueRow=false},b),"duplicate archived hand denies");
P(!lease.Observe(a with{SourceFilenameAttested=false},b),"unattested archive source denies");
P(!lease.Observe(a with{ExactOriginalLeader=false},b),"unverified archived leader denies");
P(!lease.Observe(a,b with{NativeStable=8}),"nonzero native stable never takes Hand fallback");
P(!lease.Observe(a,b with{CompleteUniqueLiveHand=false}),"ambiguous live hand denies");
P(!lease.Observe(a,b with{ExactSoloLoadedWorld=false}),"not exact solo loaded world");
P(!lease.Observe(a,b with{ActorGeneration=-1}),"negative native generation denied");
P(lease.Observe(a,b)&&lease.State==Stage.Bound,"exact hydration binds with valid native generation zero");
P(lease.Observe(a,b with{OriginalHydration=false}),"same live lease does not need rehydration");
var changes=new Observation?[]{b with{World=new()},b with{Squad=new()},b with{Shop=new()},b with{Home=new()},
    b with{Cold=new()},b with{Save=new()},b with{Source=new()},b with{ActorGeneration=1},
    b with{SameNativeHomeOwnerTemplateAndLeader=false},b with{AliveAndActive=false},b with{CompleteUniqueLiveHand=false},null};
for(int i=0;i<changes.Length;i++){
    var x=new QaArchivedSellerLease(l);_ = x.Observe(a,b);
    P(!x.Observe(a,changes[i])&&x.State==Stage.Lost&&!x.Observe(a,b),"mismatch "+i+" irreversibly loses");
}
var y=new QaArchivedSellerLease(l);_ = y.Observe(a,b);
P(!y.Observe(a with{VerifiedManifest=new()},b)&&y.State==Stage.Lost,"equal manifest values do not swap proof object");
var z=new QaArchivedSellerLease(l);
P(!z.Observe(a with{Scope=l with{CharacterSourceFile="other.dat"}},b),"alternate archive path denied");
P(!z.Observe(a,b with{Scope=l with{Owner="other"}}),"wrong owner scope denied");
Console.WriteLine($"QA_ARCHIVED_SELLER_END cases={n} syntheticFixture=True nativeGame=False");
