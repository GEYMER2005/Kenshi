using System;
using LebProducerDiscovery052;
using static LebProducerDiscovery052.Discovery;

int checks=0;
void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);checks++;}
var scope=new Scope("native-town","permitted-owner","townwork:A","townwork:B");
const string Stone="native-stone";
var match=new Input(new object(),0,Stone,2,4,0,0,0,4,true,true);
var source=new Endpoint(new object(),scope.Town,scope.Owner,scope.Source,"same-data-id",true,new(Stone,1,5),[]);
var target=new Endpoint(new object(),scope.Town,scope.Owner,scope.Recipient,"same-data-id",true,new("bricks",0,3),[match]);
var decoy=source with {Site="townwork:nearby-A",Identity=new object()};
Pair? Find(params Endpoint[] slots)=>Discovery.Find(scope,slots,100,70);
var good=Find(source,target,decoy)??throw new InvalidOperationException("exact same-Data.Id distinct native sites rejected");
Check(ReferenceEquals(good.Source.Identity,source.Identity)&&ReferenceEquals(good.Recipient.Identity,target.Identity),"decoy substituted");
Check(Find(decoy,target) is null,"missing source fell back to identical record");
Check(Find(source,target,target with {Identity=new object()}) is null,"duplicate recipient accepted");
Check(Find(source,target with {Identity=source.Identity}) is null,"aliased live machine accepted");
Check(Find(source,target with {Owner="different"}) is null,"foreign-owner recipient accepted");
Check(Find(source,target with {Slots=[match with {Item="wrong"}]}) is null,"wrong recipe SKU accepted");
Check(Find(source,target with {Slots=[match, match with{Identity=new object(),Index=1,Room=0,InFillOrder=false}]}) is null,"same SKU two slots accepted");
Check(Find(source,target with {Slots=[match with {Room=0}]}) is null,"full recipient accepted");
Check(Find(source,target with {Slots=[match with {InFillOrder=false}]}) is null,"inactive FillOrder accepted");
Check(Find(source with {Product=new(Stone,0,5)},target) is null,"nonexistent stock presented");
Check(Find(source,target with {Live=false}) is null,"unloaded target presented");
Check(SameCut(good,Find(source,target)!),"equivalent readback refused");
Check(!SameCut(good,Find(source,target with {Slots=[match with {Rate=3}]})!),"changed rate accepted as same cut");
Check(!SameCut(good,Find(source,target with {Product=new("changed-output",0,3)})!),"changed target recipe accepted as same cut");
Check(!SameCut(good,Find(source,target with {Slots=[match with {Identity=new object()}]})!),"same-shaped replaced native slot accepted");
Check(!SameCut(good,good with {RegistryVersion=71}),"changed registry accepted as same cut");
Check(MatchesDryAssumptions(good,scope.Source,scope.Recipient,Stone,2),"known exact dry assumptions unexpectedly mismatched");
var irrigation=Find(source with {Product=new("water",1,5)},target with {Slots=[match with {Item="water",Rate=.5f,Level=.3f}]})
   ??throw new InvalidOperationException("fractional irrigation disappeared from read-only discovery");
Check(!MatchesDryAssumptions(irrigation,scope.Source,scope.Recipient,"water",.5f),"fractional irrigation admitted by dry assumptions");
Check(!MatchesDryAssumptions(good,scope.Source,scope.Recipient,Stone,1),"runtime rate auto-authorized");
Console.WriteLine($"PASS {checks} exact site/slot, decoy, stale recipe and fractional writer-refusal controls");
