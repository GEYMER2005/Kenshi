using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Opt-in diagnostic only. Hooks the boundary the native input pipeline itself
/// uses; no simulated input, filter invocation, retry, write or quote authority.
internal sealed class NativeShelfPurchaseReceipt:ITickSystem,ITradeObserver
{
    internal sealed record Visible(World World,long Epoch,long UiTick,CharacterId Buyer,CharacterId Seller,
        IReadOnlyList<NativeMergedStockRows.WitnessRow> Rows){internal long FrameRevision { get; init; }=-1;}
    sealed record Scope(string Save,IReadOnlyDictionary<string,ManagedBusinessStock.Authority> Licences,Action<string> Log);
    internal sealed record Mounted(ManagedBusinessStock.Authority Rights,TradeParty Buyer,TradeParty Seller,ulong BuyerStable,
        ulong SellerStable,Inventory Bag,Inventory[] Fixtures,Shop Shop,Meitou.Simulation.Factions.Squad Payee,PlayerFaction Purse);
    sealed record State(World World,long Tick,long Epoch,BuyItem Buy,NativeMergedStockRows.WitnessRow Witness,
        Mounted Native,ItemInstance Lot,long BuyerMoney,long SellerMoney,long BuyerUnits,long Shelf,long Depot)
    {
        internal int Events;
        internal TradeSale? Receipt;
        internal bool Invalid;
    }
    static Scope? scope;
    static PropertyInfo? nativeWindow;
    static MethodInfo? nativePurse;
    static Visible? visible;
    [ThreadStatic] static State? active;
    internal static void Paint(Visible? rows)=>Volatile.Write(ref visible,rows);
    internal static void Publish(IReadOnlyList<UiControl> controls,TradeView view,WarehouseCatalogPublisher.Frame frame,
        World world,long epoch,long uiTick)
    {
        if(frame.ShelfWitness is not {Count:>0} offered||view.Stock.Count>2048)
        { Paint(null);return; }
        var rows=new List<NativeMergedStockRows.WitnessRow>();
        foreach(var proof in offered){
           var native=proof.NativeRow;
           var actual=view.Stock.Where(x=>x.Index==native.Index).Take(2).ToArray();
           if(actual is not [var row]||row.Token!=native.Token||row!=native)continue;
           string token=native.Index.ToString(CultureInfo.InvariantCulture);
           string name="trade-item-"+token;
           if(controls.Where(c=>c.Enabled&&c.Name==name&&c.Bounds.Width>0&&c.Bounds.Height>0&&
               c.Properties.TryGetValue("TradeItem",out var text)&&text==token).Take(2).Count()==1)rows.Add(proof);
        }
        Paint(rows.Count>0?new(world,epoch,uiTick,frame.Buyer,frame.Seller,Array.AsReadOnly(rows.ToArray())){FrameRevision=frame.Generation}:null);
    }
    internal static bool Install(ModContext c,string path,IReadOnlyDictionary<string,ManagedBusinessStock.Authority> rights)
        =>Configure(c,path,rights,standalone:true);

    // Dormant until the exclusive serial host is integrated. It registers the
    // same TradeSale observer and never adds an Inputs patch. The existing
    // standalone Install path remains the only production caller.
    internal static bool ConfigureInline(ModContext c,string path,IReadOnlyDictionary<string,ManagedBusinessStock.Authority> rights)
        =>Configure(c,path,rights,standalone:false);

    static bool Configure(ModContext c,string path,IReadOnlyDictionary<string,ManagedBusinessStock.Authority> rights,bool standalone)
    {
        var input=typeof(TradeSystem).GetMethod(nameof(TradeSystem.Inputs),
            BindingFlags.Instance|BindingFlags.Public,null,[typeof(World),typeof(IReadOnlyList<SimCommand>)],null);
        nativeWindow=typeof(Shop).GetProperty("Window",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        nativePurse=typeof(PlayerRoster).GetMethod("OfCharacter",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,[typeof(CharacterCold)],null);
        if(input?.ReturnType!=typeof(void)||nativeWindow?.PropertyType!=typeof(Inventory)||nativePurse?.ReturnType!=typeof(PlayerFaction)||scope is not null)return false;
        if(standalone){
            HarmonyMethod H(string n)=>new(typeof(NativeShelfPurchaseReceipt).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic)!);
            c.Harmony.Patch(input,prefix:H(nameof(BeforeInput)),finalizer:H(nameof(AfterInput)));
        }
        c.AddSystem("connected-native-shelf-receipt",_=>new NativeShelfPurchaseReceipt(),SystemAnchor.End);
        scope=new(path,rights,c.Log);
        return true;
    }

