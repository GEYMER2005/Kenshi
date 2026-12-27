using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

// Candidate link between the native trade adjunct and real warehouse stock. The
// button is inspection-only here; it cannot authorize an order or mutate any purse.
internal sealed class WarehousePreview052(string save,ManagedBusinessStock.Authority rights,Action<string> log) : ITickSystem
{
    sealed record Config(int Schema,string SaveFolder,string Business,string CounterKey,string OwnerRecord,
                         string[] WarehouseSites,bool ExplicitBaseNativePreview);
    static bool Key(string? x)=>x is {Length:>0 and <=200}&&x==x.Trim()&&!x.Any(char.IsControl);
    static string? PathKey(string? p)=>p is not null&&Path.IsPathFullyQualified(p)?Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)):null;
    readonly WarehouseCatalogPublisher catalogue=new();
    static StringComparison PathComparison=>OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;

    internal static void Register(ModContext ctx)
    {
        string config=Path.Combine(ctx.Folder,"warehouse-preview-052.json");
        if(!File.Exists(config))return;
        try
        {
            if(new FileInfo(config).Length is <=0 or >16384)throw new InvalidDataException("config length");
            using var json=JsonDocument.Parse(File.ReadAllBytes(config),new JsonDocumentOptions{MaxDepth=4});
            if(json.RootElement.ValueKind!=JsonValueKind.Object||
               json.RootElement.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(g=>g.Count()!=1))
                throw new InvalidDataException("config shape");
            var cfg=json.RootElement.Deserialize<Config>(new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
            if(cfg is not {Schema:1,ExplicitBaseNativePreview:true,WarehouseSites.Length:>=1 and <=64}||
               PathKey(cfg.SaveFolder) is not {} save||!Key(cfg.Business)||!Key(cfg.CounterKey)||!Key(cfg.OwnerRecord)||
               cfg.WarehouseSites.Any(k=>!Key(k)||k==cfg.CounterKey)||
               cfg.WarehouseSites.Distinct(StringComparer.Ordinal).Count()!=cfg.WarehouseSites.Length)
                throw new InvalidDataException("warehouse authority");
            if(!NativeWarehouseUi052.Install(ctx))return;
            var frozen=new ManagedBusinessStock.Authority(cfg.Business,cfg.CounterKey,cfg.OwnerRecord,cfg.WarehouseSites.ToArray(),[]);
            ctx.AddSystem("leb-warehouse-preview-live-052",_=>new WarehousePreview052(save,frozen,ctx.Log),SystemAnchor.End);
        }
        catch(Exception x)when(x is IOException or InvalidDataException or ArgumentException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {ctx.LogError($"LEB052 warehouse preview rejected: {x.GetType().Name}");}
    }

    public void SlowWorld(World world)
    {
        if(world.Settings.Server is not null||world.Players.Seats.Count!=1||
           !string.Equals(PathKey(world.Start.SaveFolder),save,PathComparison))
        {
            catalogue.Invalidate();
            NativeWarehouseUi052.Publish(null);
            return;
        }
        var epoch=NativeWarehouseUi052.Epoch;
        var frame=catalogue.Sample(world,rights,epoch,true);
        if(frame is not {Rows.Count:>0, Generation:>0})
        {
            NativeWarehouseUi052.Publish(null);
            return;
        }
        var first=frame.Rows[0];
        string name=first.Name;
        if(name.Length>50)name=name[..50];
        var offer=new NativeWarehouseUi052.Offer(frame.Buyer,frame.Seller,frame.Epoch,frame.Generation,first.Token,
               $"Склад: {name}",(int)Math.Min(first.Units,1_000_000L));
        NativeWarehouseUi052.Publish(offer);
        if(NativeWarehouseUi052.TakePick(offer) is null)return;
        // Recompute physical quantity, exact lineage and base native price on
        // the simulation thread. A detached UI token is never proof of a trade.
        var quote=catalogue.Resolve(world,rights,first.Token,epoch,frame.Generation,1,world.Tick+120,true);
        if(quote is not null)log($"LEB052 склад: {quote.Variant.Name}, {quote.Unit} катов/шт. (просмотр; заказ не сделан).");
    }
}
