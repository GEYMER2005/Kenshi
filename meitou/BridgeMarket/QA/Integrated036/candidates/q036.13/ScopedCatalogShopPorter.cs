using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Collections.Generic;
using System.Security.Cryptography;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

internal sealed record CatalogItemSettings(string Item,string Caption,int Capacity,int RefillAt,int Batch,long UnitPrice,int WarehouseReserve=0,bool AutoRefill=true);
internal sealed record ShopCatalogSettings(string SaveFolder,string CounterSite,string WarehouseSite,ulong Porter,ulong Seller,
    float AccessRange,CatalogItemSettings[] Items,bool ClaimNativePorter=false);
internal sealed record CatalogBuyCommand(CharacterId Buyer,int Quantity,int AtCounter,int AtWarehouse,CatalogQuote Quote):SimCommand;
internal sealed record CatalogUiRow(string Caption,CatalogQuote Quote,PorterOffer? Offer);
internal sealed class CatalogUiStatus
{
    internal volatile CatalogUiRow[] Rows=[];
    internal volatile string Note="";
}

internal sealed class ScopedCatalogShopPorter : ITickSystem,IWorldReady,IModSaveData,IStateHashed
{
    const int Magic=0x43415431;
    const int MaxPayload=65536;
    readonly ShopCatalogSettings settings;
    readonly CatalogUiStatus status;
    readonly Dictionary<string,Row> rows;
    readonly CatalogTransportSchedule transport=new();
    Guid epoch;
    bool enabled,corrupt;
    int warmDockLog;
    sealed record Row(CatalogItemSettings Item,ShopPorterStatus Status,ScopedShopPorter System);

    internal static ShopCatalogSettings? ReadConfig(string folder,bool allowSingularFreight=false)
    {
        string path=Path.Combine(folder,"qa-shop-catalog.json");
        if(!File.Exists(path))return null;
        if(new[]{"qa-shop-porter.json","qa-shop-porters.json","auto-haul.json","procurement-orders.json"}
           .Any(n=>File.Exists(Path.Combine(folder,n))) || (!allowSingularFreight && File.Exists(Path.Combine(folder,"procurement-order.json"))))
            throw new InvalidDataException("This catalog QA profile cannot share another worker-role configuration.");
        if(new FileInfo(path).Length>16384)throw new InvalidDataException("Catalog exceeds 16 KiB.");
        var cfg=JsonSerializer.Deserialize<ShopCatalogSettings>(File.ReadAllText(path),new JsonSerializerOptions{
           RespectRequiredConstructorParameters=true,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow});
        if(cfg is null || cfg.Items is null || cfg.Items.Length is <2 or >4 ||
           cfg.Seller==0 || cfg.Seller==cfg.Porter || cfg.CounterSite==cfg.WarehouseSite ||
           cfg.Items.Any(r=>r is null || string.IsNullOrWhiteSpace(r.Caption) || r.Caption.Length>48 ||
             r.Caption.Any(char.IsControl) || !ScopedShopPorter.Valid(ToSingle(cfg,r))) ||
           cfg.Items.Select(r=>r.Item).Distinct(StringComparer.Ordinal).Count()!=cfg.Items.Length)
            throw new InvalidDataException("Expected 2–4 exact SKUs of one shop with distinct storage and validated staff.");
        return cfg with {Items=cfg.Items.OrderBy(r=>r.Item,StringComparer.Ordinal).ToArray()};
    }

    private static ShopPorterSettings ToSingle(ShopCatalogSettings shop,CatalogItemSettings row) =>
        new(shop.SaveFolder,shop.CounterSite,shop.WarehouseSite,row.Item,shop.Porter,row.Capacity,row.RefillAt,row.Batch,
            shop.AccessRange,shop.Seller,row.UnitPrice,WarehouseReserve:row.WarehouseReserve,ClaimNativePorter:shop.ClaimNativePorter);

