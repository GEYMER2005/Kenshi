using System;
using System.Linq;
using System.Collections.Generic;
using LivingEconomyBridge.ConnectedOrder;
using Team=LivingEconomyBridge.ConnectedOrder.NativeRelayCrew;
var keys=Enumerable.Range(1,5).Select(i=>new Guid(i,0,0,new byte[8])).ToArray();
var needs=keys.SelectMany(k=>new[]{new Team.Need(k,Team.Role.Keeper),new Team.Need(k,Team.Role.Porter)}).ToArray();
var repeatedNear=needs.SelectMany((n,i)=>new[]{new Team.Edge(n,1,1),new Team.Edge(n,(ulong)(i+1),10)}).ToArray();
var noClaims=new HashSet<ulong>();
var good=Team.Assign(needs,repeatedNear,noClaims);
if(good?.Count!=10||good.Values.Distinct().Count()!=10)throw new Exception("incomplete or reused worker");
if(Team.Assign(needs,repeatedNear,new HashSet<ulong>{10}) is not null)throw new Exception("assigned known busy worker");
if(Team.Assign(needs,repeatedNear.Where(x=>x.NativeWorker<9).ToArray(),noClaims) is not null)throw new Exception("admitted five with eight");
if(Team.Assign(needs.Append(needs[0]).ToArray(),repeatedNear,noClaims) is not null)throw new Exception("duplicate role accepted");
if(Team.Assign(needs.Reverse().ToArray(),repeatedNear.Reverse().ToArray(),noClaims) is not {} repeat||good.Any(x=>repeat[x.Key]!=x.Value))
 throw new Exception("unstable assignment");
Console.WriteLine("CHECKS=5 ROLE_SLOTS=10 productionRun=False");
