using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Opt-in production candidate. Existing solo shops only; no fixture creation,
/// timer override, blanket Refill patch or assumed merchant replacement.
internal static class ManagedPeriodicRestockRuntime
{
    internal const string ConfigName="connected-order-periodic-restock.json";
    sealed record Licence(string Counter,string OwnerFaction,ulong NativeSeller);
    sealed record Config(int Schema,string SaveFolder,Licence[] Businesses);
    sealed record Runtime(string ExactSave,IReadOnlyDictionary<string,Licence> Shops,Action<string> Log);
    static Runtime? policy;
    static LivingEconomyBridge.Qa.E360SellerQaBinder? qa;
    static Action<string>? qaLog;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<World,HashSet<string>> Announced=new();

    internal static void Register(ModContext context,string path)
    {
       try {
         if(new FileInfo(path).Length is <=0 or >24000)throw new InvalidDataException("length");
         using var json=JsonDocument.Parse(File.ReadAllBytes(path),new JsonDocumentOptions{MaxDepth=5});
         static bool Unique(JsonElement e)=>e.ValueKind switch
         {
           JsonValueKind.Object=>e.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).All(x=>x.Count()==1&&Unique(x.First().Value)),
           JsonValueKind.Array=>e.EnumerateArray().All(Unique), _=>true
         };
         if(json.RootElement.ValueKind!=JsonValueKind.Object||!Unique(json.RootElement))
            throw new InvalidDataException("duplicate or malformed configuration");
         var cfg=json.RootElement.Deserialize<Config>(new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true});
         if(cfg is not {Schema:1,Businesses.Length:>=1 and <=32}||
            RetailScope.Normalize(cfg.SaveFolder) is not {} save||
            cfg.Businesses.Any(x=>x is null||!Key(x.Counter)||!Key(x.OwnerFaction)||x.NativeSeller==0)||
            cfg.Businesses.Select(x=>x.Counter).Distinct(StringComparer.Ordinal).Count()!=cfg.Businesses.Length||
            cfg.Businesses.Select(x=>x.NativeSeller).Distinct().Count()!=cfg.Businesses.Length)
             throw new InvalidDataException("exact native shop licences unavailable");
         const BindingFlags all=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
         var types=typeof(TradeSystem).Assembly.GetTypes().Where(t=>t.Name=="DailyRestock").Take(2).ToArray();
         var due=types.Length==1?types[0].GetMethod("Due",all,null,[typeof(World),typeof(Shop)],null):null;
         var prefix=typeof(ManagedPeriodicRestockRuntime).GetMethod(nameof(BeforeDue),BindingFlags.Static|BindingFlags.NonPublic);
         if(due?.ReturnType!=typeof(bool)||prefix is null)throw new InvalidDataException("native periodic API shape changed");
         if(policy is not null||qa is not null)throw new InvalidDataException("runtime already mounted");
         context.Harmony.Patch(due,prefix:new HarmonyMethod(prefix));
         policy=new(save,cfg.Businesses.ToDictionary(x=>x.Counter,StringComparer.Ordinal),context.Log);
         context.Log($"CONNECTED_PERIODIC registered existing exact scopes={cfg.Businesses.Length} noGenesisHook=True");
       }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
               ArgumentException or NotSupportedException or ReflectionTypeLoadException or HarmonyException){
          context.LogError("CONNECTED_PERIODIC disabled: "+e.GetType().Name);
       }
    }
    // No production caller. Only a separate QA harness may select this mode.
    // Shares the sole BeforeDue prefix; configured schema1 is mutually exclusive.
    internal static bool RegisterE360Qa(ModContext c,string exactSave,
        Func<World,CharacterId,CharacterCold,object,Meitou.Data.Save.SaveCharacter,bool> earlyHydration)
    {
       if(policy is not null||qa is not null||File.Exists(Path.Combine(c.Folder,ConfigName))||
          Environment.GetEnvironmentVariable("LEB_E360_EXISTING_DUE_QA")!="1"||
          LivingEconomyBridge.Qa.E360SellerQaBinder.Open(c,exactSave,earlyHydration) is not {} binder)return false;
       try{
           const BindingFlags all=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
           var types=typeof(TradeSystem).Assembly.GetTypes().Where(t=>t.Name=="DailyRestock").Take(2).ToArray();
           var due=types.Length==1?types[0].GetMethod("Due",all,null,[typeof(World),typeof(Shop)],null):null;
           var pre=typeof(ManagedPeriodicRestockRuntime).GetMethod(nameof(BeforeDue),BindingFlags.Static|BindingFlags.NonPublic);
           if(due?.ReturnType!=typeof(bool)||pre is null||Harmony.GetPatchInfo(due) is not null)return false;
           c.Harmony.Patch(due,prefix:new HarmonyMethod(pre));
           qaLog=c.Log;qa=binder;
           c.Log("CONNECTED_PERIODIC_QA mounted=True onlyE360A=True existingPrefix=True");
           return true;
       }catch(Exception e)when(e is ArgumentException or ReflectionTypeLoadException or HarmonyException){
           c.LogError("CONNECTED_PERIODIC_QA disabled="+e.GetType().Name);return false;
       }
    }
    static bool Key(string? x)=>x is {Length:>0 and <=200}&&x==x.Trim()&&!x.Any(char.IsControl);
    static bool BeforeDue(World __0,Shop __1,ref bool __result){
       if(qa is {} alternate){
          if(policy is not null||__1.Building!="46.16:5400-rebirth-INGAME"||
             __0.Settings.Server is not null||__0.Players.Seats.Count!=1||__0.PerPlayerVendorCats||
             __1.Fills<=0||__0.Tick<__1.NextRestockTick||(__0.DailyRestock&&__1.RestockWaits)||
             !alternate.Allows(__0,__1))return true;
          if(Announced.GetValue(__0,_=>new(StringComparer.Ordinal)).Add(__1.Building))
             qaLog?.Invoke("CONNECTED_PERIODIC_QA firstHold due=True coldHandPinned=True");
          __result=false;return false;
       }
       if(policy is not {} rules||__1.Building is not {} counter||!rules.Shops.TryGetValue(counter,out var licence)||
          __0.Settings.Server is not null||__0.Players.Seats.Count!=1||__0.PerPlayerVendorCats||
          !string.Equals(RetailScope.Normalize(__0.Start.SaveFolder),rules.ExactSave,
             OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
          __1.Fills<=0||__0.Tick<__1.NextRestockTick||(__0.DailyRestock&&__1.RestockWaits)||
          __0.SystemOf<PopulationSystem>() is not {} population)return true;
       var actor=__0.LastingIds.Find(new(licence.NativeSeller));
       if(actor.IsNone)return true;
       var exact=__0.Squads.All.Where(x=>ReferenceEquals(x.Shop,__1)).Take(2).ToArray();
       if(exact is not [var native]||native.Leader!=actor||native.HomeBuilding?.Key!=licence.Counter||
          population.Data.FactionId(native.Faction)!=licence.OwnerFaction)return true;
       if(Announced.GetValue(__0,_=>new(StringComparer.Ordinal)).Add(counter))
          rules.Log($"CONNECTED_PERIODIC firstHold counter={counter} stableSeller={licence.NativeSeller} due=True");
       __result=false;return false;
    }
}
