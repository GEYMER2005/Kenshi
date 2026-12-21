using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only serial code touches inventories/pricing. The renderer gets detached,
/// immutable pages. No registry version is treated as proof of unchanged stock.
internal sealed class WarehouseCatalogPublisher
{
    internal sealed record Row(Guid Token,string Record,string Name,string? Material,long Units,long BaseUnit);
    internal sealed record Frame(long Epoch,long Generation,long MeasuredTick,CharacterId Buyer,CharacterId Seller,
        IReadOnlyList<Row> Rows,IReadOnlyList<NativeMergedStockRows.Badge>? Merged=null,IReadOnlyList<NativeMergedStockRows.WitnessRow>? ShelfWitness=null);
    internal sealed record Page(int Index,int Count,int Total,IReadOnlyList<Row> Rows);
    sealed record Tracked(Row View,ItemInstance Physical);
    readonly int refresh;
    readonly bool merged,shelfWitness;
    World? owner;
    ManagedBusinessStock.Authority? policy;
    Tracked[] tracked=[];
    Frame? frame;
    long movementGeneration,next;
    internal WarehouseCatalogPublisher(int refreshTicks=6,bool includeMerged=false,bool includeShelfWitness=false)
    { merged=includeMerged;shelfWitness=includeShelfWitness;refresh=merged||shelfWitness?1:Math.Clamp(refreshTicks,1,15); }
    static bool Same(ManagedBusinessStock.Authority a,ManagedBusinessStock.Authority b)=>
       a.Business==b.Business&&a.CounterKey==b.CounterKey&&a.OwnerRecord==b.OwnerRecord&&
       a.WarehouseSites.Order(StringComparer.Ordinal).SequenceEqual(b.WarehouseSites.Order(StringComparer.Ordinal),StringComparer.Ordinal)&&
       a.EscrowSites.Order(StringComparer.Ordinal).SequenceEqual(b.EscrowSites.Order(StringComparer.Ordinal),StringComparer.Ordinal);
    static ManagedBusinessStock.Authority Freeze(ManagedBusinessStock.Authority a)=>
       a with {WarehouseSites=a.WarehouseSites.ToArray(),EscrowSites=a.EscrowSites.ToArray()};

    internal void Invalidate() { next=0;frame=null;tracked=[]; }
    internal Frame? Sample(World world,ManagedBusinessStock.Authority rights,long epoch,bool permitBaseNativePricing)
    {
       if(!permitBaseNativePricing||epoch<=0||world.Settings.Server is not null||world.Players.Seats.Count!=1||
          world.SystemOf<TradeSystem>() is not {} trade||trade.PublishTrade() is not {} window||window.Customer==window.Trader)
       {Invalidate();return null;}
       if(!ReferenceEquals(owner,world)||policy is not {} previous||!Same(previous,rights)||
          frame is {} existingFrame&&(existingFrame.Epoch!=epoch||existingFrame.Buyer!=window.Customer||existingFrame.Seller!=window.Trader))Invalidate();
       owner=world;policy=Freeze(rights);
       if(world.Tick<next)return frame;
       next=world.Tick+refresh;
       var merchant=world.Squads.All.Where(x=>x.Leader==window.Trader&&x.Shop?.Building==rights.CounterKey).Take(2).ToArray();
       if(merchant.Length!=1||merchant[0].Shop is not {} shop){frame=null;tracked=[];return null;}
       var exact=ManagedBusinessStock.Read(world,rights);
       if(!exact.Attested||exact.Stock is not {} catalog){frame=null;tracked=[];return null;}
       // Bounded logical publication; never turn a truncated or unknown lot list into verified zero.
       if(catalog.Rows.Count>2048){frame=null;tracked=[];return null;}
       var market=trade.Market(world);
       var grouped=catalog.Rows.GroupBy(x=>(x.Variant.Record,x.Variant.MaterialId));
       var list=new List<Tracked>();
       var liveStock=window.Stock.Select(x=>(x.Record,x.Material)).ToHashSet();
       var byPrior=tracked.ToLookup(x=>(x.View.Record,x.View.Material));
       foreach(var group in grouped)
       {
           var only=group.Take(2).ToArray();
           if(only.Length!=1||only[0] is not {Shelf:0,Depot:>0} offered||!PlainGoodsIdentity.Eligible(offered.Variant)||
              liveStock.Contains((group.Key.Record,group.Key.MaterialId)))continue;
           long price=market.StackPrice(offered.Variant.WithQuantity(1),false,shop.Terms,merchant[0].Faction);
           if(price is <=0 or >1000000)continue;
           var existing=byPrior[(offered.Variant.Record,offered.Variant.MaterialId)].Where(x=>PlainGoodsIdentity.CanCompare(x.Physical,offered.Variant)).Take(2).ToArray();
           var token=existing.Length==1?existing[0].View.Token:Guid.NewGuid();
           list.Add(new(new(token,offered.Variant.Record,offered.Variant.Name,offered.Variant.MaterialId,offered.Depot,price),offered.Variant.Copy()));
       }
       var ordered=list.OrderBy(x=>x.View.Name,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.View.Record,StringComparer.Ordinal)
         .ThenBy(x=>x.View.Material,StringComparer.Ordinal).ToArray();
       var display=ordered.Select(x=>x.View).ToArray();
       var badges=merged?NativeMergedStockRows.Read(window,shop,catalog):null;
       if(frame is not {} last||!last.Rows.SequenceEqual(display)||
          last.Merged is {} prior&&badges is {} current&&!prior.SequenceEqual(current))movementGeneration++;
       tracked=ordered;
       return frame=new(epoch,movementGeneration,world.Tick,window.Customer,window.Trader,Array.AsReadOnly(display),badges,shelfWitness?NativeMergedStockRows.ShelfRows(window,shop,catalog):null);
    }

    /// The published UI token is only an intent. Re-read native authority, price and stock.
    internal WarehouseOnlyQuote.Offer? Resolve(World world,ManagedBusinessStock.Authority scope,Guid selected,long epoch,long generation,
                            int units,long expires,bool permitBaseNativePricing)
    {
       if(!ReferenceEquals(owner,world)||policy is not {} frozen||!Same(frozen,scope)||frame is not {} prior||
           prior.Epoch!=epoch||prior.Generation!=generation||world.Tick-prior.MeasuredTick>refresh+2||
           tracked.SingleOrDefault(x=>x.View.Token==selected) is not {} item)return null;
       var q=WarehouseOnlyQuote.Read(world,scope,item.Physical,units,epoch,expires,permitBaseNativePricing);
       return q is not null&&q.Buyer==prior.Buyer&&q.Seller==prior.Seller&&q.Unit==item.View.BaseUnit?q:null;
    }

    internal static Page GetPage(Frame frame,int wanted,int pageSize)
    {
       int size=Math.Clamp(pageSize,1,32),count=Math.Max(1,(frame.Rows.Count+size-1)/size);
       int index=Math.Clamp(wanted,0,count-1);
       return new(index,count,frame.Rows.Count,Array.AsReadOnly(frame.Rows.Skip(index*size).Take(size).ToArray()));
    }
}
