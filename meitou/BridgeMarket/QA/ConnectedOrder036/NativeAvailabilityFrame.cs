using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Meitou.Data.Ui;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Warehouse availability is only an overlay; ordinary native cells remain untouched.
/// Capture on the serial world thread. Draw only from one matched render snapshot.
internal static class NativeAvailabilityFrame
{
    internal sealed record Row(int Index,string Record,string? Material,int Quantity,long UnitPrice,InventoryItemToken Token);
    internal sealed record Caption(Row Anchor,int Shelf,int Depot);
    internal sealed record Frame(long Epoch,long InventoryRevision,CharacterId Buyer,CharacterId Seller,
        IReadOnlyList<Row> Observed,IReadOnlyList<Caption> Captions);

    internal static Frame? Capture(World world,ManagedBusinessStock.Authority authority,long epoch,long revision)
    {
        if(epoch<=0||revision<=0||world.Settings.Server is not null||world.Players.Seats.Count!=1||
           world.SystemOf<TradeSystem>()?.PublishTrade() is not {} trade||trade.Trader==trade.Customer)return null;
        if(world.Squads.All.Count(s=>s.Leader==trade.Trader&&s.Shop?.Building==authority.CounterKey)!=1)return null;
        var physical=ManagedBusinessStock.Read(world,authority);
        if(!physical.Attested||physical.Stock is not {} stock)return null;
        var native=trade.Stock.Select(x=>new Row(x.Index,x.Record,x.Material,x.Quantity,x.UnitPrice,x.Token)).ToArray();
        if(native.Any(x=>x.Index<0||x.Quantity<=0||string.IsNullOrEmpty(x.Record))||
           native.Select(x=>x.Index).Distinct().Count()!=native.Length)return null;
        var captions=new List<Caption>();
        foreach(var group in native.GroupBy(r=>(r.Record,r.Material)))
        {
            var results=stock.Rows.Where(r=>r.Variant.Record==group.Key.Record&&r.Variant.MaterialId==group.Key.Material).Take(2).ToArray();
            if(results.Length!=1||results[0] is not {Shelf:>0,Depot:>0} counted||
               !PlainGoodsIdentity.Eligible(counted.Variant)||group.Select(r=>r.UnitPrice).Distinct().Count()!=1||
               group.Sum(r=>(long)r.Quantity)!=counted.Shelf||counted.Shelf>99999||counted.Depot>99999||counted.Shelf+counted.Depot>99999)continue;
            captions.Add(new(group.OrderBy(r=>r.Index).First(),(int)counted.Shelf,(int)counted.Depot));
        }
        // Underlying arrays cannot be mutated by UI caller; Rows have value anchors and no native inventory objects.
        return new(epoch,revision,trade.Customer,trade.Trader,Array.AsReadOnly(native),captions.AsReadOnly());
    }

    /// The caller must take currentRows and currentRevision from the current native render/authority generation,
    /// not from frame. A stale caption is hidden rather than showing warehouse=0.
    internal static int Paint(List<UiControl> emitted,Frame? frame,long epoch,long currentRevision,
          CharacterId buyer,CharacterId seller,IReadOnlyList<Row> currentRows)
    {
        if(frame is null||frame.Epoch!=epoch||frame.InventoryRevision!=currentRevision||
           frame.Buyer!=buyer||frame.Seller!=seller||currentRows.Count!=frame.Observed.Count||
           currentRows.GroupBy(x=>x.Index).Any(g=>g.Count()!=1))return 0;
        var byIndex=currentRows.ToDictionary(x=>x.Index);
        if(frame.Observed.Any(x=>!byIndex.TryGetValue(x.Index,out var current)||current!=x))return 0;
        var nativeControls=emitted.Where(x=>x.Enabled&&x.Properties.ContainsKey("TradeItem")).ToArray();
        int painted=0;
        foreach(var badge in frame.Captions)
        {
           string index=badge.Anchor.Index.ToString(CultureInfo.InvariantCulture);
           var cells=nativeControls.Where(x=>x.Name=="trade-item-"+index&&x.Properties["TradeItem"]==index).Take(2).ToArray();
           if(cells.Length==1&&NativeCommercialBadge.TryAdd(emitted,cells[0],badge.Anchor.Index,badge.Shelf,badge.Depot))painted++;
        }
        return painted;
    }
}
