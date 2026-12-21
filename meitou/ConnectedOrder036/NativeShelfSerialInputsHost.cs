using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Player;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Dormant serial host. No configuration, registration call site, UI, wallet
/// writes, warehouse permission, refunds or recovery actions. Current mount and
/// explicit click proof must be wired by a separate verified integration.
internal sealed class NativeShelfSerialInputsHost : ITickSystem,ITradeObserver
{
    internal sealed record Sample(NativeShelfBuySelection.Current Current,
        NativeShelfLegProvenance.Stamp Stamp,NativeShelfLegProvenance.Row Row,TradeParty BuyerParty,
        TradeParty SellerParty,TradeItemView Projected,object LiveMount);
    internal sealed record Post(NativeShelfLegProvenance.Stamp Stamp,NativeShelfBuySelection.Mounted Native,object LiveMount);
    internal sealed record Explicit(NativeShelfBuySelection Selection,NativeShelfBuySelection.Intent Intent);
    internal interface IBridge
    {
        // Only authoritative native/session/physical readings. A read may return
        // null. No pricing filter calls, mutations, UI, or nested Inputs.
        Sample? ReadBefore(World w,TradeSystem trade);
        Post? ReadAfter(World w,TradeSystem trade,Sample before);
        // Consume an existing explicit choice. Never synthesize one from a
        // preview. A pending attempt is not permitted outside this boundary.
        Explicit? TakeExplicit(Sample exact);
    }
    sealed record Canary(World World,TradeSystem Trade,object Window,int Thread,long Tick,
        bool CameraOnly,int Count);
    sealed record Dispatch(World World,long Tick,TradeSystem Trade,BuyItem Command,
        IReadOnlyList<SimCommand> ExactBatch,Sample Before,NativeShelfLegProvenance.Ticket Ticket);
    sealed class Invocation
    {
        internal required World World;
        internal required TradeSystem Trade;
        internal required int Thread;
        internal required long Tick;
        internal required Sample Before;
        internal required IReadOnlyList<SimCommand> Original;
        internal Dispatch? Active;
        internal int Events;
        internal TradeSale? Receipt;
        internal bool Invalid;
    }

    sealed record EngineFrame(World World,long Tick,int Thread);
    static NativeShelfSerialInputsHost? installed;
    [ThreadStatic]static EngineFrame? engine;
    [ThreadStatic]static Invocation? inFlight;
    readonly MethodInfo target,prefix,finalizer,boundary,boundaryPrefix,boundaryFinalizer;
    readonly string owner;
    readonly Action<string> log;
    readonly IBridge bridge;
    readonly NativeShelfLegProvenance provenance=new();
    Canary? canary;
    bool closed;

    NativeShelfSerialInputsHost(MethodInfo target,MethodInfo prefix,MethodInfo finalizer,MethodInfo boundary,
       MethodInfo boundaryPrefix,MethodInfo boundaryFinalizer,string owner,IBridge bridge,Action<string> log)
       =>(this.target,this.prefix,this.finalizer,this.boundary,this.boundaryPrefix,this.boundaryFinalizer,this.owner,this.bridge,this.log)=
         (target,prefix,finalizer,boundary,boundaryPrefix,boundaryFinalizer,owner,bridge,log);
    // Defined only: no caller in this patch. Reject all pre-existing foreign
    // hooks, even apparently read-only. This avoids inferring patch behavior
    // from an owner name or from a successful UI preview.
    internal static bool TryInstall(ModContext c,IBridge bridge)
    {
       const BindingFlags self=BindingFlags.Static|BindingFlags.NonPublic;
       var target=typeof(TradeSystem).GetMethod(nameof(TradeSystem.Inputs),BindingFlags.Instance|BindingFlags.Public,
           null,[typeof(World),typeof(IReadOnlyList<SimCommand>)],null);
       var before=typeof(NativeShelfSerialInputsHost).GetMethod(nameof(Before),self);
       var after=typeof(NativeShelfSerialInputsHost).GetMethod(nameof(After),self);
       // Local Meitou 0.36 IL: AdvanceSystems -> RunInputs(CharacterTable,
       // TickProfile) sets Inputs phase and enters every ITickSystem.Inputs,
       // even with a zero-count due batch. ApplyHeldCommands handles only the
       // separate paused/held route and must never authorize this feature.
       const BindingFlags worldMembers=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
       var chars=typeof(World).GetProperty("Characters",worldMembers)?.PropertyType;
       var profile=typeof(World).GetProperty("Profile",worldMembers)?.PropertyType;
       var boundary=chars is null||profile is null?null:typeof(World).GetMethod("RunInputs",
           BindingFlags.Instance|BindingFlags.NonPublic,null,[chars,profile],null);
       var enter=typeof(NativeShelfSerialInputsHost).GetMethod(nameof(EnterEngine),self);
       var exit=typeof(NativeShelfSerialInputsHost).GetMethod(nameof(ExitEngine),self);
       if(target is null||target.DeclaringType!=typeof(TradeSystem)||!target.IsPublic||target.IsStatic||
          target.ContainsGenericParameters||target.ReturnType!=typeof(void)||target.GetMethodBody() is null||
          boundary is null||boundary.DeclaringType!=typeof(World)||boundary.IsStatic||boundary.ReturnType!=typeof(void)||
          boundary.ContainsGenericParameters||boundary.GetMethodBody() is null||
          before is null||after is null||enter is null||exit is null||installed is not null||
          Harmony.GetPatchInfo(target) is not null||Harmony.GetPatchInfo(boundary) is not null)return false;
       var host=new NativeShelfSerialInputsHost(target,before,after,boundary,enter,exit,c.Harmony.Id,bridge,c.Log);
       try{
          c.Harmony.Patch(target,prefix:new HarmonyMethod(before){priority=Priority.First},
                                 finalizer:new HarmonyMethod(after){priority=Priority.Last});
          c.Harmony.Patch(boundary,prefix:new HarmonyMethod(enter){priority=Priority.First},
                                   finalizer:new HarmonyMethod(exit){priority=Priority.Last});
          if(!host.Exclusive())return false;
          c.AddSystem("connected-native-shelf-serial-host",_=>host,SystemAnchor.End);
          installed=host;
          return true;
       }catch(Exception){return false;}
    }

