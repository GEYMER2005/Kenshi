using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only offers a same-owner, non-combat job to an already existing adult NPC
/// accepted by the configured city employer. Does not "recruit" into the
/// player's party, manufacture a person, or pay before verified work.
internal sealed class NativeLocalEmployment
{
    internal sealed record Request(Guid Id,string ExactSite,string ExactOwner,ulong AuthorizedEmployer,long AgreedWage,
                                  bool Construction);
    internal sealed record Worker(ulong NativeId,CharacterId Actor,float Skill,float Distance);
    internal sealed record Contract(Request Request,ulong Worker,long AcceptedAt,TaskType Row);
    readonly Dictionary<Guid,Contract> contracts=new();
    sealed record Binding(World World,int Faction,PermaJob[] Prefix,PermaJob Appended);
    readonly Dictionary<Guid,Binding> bindings=new();

    static bool Evaluate(World w,Request q,out BuildingContext? context)
    {
        context=null;
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||q.Id==Guid.Empty||q.AgreedWage is <1 or >1000000||
           w.Buildings.Find(q.ExactSite) is not {Destroyed:false,Stowed:false} site||
           w.ActiveZones?.Contains(site.Zone)!=true||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||p.FactionId(site.Owner)!=q.ExactOwner)return false;
        var chief=w.LastingIds.Find(new(q.AuthorizedEmployer));
        if(chief.IsNone||!w.Characters.TryResolveNext(chief,out int ci)||!w.Characters.IsAlive(chief)||
           w.Characters.Cold(ci) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} chiefData||
           chiefData.Faction!=site.Owner||w.Squads.Find(chiefData.SquadId) is not {} payer||
           payer.Leader!=chief||payer.Faction!=site.Owner||payer.Money<q.AgreedWage)return false;
        if(q.Construction)
        {
           if(site.Complete||!site.Materials.Any(x=>x.Delivered<x.Required))return false;
           context=new(site.Owner,site.Position,payer.Id,TaskType.JobBuilder,0);return true;
        }
        if(!site.Complete||w.Machines.Find(site.Id) is not {Data.Unattended:false,Data.IsProducer:true,Output:{},Farm:null,Craft:null} m||
           m.Output is not {} output||output.Full||m.Data.IsResearch||m.Data.IsFuelGenerator||
           m.Inputs.Any(x=>x.Rate>0&&x.Count+x.Level<=0))return false;
        context=new(site.Owner,site.Position,payer.Id,TaskType.OperateMachinery,m.Data.Stat);
        return true;
    }

    sealed record BuildingContext(int Owner,Vector3 Position,int EmployerSquad,TaskType Row,int Skill);

    internal IReadOnlyList<Worker> Scout(World w,Request q,float radius)
    {
       if(!float.IsFinite(radius)||radius<=0||radius>1500||!Evaluate(w,q,out var match)||match is not {} e)return [];
       var result=new List<Worker>();
       var reserved=contracts.Values.Select(c=>c.Worker).ToHashSet();
       foreach(var group in w.Squads.All)
       {
           if(group.Faction!=e.Owner||group.Id==e.EmployerSquad||group.Ai?.Contract is not null||group.Shop is not null)continue;
           foreach(var id in group.Members)
           {
              if(!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
                 w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                         Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} c||
                 c.Faction!=e.Owner||c.LastingId.Value!=0&&reserved.Contains(c.LastingId.Value)||
                 c.OrderQueue.Count!=0||!c.Carrying.IsNone||!c.CarriedBy.IsNone||c.Age<0.9f||CarrySystem.Asleep(w.Characters,slot)||
                 c.Running?.Row.ToString() is not ("RelaxInTownPackage" or "StayInHome" or "Shopping"))continue;
              var at=w.Characters.Next[slot].Position;
              var dist=Vector3.Distance(at,e.Position);
              if(dist>radius||w.ActiveZones?.Contains(WorldLayout.ZoneOf(at.X,at.Z))!=true)continue;
              float skill=e.Skill>0?(c.Stats?[(StatsEnumerated)e.Skill]??0):0;
              if(!float.IsFinite(skill))continue;
              result.Add(new(c.LastingId.Value,id,skill,dist));
           }
       }
       return result.OrderByDescending(c=>c.Skill).ThenBy(c=>c.Distance).ThenBy(c=>c.NativeId).ToArray();
    }

    /// The caller obtained the employer's real authority for this exact offer.
    /// No wages are booked or debited here; the NPC's other goals remain native.
    internal Contract? Appoint(World w,Request request,ulong selected,float radius)
    {
        if(selected==0||Scout(w,request,radius).FirstOrDefault(x=>x.NativeId==selected) is not {} candidate)return null;
       return AppointExisting(w,request,candidate,radius);
    }

    /// The observed runtime actor can legitimately lack a durable native id.
    /// Mint that engine identity only after a second exact live check, not in Scout.
    internal Contract? AppointExisting(World w,Request request,Worker selected,float radius)
    {
       if(request.Construction||contracts.ContainsKey(request.Id)||!Evaluate(w,request,out var context)||context is not {} e||
          Scout(w,request,radius).FirstOrDefault(x=>x.Actor==selected.Actor&&
              (selected.NativeId==0||selected.NativeId==x.NativeId)) is not {} current||
          !w.Characters.TryResolveNext(current.Actor,out var ix)||w.Characters.Cold(ix)is not {} c)return null;
       ulong stable=c.LastingId.Value==0?w.LastingIds.GetOrGive(current.Actor).Value:c.LastingId.Value;
       if(stable==0||contracts.Values.Any(x=>x.Worker==stable))return null;
        var prefix=c.Jobs.ToArray();
        bool added=PermaJobs.Add(c,e.Row,new PermaJob(e.Row,request.ExactSite));
        if(!added)return null;
        var agreement=new Contract(request,stable,w.Tick,e.Row);contracts.Add(request.Id,agreement);
        bindings.Add(request.Id,new(w,e.Owner,prefix,c.Jobs[^1]));
        return agreement;
    }
    /// Explicit one-shot native Build command at the configured target.
    /// This is Bridge scheduling, not automatic native JobBuilder selection.
    /// Call serially only under verified city employer authorization.
    internal Contract? StartTargetedConstruction(World w,Request request,Worker selected,float radius)
    {
       if(!request.Construction||contracts.ContainsKey(request.Id)||!Evaluate(w,request,out var context)||context is not {} valid||
          Scout(w,request,radius).FirstOrDefault(x=>x.Actor==selected.Actor&&
              (selected.NativeId==0||x.NativeId==selected.NativeId)) is not {} current||
          !w.Characters.TryResolveNext(current.Actor,out int slot)||w.Characters.Cold(slot) is not {} worker||
          worker.Faction!=valid.Owner||worker.Jobs.Count!=0||worker.OrderQueue.Count!=0||
          worker.Inventory is not {} supplied||w.Buildings.Find(request.ExactSite) is not {} target)return null;
       var outstanding=target.Materials.Where(x=>x.Required>x.Delivered).GroupBy(x=>x.Item);
       if(outstanding.Any(g=> supplied.All().Where(x=>x.Record==g.Key&&x.Mark==StolenMark.None&&!x.Death&&x.Quantity>0)
             .Sum(x=>(long)x.Quantity)<g.Sum(x=>(long)(x.Required-x.Delivered))))return null;
       var existing=worker.LastingId.Value;
       if(existing!=0&&contracts.Values.Any(c=>c.Worker==existing))return null;
       // Assign a durable identity only after live actor ownership and availability are known.
       var durable=existing!=0?existing:w.LastingIds.GetOrGive(current.Actor).Value;
       if(durable==0||contracts.Values.Any(c=>c.Worker==durable))return null;
       if(!w.GiveOrder(current.Actor,TaskType.Build,site:request.ExactSite).CanRun)return null;
       var intent=new Contract(request,durable,w.Tick,TaskType.Build);contracts.Add(request.Id,intent);
       return intent;
    }
    internal enum ReleaseResult { Released, NotTracked, AwaitingNativeWork, Changed }
    /// Only same-world in-memory appointment ownership is proven here. Never infer
    /// ownership of a superficially equal job after a cold reload or another edit.
    internal ReleaseResult TryRelease(World w,Guid order,bool noUnsettledPhysicalObligation)
    {
       if(!contracts.TryGetValue(order,out var c)||!bindings.TryGetValue(order,out var own))return ReleaseResult.NotTracked;
       var id=w.LastingIds.Find(new(c.Worker));
       if(!ReferenceEquals(own.World,w)||w.Settings.Server is not null||w.Players.Seats.Count!=1||
          id.IsNone||
          !w.Characters.TryResolveNext(id,out int slot)||!w.Characters.IsAlive(id)||
          w.Characters.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} worker||
          worker.LastingId.Value!=c.Worker||worker.Faction!=own.Faction||
          w.SystemOf<ProductionSystem>() is not {} production)return ReleaseResult.Changed;
       int idx=own.Prefix.Length;
       if(worker.Jobs.Count!=idx+1||!ReferenceEquals(worker.Jobs[idx],own.Appended)||
          own.Prefix.Where((job,index)=>!ReferenceEquals(worker.Jobs[index],job)).Any())
          return ReleaseResult.Changed;
       var running=worker.Running;
       if(!noUnsettledPhysicalObligation||worker.Operating||worker.OrderQueue.Count>0||
          !worker.Carrying.IsNone||!worker.CarriedBy.IsNone||
          (running is {Implicit:false}&&running.Source.ToString()=="Job"&&running.Job==idx))
          return ReleaseResult.AwaitingNativeWork;
       // Public native handler is called synchronously on the serial world thread,
       // so an unversioned index is not queued across another editor's job mutation.
       production.Inputs(w,new SimCommand[]{new RemoveJob(id,idx){Tick=w.Tick}});
       if(worker.Jobs.Count!=idx||own.Prefix.Where((job,index)=>!ReferenceEquals(worker.Jobs[index],job)).Any())
          return ReleaseResult.Changed;
       contracts.Remove(order);
       bindings.Remove(order);
       return ReleaseResult.Released;
    }
}
