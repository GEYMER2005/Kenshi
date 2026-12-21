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
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Explicit opt-in presentation test. Its private button is not a native stock
/// control and never emits a game command, opens checkout, or persists an order.
internal static class NativeCombinedQuantityPilot
{
    sealed record Basis(World World,long Epoch,CharacterId Buyer,CharacterId Seller,ulong BuyerStable,
        ulong SellerStable,string Business,string Counter,string Owner,string Depot,TradeItemView Row,
        string Variant,long BuyerCats,long SellerCats);
    sealed record Frame(Basis Proof,long MeasuredTick);
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const string Marker="LebPassiveQuantityIntent";
    const string Name="leb-passive-quantity-3-plus-2";
    static readonly PassiveQuantityIntent<Basis> state=new();
    static Frame? current;
    static FieldInfo? player;
    static PropertyInfo? picker,front;
    static FieldInfo? modal;
    static MethodInfo? ask;
    static Action<string>? log;

    internal static bool Install(ModContext c)
    {
       var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.InventoryWindows");
       var lift=ui?.GetMethod("LiftAt",Any,null,[typeof(string),typeof(UiControl),typeof(Vector2)],null);
       var players=ui?.GetFields(Any).Where(x=>x.FieldType.Name=="PlayerInterface").Take(2).ToArray();
       if(players is not [var owner]||lift?.ReturnType!=typeof(bool)||log is not null)return false;
       player=owner;var p=owner.FieldType;
       picker=p.GetProperty("StackSplitDialog",Any);
       ask=picker?.PropertyType.GetMethod("Ask",Any,null,[typeof(HeldItemView),typeof(Action<int>)],null);
       front=p.GetProperty("Frontend",Any);
       modal=front?.PropertyType.GetField("PendingConfirmation",Any);
       if(ask?.ReturnType!=typeof(void)||modal is null)return false;
       c.Harmony.Patch(lift,prefix:new HarmonyMethod(typeof(NativeCombinedQuantityPilot).GetMethod(nameof(Picked),BindingFlags.Static|BindingFlags.NonPublic)!));
       log=c.Log;
       return true;
    }

    internal static void Clear(){Volatile.Write(ref current,null);state.Clear();}

