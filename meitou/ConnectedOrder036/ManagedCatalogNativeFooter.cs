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
  sealed record Session(World World,object NativeWindow,long Epoch);
  static long next;
  static Session? current;
  internal static long EpochFor(World world)=>Volatile.Read(ref current) is {} s&&ReferenceEquals(s.World,world)?s.Epoch:0;
  internal sealed record NativeMount(object SessionIdentity,object Window,Meitou.Simulation.Player.PlayerSeat Seat,long Epoch);
  // Only return a window already opened by the engine. WindowOf would
  // allocate native windows on demand, so the sampler never invokes it.
  internal static NativeMount? ReadNativeMount(World w,long epoch)
  {
    var s=Volatile.Read(ref current);
    if(epoch<=0||s is null||!ReferenceEquals(s.World,w)||s.Epoch!=epoch||
       w.Settings.Server is not null||w.Players.Seats.Count!=1||
       nativeOpen?.GetValue(s.NativeWindow) is not true||
       nativeSeat?.GetValue(s.NativeWindow) is not Meitou.Simulation.Player.PlayerSeat seat||
       seat.Id!=0||!ReferenceEquals(seat,w.Players.Seats[0])||!ReferenceEquals(s,Volatile.Read(ref current)))return null;
    return new(s,s.NativeWindow,seat,s.Epoch);
  }
  internal static bool IsCurrent(long epoch)=>epoch>0&&Volatile.Read(ref current)?.Epoch==epoch;
  static Func<WarehouseCatalogPublisher.Frame?>? read;
  static FieldInfo? actualTrader,player;
  static PropertyInfo? session,snapshot,nativeSeat,nativeOpen;
  static bool footer,badges,witness,quantityPilot;
  static (long Epoch,long Generation)? lastBadge;
  static Action<string>? log;
  static (CharacterId Seller,long Epoch,long Generation)? last;
  internal static bool Install(ModContext c,Func<WarehouseCatalogPublisher.Frame?> frame,bool showFooter,bool showBadges,bool witnessShelf,bool showQuantityPilot){
    const BindingFlags all=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows");
    var paint=ui?.GetMethod("AddTraderContent",all,null,[typeof(List<UiControl>)],null);
    actualTrader=ui?.GetField("ShownTrader",all);
    var opens=typeof(TradeSystem).GetMethods(all).Where(x=>x.Name=="Open"&&x.ReturnType==typeof(void)&&
        x.GetParameters() is [{ParameterType:var world},{ParameterType:var window},{ParameterType:var slot}]&&
        world==typeof(World)&&window.Name=="TradeWindow"&&slot==typeof(int)).Take(2).ToArray();
    if(opens is not [var open])return false;
    var windowType=open.GetParameters()[1].ParameterType;
    var close=windowType.GetMethod("Close",all,null,Type.EmptyTypes,null);
    nativeSeat=windowType.GetProperty("Seat",all);
    nativeOpen=windowType.GetProperty("Open",all);
    if(paint?.ReturnType!=typeof(void)||actualTrader?.FieldType!=typeof(CharacterId)||
       close?.ReturnType!=typeof(void)||nativeSeat?.PropertyType!=typeof(Meitou.Simulation.Player.PlayerSeat)||
       nativeOpen?.PropertyType!=typeof(bool)||read is not null)return false;
    if(showBadges||witnessShelf){
      player=ui?.GetFields(all).SingleOrDefault(x=>x.FieldType.Name=="PlayerInterface");
      session=player?.FieldType.GetProperty("Session",all);
      snapshot=session?.PropertyType.GetProperty("CurrentSnapshot",all);
      if(snapshot?.PropertyType!=typeof(WorldSnapshot))return false;
    }
    HarmonyMethod H(string n)=>new(typeof(ManagedCatalogNativeFooter).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic)!);
    c.Harmony.Patch(open,postfix:H(nameof(Opened)));
    c.Harmony.Patch(close,prefix:H(nameof(Closing)));
    c.Harmony.Patch(paint,prefix:H(nameof(BeforePaint)),postfix:H(nameof(Paint)));
    footer=showFooter;badges=showBadges;witness=witnessShelf;quantityPilot=showQuantityPilot;read=frame;log=c.Log;
    return true;
  }
  static void Opened(World __0,object __1){
    long epoch=Interlocked.Increment(ref next);
    if(witness)NativeShelfPurchaseReceipt.Paint(null);
    if(quantityPilot)NativeCombinedQuantityPilot.Clear();
    Volatile.Write(ref current,epoch>0&&__0.Settings.Server is null&&__0.Players.Seats.Count==1&&
       nativeOpen?.GetValue(__1) is true&&ReferenceEquals(nativeSeat?.GetValue(__1),__0.Players.Seats[0])?
       new Session(__0,__1,epoch):null);
  }
  static void Closing(object __instance){
    var p=Volatile.Read(ref current);
    if(p is not null&&ReferenceEquals(p.NativeWindow,__instance)){
       Interlocked.CompareExchange(ref current,null,p);
       if(witness)NativeShelfPurchaseReceipt.Paint(null);
       if(quantityPilot)NativeCombinedQuantityPilot.Clear();
    }
  }
  static WorldSnapshot? Snapshot(object ui)=>player?.GetValue(ui) is {} p&&session?.GetValue(p) is {} s?
    snapshot?.GetValue(s) as WorldSnapshot:null;
  static void BeforePaint(object __instance,out WorldSnapshot? __state)=>__state=badges||witness?Snapshot(__instance):null;
  static void Paint(object __instance,List<UiControl> __0,WorldSnapshot? __state){
    var s=Volatile.Read(ref current);
    var f=read?.Invoke();
    if(f is null||s is null||f.Epoch!=s.Epoch||
       actualTrader?.GetValue(__instance) is not CharacterId who||who!=f.Seller){
       if(witness)NativeShelfPurchaseReceipt.Paint(null);
       if(quantityPilot)NativeCombinedQuantityPilot.Clear();
       return;
    }
    // Meitou 0.36 publishes completed world tick T as UI snapshot T+1.
    // Accept that exact transition only, never a generic age allowance.
    if((badges||witness)&&__state is {} captured&&captured.Tick>0&&captured.Tick-1==f.MeasuredTick&&
       ReferenceEquals(captured,Snapshot(__instance))&&captured.Trade is {} trade&&
       trade.Trader==f.Seller&&trade.Customer==f.Buyer&&ReferenceEquals(s,Volatile.Read(ref current)))
    {
       if(witness)NativeShelfPurchaseReceipt.Publish(__0,trade,f,s.World,s.Epoch,captured.Tick);
       if(badges)PaintBadges(__0,trade,f,s,captured.Tick);
       if(quantityPilot&&player?.GetValue(__instance) is {} uiPlayer)
          NativeCombinedQuantityPilot.Render(uiPlayer,s.World,s.Epoch,captured,__0);
    }else if(witness)NativeShelfPurchaseReceipt.Paint(null);
    if(!footer||f.Rows.Count==0)return;
    const string name="leb-catalog-native-readonly-footer";
    if(__0.Any(c=>c.Name==name))return;
    var arrange=__0.FirstOrDefault(c=>c.Enabled&&c.Name=="ArrangeButton");
    var scroll=__0.Where(c=>c.Name.Contains("backpack_content",StringComparison.Ordinal)&&c.Name.Contains("@VScroll#",StringComparison.Ordinal))
                   .OrderByDescending(c=>c.Bounds.X).FirstOrDefault();
    if(arrange is null||scroll is null)return;
    var b=arrange.Bounds;
    var blockers=__0.Where(c=>c.Enabled&&(c.Properties.ContainsKey("TradeItem")||
       c.Name=="leb-passive-quantity-3-plus-2"||c.Name.Contains("Button",StringComparison.OrdinalIgnoreCase)||c.Name.Contains("Edit",StringComparison.OrdinalIgnoreCase)||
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
    if(!chosen||!ReferenceEquals(s,Volatile.Read(ref current)))return;
    var row=f.Rows[0];var label=row.Name;
    var names=new StringInfo(label);
    if(names.LengthInTextElements>22)label=names.SubstringByTextElements(0,21)+"…";
    string more=f.Rows.Count>1?$" (+{f.Rows.Count-1})":"";
    __0.Add(new(name,"TextBox",new(x,y,width,height),$"{label}: {row.Units}{more}","","",true,
          new Dictionary<string,string>{{"TextAlign","Center"},{"FontName","Kenshi_StandardFont_Medium"}},
          new Vector4(.10f,.17f,.20f,.9f),TextColour:new(.72f,1f,.9f,1f),Pickable:false));
    var footerWitness=(f.Seller,f.Epoch,f.Generation);
    if(last!=footerWitness){last=footerWitness;log?.Invoke($"CONNECTED_CATALOG_NATIVE displayed=True rows={f.Rows.Count} firstPhysical={row.Units} readOnly=True");}
  }
  static void PaintBadges(List<UiControl> controls,TradeView trade,WarehouseCatalogPublisher.Frame frame,Session exact,long uiTick){
    if(frame.Merged is not {Count:>0} rows||trade.Stock.Count>2048)return;
    foreach(var item in rows){
      var expected=item.NativeRow;
      var native=trade.Stock.Where(x=>x.Index==expected.Index).Take(2).ToArray();
      if(native is not [var live]||live.Token!=expected.Token||live!=expected)continue;
      string token=expected.Index.ToString(CultureInfo.InvariantCulture);
      string cellName="trade-item-"+token;
      var cells=controls.Where(c=>c.Enabled&&c.Name==cellName&&
          c.Properties.TryGetValue("TradeItem",out var text)&&text==token).Take(2).ToArray();
      if(cells is not [var cell]||cell.Bounds.Width<=0||cell.Bounds.Height<=0||
         !ReferenceEquals(exact,Volatile.Read(ref current)))continue;
      string name=cellName+"-leb-stock-readonly";
      if(controls.Any(x=>x.Name==name))continue;
      controls.Add(new(name,"TextBox",cell.Bounds,$"{item.Shelf}+{item.Depot}={item.Shelf+item.Depot}","","",true,
          new Dictionary<string,string>{{"TextAlign","Left Top"},{"FontName","Kenshi_StandardFont_Medium"}},Vector4.Zero,
          TextColour:new(.5f,1f,.87f,1f),Pickable:false,TextScale:cell.TextScale,Clip:cell.Clip));
      var key=(frame.Epoch,frame.Generation);
      if(lastBadge!=key){lastBadge=key;log?.Invoke($"CONNECTED_MERGED_NATIVE epoch={frame.Epoch} tick={frame.MeasuredTick} uiTick={uiTick} seller={frame.Seller} row={expected.Index} shelf={item.Shelf} depot={item.Depot} readOnly=True");}
    }
  }
}