    bool Exclusive()=>Only(target,prefix,finalizer)&&Only(boundary,boundaryPrefix,boundaryFinalizer);
    bool Only(MethodInfo method,MethodInfo enter,MethodInfo exit)
    {
       if(Harmony.GetPatchInfo(method) is not {} p||
          p.Prefixes is not [var before]||p.Finalizers is not [var after]||
          p.Postfixes.Count!=0||p.Transpilers.Count!=0)return false;
       static bool Exact(Patch found,MethodInfo method,string id,int priority)
          =>found.PatchMethod==method&&found.owner==id&&found.priority==priority&&
             (found.before?.Length??0)==0&&(found.after?.Length??0)==0;
       if(!Exact(before,enter,owner,Priority.First)||!Exact(after,exit,owner,Priority.Last))return false;
       // Some Harmony builds expose extra mutating patch collections. If
       // present and nonempty, never assume they are observational.
       foreach(var property in p.GetType().GetProperties(BindingFlags.Instance|BindingFlags.Public)){
          if(property.Name is "Prefixes" or "Finalizers" or "Postfixes" or "Transpilers" or "Owners")continue;
          if(property.GetIndexParameters().Length!=0)continue;
          if(typeof(IEnumerable<Patch>).IsAssignableFrom(property.PropertyType)&&
             property.GetValue(p) is IEnumerable<Patch> other&&other.Any())return false;
       }
       return true;
    }

