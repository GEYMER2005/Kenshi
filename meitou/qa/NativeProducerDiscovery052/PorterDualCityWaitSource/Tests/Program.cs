using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Content;
using Meitou.Data;
using Meitou.Simulation;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;
using LebProducerDiscovery052;
const string lab=@"D:\Kenshi-LEB-Test";
const string owner="leb-native-city-porter-dual-city-wait-052-qa";
var install=GameInstall.Open(System.IO.Path.Combine(lab,"game"));
var db=GameDatabase.Load(LoadOrder.BaseGame(install));
var pop=PopulationData.Create(db,[]);
var walk=new OpenGroundWalkability((_,_)=>0);
void Assert(bool yes,string msg){if(!yes)throw new Exception(msg);}
foreach(bool valid in new[]{false,true})
{
    var log=new List<string>();
    var host=new PorterDualCityWait(log.Add);
    var ext=new SimulationExtensions();
    ext.GoalTypes[PorterDualCityWait.Goal]=new(owner,"QA only");
    ext.TaskOwners[PorterDualCityWait.Goal]=owner;
    ext.Systems.Add(new(valid?owner:"foreign","porter-actual-sdk-test",SystemAnchor.End,_=>host));
    var systems=StandardSystems.Build(pop,walk,new StandardSystemOptions{Parts=StandardParts.Ai,Extensions=ext});
    using var w=new World(new WorldSettings(),walk,systems.Systems);
    w.TellReady(false);w.RunTick(publish:false,views:false);
    Assert(w.Machines.Version==0&&!log.Any(x=>x.StartsWith("PORTERCITYWAIT052_OFFER")||x.StartsWith("PORTERCITYWAIT052_START")||
       x.StartsWith("PORTERCITYWAIT052_HOLD")),"unbound native world must never offer/start or mutate");
    if(valid)Assert(log.Any(x=>x.StartsWith("PORTERCITYWAIT052_ARMED"))||log.Any(x=>x.StartsWith("PORTERCITYWAIT052_REFUSED")),"native Ready delivered");
    else Assert(!log.Any(x=>x.StartsWith("PORTERCITYWAIT052_ARMED")),"foreign claim armed");
    Console.WriteLine($"native SDK world validClaim={valid} {string.Join(";",log)}");
}
Console.WriteLine("PASS actual SDK native factory/registration + no-scope refusal, no actor, stock or game.");
var t=typeof(PorterDualCityWait).Assembly.GetType("LebProducerDiscovery052.ProspectiveRoutes")!;
foreach(var name in new[]{"marker","contact","nodes","ids","deadEnd"}){
    var d=t.GetField(name,System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)?.GetValue(null) as Delegate;
    Assert(d is not null,"actual native read-only accessor not bound "+name);
}
Console.WriteLine("PASS actual SDK marker/contact/node IDs/dead-end binding, no native actor path executed.");
// Exercise actual installed PathService worker/pending/drain ordering using a detached fake surface.
var delayed=new DelayedSurface();
using(var service=new PathService(delayed,synchronous:false))
{
    try{
        var id=service.Submit(CharacterId.None,new System.Numerics.Vector3(0,0,0),new System.Numerics.Vector3(842,0,0));
        Assert(delayed.Entered.Wait(2000),"native path worker entered");
        Assert(service.Pending==1&&service.Submitted==id&&service.Skipped==0&&service.Drain().Count==0,"actual pending worker, no fabricated answer");
        delayed.Release.Set();
        Assert(System.Threading.SpinWait.SpinUntil(()=>service.Pending==0,2000),"native worker completed within mocked wall bound");
        var answers=service.Drain();
        Assert(answers.Count==1&&answers[0].Id==id&&answers[0].Character==CharacterId.None&&answers[0].Path.Found&&service.Skipped==0,"exact actual native asynchronous answer");
        Assert(service.Drain().Count==0,"no duplicate answer/retry");
    }finally{delayed.Release.Set();}
}
Console.WriteLine("PASS native PathService actual pending→exact answer in detached surface, no loaded-world route.");
sealed class DelayedSurface:IWalkability
{
    public readonly System.Threading.ManualResetEventSlim Entered=new(false),Release=new(false);
    public float GroundHeight(float x,float z)=>0;
    public bool IsWalkable(float x,float z)=>true;
    public PathResult FindPath(System.Numerics.Vector3 from,System.Numerics.Vector3 to){Entered.Set();return Release.Wait(2000)?new([from,to]):PathResult.NotFound;}
}
