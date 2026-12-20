using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;using Meitou.Simulation.Items;using Meitou.Simulation.Movement;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only intercepts the real native cell for the separately verified active pilot scope.
internal static class NativeMergedQuantityTap
{
    internal sealed record Offer(CharacterId Seller,long Epoch,int Row,HeldItemView Picker);
    static readonly object Gate=new();
    static Offer? armed;
    static int amount;
    static bool opened,observed;
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static FieldInfo? actualTrader,inventoryPlayer;
    static PropertyInfo? quantityPanel;
    static MethodInfo? ask;
    static Action<string>? log;
    internal static bool Install(ModContext c)
    {
       var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows");
       var inventory=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.InventoryWindows");
       var paint=ui?.GetMethod("AddTraderContent",Flags,null,[typeof(List<UiControl>)],null);
       var lift=inventory?.GetMethod("LiftAt",Flags,null,[typeof(string),typeof(UiControl),typeof(Vector2)],null);
       var player=ui?.GetFields(Flags).SingleOrDefault(x=>x.FieldType.Name=="PlayerInterface")?.FieldType;
       actualTrader=ui?.GetField("ShownTrader",Flags);
       inventoryPlayer=inventory?.GetFields(Flags).SingleOrDefault(x=>x.FieldType==player);
       quantityPanel=player?.GetProperty("StackSplitDialog",Flags);
       ask=quantityPanel?.PropertyType.GetMethod("Ask",Flags,null,[typeof(HeldItemView),typeof(Action<int>)],null);
       if(paint?.ReturnType!=typeof(void)||lift?.ReturnType!=typeof(bool)||actualTrader?.FieldType!=typeof(CharacterId)||
          inventoryPlayer is null||quantityPanel is null||ask?.ReturnType!=typeof(void)){
           c.LogError("COMBINED_END pass=False native quantity interface signature");return false;
       }
       log=c.Log;
       HarmonyMethod H(string method)=>new(typeof(NativeMergedQuantityTap).GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic)!);
       c.Harmony.Patch(lift,prefix:H(nameof(Picked)));
       c.Harmony.Patch(paint,postfix:H(nameof(Paint)));
       return true;
    }
    internal static void Arm(Offer offer){lock(Gate){
       if(armed==offer)return;armed=null;amount=0;opened=false;observed=false;
       if(offer.Epoch==NativeConsentTap.Epoch&&offer.Picker.Quantity==5)armed=offer;
    }}
    internal static int Approved(Offer identity){lock(Gate){
       return identity==armed&&identity.Epoch==NativeConsentTap.Epoch?amount:0;
    }}
    internal static void Clear(){lock(Gate){armed=null;amount=0;opened=false;observed=false;}}
    static bool IsRow(UiControl c,int row)=>c.Enabled&&c.Properties.TryGetValue("TradeItem",out var code)&&
         int.TryParse(code,NumberStyles.None,CultureInfo.InvariantCulture,out int index)&&row==index;
    static bool Picked(object __instance,string __0,UiControl __1,ref bool __result){
       lock(Gate){
          if(__0!="trader"||armed is not {} a||a.Epoch!=NativeConsentTap.Epoch||!IsRow(__1,a.Row))return true;
          if(!opened&&inventoryPlayer?.GetValue(__instance) is {} player&&quantityPanel?.GetValue(player) is {} panel){
             opened=true;
             Action<int> selection=i=>{lock(Gate){if(armed==a&&a.Epoch==NativeConsentTap.Epoch){amount=i;log?.Invoke($"COMBINED_NATIVE_QUANTITY selected={i}");}}};
             try{ask!.Invoke(panel,[a.Picker,selection]);log?.Invoke("COMBINED_NATIVE_CELL pickedActualNativeTradeItem=True");}
             catch(TargetInvocationException ex){Clear();log?.Invoke("COMBINED_END pass=False actual picker "+ex.GetBaseException().GetType().Name);}
          }
          __result=true;return false;
       }
    }
    static void Paint(object __instance,List<UiControl> __0){
       lock(Gate){
          if(armed is not {} a||a.Epoch!=NativeConsentTap.Epoch||actualTrader?.GetValue(__instance) is not CharacterId id||id!=a.Seller)return;
          var cell=__0.FirstOrDefault(c=>IsRow(c,a.Row));var btn=__0.FirstOrDefault(c=>c.Name=="ArrangeButton");
          if(cell is null||btn is null)return;
          var name=cell.Name+"-bridge-stock-breakdown-qa";
          if(!__0.Any(c=>c.Name==name))__0.Add(new(name,"TextBox",cell.Bounds,"3+2=5","","",true,
               new Dictionary<string,string>{{"TextAlign","Left Top"},{"FontName","Kenshi_StandardFont_Medium"}},Vector4.Zero,
               TextColour:new(.5f,1f,.87f,1f),Pickable:false,TextScale:cell.TextScale,Clip:cell.Clip));
          if(!observed){
             observed=true;
             log?.Invoke($"COMBINED_NATIVE_ROW cx={(int)Math.Round(cell.Bounds.X+cell.Bounds.Width/2)} cy={(int)Math.Round(cell.Bounds.Y+cell.Bounds.Height/2)} anchorX={(int)Math.Round(btn.Bounds.X+btn.Bounds.Width/2)} anchorY={(int)Math.Round(btn.Bounds.Y+btn.Bounds.Height/2)} nativeCellUntouched=True");
          }
       }
    }
}