    static void EnterEngine(World __instance,out EngineFrame? __state)
    {
       __state=null;
       if(installed is not {closed:false} h)return;
       try{
          if(engine is not null||!h.Exclusive()){h.closed=true;return;}
          if(__instance.Settings.Server is not null||__instance.Players.Seats.Count!=1)return;
          __state=engine=new(__instance,__instance.Tick,Environment.CurrentManagedThreadId);
       }catch(Exception){h.closed=true;}
    }
    static Exception? ExitEngine(EngineFrame? __state,Exception? __exception)
    {
       if(__state is not null&&ReferenceEquals(engine,__state))engine=null;
       if(__state is not null&&__exception is not null&&installed is {} h)h.closed=true;
       return __exception;
    }
    static bool Here(World w,TradeSystem trade) =>
       engine is {} scoped&&ReferenceEquals(scoped.World,w)&&scoped.Tick==w.Tick&&
       scoped.Thread==Environment.CurrentManagedThreadId&&w.Characters.Phase==TablePhase.Inputs&&w.Tick>=0&&w.Settings.Server is null&&
       w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&w.Players.Seats[0].Held is null&&
       ReferenceEquals(w.SystemOf<TradeSystem>(),trade);
    static bool Benign(IReadOnlyList<SimCommand> batch)=>
       batch.Count==0||(batch.Count==1&&batch[0].GetType()==typeof(CameraViewCommand));
    static bool CanRead(World w,TradeSystem trade,Sample s)
    {
       var b=s.Current.Basis;var session=b.Scope.Session;
       if(!ReferenceEquals(session.World,w)||s.LiveMount is null||s.Current.WorldTick!=w.Tick||
          s.Current.SnapshotTick!=w.Tick||s.Stamp.Tick!=w.Tick||s.Stamp.Source!=b.Scope||
          s.Row.Revision!=s.Stamp.StockRevision||s.Row.Index!=b.NativeRow.Index||
          b.NativeRow!=s.Projected.Token||b.NativeRowUnits!=3||
          s.Stamp.BuyerUnits!=b.BuyerUnits||s.Stamp.Shelf!=3||s.Stamp.Depot!=2||
          s.Stamp.BuyerCats!=b.BuyerCats||s.Stamp.SellerCats!=b.SellerCats||
          s.BuyerParty.Character!=b.Buyer||s.SellerParty.Character!=b.Seller||
          trade.PublishTrade() is not {Held:null} active||active.Customer!=b.Buyer||active.Trader!=b.Seller||
          active.PlayerMoney!=b.BuyerCats||active.ShopMoney!=b.SellerCats||
          active.Stock.Where(x=>x.Token==b.NativeRow).Take(2).ToArray() is not [var real]||
          real!=s.Projected||real.Quantity!=3||real.Buyback||real.BuybackUnits!=0||
          real.UnitPrice<=0||real.UnitPrice>long.MaxValue/3||real.UnitPrice*3!=b.QuotedShelfCats||
          !b.RowEnabled||!b.FilterFree||!b.NoBuyback||b.Held)return false;
       return true;
    }

    static void Before(TradeSystem __instance,World __0,ref IReadOnlyList<SimCommand> __1,out Invocation? __state)
    {
       __state=null;
       if(installed is not {} h||h.closed)return;
       if(inFlight is {} nested){nested.Invalid=true;h.closed=true;return;}
       try{
          if(!h.Exclusive()){h.closed=true;return;}
          if(!Here(__0,__instance)||!Benign(__1))return;
          if(h.bridge.ReadBefore(__0,__instance) is not {} before||!CanRead(__0,__instance,before))return;
          var thread=Environment.CurrentManagedThreadId;
          var invocation=new Invocation{ World=__0,Trade=__instance,Tick=__0.Tick,Thread=thread,Before=before,Original=__1 };
          if(h.canary is not {Count:>=2} sampled||!ReferenceEquals(sampled.World,__0)||
             !ReferenceEquals(sampled.Trade,__instance)||sampled.Thread!=thread||
             !ReferenceEquals(sampled.Window,before.Current.Basis.Scope.Session.Window)||
             sampled.CameraOnly!=(__1.Count==1)||__0.Tick<=sampled.Tick||__0.Tick-sampled.Tick>2){
             __state=inFlight=invocation;return; // passive calibration only
          }
          if(h.bridge.TakeExplicit(before) is not {} chosen){__state=inFlight=invocation;return;}
          if(chosen.Selection.TakeForImmediateInputs(chosen.Intent,before.Current) is not {} cmd||
             cmd.Tick!=__0.Tick||cmd.Item!=before.Projected.Token||cmd.Quantity!=3||cmd.Seat!=0||
             cmd.Into!=before.BuyerParty.Character||cmd.Equip||cmd.IntoBag)return;
          // Re-sample after external bridge callbacks. No subsequent queue or
          // dispatcher participates: Harmony immediately enters the original.
          if(!h.Exclusive()||!Here(__0,__instance)||h.bridge.ReadBefore(__0,__instance) is not {} then||
             !CanRead(__0,__instance,then)||!ReferenceEquals(before.LiveMount,then.LiveMount)||
             !Same(before,then))return;
          var spec=new NativeShelfLegProvenance.Spec(chosen.Intent.SelectionNonce,3,2,chosen.Intent.Deadline);
          if(h.provenance.Arm(spec,then.Stamp,then.Row,cmd) is not {} ticket)return;
          var exact=Array.AsReadOnly(__1.Append<SimCommand>(cmd).ToArray());
          invocation.Active=new(__0,__0.Tick,__instance,cmd,exact,then,ticket);
          __state=inFlight=invocation;
          __1=exact;
       }catch(Exception){
          h.closed=true;
          h.provenance.Clear(null);
          inFlight=null;__state=null;
       }
    }

