using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using LivingEconomyBridge.Meitou;
using LivingEconomyBridge.Trading;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;
// A single native-window acceptance fixture, never part of a candidate/production DLL.
internal sealed class NativeRemainderQa(Action<string> log,string save,ulong traderStable):ITickSystem,IModSaveData
{
    const string Item="1914-gamedata.base", Backup="1-zone18.35-INGAME", Warehouse="2-zone18.35-INGAME";
    const BindingFlags Internal = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    sealed record Ticket(CharacterId Trader,NativeRemainderPrompt Prompt);
    sealed record ClickArm(CharacterId Trader,int Row,HeldItemView View);
    static ClickArm? armed;
    static int pressed,location;
    static FieldInfo? shownTrader,playerField,frontendField,inventoryPlayerField;
    static PropertyInfo? frontendProp,pendingProp;
    static FieldInfo? pendingField;
    static MethodInfo? confirm,menuPause,askQuantity;
    static PropertyInfo? quantityPanel;
    static int requestedUnits;
    static Ticket? ticket;
    static Action<string>? trace;
    static int uiStage,answer;
    sealed record SavedLease(int Version,string Order,ulong Seller,ulong Buyer,int Units,long BuyerCats,long SellerCats,long BuyerGoods,long UnitPrice,string Shop,string Item);
    SavedLease? held;
    bool broken;
    public void Write(System.IO.Stream output) => System.Text.Json.JsonSerializer.Serialize(output,held);
    public void Read(System.IO.Stream input)
    {
        try
        {
            held=System.Text.Json.JsonSerializer.Deserialize<SavedLease>(input);
            broken=held is not null&&(held.Version!=2||held.UnitPrice<=0||held.Units!=2||held.Seller==0||held.Buyer==0||
                 !Guid.TryParse(held.Order,out _)||held.BuyerCats<0||held.SellerCats<0||held.BuyerGoods<3);
        }
        catch(System.Text.Json.JsonException){broken=true;}
    }
    bool FreeExact(long stock,int q)=>!broken&&held is null&&q==2&&stock>=q;
    int stage; ItemInstance? capacitySample;
    long startingMoney,startingOwned,shopMoney;
    NativeSplitAttempt? attempt;
    NativeRemainderPrompt? dialog;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
          false)return; ulong seller=0;
        var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows",false);
        var inventory=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.InventoryWindows",false);
        var lift=inventory?.GetMethod("LiftAt",Internal,null,[typeof(string),typeof(UiControl),typeof(System.Numerics.Vector2)],null);
        var target=ui?.GetMethod("AddTraderContent",Internal,null,[typeof(List<UiControl>)],null);
        shownTrader=ui?.GetField("ShownTrader",Internal);
        playerField=ui?.GetFields(Internal).SingleOrDefault(f=>f.FieldType.Name=="PlayerInterface");
        var player=playerField?.FieldType;
        inventoryPlayerField=inventory?.GetFields(Internal).SingleOrDefault(f=>f.FieldType==player);
        quantityPanel=player?.GetProperty("StackSplitDialog",Internal);
        askQuantity=quantityPanel?.PropertyType.GetMethod("Ask",Internal,null,[typeof(HeldItemView),typeof(Action<int>)],null);
        confirm=player?.GetMethod("Confirm",Internal,null,[typeof(string),typeof(string),typeof(Action),typeof(string),
            typeof(ValueTuple<string,Action>?),typeof(string),typeof(bool)],null);
        menuPause=player?.GetMethod("UpdateMenuPause",Internal,null,Type.EmptyTypes,null);
        frontendProp=player?.GetProperty("Frontend",Internal);
        frontendField=player?.GetField("Frontend",Internal);
        var frontend=frontendProp?.PropertyType??frontendField?.FieldType;
        pendingProp=frontend?.GetProperty("PendingConfirmation",Internal);
        pendingField=frontend?.GetField("PendingConfirmation",Internal);
        if(shownTrader?.FieldType!=typeof(CharacterId)||target?.ReturnType!=typeof(void)||confirm?.ReturnType!=typeof(void)||
           playerField is null||inventoryPlayerField is null||askQuantity?.ReturnType!=typeof(void)||lift?.ReturnType!=typeof(bool)||(pendingProp is null&&pendingField is null))
        {c.LogError($"QA_NATIVE_REMAINDER unsupported native modal signature: player={player!=null} confirm={confirm!=null} pending={pendingProp!=null||pendingField!=null}");return;}
        trace=c.Log;
        c.Harmony.Patch(target,postfix:new HarmonyMethod(typeof(NativeRemainderQa).GetMethod(nameof(NativeWindow),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.Harmony.Patch(lift!,prefix:new HarmonyMethod(typeof(NativeRemainderQa).GetMethod(nameof(InputRequest),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.AddSystem("native-remainder-qa",_=>new NativeRemainderQa(c.Log,p,seller),SystemAnchor.End);
    }
    static bool InputRequest(object __instance,string __0,UiControl __1,ref bool __result)
    {
        if(__0!="trader" || Volatile.Read(ref armed) is not {} a ||
           !__1.Properties.TryGetValue("TradeItem",out var token) || !int.TryParse(token,out int row) || row!=a.Row)
            return true;
        if(inventoryPlayerField?.GetValue(__instance) is not {} player || quantityPanel?.GetValue(player) is not {} pane)return true;
        if(Interlocked.CompareExchange(ref pressed,1,0)==0)
        {
            Action<int> amount=value=>Volatile.Write(ref requestedUnits,value);
            askQuantity!.Invoke(pane,[a.View,amount]); 
            trace?.Invoke("QA_NATIVE_REAL_CLICK_RECEIVED native quantity picker opened");
        }
        __result=true;return false; // no lift of a synthetic item
    }
    static void NativeWindow(object __instance,List<UiControl> __0)
    {
        try
        {
            if(Volatile.Read(ref armed) is {} awaiting && shownTrader?.GetValue(__instance) is CharacterId actual && actual==awaiting.Trader &&
               Volatile.Read(ref location)==0)
            {
                var cell=__0.FirstOrDefault(x=>x.Enabled&&x.Properties.TryGetValue("TradeItem",out var index)&&
                   int.TryParse(index,out int row)&&row==awaiting.Row);
                var frameButton=__0.FirstOrDefault(x=>x.Name=="ArrangeButton");
                if(cell is not null && frameButton is not null && Interlocked.Exchange(ref location,1)==0)
                   trace?.Invoke($"QA_NATIVE_REAL_CLICK_TARGET cx={(int)Math.Round(cell.Bounds.X+cell.Bounds.Width/2)} cy={(int)Math.Round(cell.Bounds.Y+cell.Bounds.Height/2)} anchorX={(int)Math.Round(frameButton.Bounds.X+frameButton.Bounds.Width/2)} anchorY={(int)Math.Round(frameButton.Bounds.Y+frameButton.Bounds.Height/2)}");
            }
            if(Volatile.Read(ref ticket) is not {} t || shownTrader?.GetValue(__instance) is not CharacterId who || who!=t.Trader ||
               playerField?.GetValue(__instance) is not {} player)return;
            int state=Volatile.Read(ref uiStage);
            if(state==0&&Interlocked.CompareExchange(ref uiStage,1,0)==0)
            {
                Action yes=()=>Interlocked.CompareExchange(ref answer,1,0);
                confirm!.Invoke(player,["����� � ᪫���",$"���㯨�� ��� {t.Prompt.Units} ��. ���� � ᪫���?",yes,"��",null,"���",false]);
                menuPause?.Invoke(player,null);
                trace?.Invoke("QA_NATIVE_REMAINDER_MODAL shown nativeMessage=true deferred=2");
                return;
            }
            if(state==1)
            {
                var front=frontendProp?.GetValue(player)??frontendField?.GetValue(player);
                if(front is not null&&(pendingProp?.GetValue(front)??pendingField?.GetValue(front)) is null)
                    Interlocked.CompareExchange(ref answer,2,0);
            }
        }
        catch(Exception ex) when(ex is TargetInvocationException or ArgumentException or InvalidOperationException)
        {if(Interlocked.Exchange(ref uiStage,99)!=99)trace?.Invoke("QA_NATIVE_REMAINDER_END pass=False modal "+ex.GetBaseException().Message);}
    }
    void Fail(string reason){stage=99;log("QA_NATIVE_REMAINDER_END pass=False "+reason);}
    public void SlowWorld(World w)
    {
        if(stage>=99 || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(w.SystemOf<TradeSystem>() is not {} trade)return;
        var native=w.Squads.All.Where(x=>x.Faction==23&&x.Shop?.Building=="18.35:17-rebirth-INGAME"&&w.Characters.IsAlive(x.Leader)).Take(2).ToArray(); if(native.Length!=1)return; var seller=native[0].Leader; var currentSeller=w.LastingIds.GetOrGive(seller).Value; if(traderStable!=0&&traderStable!=currentSeller)return;
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true,Inventory:{} bag} ||
           !w.Characters.TryResolveNext(seller,out var m)||!w.Characters.IsAlive(seller) ||
           w.Squads.All.SingleOrDefault(x=>x.Leader==seller && x.Faction==23 && x.Shop is not null) is not {} squad ||
           squad.Shop is not {Building:{Length:>0} shopBuilding} shop || w.Machines.Find(Warehouse) is not {Storage:{} depot})return;
        long Count(Inventory g)=>NativeFreightRoute.Units(g,Item);
        long owned=Count(bag);
        if(broken){stage=99;log("B2_LEASE_COLD pass=False invalid envelope");return;}
        if(held is {} old)
        {
            bool coldPass=old.Seller==currentSeller&&w.LastingIds.Find(new LastingId(old.Buyer))==buyer&&
              old.BuyerCats==w.Player.Money&&old.SellerCats==squad.Money&&old.BuyerGoods==owned&&Count(depot)==2&&!FreeExact(Count(depot),2);
            stage=99;
            log($"B2_LEASE_COLD pass={coldPass} order={old.Order} buyerGoods={owned} buyerCats={w.Player.Money} sellerCats={squad.Money} stock={Count(depot)} secondHold={FreeExact(Count(depot),2)}");
            return;
        }
        if(stage==0)
        {
            if(w.Machines.Find(Backup) is not {Storage:{} buffer} || Count(depot)!=1)return;
            var offers=PhysicalLots036.Of(w,trade,shop,squad.HomeInteriorShown,Item,1);
            capacitySample=offers.FirstOrDefault().Lot?.Copy();
            long stock=offers.Sum(x=>(long)x.Lot.Quantity);
            if(stock<3 || ReferenceEquals(depot,buffer))return;
            foreach(var item in offers)if(InventoryTransfer.TryMove(item.Grid,item.Lot,depot,1))break;
            if(Count(depot)!=2){Fail("fixture could not preserve second water");return;}
            long excess=stock-4;
            foreach(var item in PhysicalLots036.Of(w,trade,shop,squad.HomeInteriorShown,Item,1))
            {
                int qty=(int)Math.Min(excess,item.Lot.Quantity);
                if(qty==0)break;
                if(!InventoryTransfer.TryMove(item.Grid,item.Lot,buffer,qty)){Fail("fixture buffer did not fit excess");return;}
                excess-=qty;
            }
            stock=PhysicalLots036.Of(w,trade,shop,squad.HomeInteriorShown,Item,1).Sum(x=>(long)x.Lot.Quantity);
            if(excess!=0||stock!=3||Count(depot)!=2){Fail($"fixture stock={stock} warehouse={Count(depot)}");return;}
            // The first real control correctly issued only one when the buyer lacked space. This separate QA fixture
            // physically parks their existing pack items in the independent buffer, never deletes or changes real gear.
            foreach(var item in bag.Items.Where(x=>x.Section=="main"&&x.Contents is null&&x.Quantity>0).ToArray())
                if(!InventoryTransfer.TryMove(bag,item,buffer,item.Quantity)){Fail("QA spare storage cannot hold buyer's previous possessions");return;}
            stage=1;log("QA_NATIVE_REMAINDER_SEEDED physicalShop=3 warehouse=2 excessPreserved=True buyerMainClearedIntoBuffer=True");return;
        }
        if(stage==1)
        {
            if(System.Numerics.Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85)return;
            trade.Inputs(w,[new OpenTrade(buyer,seller){Tick=w.Tick}]);stage=2;return;
        }
        if(stage==2)
        {
            if(trade.PublishTrade() is not {} view || view.Trader!=seller||view.Customer!=buyer)return;
            var row=view.Stock.SingleOrDefault(i=>i.Record==Item&&i.Quantity==3);
            if(row is null){Fail("native shop did not produce the real 3-unit stack");return;}
            if(Volatile.Read(ref pressed)==0)
            {
                var preview=new HeldItemView(row.Record,row.Name,row.Material,default,"",row.Quantity+(int)Count(depot),
                    row.Width,row.Height,row.Charge,ItemOwner.Stock,-1){Rotated=row.Rotated};
                Volatile.Write(ref armed,new(seller,row.Index,preview));return;
            }
            int requested=Volatile.Read(ref requestedUnits);
            if(requested<=0)return; // actual native picker action not a virtual stack transfer
            if(requested!=5){Fail($"test expects 5 from quantity picker, got {requested}");return;}
            log($"QA_NATIVE_PICKER selected={requested} shelf={row.Quantity} warehouse={Count(depot)}");
            if(Volatile.Read(ref armed) is not {} clickIdentity||clickIdentity.Trader!=seller||clickIdentity.Row!=row.Index)
            {Fail("native stock identity changed between click and purchase");return;}
            Volatile.Write(ref armed,null);
            var payer=w.LastingIds.GetOrGive(buyer).Value;
            var q=new NativeTradeQuote(Guid.NewGuid(),currentSeller,payer,shopBuilding,"water:verified-fixture",row.UnitPrice,1);
            if(!NativeSplitAttempt.TryPlan(Guid.NewGuid(),q,new(3,2),requested,out attempt)||attempt is null)
            {Fail("quote refused");return;}
            ItemInstance[] preItems=capacitySample is {} raw?[raw]:Array.Empty<ItemInstance>();
            if(preItems.Length==0){Fail("physical checkout has no raw item");return;}
            int WouldFit(Inventory grid)
            {
                var copy=grid.Copy();var test=preItems[0].Copy();test.Quantity=3;test.Section="main";
                long prev=Count(copy);copy.Add(test);
                return (int)(Count(copy)-prev);
            }
            int fit=WouldFit(bag);
            log($"QA_NATIVE_CAPACITY before money={w.Player.Money} window={string.Join(",",preItems.Select(x=>x.Quantity))} dryFit={fit} worn={bag.Backpack is not null} grid={bag.Width}x{bag.Height}");
            if(fit<3 && bag.Backpack is null)
            {
                var factory=w.SystemOf<global::Meitou.Simulation.Population.PopulationSystem>()?.Data;
                var pack=factory?.Db.Records.Where(r=>r.Value.Type==global::Meitou.Data.Fcs.FcsRecordType.Container && r.Value.Name.Contains("Backpack",StringComparison.OrdinalIgnoreCase))
                    .Select(r=>factory.Items.Create(r.Key,1)).FirstOrDefault(x=>x?.Contents is {Width:>=5,Height:>=5});
                if(pack is null){Fail("no isolated native backpack fixture");return;}
                // QA-only change: one empty native backpack, no trade stock or money changes.
                pack.Section="backpack_attach";bag.Items.Add(pack);
                log($"QA_NATIVE_CAPACITY fixture empty native bag={pack.Record} fitAfter={WouldFit(bag)}");
            }
            startingMoney=w.Player.Money;startingOwned=owned;shopMoney=squad.Money;
            trade.Inputs(w,[new BuyItem(row.Token,3){Tick=w.Tick,Into=buyer}]);
            long paid=startingMoney-w.Player.Money;
            int moved=(int)(Count(bag)-owned);
            var revised=q with{Revision=2};
            if(paid<=0||squad.Money-shopMoney!=paid||
               !attempt.TryCompleteImmediate(new(attempt.Plan.Attempt,q,moved,true,revised),out var ask))
            {Fail($"native receipt missing moved={moved} paid={paid}");return;}
            dialog=ask;
            Volatile.Write(ref ticket,new(seller,ask));
            stage=3;log($"QA_NATIVE_REMAINDER_IMMEDIATE pass=True moved={moved} paid={paid} warehouse={Count(depot)}");return;
        }
        int choice=Volatile.Read(ref answer);
        if(stage==3&&choice>0&&dialog is {} pending&&attempt is not null)
        {
            bool yes=choice==1;
            bool accepted=attempt.TryResolve(pending,yes,pending.Quote,(int)Count(depot),out var intent);
            bool replay=attempt.TryResolve(pending,true,pending.Quote,(int)Count(depot),out _);
            bool pass=accepted==yes && (!yes||intent.Units==2) && !replay && owned==startingOwned+3 &&
                      w.Player.Money<startingMoney && startingMoney-w.Player.Money==squad.Money-shopMoney && Count(depot)==2;
            if(pass&&yes&&FreeExact(Count(depot),2))
            {
                held=new SavedLease(2,pending.Quote.Epoch.ToString("D"),currentSeller,w.LastingIds.GetOrGive(buyer).Value,
                    2,w.Player.Money,squad.Money,owned,pending.Quote.UnitPrice,pending.Quote.Counter,Item);
                log($"B2_LEASE_HELD order={held.Order} physical={Count(depot)} unitPrice={held.UnitPrice} shop={held.Shop} item={held.Item} free={Count(depot)-held.Units} secondHold={FreeExact(Count(depot),2)} buyerCats={held.BuyerCats} sellerCats={held.SellerCats}");
            }
            stage=99;Volatile.Write(ref ticket,null);
            log($"QA_NATIVE_REMAINDER_END pass={pass} decision={(yes?"yes":"no")} immediate=3 warehouse={Count(depot)} intent={(accepted?intent.Units:0)} replay={replay} noDeferredCharge=True");
        }
    }
}