    // Opaque observation handle, never trade or warehouse authority. The host
    // must use the exact same batch/actual engine invocation, enclosing the
    // original Inputs call; these methods do not dispatch or change it.
    internal static object? BeginObservation(TradeSystem trade,World world,IReadOnlyList<SimCommand> batch)
    {
        ObserveBefore(trade,world,batch,out var exact);
        return exact;
    }

    internal static Exception? EndObservation(TradeSystem trade,World world,object? handle,Exception? nativeException)
        =>handle is State exact&&ReferenceEquals(active,exact)?ObserveAfter(trade,world,exact,nativeException):nativeException;

    static void BeforeInput(TradeSystem __instance,World __0,IReadOnlyList<SimCommand> __1,out object? __state)
        =>__state=BeginObservation(__instance,__0,__1);

    static Exception? AfterInput(TradeSystem __instance,World __0,object? __state,Exception? __exception)
        =>EndObservation(__instance,__0,__state,__exception);
    internal static Visible? ReadRendered()=>Volatile.Read(ref visible);
    internal static Mounted? BindObserved(World world,TradeSystem trade,Visible exact)
        =>scope is {} configured?Bind(world,trade,exact,configured):null;
    internal static Inventory? Projection(Mounted mount)=>nativeWindow?.GetValue(mount.Shop) as Inventory;
    // Same pure purse resolver called by native Buy: PlayerRoster.OfCharacter,
    // or the actual open TradeWindow.Seat.Faction if the roster returns null.
    // No guessed purse fallback: compare the returned native object by reference.
    internal static bool NativeBuyer(World world,Mounted m,ManagedCatalogNativeFooter.NativeMount exact,out CharacterCold? buyer)
    {
       buyer=null;
       var purseOf=typeof(TradeSystem).GetMethod("PurseOf",BindingFlags.Static|BindingFlags.NonPublic,null,
           [typeof(World),exact.Window.GetType(),typeof(CharacterCold)],null);
       if(world.Players.Seats.Count!=1||!ReferenceEquals(world.Players.Seats[0],exact.Seat)||
          nativePurse is null||Harmony.GetPatchInfo(nativePurse) is not null||
          purseOf?.ReturnType!=typeof(PlayerFaction)||Harmony.GetPatchInfo(purseOf) is not null||
          !world.Characters.TryResolveNext(m.Buyer.Character,out int i)||
          world.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}} c||
          c.LastingId.Value!=m.BuyerStable||!ReferenceEquals(c.Inventory,m.Bag)||
          purseOf.Invoke(null,[world,exact.Window,c]) is not PlayerFaction resolved||
          !ReferenceEquals(resolved,m.Purse)||!ReferenceEquals(resolved,exact.Seat.Faction))return false;
       buyer=c;
       return true;
    }
    static Mounted? Bind(World world,TradeSystem trade,Visible paint,Scope ctx)
    {
       var cmp=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
       if(world.Settings.Server is not null||world.Players.Seats.Count!=1||world.PerPlayerVendorCats||
          !ReferenceEquals(world,paint.World)||!ReferenceEquals(world.SystemOf<TradeSystem>(),trade)||
          !string.Equals(RetailScope.Normalize(world.Start.SaveFolder),ctx.Save,cmp)||
          ManagedCatalogNativeFooter.EpochFor(world)!=paint.Epoch||world.Players.Seats[0].Held is not null||
          trade.PublishTrade() is not {Held:null} view||view.Customer!=paint.Buyer||view.Trader!=paint.Seller||
          world.ActiveZones is not {} activeZones||
          !world.Characters.IsAlive(paint.Buyer)||!world.Characters.IsAlive(paint.Seller)||
          !world.Characters.TryResolveNext(paint.Buyer,out int bi)||!world.Characters.TryResolveNext(paint.Seller,out int si)||
          world.Characters.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false},Inventory:{} bag} buyer||
          world.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} seller||
          buyer.LastingId.Value==0||seller.LastingId.Value==0||
          !activeZones.Contains(WorldLayout.ZoneOf(world.Characters.Next[bi].Position.X,world.Characters.Next[bi].Position.Z))||
          !activeZones.Contains(WorldLayout.ZoneOf(world.Characters.Next[si].Position.X,world.Characters.Next[si].Position.Z))||
          world.Squads.Find(seller.SquadId) is not {} payee||payee.Leader!=paint.Seller||payee.Faction!=seller.Faction||
          payee.Shop is not {Building:{} counter} shop||!ctx.Licences.TryGetValue(counter,out var rights)||
          shop.Containers.Count is <1 or >1024||
          !CatalogScopeSet.NoKnownLiveAlias(world,shop,rights,ctx.Licences.Values))return null;
       var fixtures=new List<Inventory>();var references=new HashSet<Inventory>(ReferenceEqualityComparer.Instance){bag,shop.Stock};
       foreach(string key in shop.Containers){
         if(world.Fixtures.Find(key)?.Contents is not {} inv||!references.Add(inv)||inv.Items.Count>4096)return null;
         fixtures.Add(inv);
       }
       var seatFaction=world.Players.Seats[0].Faction;
       if(nativePurse is null)return null;
       var purse=nativePurse.Invoke(world.Players,[buyer]) as PlayerFaction??seatFaction;
       if(!ReferenceEquals(purse,seatFaction))return null;
       return new(rights,new(paint.Buyer,buyer.SquadId,buyer.Faction),new(paint.Seller,seller.SquadId,seller.Faction),
           buyer.LastingId.Value,seller.LastingId.Value,bag,fixtures.ToArray(),shop,payee,purse);
    }

    internal static long? Count(Inventory grid,ItemInstance variant)
    {
       long n=0;int scanned=0;
       foreach(var item in grid.All()){
         if(++scanned>4096)return null;
         if(PlainGoodsIdentity.CanCompare(item,variant))n+=item.Quantity;
       }
       return n;
    }

    internal static (long Shelf,long Depot)? Stock(World world,Mounted native,ItemInstance variant)
    {
       if(ManagedBusinessStock.Read(world,native.Rights) is not {Attested:true,Stock:{} attested}||
          attested.Rows.Where(x=>x.Variant.Record==variant.Record&&x.Variant.MaterialId==variant.MaterialId).
              Take(2).ToArray() is not {} family||family.Length>1)return null;
       if(family.Length==1&&!PlainGoodsIdentity.CanCompare(family[0].Variant,variant))return null;
       long physical=0;
       foreach(var shelf in native.Fixtures){
          if(Count(shelf,variant) is not {} units)return null;
          physical+=units;
       }
       long represented=family.Length==1?family[0].Shelf:0;
       return physical==represented?(physical,family.Length==1?family[0].Depot:0):null;
    }

    static void ObserveBefore(TradeSystem __instance,World __0,IReadOnlyList<SimCommand> __1,out State? __state)
    {
       __state=null;
       if(active is {} nested){nested.Invalid=true;return;}
       try {
         if(scope is not {} ctx||Volatile.Read(ref visible) is not {} painted||
            __1.Count is <1 or >2||__1.OfType<BuyItem>().Take(2).ToArray() is not [var buy]||
            __1.Any(x=>x.GetType()!=typeof(BuyItem)&&x.GetType()!=typeof(CameraViewCommand))||
            buy.Quantity is <=0 or >4096||buy.Seat!=0||
            !buy.Into.IsNone&&buy.Into!=painted.Buyer||__0.Tick<painted.UiTick||__0.Tick-painted.UiTick>2||
            painted.Rows.Where(x=>x.NativeRow.Token==buy.Item).Take(2).ToArray() is not [var proof]||
            Bind(__0,__instance,painted,ctx) is not {} native||
            __instance.PublishTrade() is not {} view||view.Stock.Where(x=>x.Index==proof.NativeRow.Index).Take(2).ToArray() is not [var row]||
            row!=proof.NativeRow||row.Token!=buy.Item||row.Quantity<buy.Quantity||row.Index<0||
            nativeWindow?.GetValue(native.Shop) is not Inventory projection||row.Index>=projection.Items.Count||
            projection.Items[row.Index] is not {} actual||
            !NativeMergedStockRows.Match(row,actual)||PreparedNativeCarriedSettlement.Variant(actual)!=proof.Variant||
            PlainGoodsIdentity.CopyExact(actual) is not {} lot||Count(native.Bag,lot) is not {} before||
            Stock(__0,native,lot) is not {} stock||stock.Shelf!=proof.Shelf||stock.Depot!=proof.Depot||
            stock.Shelf<buy.Quantity||native.Purse.Money<0||native.Payee.Money<0||
            view.PlayerMoney!=native.Purse.Money||view.ShopMoney!=native.Payee.Money)return;
         __state=active=new(__0,__0.Tick,painted.Epoch,buy,proof,native,lot,native.Purse.Money,native.Payee.Money,
             before,stock.Shelf,stock.Depot);
         ctx.Log($"CONNECTED_SHELF_RECEIPT armed=True phase={__0.Characters.Phase} tick={__0.Tick} uiTick={painted.UiTick} tokenRow={row.Index} units={buy.Quantity}");
       }catch(Exception){__state=null;active=null;} // observation must never interfere with vanilla
    }

    public void Traded(World world,in TradeSale sale)
    {
       if(active is not {} a||!ReferenceEquals(world,a.World))return;
       if(a.Events<2)a.Events++;
       if(a.Events==1)a.Receipt=sale;
    }

    static Exception? ObserveAfter(TradeSystem __instance,World __0,State? __state,Exception? __exception)
    {
       if(__state is not {} a)return __exception;
       active=null;
       if(__exception is not null)return __exception;
       try{
         if(a.Invalid||a.Events!=1||a.Receipt is not {Delivered:true,Buyback:false,Kind:TradeSaleKind.WindowBuy} sale||
            !ReferenceEquals(a.World,__0)||a.Tick!=__0.Tick||sale.Tick!=a.Tick||
            sale.Record!=a.Witness.NativeRow.Record||sale.Units!=a.Buy.Quantity||sale.Price<=0||
            sale.Buyer!=a.Native.Buyer||sale.Seller!=a.Native.Seller||
            sale.Price>a.BuyerMoney||a.SellerMoney>long.MaxValue-sale.Price||
            scope is not {} ctx||Bind(__0,__instance,new(__0,a.Epoch,a.Tick,a.Native.Buyer.Character,a.Native.Seller.Character,[]),ctx) is not {} now||
            a.Native.Rights!=now.Rights||a.Native.BuyerStable!=now.BuyerStable||a.Native.SellerStable!=now.SellerStable||
            !ReferenceEquals(a.Native.Bag,now.Bag)||!ReferenceEquals(a.Native.Shop,now.Shop)||!ReferenceEquals(a.Native.Payee,now.Payee)||!ReferenceEquals(a.Native.Purse,now.Purse)||
            !a.Native.Fixtures.SequenceEqual(now.Fixtures,ReferenceEqualityComparer.Instance)||
            Count(now.Bag,a.Lot)!=a.BuyerUnits+sale.Units||Stock(__0,now,a.Lot) is not {} stock||
            stock.Shelf!=a.Shelf-sale.Units||stock.Depot!=a.Depot||
            now.Purse.Money!=a.BuyerMoney-sale.Price||now.Payee.Money!=a.SellerMoney+sale.Price){
              scope?.Log($"CONNECTED_SHELF_RECEIPT verified=False events={a.Events} tick={a.Tick} noFollowUp=True");
              return null;
            }
         ctx.Log($"CONNECTED_SHELF_RECEIPT verified=True epoch={a.Epoch} tick={a.Tick} counter={now.Rights.CounterKey} tokenRow={a.Witness.NativeRow.Index} sku={sale.Record} units={sale.Units} price={sale.Price} buyerCats={a.BuyerMoney}->{now.Purse.Money} sellerCats={a.SellerMoney}->{now.Payee.Money} buyerUnits={a.BuyerUnits}->{a.BuyerUnits+sale.Units} physicalShelf={a.Shelf}->{stock.Shelf} depot={stock.Depot} readOnly=True");
       }catch(Exception){ /* diagnostic only: preserve the engine return */ }
       return null;
    }
}