    static bool Same(Sample a,Sample b)
    {
       return a.Current==b.Current&&a.Stamp==b.Stamp&&a.Row==b.Row&&a.BuyerParty==b.BuyerParty&&
          a.SellerParty==b.SellerParty&&a.Projected==b.Projected&&
          ReferenceEquals(a.Current.Basis.Scope.Session.Window,b.Current.Basis.Scope.Session.Window)&&
          SameNative(a.Current.Basis.Native,b.Current.Basis.Native);
    }
    static bool SameNative(NativeShelfBuySelection.Mounted x,NativeShelfBuySelection.Mounted y)=>
          x.Seats==y.Seats&&x.BuyerOwnedBySeat==y.BuyerOwnedBySeat&&x.PerPlayerVendorCats==y.PerPlayerVendorCats&&
          ReferenceEquals(x.WorldSeat,y.WorldSeat)&&ReferenceEquals(x.NativeWindowSeat,y.NativeWindowSeat)&&
          ReferenceEquals(x.BuyerPurse,y.BuyerPurse)&&ReferenceEquals(x.SellerPurse,y.SellerPurse)&&
          ReferenceEquals(x.PhysicalShelfIdentity,y.PhysicalShelfIdentity)&&
          ReferenceEquals(x.PhysicalDepotIdentity,y.PhysicalDepotIdentity);
    public void Traded(World w,in TradeSale sale)
    {
       if(inFlight is not {} i||!ReferenceEquals(i.World,w))return;
       if(i.Events<2)i.Events++;
       if(i.Events==1)i.Receipt=sale;
    }

    static Exception? After(TradeSystem __instance,World __0,IReadOnlyList<SimCommand> __1,
       bool __runOriginal,Invocation? __state,Exception? __exception)
    {
       if(__state is not {} i||installed is not {} h)return __exception;
       if(ReferenceEquals(inFlight,i))inFlight=null;
       try{
          if(h.closed||i.Invalid||!__runOriginal||__exception is not null||__0.Tick!=i.Tick||
             !ReferenceEquals(i.Trade,__instance)||!Here(__0,__instance)||!h.Exclusive()||
             Environment.CurrentManagedThreadId!=i.Thread){
             h.closed=true;return __exception;
          }
          var post=h.bridge.ReadAfter(__0,__instance,i.Before);
          var after=post is {} mounted&&ReferenceEquals(mounted.LiveMount,i.Before.LiveMount)&&
             SameNative(mounted.Native,i.Before.Current.Basis.Native)?mounted.Stamp:null;
          if(i.Active is not {} d){
             if(!ReferenceEquals(__1,i.Original)||!Benign(__1)||i.Events!=0||after!=i.Before.Stamp){
                h.canary=null;return __exception;
             }
             int count=h.canary is {} old&&ReferenceEquals(old.World,__0)&&ReferenceEquals(old.Trade,__instance)&&
                ReferenceEquals(old.Window,i.Before.Current.Basis.Scope.Session.Window)&&old.Thread==i.Thread&&
                old.CameraOnly==(__1.Count==1)&&i.Tick>old.Tick&&i.Tick-old.Tick<=2?Math.Min(2,old.Count+1):1;
             h.canary=new(__0,__instance,i.Before.Current.Basis.Scope.Session.Window,i.Thread,i.Tick,__1.Count==1,count);
             return __exception;
          }
          bool proven=false;
          if(ReferenceEquals(__1,d.ExactBatch)&&__1.Count(x=>ReferenceEquals(x,d.Command))==1&&
             after is {} fresh&&i.Events==1&&i.Receipt is {} sale&&
             sale.Buyer==d.Before.BuyerParty&&sale.Seller==d.Before.SellerParty&&
             sale.Price==d.Before.Current.Basis.QuotedShelfCats&&
             sale.Price<=d.Before.Current.Basis.ConfirmedShelfCap){
             var native=new NativeShelfLegProvenance.NativeSale(1,sale.Kind==TradeSaleKind.WindowBuy,
                sale.Delivered,sale.Buyback,d.Before.Current.Basis.Scope.Session.Buyer,
                d.Before.Current.Basis.Scope.Session.Seller,sale.Record,sale.Units,sale.Price,sale.Tick);
             if(h.provenance.Submit(d.Ticket,new(d.Command,d.Before.Row,d.Before.Stamp,fresh,native))&&
                h.provenance.Take(d.Ticket,fresh) is not null)proven=true;
          }
          h.log($"CONNECTED_NATIVE_SERIAL_SHELF proven={proven} tick={i.Tick} units=3 events={i.Events} noRetry=True noRefund=True noWarehouseAuthority=True");
          if(!proven)h.closed=true; // uncertain or changed native outcome: no automated compensation
       }catch(Exception){h.closed=true;}
       finally{if(i.Active is not null)h.provenance.Clear(null);}
       return __exception;
    }
}
