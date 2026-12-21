using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Opt-in first-row preview only. A non-pickable control never creates or
/// intercepts native TradeItem tokens. The full catalog stays in the console.
internal static class ManagedCatalogNativeFooter
{
  static long current;
  internal static long Epoch=>Interlocked.Read(ref current);
  static Func<WarehouseCatalogPublisher.Frame?>? read;
  static FieldInfo? actualTrader;
  static Action<string>? log;
  static (CharacterId Seller,long Epoch,long Generation)? last;
  internal static bool Install(ModContext c,Func<WarehouseCatalogPublisher.Frame?> frame){
    const BindingFlags all=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows");
    var paint=ui?.GetMethod("AddTraderContent",all,null,[typeof(List<UiControl>)],null);
    actualTrader=ui?.GetField("ShownTrader",all);
    var open=typeof(TradeSystem).GetMethods(all).SingleOrDefault(x=>x.Name=="Open"&&x.ReturnType==typeof(void)&&
        x.GetParameters() is [{ParameterType:var world},{ParameterType:var window},{ParameterType:var slot}]&&
        world==typeof(World)&&window.Name=="TradeWindow"&&slot==typeof(int));
    var close=open?.GetParameters()[1].ParameterType.GetMethod("Close",all,null,Type.EmptyTypes,null);
    if(paint?.ReturnType!=typeof(void)||actualTrader?.FieldType!=typeof(CharacterId)||open is null||
       close?.ReturnType!=typeof(void)||read is not null)return false;
    HarmonyMethod H(string n)=>new(typeof(ManagedCatalogNativeFooter).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic)!);
    c.Harmony.Patch(open,postfix:H(nameof(Changed)));
    c.Harmony.Patch(close,postfix:H(nameof(Changed)));
    c.Harmony.Patch(paint,postfix:H(nameof(Paint)));
    read=frame;log=c.Log;
    return true;
  }
  static void Changed()=>Interlocked.Increment(ref current);
  static void Paint(object __instance,List<UiControl> __0){
    var f=read?.Invoke();
    if(f is not {Rows.Count:>0}||f.Epoch<=0||f.Epoch!=Epoch||
       actualTrader?.GetValue(__instance) is not CharacterId who||who!=f.Seller)return;
    const string name="leb-catalog-native-readonly-footer";
    if(__0.Any(c=>c.Name==name))return;
    var arrange=__0.FirstOrDefault(c=>c.Enabled&&c.Name=="ArrangeButton");
    var scroll=__0.Where(c=>c.Name.Contains("backpack_content",StringComparison.Ordinal)&&c.Name.Contains("@VScroll#",StringComparison.Ordinal))
                   .OrderByDescending(c=>c.Bounds.X).FirstOrDefault();
    if(arrange is null||scroll is null)return;
    var b=arrange.Bounds;
    var blockers=__0.Where(c=>c.Enabled&&(c.Properties.ContainsKey("TradeItem")||
       c.Name.Contains("Button",StringComparison.OrdinalIgnoreCase)||c.Name.Contains("Edit",StringComparison.OrdinalIgnoreCase)||
       c.Name.Contains("@VScroll#",StringComparison.OrdinalIgnoreCase))).ToArray();
    float width=MathF.Min(150,scroll.Bounds.X-b.X-8),height=20,x=0,y=0;
    bool chosen=false;
    bool Free(float l,float t)=>!blockers.Any(c=>c.Bounds.X+c.Bounds.Width>l&&c.Bounds.X<l+width&&
                                                 c.Bounds.Y+c.Bounds.Height>t&&c.Bounds.Y<t+height);
    if(width>=52){
      for(float yy=b.Y+2;yy>=MathF.Max(b.Y-126,scroll.Bounds.Y+3)&&!chosen;yy-=22)
        for(float xx=b.X+3;xx+width<scroll.Bounds.X-3&&!chosen;xx+=18)
          if(Free(xx,yy)){x=xx;y=yy;chosen=true;}
    }
    if(!chosen||f.Epoch!=Epoch)return;
    var row=f.Rows[0];var label=row.Name;
    var names=new StringInfo(label);
    if(names.LengthInTextElements>22)label=names.SubstringByTextElements(0,21)+"…";
    string more=f.Rows.Count>1?$" (+{f.Rows.Count-1})":"";
    __0.Add(new(name,"TextBox",new(x,y,width,height),$"{label}: {row.Units}{more}","","",true,
          new Dictionary<string,string>{{"TextAlign","Center"},{"FontName","Kenshi_StandardFont_Medium"}},
          new Vector4(.10f,.17f,.20f,.9f),TextColour:new(.72f,1f,.9f,1f),Pickable:false));
    var witness=(f.Seller,f.Epoch,f.Generation);
    if(last!=witness){last=witness;log?.Invoke($"CONNECTED_CATALOG_NATIVE displayed=True rows={f.Rows.Count} firstPhysical={row.Units} readOnly=True");}
  }
}
