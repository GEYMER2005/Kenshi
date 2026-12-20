using System;
using System.Collections.Generic;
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

/// Single-order QA bridge. Input only, no stock, payment or movement hooks.
internal static class NativeConsentTap
{
    internal sealed record Row(CharacterId Seller,WarehouseConsentBridge.Session Session,Guid Token,string Text);
    internal sealed record Reply(Row Context,Guid Nonce,bool Yes);
    static readonly object gate=new();
    static long epoch;
    static Row? row;
    static Guid pick;
    static WarehouseConsentBridge.Dialog? dialog;
    static Reply? reply;
    static bool initialModal,laidOut;
    static object? owned;
    static FieldInfo? shown,player,frontField,pendingField;
    static PropertyInfo? frontProp,pendingProp;
    static MethodInfo? confirm;
    static Action<string>? log;
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const string Code="LebDirectWarehouseQa";
    internal static long Epoch=>Interlocked.Read(ref epoch);
    static void Opened(){lock(gate){Interlocked.Increment(ref epoch);ClearInner();}}
    static void Closed(){lock(gate){Interlocked.Increment(ref epoch);ClearInner();}}
    static void ClearInner(){row=null;pick=Guid.Empty;dialog=null;reply=null;initialModal=false;laidOut=false;owned=null;}
    internal static void Clear(){lock(gate){ClearInner();}}
    internal static bool Install(ModContext c)
    {
       var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows");
       var inventory=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.InventoryWindows");
       var render=ui?.GetMethod("AddTraderContent",Any,null,[typeof(List<UiControl>)],null);
       var lift=inventory?.GetMethod("LiftAt",Any,null,[typeof(string),typeof(UiControl),typeof(Vector2)],null);
       shown=ui?.GetField("ShownTrader",Any);
       player=ui?.GetFields(Any).SingleOrDefault(x=>x.FieldType.Name=="PlayerInterface");
       var p=player?.FieldType;
       confirm=p?.GetMethod("Confirm",Any,null,[typeof(string),typeof(string),typeof(Action),typeof(string),typeof(ValueTuple<string,Action>?),typeof(string),typeof(bool)],null);
       frontField=p?.GetField("Frontend",Any);frontProp=p?.GetProperty("Frontend",Any);
       var f=frontField?.FieldType??frontProp?.PropertyType;
       pendingField=f?.GetField("PendingConfirmation",Any);pendingProp=f?.GetProperty("PendingConfirmation",Any);
       var open=typeof(TradeSystem).GetMethods(Any).SingleOrDefault(x=>x.Name=="Open"&&x.ReturnType==typeof(void)&&
           x.GetParameters() is [{ParameterType:var world},{ParameterType:var window},{ParameterType:var slot}]&&
           world==typeof(World)&&window.Name=="TradeWindow"&&slot==typeof(int));
       var close=open?.GetParameters()[1].ParameterType.GetMethod("Close",Any,null,Type.EmptyTypes,null);
       if(render?.ReturnType!=typeof(void)||lift?.ReturnType!=typeof(bool)||shown?.FieldType!=typeof(CharacterId)||
          confirm?.ReturnType!=typeof(void)||pendingField is null&&pendingProp is null||open is null||close?.ReturnType!=typeof(void)){
           c.LogError("DIRECT_UI_END pass=False native signature mismatch");return false;
       }
       log=c.Log;
       HarmonyMethod H(string method)=>new(typeof(NativeConsentTap).GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic)!);
       c.Harmony.Patch(open,postfix:H(nameof(Opened)));
       c.Harmony.Patch(close,postfix:H(nameof(Closed)));
       c.Harmony.Patch(render,postfix:H(nameof(Paint)));
       c.Harmony.Patch(lift,prefix:H(nameof(Picked)));
       return true;
    }
    internal static void Show(Row next){lock(gate){if(row==next)return;ClearInner();if(next.Session.WindowEpoch==Epoch)row=next;}}
    internal static bool TakePick(Row expected){lock(gate){if(row!=expected||pick!=expected.Token)return false;pick=Guid.Empty;return true;}}
    internal static void Ask(Row expected,WarehouseConsentBridge.Dialog issue){lock(gate){if(row==expected&&dialog is null)dialog=issue;}}
    internal static Reply? TakeReply(){lock(gate){var result=reply;reply=null;return result;}}
    static bool Picked(string __0,UiControl __1,ref bool __result){
       if(__0!="trader"||!__1.Properties.TryGetValue(Code,out var value))return true;
       lock(gate){
          if(row is {} a&&dialog is null&&value==a.Token.ToString("N")&&a.Session.WindowEpoch==Epoch){
              pick=a.Token;log?.Invoke("DIRECT_UI_PICK actualHit=True detachedRow=True");
          }
       }
       __result=true;return false;
    }
    static object? Pending(object front)=>pendingProp?.GetValue(front)??pendingField?.GetValue(front);
    static void Paint(object __instance,List<UiControl> __0)
    {
       try {
         lock(gate){
           if(row is not {} a||a.Session.WindowEpoch!=Epoch||shown?.GetValue(__instance) is not CharacterId id||id!=a.Seller||
              player?.GetValue(__instance) is not {} app|| (frontProp?.GetValue(app)??frontField?.GetValue(app)) is not {} front)return;
           if(dialog is {} d){
               if(initialModal){
                   if(owned is not null&&!ReferenceEquals(Pending(front),owned)&&reply is null){
                      reply=new(a,d.Nonce,false);owned=null;
                   }
                   return;
               }
               if(Pending(front) is not null)return;
               Action yes=()=>{lock(gate){if(row==a&&dialog==d&&a.Session.WindowEpoch==Epoch&&reply is null){reply=new(a,d.Nonce,true);owned=null;log?.Invoke("DIRECT_UI_CLICK_YES actualNativeCallback=True");}}};
               confirm!.Invoke(app,["Warehouse order",$"Order {d.Request.Units} units from warehouse for {d.Request.UnitPrice*d.Request.Units} cats? Pay on delivery.",yes,"Yes",null,"No",false]);
               owned=Pending(front);initialModal=owned is not null;
               if(initialModal)log?.Invoke("DIRECT_UI_MODAL actualNativeMessage=True");
               return;
           }
           var grid=__0.FirstOrDefault(c=>c.Name=="backpack_content")??__0.FirstOrDefault(c=>c.Name=="main")??
               __0.Where(c=>c.Skin.Contains("InventorySlot",StringComparison.Ordinal)).OrderByDescending(c=>c.Bounds.Width*c.Bounds.Height).FirstOrDefault();
           var anchor=__0.FirstOrDefault(c=>c.Name=="ArrangeButton");
           if(grid is null||anchor is null)return;
           var items=__0.Where(c=>c.Enabled&&c.Properties.ContainsKey("TradeItem")).ToArray();
           var g=grid.Bounds;float width=MathF.Min(104,g.Width/2),height=MathF.Min(30,g.Height/3);
           if(width<32||height<13)return;
           for(float y=g.Y+1;y+height<=g.Y+g.Height;y+=height)for(float x=g.X+1;x+width<=g.X+g.Width;x+=width){
             if(grid.Clip is {} clip&&(x<clip.X||y<clip.Y||x+width>clip.X+clip.Width||y+height>clip.Y+clip.Height))continue;
             if(items.Any(q=>q.Bounds.X+q.Bounds.Width>x&&q.Bounds.X<x+width&&q.Bounds.Y+q.Bounds.Height>y&&q.Bounds.Y<y+height))continue;
             var props=new Dictionary<string,string>{{Code,a.Token.ToString("N")},{"TextAlign","Center"},{"NeedMouse","true"},{"FontName","Kenshi_StandardFont_Medium"}};
             __0.Add(new("direct-warehouse-order-qa","TextBox",new(x,y,width,height),a.Text,"","",true,props,
               new Vector4(.10f,.17f,.20f,.85f),TextColour:new(.72f,1f,.9f,1f),Pickable:true,Clip:grid.Clip));
             if(!laidOut){
              laidOut=true;log?.Invoke($"DIRECT_UI_TARGET cx={(int)Math.Round(x+width/2)} cy={(int)Math.Round(y+height/2)} anchorX={(int)Math.Round(anchor.Bounds.X+anchor.Bounds.Width/2)} anchorY={(int)Math.Round(anchor.Bounds.Y+anchor.Bounds.Height/2)}");
             }
             return;
           }
         }
       }catch(Exception e)when(e is TargetInvocationException or InvalidOperationException or ArgumentException){
          Clear();log?.Invoke("DIRECT_UI_END pass=False native modal handler "+e.GetType().Name);
       }
    }
}