    /// Only the serial catalogue observer calls this after its exact physical
    /// stock sample. Read the actual native actor and scope from that world.
    internal static void Observe(World w,ManagedBusinessStock.Authority rights,WarehouseCatalogPublisher.Frame? frame)
    {
       if(log is null||frame is not {Merged:{},ShelfWitness:{}} f||f.MeasuredTick!=w.Tick||
          rights.WarehouseSites.Count!=1||w.Settings.Server is not null||w.Players.Seats.Count!=1||
          w.PerPlayerVendorCats||w.Players.Seats[0].Held is not null||ManagedCatalogNativeFooter.EpochFor(w)!=f.Epoch||
          w.SystemOf<TradeSystem>()?.PublishTrade() is not {Held:null} view||view.Customer!=f.Buyer||view.Trader!=f.Seller||
          !w.Characters.TryResolveNext(f.Buyer,out int bi)||!w.Characters.TryResolveNext(f.Seller,out int si)||
          w.Characters.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}} buyer||
          w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} seller||
          buyer.LastingId.Value==0||seller.LastingId.Value==0||view.PlayerMoney<0||view.ShopMoney<0)
       {Clear();return;}
       // Strict pilot: one unambiguous exact FAMILY, real native stack 3, physical depot 2.
       var candidates=f.ShelfWitness.Where(x=>x.Shelf==3&&x.Depot==2&&x.NativeRow.Quantity==3&&
          f.Merged.Count(y=>y.Shelf==3&&y.Depot==2&&y.NativeRow==x.NativeRow)==1).Take(2).ToArray();
       if(candidates is not [var row]){Clear();return;}
       var basis=new Basis(w,f.Epoch,f.Buyer,f.Seller,buyer.LastingId.Value,seller.LastingId.Value,
           rights.Business,rights.CounterKey,rights.OwnerRecord,rights.WarehouseSites[0],row.NativeRow,row.Variant,view.PlayerMoney,view.ShopMoney);
       int answer=state.Observe(basis,w.Tick);
       Volatile.Write(ref current,new(basis,w.Tick));
       if(answer==5&&ManagedCatalogNativeFooter.EpochFor(w)==basis.Epoch)log?.Invoke($"CONNECTED_COMBINED_QUANTITY selected=5 epoch={basis.Epoch} row={basis.Row.Index} physicalShelf=3 physicalDepot=2 noBuy=True noWarehouseModal=True buyerCats={basis.BuyerCats} sellerCats={basis.SellerCats}");
    }

    static bool Picked(object __instance,string __0,UiControl __1,ref bool __result)
    {
       if(__0!="trader"||__1.Name!=Name||!__1.Properties.TryGetValue(Marker,out var marker))return true;
       // Even a stale private marker can never become an ordinary native lift.
       if(__1.Enabled&&Guid.TryParseExact(marker,"N",out var nonce))state.Pick(nonce);
       __result=true;return false;
    }

    internal static void Render(object uiPlayer,World world,long epoch,WorldSnapshot captured,List<UiControl> controls)
    {
       if(log is null||Volatile.Read(ref current) is not {} packet||captured.Tick<=0||
          captured.Tick-1!=packet.MeasuredTick||!ReferenceEquals(world,packet.Proof.World)||epoch!=packet.Proof.Epoch||
          !ManagedCatalogNativeFooter.IsCurrent(epoch)||captured.Trade is not {Held:null} view)return;
       var b=packet.Proof;
       if(view.Customer!=b.Buyer||view.Trader!=b.Seller||view.PlayerMoney!=b.BuyerCats||view.ShopMoney!=b.SellerCats||
          view.Stock.Where(x=>x.Index==b.Row.Index).Take(2).ToArray() is not [var row]||row.Token!=b.Row.Token||row!=b.Row)return;
       string token=b.Row.Index.ToString(CultureInfo.InvariantCulture);
       if(controls.Where(c=>c.Enabled&&c.Name=="trade-item-"+token&&
          c.Properties.TryGetValue("TradeItem",out var text)&&text==token).Take(2).Count()!=1)return;
       try{
          if(front?.GetValue(uiPlayer) is not {} frontend||modal?.GetValue(frontend) is not null)return;
          if(state.TakeOpen(b) is {} pending){
             if(picker?.GetValue(uiPlayer) is not {} panel){state.Clear();return;}
             var display=new HeldItemView(row.Record,row.Name,row.Material,default,"",5,row.Width,row.Height,row.Charge,ItemOwner.Stock,-1){Rotated=row.Rotated};
             Action<int> finish=n=>{if(ManagedCatalogNativeFooter.IsCurrent(epoch))state.Reply(pending,n);};
             ask!.Invoke(panel,[display,finish]);
             log?.Invoke($"CONNECTED_COMBINED_QUANTITY picker=True epoch={epoch} row={b.Row.Index} maximum=5 noBuy=True");
             return;
          }
          if(state.Visible(b) is not {} offer||controls.Any(x=>x.Name==Name))return;
          static bool Good(UiRect r)=>float.IsFinite(r.X)&&float.IsFinite(r.Y)&&
            float.IsFinite(r.Width)&&float.IsFinite(r.Height)&&float.IsFinite(r.X+r.Width)&&
            float.IsFinite(r.Y+r.Height)&&r.Width>0&&r.Height>0;
          static UiRect Intersect(UiRect a,UiRect b){
             float x=MathF.Max(a.X,b.X),y=MathF.Max(a.Y,b.Y);
             return new(x,y,MathF.Min(a.X+a.Width,b.X+b.Width)-x,MathF.Min(a.Y+a.Height,b.Y+b.Height)-y);
          }
          static bool Contains(UiRect a,UiRect b)=>Good(a)&&Good(b)&&b.X>=a.X&&b.Y>=a.Y&&
               b.X+b.Width<=a.X+a.Width&&b.Y+b.Height<=a.Y+a.Height;
          UiControl? Unique(string name)=>controls.Where(c=>c.Enabled&&c.Name==name).Take(2).ToArray()
              is [var match]?match:null;
          if(Unique("Content") is not {} content||Unique("Root") is not {} root||
             Unique("Root@part#0") is not {} backdrop||Unique("Root@Client#1") is not {} client||
             Unique("ArrangeButton") is not {} arrange||Unique("scrollview_backpack_content") is not {} scroll||
             Unique("scrollview_backpack_content@VScroll#1") is not {} bar||
             !Contains(root.Bounds,content.Bounds)||!Contains(backdrop.Bounds,content.Bounds)||
             !Contains(client.Bounds,content.Bounds)||!Contains(content.Bounds,arrange.Bounds)||
             !Contains(content.Bounds,scroll.Bounds)||!Contains(scroll.Bounds,bar.Bounds))return;
          var clip=content.Clip is {} inner?Intersect(content.Bounds,inner):content.Bounds;
          if(client.Clip is {} clientClip)clip=Intersect(clip,clientClip);
          if(root.Clip is {} rootClip)clip=Intersect(clip,rootClip);
          if(!Good(clip))return;
          // The native grid is a pickable scrolling canvas; test only its
          // visible hit box, never the unbounded backing canvas.
          var a=arrange.Bounds;var v=scroll.Bounds;
          float x=MathF.Max(a.X+a.Width+8,clip.X+4),y=MathF.Max(a.Y+2,v.Y+v.Height+4);
          float width=MathF.Min(100,MathF.Min(bar.Bounds.X-4,clip.X+clip.Width-4)-x);
          float height=MathF.Min(24,a.Y+a.Height-2-y);
          var slot=new UiRect(x,y,width,height);
          if(width<60||height<16||!Contains(clip,slot))return;
          foreach(var c in controls){
             if(!c.Enabled||ReferenceEquals(c,root)||ReferenceEquals(c,backdrop))continue;
             if(c.Pickable!=true&&!c.Properties.ContainsKey("TradeItem")&&
                !c.Name.Contains("@VScroll#",StringComparison.Ordinal)&&
                c.Name!="leb-catalog-native-readonly-footer")continue;
             var hit=c.Clip is {} cClip?Intersect(c.Bounds,cClip):c.Bounds;
             if(Good(hit)&&Good(Intersect(hit,slot)))return;
          }
          controls.Add(new(Name,arrange.Skin,slot,"Quantity test","","",true,
            new Dictionary<string,string>{{Marker,offer.Nonce.ToString("N")},{"TextAlign","Center"},
                {"NeedMouse","true"},{"FontName","Kenshi_StandardFont_Medium"}},new(.10f,.17f,.20f,.9f),
            TextColour:new(.72f,1f,.9f,1f),Pickable:true,Clip:clip));
       }catch(Exception e) when(e is TargetInvocationException or InvalidOperationException or ArgumentException)
       {Clear();}
    }
}