    internal static void Register(ModContext c)
    {
        try
        {
            if(ReadConfig(c.Folder) is not {} cfg)return;
            RegisterApproved(c,cfg);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        {c.Log($"QA catalog ignored: {ex.Message}");}
    }

    internal static void RegisterApproved(ModContext c,ShopCatalogSettings cfg)
    {
        var status=new CatalogUiStatus();
        string key=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(cfg)).AsSpan(0,16));
        ScopedCatalogUi.Register(c,status);
        c.AddSystem("shop-catalog-"+key,_=>new ScopedCatalogShopPorter(cfg,status,c.Log,c.Id),SystemAnchor.End);
    }

    internal ScopedCatalogShopPorter(ShopCatalogSettings settings,CatalogUiStatus status,Action<string> log,string owner)
    {
        this.settings=settings;this.status=status;
        rows=settings.Items.ToDictionary(r=>r.Item,r=>{
            var rs=new ShopPorterStatus();
            return new Row(r,rs,new ScopedShopPorter(ToSingle(settings,r),
                 new ShopPorterLedger(r.Item,settings.Porter,r.Capacity,r.RefillAt,r.WarehouseReserve),rs,log,owner));
        },StringComparer.Ordinal);
    }

    public void Ready(World w,bool fromSave)
    {
        epoch=CatalogQuote.NewEpoch();
        enabled=fromSave && w.Settings.Server is null && w.Players.Seats.Count==1 &&
            string.Equals(w.Start.SaveFolder,settings.SaveFolder,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
        status.Rows=[];status.Note="";
        foreach(var row in rows.Values)row.System.Ready(w,fromSave);
        if(corrupt)status.Note="Каталог отключён: сохранённые заказы не удалось проверить.";
    }

    private void Publish(World w)
    {
        foreach(var row in rows.Values)row.System.RefreshCatalog(w);
        status.Rows=rows.Values.Select(r=>new CatalogUiRow(r.Item.Caption,
            new CatalogQuote(settings.CounterSite,r.Item.Item,epoch,r.Status.Offer?.Revision??0,r.Item.UnitPrice),r.Status.Offer)).ToArray();
    }

    internal CatalogUiRow[] VisibleRows => status.Rows;
    internal CatalogTransportKey? ActiveTransport => transport.Active;

    public void Inputs(World w,IReadOnlyList<SimCommand> commands)
    {
        if(!enabled || corrupt || w.Settings.Server is not null || w.Players.Seats.Count!=1)return;
        foreach(var cmd in commands.OfType<CatalogBuyCommand>())
        {
            if(cmd.Seat!=0 || !rows.TryGetValue(cmd.Quote.Item,out var r) || r.Status.Offer is not {} offer ||
               !cmd.Quote.Matches(new(settings.CounterSite,r.Item.Item,epoch,offer.Revision,r.Item.UnitPrice)))
                continue;
            if(!w.Characters.TryResolveNext(cmd.Buyer,out int buyerSlot) || !w.Characters.IsAlive(cmd.Buyer) ||
                w.Characters.Cold(buyerSlot) is not {IsPlayer:true,InCombat:false})continue;
            ulong buyer=w.LastingIds.GetOrGive(cmd.Buyer).Value;
            if(rows.Values.Any(x=>x.System.CatalogHasCustomer(buyer)))
            {status.Note="У покупателя уже есть открытый заказ в этом магазине.";continue;}
            if(cmd.Quantity>offer.Stock.AtCounter && transport.Active is {Kind:CatalogTransportKind.Refill})
            {status.Note="Грузчик уже пополняет прилавок. Повторите заказ чуть позже.";continue;}
            // The component revalidates the buyer, merchant, purses, exact item-specific physical stock and radius.
            r.System.Inputs(w,[new PorterOrderCommand(cmd.Buyer,cmd.Quantity,cmd.AtCounter,cmd.AtWarehouse,
                cmd.Quote.Revision,cmd.Quote.Counter){Tick=cmd.Tick}]);
            status.Note=r.Status.Offer?.Note ?? "";
            Publish(w);
        }
    }

    static long Count(Inventory g,string item)=>NativeFreightRoute.Units(g,item);

    public void SlowWorld(World w)
    {
        if(!enabled || corrupt || w.Tick%300!=0 || w.Settings.Server is not null || w.Players.Seats.Count!=1)return;
        Publish(w);
        var id=w.LastingIds.Find(new LastingId(settings.Porter));
        if(!w.Characters.TryResolveNext(id,out int slot) || !w.Characters.IsAlive(id) ||
           w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Inventory:{} bag})return;
        if(bag.Backpack is {Contents:null})return;
        if(transport.Active is {} prior && rows.TryGetValue(prior.Item,out var priorRow) && priorRow.System.CatalogInTransit()==0 &&
           (priorRow.System.CatalogPending(w,priorRow.Item.AutoRefill) is not {} work || work!=prior))
            transport.TryFinish(prior,true);
        var owner=transport.Active;
        bool stray=rows.Values.Any(r=>{
            long held=Count(bag,r.Item.Item);
            return owner is {} k && k.Item==r.Item.Item ? held>r.System.CatalogInTransit() : held>0;
        });
        if(stray)
        {if(warmDockLog++==0)status.Note="В инвентаре грузчика обнаружен товар без подтверждённого заказа.";return;}
        warmDockLog=0;
        var candidates=rows.Values.Select(r=>r.System.CatalogPending(w,r.Item.AutoRefill)).OfType<CatalogTransportKey>();
        if(!transport.TrySelect(candidates,false,out var chosen) || !rows.TryGetValue(chosen.Item,out var selected))return;
        selected.System.SlowWorld(w);
        if(selected.System.CatalogInTransit()==0 && (selected.System.CatalogPending(w,selected.Item.AutoRefill) is not {} current || current!=chosen))
            transport.TryFinish(chosen,true);
        Publish(w);
    }

    static void WriteKey(BinaryWriter w,string s)
    {
        byte[] b=Encoding.UTF8.GetBytes(s);
        if(b.Length is <1 or >256)throw new InvalidDataException("Invalid item ID.");
        w.Write((ushort)b.Length);w.Write(b);
    }
    static string ReadKey(BinaryReader r)
    {
        int n=r.ReadUInt16();if(n is <1 or >256)throw new InvalidDataException("Invalid item ID size.");
        var bytes=r.ReadBytes(n);if(bytes.Length!=n)throw new EndOfStreamException();
        return new UTF8Encoding(false,true).GetString(bytes);
    }

    public void Write(Stream stream)
    {
        using var w=new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        w.Write(corrupt ? -1 : Magic);
        if(corrupt)return;
        w.Write(rows.Count);
        foreach(var r in rows.Values)
        {
            WriteKey(w,r.Item.Item);
            using var p=new MemoryStream();r.System.Write(p);
            if(p.Length>MaxPayload)throw new InvalidDataException("Catalog order state exceeds limit.");
            w.Write((int)p.Length);w.Write(p.ToArray());
        }
        w.Write(transport.Active is not null);
        if(transport.Active is {} owner)
        {WriteKey(w,owner.Item);w.Write((byte)owner.Kind);w.Write(owner.OrderId);}
    }

    public void Read(Stream stream)
    {
        try
        {
            using var r=new BinaryReader(stream,Encoding.UTF8,leaveOpen:true);
            if(r.ReadInt32()!=Magic || r.ReadInt32()!=rows.Count)throw new InvalidDataException("Invalid catalog header.");
            var read=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<rows.Count;i++)
            {
                string key=ReadKey(r);int n=r.ReadInt32();
                if(!rows.TryGetValue(key,out var row) || !read.Add(key) || n is <1 or >MaxPayload)
                    throw new InvalidDataException("Invalid catalog row.");
                byte[] p=r.ReadBytes(n);if(p.Length!=n)throw new EndOfStreamException();
                using var s=new MemoryStream(p,writable:false);row.System.Read(s);
                if(row.System.CatalogIsCorrupt)throw new InvalidDataException("Invalid SKU order state.");
            }
            CatalogTransportKey? owner=r.ReadByte() switch {
                0=>null,
                1=>new(ReadKey(r),(CatalogTransportKind)r.ReadByte(),r.ReadInt64()),
                _=>throw new InvalidDataException("Invalid catalog owner flag.")};
            var flying=rows.Values.Where(x=>x.System.CatalogInTransit()>0).ToArray();
            if(r.BaseStream.ReadByte()!=-1 || flying.Length>1 ||
               (flying.Length==1 && owner?.Item!=flying[0].Item.Item) ||
               (owner is {} keyOwner && (!rows.TryGetValue(keyOwner.Item,out var owning) || !owning.System.CatalogOwns(keyOwner,true))) ||
               !transport.TryRestore(owner,true,false))
                throw new InvalidDataException("Catalog transport no longer matches order records.");
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or DecoderFallbackException)
        {corrupt=true;foreach(var row in rows.Values)row.System.CatalogFlagCorrupt();}
    }

    public void Hash(ref StateHasher h)
    {
        h.Add(corrupt?1:0);
        h.Add(rows.Count);
        foreach(var r in rows.Values){foreach(char t in r.Item.Item)h.Add((int)t);r.System.Hash(ref h);}
        if(transport.Active is {} a){h.Add((int)a.Kind+1);h.Add((ulong)a.OrderId);foreach(char t in a.Item)h.Add((int)t);}
        else h.Add(0);
    }
}




