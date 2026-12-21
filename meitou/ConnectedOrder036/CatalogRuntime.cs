using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Opt-in read-only runtime integration. Its optional native footer does not make reservations,
/// generate stock or charge. Only the currently open licensed trade is published.
internal static class CatalogRuntime
{
    internal const string ConfigName="connected-order-catalog.json";
    sealed record Licence(string Business,string CounterKey,string OwnerRecord,string[] WarehouseSites,string[]? EscrowSites);
    sealed record Config(int Schema,string SaveFolder,bool AllowBasePrices,Licence[] Businesses,bool ShowReadOnlyNativeFooter=false,bool ShowReadOnlyNativeStockBadges=false,bool ObserveNativeShelfPurchases=false,bool ShowCombinedQuantityPilot=false,bool ShowShelfConfirmationBench=false);
    static bool Key(string? x)=>x is {Length:>0 and <=200}&&x==x.Trim()&&!x.Any(char.IsControl);
    static ManagedBusinessStock.Authority? Authorize(Licence r)
    {
        if(!Key(r.Business)||!Key(r.CounterKey)||!Key(r.OwnerRecord)||r.WarehouseSites is not {Length:>=1 and <=64}||
           r.EscrowSites is {Length:>64})return null;
        string[] e=r.EscrowSites??[];
        var all=r.WarehouseSites.Concat(e).ToArray();
        if(all.Any(x=>!Key(x))||all.Distinct(StringComparer.Ordinal).Count()!=all.Length||all.Contains(r.CounterKey,StringComparer.Ordinal))return null;
        return new(r.Business,r.CounterKey,r.OwnerRecord,r.WarehouseSites.ToArray(),e.ToArray());
    }
    internal static void Register(ModContext c,string path)
    {
        try {
            if(new FileInfo(path).Length is <=0 or >32768)throw new InvalidDataException("catalogue config length");
            using var json=JsonDocument.Parse(File.ReadAllBytes(path),new JsonDocumentOptions{MaxDepth=5});
            static bool Unique(JsonElement e)=>e.ValueKind switch
            {
                JsonValueKind.Object=>e.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).All(g=>g.Count()==1&&Unique(g.First().Value)),
                JsonValueKind.Array=>e.EnumerateArray().All(Unique), _=>true
            };
            if(json.RootElement.ValueKind!=JsonValueKind.Object||!Unique(json.RootElement))
                throw new InvalidDataException("catalogue config shape or duplicate key");
            var cfg=json.RootElement.Deserialize<Config>(new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
            if(cfg is not {Schema:1,AllowBasePrices:true,Businesses.Length:>=1 and <=32}||
               RetailScope.Normalize(cfg.SaveFolder) is not {} save)
                throw new InvalidDataException("invalid read-only catalogue authority");
            var scopes=cfg.Businesses.Select(r=>r is null?null:Authorize(r)).ToArray();
            if(scopes.Any(x=>x is null)||scopes.Select(x=>x!.CounterKey).Distinct(StringComparer.Ordinal).Count()!=scopes.Length||
               scopes.Select(x=>x!.Business).Distinct(StringComparer.Ordinal).Count()!=scopes.Length)
                throw new InvalidDataException("invalid or duplicate business catalogue scope");
            var exact=scopes.Select(x=>x!).ToArray();
            if(!CatalogScopeSet.Valid(exact))throw new InvalidDataException("physical site reused across catalogue licences");
            if(cfg.ShowShelfConfirmationBench&&!cfg.ShowCombinedQuantityPilot)
                throw new InvalidDataException("shelf confirmation bench requires combined quantity pilot");
            if(cfg.ShowCombinedQuantityPilot&&(!cfg.ShowReadOnlyNativeStockBadges||!NativeCombinedQuantityPilot.Install(c,cfg.ShowShelfConfirmationBench)))
                throw new InvalidDataException("combined quantity pilot requires verified native stock badges");
            bool nativeUi=cfg.ShowReadOnlyNativeFooter||cfg.ShowReadOnlyNativeStockBadges||cfg.ObserveNativeShelfPurchases;
            var byCounter=exact.ToDictionary(x=>x.CounterKey,StringComparer.Ordinal);
            var runtime=new Observer(save,byCounter,nativeUi,cfg.ShowReadOnlyNativeStockBadges,cfg.ObserveNativeShelfPurchases,cfg.ShowCombinedQuantityPilot);
            if(cfg.ObserveNativeShelfPurchases&&!NativeShelfPurchaseReceipt.Install(c,save,byCounter))
                throw new InvalidDataException("native shelf purchase observer API unsupported");
            if(nativeUi&&!ManagedCatalogNativeFooter.Install(c,runtime.Current,cfg.ShowReadOnlyNativeFooter,cfg.ShowReadOnlyNativeStockBadges,cfg.ObserveNativeShelfPurchases,cfg.ShowCombinedQuantityPilot))
                throw new InvalidDataException("native catalogue footer API unsupported");
            c.AddSystem("connected-warehouse-readonly",_=>runtime,SystemAnchor.End);
            c.AddConsoleCommand("connected-warehouse","connected-warehouse [page]",
                "Read the current licensed trade's physical warehouse catalogue at base Meitou prices; never orders anything.",
                context=>runtime.Read(context.Arguments));
            c.Log($"CONNECTED_WAREHOUSE registered read-only; businesses={scopes.Length}; no orders or debits.");
        }
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException or HarmonyException)
        {c.LogError("CONNECTED_WAREHOUSE disabled: "+e.GetType().Name);}
    }
    sealed class Observer(string save,IReadOnlyDictionary<string,ManagedBusinessStock.Authority> licences,bool nativeFooter,bool stockBadges,bool shelfWitness,bool quantityPilot):ITickSystem
    {
       readonly WarehouseCatalogPublisher catalogue=new(includeMerged:stockBadges,includeShelfWitness:shelfWitness||quantityPilot);
       WarehouseCatalogPublisher.Frame? published;
       CharacterId buyer,seller;
       string? counter;
       long epoch;
       internal WarehouseCatalogPublisher.Frame? Current()=>Volatile.Read(ref published);
       void Clear(){counter=null;catalogue.Invalidate();Volatile.Write(ref published,null);if(quantityPilot)NativeCombinedQuantityPilot.Clear();}
       public void SlowWorld(World w)
       {
           if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
              !string.Equals(RetailScope.Normalize(w.Start.SaveFolder),save,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
              w.SystemOf<TradeSystem>()?.PublishTrade() is not {} trade)
             {Clear();return;}
           var matches=w.Squads.All.Where(x=>x.Leader==trade.Trader&&x.Shop?.Building is not null).Take(2).ToArray();
           if(matches.Length!=1||matches[0].Shop?.Building is not {} key||!licences.TryGetValue(key,out var rights))
             {Clear();return;}
           if(counter!=key||buyer!=trade.Customer||seller!=trade.Trader)
           {Clear();counter=key;buyer=trade.Customer;seller=trade.Trader;epoch++;}
           long verifiedEpoch=nativeFooter?ManagedCatalogNativeFooter.EpochFor(w):epoch;
           if(verifiedEpoch<=0||matches[0].Shop is not {} actual||!CatalogScopeSet.NoKnownLiveAlias(w,actual,rights,licences.Values)){
               Clear();return;
           }
           var frame=catalogue.Sample(w,rights,verifiedEpoch,true);
           if(nativeFooter&&ManagedCatalogNativeFooter.EpochFor(w)!=verifiedEpoch){Clear();return;}
           if(quantityPilot)NativeCombinedQuantityPilot.Observe(w,rights,frame);
           Volatile.Write(ref published,frame);
       }
       internal string Read(IReadOnlyList<string> args)
       {
           int wanted=1;
           if(args.Count>1||args.Count==1&&(!int.TryParse(args[0],NumberStyles.None,CultureInfo.InvariantCulture,out wanted)||wanted<1))
               return "Usage: connected-warehouse [page]";
           if(Current() is not {} frame||nativeFooter&&!ManagedCatalogNativeFooter.IsCurrent(frame.Epoch))return "Open the licensed trader in the authorized save. Physical stock is not currently verified.";
           var page=WarehouseCatalogPublisher.GetPage(frame,wanted-1,8);
           if(page.Total==0)return "No verified warehouse-only offers in this trade.";
           return $"Warehouse · page {page.Index+1}/{page.Count} · base Meitou prices (external filters not applied)"
                +Environment.NewLine+string.Join(Environment.NewLine,page.Rows.Select(x=>$"{x.Name} [{x.Record}]: {x.Units}, {x.BaseUnit} cats/unit"));
       }
    }
}
