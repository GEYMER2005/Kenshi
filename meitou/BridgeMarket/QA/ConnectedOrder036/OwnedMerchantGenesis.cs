using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only Bridge-owned births carrying a precommitted nonce enter this gate.
/// Engine auto-spawned merchants, all city shops, and other mods are untouched.
internal sealed class OwnedMerchantGenesis
{
    internal const string Origin="connected-order-owned-merchant";
    const string KeyPrefix="v1:";
    internal sealed record Witness(string Name,string Template,string Owner,string Proof,int Quantity,long NativePurse,long GeneratedPurse=0,int ReferenceCapacity=0,string ReferenceSku="",long ReferenceUnitQuote=0);
    static OwnedMerchantGenesis? current;
    [ThreadStatic] static World? constructingWorld;
    [ThreadStatic] static int constructingSquad;
    readonly Dictionary<string,RestockAuthority.Ledger> policy=new(StringComparer.Ordinal);
    readonly Dictionary<string,Witness> init=new(StringComparer.Ordinal);
    readonly HashSet<string> firstDeny=new(StringComparer.Ordinal);
    readonly string save;
    readonly Action<string> log;

    OwnedMerchantGenesis(string expectedSave,Action<string> output)
    { save=expectedSave;log=output; }

    internal static OwnedMerchantGenesis? Install(ModContext c,string expectedSave)
    {
        const BindingFlags Internal=BindingFlags.Instance|BindingFlags.NonPublic;
        var shop=typeof(TradeSystem).GetMethod("MakeShop",Internal,null,[typeof(World),typeof(Squad),typeof(SquadTemplate)],null);
        var refill=typeof(TradeSystem).GetMethod("Refill",Internal,null,[typeof(World),typeof(Squad),typeof(Shop),typeof(SquadTemplate)],null);
        if(shop?.ReturnType!=typeof(void)||refill?.ReturnType!=typeof(void)||!System.IO.Path.IsPathFullyQualified(expectedSave))return null;
        static HarmonyMethod Patch(string name)=>new(typeof(OwnedMerchantGenesis).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)!);
        c.Harmony.Patch(shop,prefix:Patch(nameof(WillConstruct)),finalizer:Patch(nameof(ConstructionFinished)));
        c.Harmony.Patch(refill,prefix:Patch(nameof(BeforeRefill)),postfix:Patch(nameof(AfterRefill)));
        current=new(expectedSave,c.Log);
        return current;
    }

    bool Exact(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&
       string.Equals(System.IO.Path.TrimEndingDirectorySeparator(w.Start.SaveFolder??""),save,
                     OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    internal bool Precommit(World w,Guid nonce,string lineage)
    {
       if(!Exact(w)||nonce==Guid.Empty||string.IsNullOrWhiteSpace(lineage))return false;
       var key=KeyPrefix+nonce.ToString("N");
       if(policy.ContainsKey(key))return false;
       policy.Add(key,new RestockAuthority.Ledger(lineage,key,RestockAuthority.Stage.GenesisPending,0,0));
       return true;
    }

    internal bool BindNew(World w,int nativeId,Guid nonce)
    {
       string key=KeyPrefix+nonce.ToString("N");
       if(!Exact(w)||!policy.TryGetValue(key,out var row)||row.State!=RestockAuthority.Stage.GenesisPending||
          w.Platoons.Find(nativeId) is not {ModSpawned:true} p||p.Held||p.ModTags.ContainsKey(Origin)||
          w.Platoons.FindByTag(Origin,key) is not null)return false;
       p.ModTags[Origin]=key;
       return true;
    }

    // Only the restore caller validated lineage and inventory state. A restored
    // managed group never gets another authorization to call the initial fill.
    internal bool Restore(RestockAuthority.Ledger l,Witness proof)
    {
       if(l.State!=RestockAuthority.Stage.Managed||l.FillWitness!=1||l.Revision<2||
          l.NativeBusiness!=proof.Proof||proof.Quantity<=0||proof.NativePurse<0||
          !proof.Proof.StartsWith(KeyPrefix,StringComparison.Ordinal)||policy.ContainsKey(proof.Proof))return false;
       policy.Add(proof.Proof,l);init.Add(proof.Proof,proof);return true;
    }
    internal (RestockAuthority.Ledger Row,Witness Proof)? Receipt(Guid id)
    {
       var key=KeyPrefix+id.ToString("N");
       return policy.TryGetValue(key,out var row)&&init.TryGetValue(key,out var seen)?(row,seen):null;
    }
    string? ScopedKey(World w,Squad s)
    {
       if(!Exact(w)||s.PlatoonId<0||w.Platoons.Find(s.PlatoonId) is not {ModSpawned:true} p||
          p.SquadId!=s.Id||!p.ModTags.TryGetValue(Origin,out var key)||!key.StartsWith(KeyPrefix,StringComparison.Ordinal))return null;
       return key;
    }

    static void WillConstruct(World __0,Squad __1)
    { if(current?.ScopedKey(__0,__1) is not null){constructingWorld=__0;constructingSquad=__1.Id;} }
    static Exception? ConstructionFinished(World __0,Squad __1,Exception? __exception)
    { if(ReferenceEquals(constructingWorld,__0)&&constructingSquad==__1.Id){constructingWorld=null;constructingSquad=0;}return __exception; }

    sealed record Run(string Key,int Before);
    static bool BeforeRefill(World __0,Squad __1,Shop __2,SquadTemplate __3,out Run? __state)
    {
        __state=null;
        if(current is not {} a||a.ScopedKey(__0,__1) is not {} key)return true;
        if(!a.policy.TryGetValue(key,out var row)||row.State!=RestockAuthority.Stage.GenesisPending||
           !ReferenceEquals(constructingWorld,__0)||constructingSquad!=__1.Id||
           __1.HomeBuilding is not null||__2.Building is not null||!ReferenceEquals(__1.Shop,__2)||
           !__3.HasShop||__2.Stock.Items.Count!=0)
        {
           if(a.firstDeny.Add(key))a.log($"OWNED_MERCHANT_REFILL_DENIED key={key} nativeFill={__2.Fills}");
           return false;
        }
        var e=new RestockAuthority.Observation(row.WorldLineage,key,true,true,true,__2.Fills);
        if(RestockAuthority.BeginGenesis(row,e) is not {} pending)return false;
        a.policy[key]=pending;__state=new(key,__2.Fills);
        return true;
    }

    static (long Budget,int Capacity,string Sku,long Unit)? NativeTreasury(World w,Squad squad,Shop shop)
    {
       if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
          w.SystemOf<TradeSystem>() is not {} trade||p.Items.CheapestFood() is not {} drySample)return null;
       int capacity=0;
       foreach(var id in squad.Members.Where(c=>w.Characters.IsAlive(c)).Distinct().Take(32))
       {
          if(!w.Characters.TryResolveNext(id,out var slot)||w.Characters.Cold(slot)?.Inventory is not {} real)continue;
          var trial=real.Copy();
          long Count()=>trial.All().Where(x=>x.Record==drySample.Record).Sum(x=>(long)x.Quantity);
          for(int k=0;k<256;k++)
          {
             var one=drySample.WithQuantity(1);one.Section="main";
             var before=Count();
             if(!trial.Add(one)||Count()!=before+1)break;
             capacity++;
          }
       }
       if(capacity<=0)return null;
       var market=trade.Market(w);
       long unit=market.StackPrice(drySample.WithQuantity(1),false,shop.Terms,squad.Faction);
       long estimated=market.StackPrice(drySample.WithQuantity(capacity),false,shop.Terms,squad.Faction);
       if(estimated<=0||unit<=0)return null;
       return (Math.Min(estimated,5000),capacity,drySample.Record,unit);
    }

    static void AfterRefill(World __0,Squad __1,Shop __2,Run? __state)
    {
       if(__state is not {} context||current is not {} a||a.ScopedKey(__0,__1)!=context.Key||
          !a.policy.TryGetValue(context.Key,out var pending))return;
       int quantity=__2.Stock.Items.Sum(i=>i.Quantity);
       var e=new RestockAuthority.Observation(pending.WorldLineage,context.Key,true,quantity>0&&__1.Money>=0,true,__2.Fills);
       if(RestockAuthority.AcceptGenesisReceipt(pending,e,true,context.Before) is not {} committed)
       {a.policy[context.Key]=pending with {State=RestockAuthority.Stage.Hold};a.log($"OWNED_MERCHANT_INCONCLUSIVE key={context.Key}; no new grant");return;}
       long generated=__1.Money;
       if(NativeTreasury(__0,__1,__2) is not {} cap)
       {
          a.policy[context.Key]=pending with {State=RestockAuthority.Stage.Hold};
          a.log($"OWNED_MERCHANT_CAP_UNKNOWN key={context.Key}: no second grant or inferred capacity");
          return;
       }
       a.policy[context.Key]=committed;
       // The initialized shop purse is native; only the approved birth grant may set
       // the active new squad's purse. Cargo and all other actors are untouched.
       __1.Money=cap.Budget;
       a.init[context.Key]=new(__1.Name??"",__1.TemplateId??"",__1.Faction.ToString(),context.Key,quantity,__1.Money,
                             generated,cap.Capacity,cap.Sku,cap.Unit);
       a.log($"OWNED_MERCHANT_INITIAL_NATIVE key={context.Key} nativeFill={__2.Fills} stock={quantity} cats={__1.Money} generatedPurse={generated} dryCapacity={cap.Capacity} referenceFood={cap.Sku} referenceUnitQuote={cap.Unit}");
    }
}