using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Compensation to a distinct NPC squad, not individual wallet or automatic
/// recruitment. Only an independently confirmed delivered native work receipt
/// qualifies. The adapter persists accepted receipts and never retries unknown.
internal sealed class NativeWorkCompensation
{
    internal sealed record Completed(Guid Id,ulong Employer,ulong Worker,string Owner,string Site,
                                      string Record,int Units,long Wage,long EarliestTick,long CompletedTick);
    internal sealed record Paid(Completed Work,long EmployerBefore,long EmployerAfter,long WorkerBefore,long WorkerAfter);
    readonly Dictionary<Guid,Paid> paid=new();
    internal IReadOnlyList<Paid> Receipts=>paid.Values.ToArray();

    internal bool LoadReceipt(Paid r)
    {
       var c=r.Work;
       if(c.Id==Guid.Empty||c.Employer==0||c.Worker==0||c.Worker==c.Employer||c.Wage<=0||c.Wage>1_000_000||
          c.Units<=0||c.Units>4096||c.CompletedTick<c.EarliestTick||
          r.EmployerBefore<c.Wage||r.WorkerBefore<0||r.WorkerBefore>long.MaxValue-c.Wage||
          r.EmployerAfter!=r.EmployerBefore-c.Wage||r.WorkerAfter!=r.WorkerBefore+c.Wage||
          paid.ContainsKey(c.Id))return false;
       paid.Add(c.Id,r);
       return true;
    }

    /// The caller attests actual native output and authorized physical handoff,
    /// not queue start, a simulated tick, sleep, or an assigned temporary title.
    internal Paid? PayExactlyOnce(World w,Completed c,bool actualOutputAndDispositionAttested)
    {
        if(!actualOutputAndDispositionAttested||w.Settings.Server is not null||w.Players.Seats.Count!=1||
           c.Id==Guid.Empty||paid.ContainsKey(c.Id)||c.Employer==0||c.Worker==0||c.Employer==c.Worker||
           c.Units is <1 or >4096||c.Wage is <1 or >1_000_000||
           c.EarliestTick<0||c.CompletedTick<c.EarliestTick||w.Tick!=c.CompletedTick||
           w.Buildings.Find(c.Site)is not {Complete:true,Destroyed:false} site||w.ActiveZones?.Contains(site.Zone)!=true||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||p.FactionId(site.Owner)!=c.Owner||
           p.Items.Info(c.Record) is null)return null;
        var employer=w.LastingIds.Find(new(c.Employer));
        var employee=w.LastingIds.Find(new(c.Worker));
        if(employer.IsNone||employee.IsNone||employer==employee||
           !w.Characters.TryResolveNext(employer,out int e)||!w.Characters.TryResolveNext(employee,out int a)||
           !w.Characters.IsAlive(employer)||!w.Characters.IsAlive(employee)||
           w.Characters.Cold(e) is not {IsPlayer:false,Medical:{Dead:false}} ec||
           w.Characters.Cold(a) is not {IsPlayer:false,Medical:{Dead:false}} ac||
           ec.Faction!=site.Owner||ac.Faction!=site.Owner||
           w.Squads.Find(ec.SquadId) is not {} boss||w.Squads.Find(ac.SquadId)is not {} worker||
           boss.Id==worker.Id||boss.Faction!=site.Owner||worker.Faction!=site.Owner||
           boss.Money<c.Wage||worker.Money<0||worker.Money>long.MaxValue-c.Wage)return null;
        var payment=new Paid(c,boss.Money,boss.Money-c.Wage,worker.Money,worker.Money+c.Wage);
        paid.Add(c.Id,payment);
        boss.Money=payment.EmployerAfter;
        worker.Money=payment.WorkerAfter;
        return payment;
    }
}