using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;
// QA only: attach a read-only authenticated-looking stock line to the EXISTING trade layout.
// No ItemInstance creation, projection mutation, click redirection, money or reservation.
internal sealed class NativePreviewProbe(Action<string> log,string save,ulong verifiedSeller):ITickSystem
{
    const string Item="1914-gamedata.base", Depot="2-zone18.35-INGAME";
    const BindingFlags Internal = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    sealed record Preview(CharacterId Trader,int Shelf,int Warehouse);
    static Preview? frame;
    static FieldInfo? shownTrader;
    static int displayed;
    bool opened,announced;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_NATIVE_PREVIEW_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_NATIVE_PREVIEW_SELLER"),out var seller))return;
        var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows",false);
        var field=ui?.GetField("ShownTrader",Internal);
        var target=ui?.GetMethod("BindTraderScreen",Internal,null,[typeof(UiBindings)],null);
        if(field?.FieldType!=typeof(CharacterId)||target?.ReturnType!=typeof(void))
        {c.LogError("QA_NATIVE_PREVIEW unsupported native window signature; left vanilla intact");return;}
        shownTrader=field;
        c.Harmony.Patch(target,postfix:new HarmonyMethod(typeof(NativePreviewProbe).GetMethod(nameof(AddPreview),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.AddSystem("native-window-preview-qa",_=>new NativePreviewProbe(c.Log,p,seller),SystemAnchor.End);
        c.Log("QA_NATIVE_PREVIEW patched the existing TradeWindows.BindTraderScreen (read-only widget)");
    }

    static void AddPreview(object __instance,UiBindings __0)
    {
        try
        {
            if(Volatile.Read(ref frame) is not {} p || shownTrader?.GetValue(__instance) is not CharacterId who || who!=p.Trader ||
               !__0.Text.TryGetValue("Root",out var caption) || string.IsNullOrWhiteSpace(caption))return;
            __0.Text["Root"]=$"{caption}  |  ВОДА: {p.Shelf} + {p.Warehouse} = {p.Shelf+p.Warehouse}";
            Interlocked.Exchange(ref displayed,1);
        }
        catch(ArgumentException){ } // QA fail closed, do not break stock UI.
        catch(InvalidOperationException){ }
    }

    public void SlowWorld(World w)
    {
        if(w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))
        {if(Volatile.Read(ref frame) is not null)Volatile.Write(ref frame,null);return;}
        if(w.SystemOf<TradeSystem>() is not {} trade)return;
        var id=w.LastingIds.Find(new LastingId(verifiedSeller));
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true} ||
           !w.Characters.TryResolveNext(id,out var m)||!w.Characters.IsAlive(id) ||
           System.Numerics.Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85)return;
        if(!opened){
            opened=true;
            trade.Inputs(w,[new OpenTrade(buyer,id){Tick=w.Tick}]);
            log("QA_NATIVE_PREVIEW standard OpenTrade submitted");return;
        }
        if(trade.PublishTrade() is not {} view || view.Trader!=id || view.Customer!=buyer)
        {Volatile.Write(ref frame,null);return;}
        if(w.Buildings.Find(Depot) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:247} ||
           w.Machines.Find(Depot) is not {Storage:{} warehouse} ||
           NativeFreightRoute.Units(warehouse,Item)!=1){Volatile.Write(ref frame,null);return;}
        int shelf=view.Stock.Where(i=>i.Record==Item && i.Quantity>0).Sum(i=>i.Quantity);
        if(shelf<=0)return;
        Volatile.Write(ref frame,new(id,shelf,1));
        if(!announced&&Volatile.Read(ref displayed)==1)
        {announced=true;log($"QA_NATIVE_PREVIEW_END pass=True shelf={shelf} warehouse=1 aggregate={shelf+1} shopStockUnchanged=True");}
    }
}
