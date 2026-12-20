using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Globalization;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;

// Passive QA observation only. Do not assign routes, admit counterfeit shops or mutate any inventory, stock policy or purse.
internal sealed class WanderingSourcesWitness(Action<string> log,string save):ITickSystem
{
    static readonly HashSet<string> ConfirmedTemplates=new(StringComparer.Ordinal)
    { "53572-Faction Caravans.mod","53573-Faction Caravans.mod","1535108-Faction Caravans.mod","53576-Faction Caravans.mod",
      "53577-Faction Caravans.mod","55169-Wandering Squads_Traders.mod" };
    static readonly PropertyInfo? ShopView=typeof(Shop).GetProperty("View",BindingFlags.Instance|BindingFlags.NonPublic);
    static readonly PropertyInfo? Live=ShopView?.PropertyType.GetProperty("Live");
    static readonly PropertyInfo? Pending=ShopView?.PropertyType.GetProperty("Pending");
    static readonly MethodInfo? NativeAdmits=typeof(TradeSystem).GetMethods(BindingFlags.Instance|BindingFlags.NonPublic)
      .SingleOrDefault(m=>m.Name=="CanOpen"&&m.ReturnType==typeof(bool)&&m.GetParameters().Select(x=>x.ParameterType.Name)
          .SequenceEqual(new[]{"CharacterTable","CharacterCold","Int32"}));
    bool reported,loaded;
    long last;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_WANDERING_SOURCE_QA_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal))return;
        if(ShopView is null||Live is null||Pending is null||NativeAdmits is null)
        {c.LogError("QA_WANDERING_SOURCE unknown active 0.36.0 trade API; read nothing");return;}
        c.AddSystem("wandering-source-witness",_=>new WanderingSourcesWitness(c.Log,p),SystemAnchor.End);
    }
    public void SlowWorld(World w)
    {
        if(reported || w.Settings.Server is not null || w.Players.Seats.Count!=1 || w.Tick<180 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(w.SystemOf<TradeSystem>() is not {} trade || trade.PublishTrade() is not null || w.Players.Seats[0].Held is not null)return;
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true} cc)return;
        if(!loaded){loaded=true;log("QA_WANDERING_SOURCE watching loaded native visits, no groups spawned");}
        foreach(var squad in w.Squads.All)
        {
            if(!ConfirmedTemplates.Contains(squad.TemplateId)||squad.Shop is not {Building:null} shop ||
               !w.Characters.TryResolveNext(squad.Leader,out int leader)||!w.Characters.IsAlive(squad.Leader)||
               w.Characters.Cold(leader) is not {IsPlayer:false,InCombat:false,Inventory:not null})continue;
            var view=ShopView!.GetValue(shop);
            if(view is null||Live!.GetValue(view) is not false||Pending!.GetValue(view) is not false)continue;
            bool allowed;
            try {allowed=NativeAdmits!.Invoke(trade,[w.Characters,cc,leader]) is true;}
            catch(TargetInvocationException){continue;}
            if(!allowed)continue;
            var stock=shop.Stock.Items.Where(item=>item.Quantity>0&&item.Contents is null).ToArray();
            if(stock.Length==0)continue;
            var p=w.Characters.Next[leader].Position;
            log(FormattableString.Invariant($"QA_WANDERING_SOURCE_END pass=True template={squad.TemplateId} faction={squad.Faction} pos={p} distinct={stock.Select(x=>x.Record).Distinct(StringComparer.Ordinal).Count()} physical={stock.Sum(x=>(long)x.Quantity)} traderMoney={squad.Money} nativeEligible=True mutations=0"));
            reported=true;return;
        }
        if(w.Tick-last>=3000){
            last=w.Tick;log($"QA_WANDERING_SOURCE checked tick={w.Tick} candidateSquads={w.Squads.All.Count(s=>ConfirmedTemplates.Contains(s.TemplateId))} noAcceptedLiveOffer");
        }
    }
}
