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
const string owner="leb-native-city-porter-dual-idle-census-052-qa";
var install=GameInstall.Open(System.IO.Path.Combine(lab,"game"));
var db=GameDatabase.Load(LoadOrder.BaseGame(install));
var pop=PopulationData.Create(db,[]);
var walk=new OpenGroundWalkability((_,_)=>0);
void Assert(bool yes,string msg){if(!yes)throw new Exception(msg);}
foreach(bool valid in new[]{false,true})
{
    var log=new List<string>();
    var host=new PorterIdleCensus(log.Add);
    var ext=new SimulationExtensions();
    ext.GoalTypes[PorterIdleCensus.Goal]=new(owner,"QA only");
    ext.TaskOwners[PorterIdleCensus.Goal]=owner;
    ext.Systems.Add(new(valid?owner:"foreign","porter-actual-sdk-test",SystemAnchor.End,_=>host));
    var systems=StandardSystems.Build(pop,walk,new StandardSystemOptions{Parts=StandardParts.Ai,Extensions=ext});
    using var w=new World(new WorldSettings(),walk,systems.Systems);
    w.TellReady(false);w.RunTick(publish:false,views:false);
    Assert(w.Machines.Version==0&&!log.Any(x=>x.StartsWith("PORTERIDLE052 OFFER")||x.StartsWith("PORTERIDLE052 START")||
       x.StartsWith("PORTERIDLE052 HOLD")),"unbound native world must never offer/start or mutate");
    if(valid)Assert(log.Any(x=>x.StartsWith("PORTERIDLE052 ARMED"))||log.Any(x=>x.StartsWith("PORTERIDLE052 REFUSED")),"native Ready delivered");
    else Assert(!log.Any(x=>x.StartsWith("PORTERIDLE052 ARMED")),"foreign claim armed");
    Console.WriteLine($"native SDK world validClaim={valid} {string.Join(";",log)}");
}
Console.WriteLine("PASS actual SDK native factory/registration + no-scope refusal, no actor, stock or game.");
