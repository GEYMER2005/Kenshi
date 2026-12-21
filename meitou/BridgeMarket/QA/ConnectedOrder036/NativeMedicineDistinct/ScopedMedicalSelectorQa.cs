using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.FirstAid;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

internal static class ScopedMedicalSelectorQa
{
    static CharacterCold? tracked;
    const string Tag="leb-native-medical-qa", Token="baseline";
    const BindingFlags Flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    internal static void Track(CharacterCold cold)=>tracked=cold;
    internal static void Clear()=>tracked=null;
    static bool IsOwn(CharacterCold cold)=>ReferenceEquals(cold,tracked)&&!cold.IsPlayer;
    static bool Protected(ItemInstance i)=>i.TagOf(Tag)==Token;
    static bool Match(ItemInstance x,int f)=>x.Type==FcsRecordType.Item&&x.ItemFunction==f&&!Protected(x);
    static bool Holds(IEnumerable<ItemInstance>? values,int f)=>values?.Any(x=>Match(x,f))==true;
    static ItemInstance? Fewest(IEnumerable<ItemInstance>? values,int f)=>
       values?.Where(x=>Match(x,f)&&x.Quantity>0&&x.Charges>0&&x.Charges<99999).OrderBy(x=>x.Charges).FirstOrDefault();
    static FieldInfo? cacheField;
    static PropertyInfo? cacheProperty;
    internal static bool Install(ModContext c)
    {
       var target=typeof(FirstAidSystem);
       var own=target.GetMethod("OwnKit",Flags,null,[typeof(CharacterCold),typeof(int)],null);
       var has=target.GetMethod("HoldsKit",Flags,null,[typeof(CharacterCold),typeof(int)],null);
       var splint=target.GetMethod("SplintKit",Flags,null,[typeof(CharacterCold)],null);
       var cached=target.GetMethod("KitOf",Flags,null,[typeof(CharacterCold),typeof(int)],null);
       var f=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
       cacheField=typeof(CharacterCold).GetField("TreatKit",f);cacheProperty=typeof(CharacterCold).GetProperty("TreatKit",f);
       var pair=typeof(ValueTuple<ItemInstance,Inventory>?);
       if(own?.ReturnType!=pair||has?.ReturnType!=typeof(bool)||splint?.ReturnType!=typeof(ItemInstance)||
          cached?.ReturnType!=pair||(cacheField?.FieldType??cacheProperty?.PropertyType)!=pair||
          cacheField is null&&cacheProperty?.SetMethod is null){
          c.LogError("MED_QA_END pass=False exact selectors or cached kit unavailable");return false;
       }
       HarmonyMethod H(string method)=>new(typeof(ScopedMedicalSelectorQa).GetMethod(method,Flags)!);
       c.Harmony.Patch(own,prefix:H(nameof(Own)));
       c.Harmony.Patch(has,prefix:H(nameof(Has)));
       c.Harmony.Patch(splint,prefix:H(nameof(Splint)));
       c.Harmony.Patch(cached,prefix:H(nameof(Cache)));
       return true;
    }
    static bool Own(CharacterCold __0,int __1,ref (ItemInstance,Inventory)? __result)
    {
       if(!IsOwn(__0))return true;
       var bag=__0.Inventory;
       var use=Fewest(bag?.Items,__1)??Fewest(bag?.Backpack?.Contents?.Items,__1);
       __result=use is not null&&bag is not null?(use,bag):null;return false;
    }
    static bool Has(CharacterCold __0,int __1,ref bool __result)
    {
       if(!IsOwn(__0))return true;
       var bag=__0.Inventory;
       __result=Holds(bag?.Items,__1)||Holds(bag?.Backpack?.Contents?.Items,__1);
       return false;
    }
    static bool Splint(CharacterCold __0,ref ItemInstance? __result)
    {
       if(!IsOwn(__0))return true;
       var bag=__0.Inventory;
       const int f=ItemInfo.SplintKitFunction;
       __result=Holds(bag?.Items,f)?Fewest(bag?.Items,f):Fewest(bag?.Backpack?.Contents?.Items,f);
       return false;
    }
    internal static bool HasExactCache(CharacterCold cold,ItemInstance expected)=>
       (cacheField?.GetValue(cold)??cacheProperty?.GetValue(cold)) is ValueTuple<ItemInstance,Inventory> x&&ReferenceEquals(x.Item1,expected);
    static void Cache(CharacterCold __0)
    {
       if(!IsOwn(__0))return;
       if((cacheField?.GetValue(__0)??cacheProperty?.GetValue(__0)) is not ValueTuple<ItemInstance,Inventory> entry||!Protected(entry.Item1))return;
       if(cacheField is not null)cacheField.SetValue(__0,null);else cacheProperty!.SetValue(__0,null);
    }
}
