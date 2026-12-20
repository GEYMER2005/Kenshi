using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

internal static class NativeHaulWitness
{
    internal sealed record Scope(World World,string Source,string Bin,string Item,int Owner);
    sealed record Pickup(IInventoryTag Grid,CharacterId Actor,int CountBefore,int OutputBefore);
    sealed record Drop(IInventoryTag Grid,int CountBefore,int BinBefore);
    internal sealed record Receipt(CharacterId ActualCarrier,long PickupTick,long DepositTick);
    // Holds an ordinary runtime reference, never persisted or used as identity across loads.
    sealed record IInventoryTag(Inventory Value);
    static Scope? scope;
    static (Scope Scope,Inventory Grid,CharacterId Actor,long Tick)? inHand;
    internal static Receipt? Delivered {get;private set;}
    static Action<string>? log;
    internal static void Arm(Scope s){scope=s;inHand=null;Delivered=null;}
    internal static bool Install(ModContext c){
        const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
        var take=typeof(ProductionSystem).GetMethod("TakeForHaul",Flags,null,[typeof(World),typeof(Inventory),typeof(Machine),typeof(Machine)],null);
        var put=typeof(ProductionSystem).GetMethod("Deposit",Flags,null,[typeof(World),typeof(CharacterCold),typeof(Inventory),typeof(Machine)],null);
        if(take?.ReturnType!=typeof(void)||put?.ReturnType!=typeof(void))return false;
        HarmonyMethod Hook(string name)=>new(typeof(NativeHaulWitness).GetMethod(name,Flags)!);
        c.Harmony.Patch(take,prefix:Hook(nameof(BeforeTake)),postfix:Hook(nameof(AfterTake)));
        c.Harmony.Patch(put,prefix:Hook(nameof(BeforePut)),postfix:Hook(nameof(AfterPut)));
        log=c.Log;
        return true;
    }
    static int Count(Inventory g,string item)=>g.All().Where(x=>x.Record==item).Sum(x=>x.Quantity);
    static void BeforeTake(World __0,Inventory __1,Machine __2,Machine __3,out Pickup? __state){
        __state=null;
        if(scope is not {} s||!ReferenceEquals(s.World,__0)||Delivered is not null||inHand is not null||
           __2.Site!=s.Source||__3.Site!=s.Bin||__2.Output is not {Count:1} output||output.Recipe.Item!=s.Item||
           Count(__1,s.Item)!=0)return;
        var actors=__0.Squads.All.SelectMany(x=>x.Members).Distinct().Where(id=>
            __0.Characters.TryResolveNext(id,out var i)&&__0.Characters.IsAlive(id)&&
            __0.Characters.Cold(i) is {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} d&&
            d.Faction==s.Owner&&ReferenceEquals(d.Inventory,__1)).Take(2).ToArray();
        if(actors.Length==1)__state=new(new(__1),actors[0],Count(__1,s.Item),output.Count);
    }
    static void AfterTake(World __0,Inventory __1,Machine __2,Machine __3,Pickup? __state){
        if(__state is not {} prior||scope is not {} s||!ReferenceEquals(s.World,__0)||
           !ReferenceEquals(prior.Grid.Value,__1)||__2.Site!=s.Source||__3.Site!=s.Bin||
           __2.Output is not {Count:0}||prior.OutputBefore!=1||Count(__1,s.Item)!=prior.CountBefore+1)return;
        inHand=(s,__1,prior.Actor,__0.Tick);
        log?.Invoke($"A4_HOOK_PICKUP tick={__0.Tick} actor={prior.Actor} from={s.Source} to={s.Bin} physical=1->0/0->1 nativeMethod=True");
    }
    static void BeforePut(World __0,CharacterCold __1,Inventory __2,Machine __3,out Drop? __state){
        __state=null;
        if(inHand is not {} pick||!ReferenceEquals(pick.Scope.World,__0)||Delivered is not null||
           !ReferenceEquals(pick.Grid,__2)||!ReferenceEquals(__1.Inventory,__2)||
           __1.IsPlayer||__1.Faction!=pick.Scope.Owner||__3.Site!=pick.Scope.Bin||
           __3.Storage is not {} destination||Count(__2,pick.Scope.Item)!=1||Count(destination,pick.Scope.Item)!=0)return;
        __state=new(new(__2),1,0);
    }
    static void AfterPut(World __0,CharacterCold __1,Inventory __2,Machine __3,Drop? __state){
        if(__state is not {} prior||inHand is not {} pick||!ReferenceEquals(pick.Scope.World,__0)||
           !ReferenceEquals(prior.Grid.Value,__2)||__3.Site!=pick.Scope.Bin||__3.Storage is not {} destination||
           Count(__2,pick.Scope.Item)!=prior.CountBefore-1||Count(destination,pick.Scope.Item)!=prior.BinBefore+1)return;
        Delivered=new(pick.Actor,pick.Tick,__0.Tick);
        inHand=null;
        log?.Invoke($"A4_HOOK_DEPOSIT tick={__0.Tick} actor={pick.Actor} from={pick.Scope.Source} to={pick.Scope.Bin} physical=1->0/0->1 nativeMethod=True");
    }
}
