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
const string owner="leb-native-city-porter-dual-approach-052-qa";
var install=GameInstall.Open(System.IO.Path.Combine(lab,"game"));
var db=GameDatabase.Load(LoadOrder.BaseGame(install));
var pop=PopulationData.Create(db,[]);
var walk=new OpenGroundWalkability((_,_)=>0);
void Assert(bool yes,string msg){if(!yes)throw new Exception(msg);}
foreach(bool valid in new[]{false,true})
{
    var log=new List<string>();
    var host=new PorterDualApproach(log.Add);
    var ext=new SimulationExtensions();
    ext.GoalTypes[PorterDualApproach.Goal]=new(owner,"QA only");
    ext.TaskOwners[PorterDualApproach.Goal]=owner;
    ext.Systems.Add(new(valid?owner:"foreign","porter-actual-sdk-test",SystemAnchor.End,_=>host));
    var systems=StandardSystems.Build(pop,walk,new StandardSystemOptions{Parts=StandardParts.Ai,Extensions=ext});
    using var w=new World(new WorldSettings(),walk,systems.Systems);
    w.TellReady(false);w.RunTick(publish:false,views:false);
    Assert(w.Machines.Version==0&&!log.Any(x=>x.StartsWith("PORTERAPPROACH052_OFFER")||x.StartsWith("PORTERAPPROACH052_START")||
       x.StartsWith("PORTERAPPROACH052_HOLD")),"unbound native world must never offer/start or mutate");
    if(valid)Assert(log.Any(x=>x.StartsWith("PORTERAPPROACH052_ARMED"))||log.Any(x=>x.StartsWith("PORTERAPPROACH052_REFUSED")),"native Ready delivered");
    else Assert(!log.Any(x=>x.StartsWith("PORTERAPPROACH052_ARMED")),"foreign claim armed");
    Console.WriteLine($"native SDK world validClaim={valid} {string.Join(";",log)}");
}
Console.WriteLine("PASS actual SDK native factory/registration + no-scope refusal, no actor, stock or game.");
var t=typeof(PorterDualApproach).Assembly.GetType("LebProducerDiscovery052.OwnedApproach")!;
foreach(var name in new[]{"marker","contact","deadEnd"}){
    var d=t.GetField(name,System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)?.GetValue(null) as Delegate;
    Assert(d is not null,"actual native read-only accessor not bound "+name);
}
Console.WriteLine("PASS actual installed SDK marker/contact/dead-end getter bindings, no actor motion.");
var diagnostic=typeof(PorterDualApproach).Assembly.GetType("LebProducerDiscovery052.ApproachDiagnostics")!;
foreach(var name in new[]{"Nodes","Ids","WorkRange","Contact"}){
    var d=diagnostic.GetField(name,System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)?.GetValue(null) as Delegate;
    Assert(d is not null,"actual native diagnostic accessor not bound "+name);
}
Console.WriteLine("PASS actual SDK diagnostic read-only node/range/contact accessors bind.");
