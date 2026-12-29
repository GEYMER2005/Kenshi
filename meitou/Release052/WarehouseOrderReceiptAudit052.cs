#if LEB_ORDER_RECEIPT_AUDIT
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

// Explicit isolated release-build receipt audit. Native YES is real, but this
// system intentionally stops before durable enrollment or any write to a world.
internal sealed class WarehouseOrderReceiptAudit052 : ITickSystem,IWorldReady
{
    const string Fence="leb-connected-custody-epoch";
    sealed record Config(bool Enabled,string SaveFolder,string PreparedSaveSha256,string Business,string CounterKey,string OwnerRecord,
                         string WarehouseSite,ulong[] AuthorizedPorters,int Units,bool ExplicitBaseNativePreview);
    static StringComparison Pc=>OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
    static string Canon(string path)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    static bool Key(string? x)=>x is {Length:>0 and <=200}&&x==x.Trim()&&!x.Any(char.IsControl);
    static bool Dir(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool FileHere(string p)=>File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool ExactScope(string folder,Config c)
    {
        if(!Path.IsPathFullyQualified(c.SaveFolder)||Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||
            Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||!Path.IsPathFullyQualified(rawProfile)||!Path.IsPathFullyQualified(rawGame))return false;
        var profile=Canon(rawProfile);var game=Canon(rawGame);var save=Canon(c.SaveFolder);var run=Path.GetDirectoryName(profile);
        if(run is null||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(run),@"^(?:Kenshi-)?OrderReceipt052-Run-[0-9]{8}-[0-9]{9}$")||
           Path.GetDirectoryName(run) is not {} parent||!(string.Equals(parent,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Pc)||
              string.Equals(parent,@"D:\Kenshi-LEB-Test",Pc))||!string.Equals(profile,Path.Combine(run,"profile"),Pc)||
           !string.Equals(game,Path.Combine(run,"game"),Pc)||!string.Equals(Canon(folder),Path.Combine(game,"mods","LivingEconomyBridge"),Pc)||
           !string.Equals(Path.GetDirectoryName(save),Path.Combine(profile,"save"),Pc)||!Path.GetFileName(save).StartsWith("Bridge-QA-",StringComparison.Ordinal)||
           !new[]{parent,run,profile,game,Path.Combine(profile,"save"),save,Path.Combine(game,"mods"),folder}.All(Dir))return false;
        bool NativeAssembly(string location,string leaf,string expected)
        {
            string path=Path.Combine(run,"client",leaf);
            if(!string.Equals(location,path,Pc)||!Dir(Path.Combine(run,"client"))||!FileHere(path))return false;
            using var native=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(native))==expected;
        }
        if(!NativeAssembly(typeof(ModContext).Assembly.Location,"MeitouClient.dll","86787233AD2A8A94383D61A202EB3B7EF217643ACEB064755B632AC24C7F9874")||
           !NativeAssembly(typeof(World).Assembly.Location,"Meitou.Simulation.dll","3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4"))return false;
        var quick=Path.Combine(save,"quick.save");if(!FileHere(quick))return false;
        using var stream=File.OpenRead(quick);return Convert.ToHexString(SHA256.HashData(stream))==c.PreparedSaveSha256;
    }
    internal static bool Register(ModContext ctx)
    {
        string path=Path.Combine(ctx.Folder,"warehouse-order-receipt-052.json");
        if(!File.Exists(path))return false;
        try
        {
            if(!FileHere(path)||new FileInfo(path).Length is <=0 or >4096)throw new InvalidDataException("config path/length");
            using var json=JsonDocument.Parse(File.ReadAllBytes(path),new JsonDocumentOptions{MaxDepth=4});
            if(json.RootElement.ValueKind!=JsonValueKind.Object||json.RootElement.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(g=>g.Count()!=1))
                throw new InvalidDataException("config keys");
            var c=json.RootElement.Deserialize<Config>(new JsonSerializerOptions{RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
            if(c is null||!c.Enabled)return true;
            if(!c.ExplicitBaseNativePreview||!Key(c.Business)||!Key(c.CounterKey)||!Key(c.OwnerRecord)||!Key(c.WarehouseSite)||c.CounterKey==c.WarehouseSite||
               c.PreparedSaveSha256 is not {Length:64}||!c.PreparedSaveSha256.All(x=>x is >= '0' and <= '9' or >= 'A' and <= 'F')||
               c.AuthorizedPorters is not {Length:>0 and <=16}||c.AuthorizedPorters.Contains(0UL)||c.AuthorizedPorters.Distinct().Count()!=c.AuthorizedPorters.Length||
               c.Units is <1 or >99||!ExactScope(ctx.Folder,c))throw new InvalidDataException("exact isolated QA authority");
            if(!WarehouseNativeModal052.Install(ctx)||!NativeWarehouseUi052.Install(ctx))return true;
            ctx.AddSystem("leb052-order-receipt-audit",_=>new WarehouseOrderReceiptAudit052(c,ctx.Log),SystemAnchor.End);
            ctx.Log("LEB052 actual native modal receipt audit only; NO purchase, reservation, money or save writes");
        }
        catch(Exception e)when(e is IOException or ArgumentException or JsonException or UnauthorizedAccessException or InvalidDataException)
        {ctx.LogError("LEB052 native order receipt refused: "+e.GetType().Name);}
        return true; // invalid/disabled explicit audit suppresses the competing preview renderer.
    }
    readonly Config config;
    readonly Action<string> log;
    readonly ManagedBusinessStock.Authority rights;
    readonly WarehouseCatalogPublisher catalogue=new();
    readonly WarehouseConsentBridge consent=new();
    bool active,terminal;
    string? last;
    PreparedNativeQuoteBinding.Bound? binding;
    BusinessCustodyEnvelope.Scope? scope;
    WarehouseModalMailbox052.Request? request;
    Balance? original;
    sealed record Balance(Inventory Source,Inventory Buyer,Inventory Porter,long BuyerCats,long SellerCats,long PorterCats,long SourceUnits,long BuyerUnits,long PorterUnits,string ShelfRows);
    WarehouseOrderReceiptAudit052(Config c,Action<string> log)
    {config=c;this.log=log;rights=new(c.Business,c.CounterKey,c.OwnerRecord,[c.WarehouseSite],[]);}
    public void Ready(World w,bool fromSave)
    {active=fromSave&&string.Equals(w.Start.SaveFolder,Canon(config.SaveFolder),Pc);if(active)Trace("armed read-only; exact native window then real confirmation; no purchase");}
    void Trace(string message){if(last!=message){last=message;log("LEB052_ORDER_RECEIPT "+message);}}
    void Reset(string reason)
    {
        binding=null;scope=null;request=null;original=null;NativeWarehouseUi052.Publish(null);
        consent.Publish(null,-1);consent.TakeAccepted();WarehouseNativeModal052.Mailbox.Invalidate();Trace(reason);
    }
    static bool Actor(World w,ulong stable,bool player,out CharacterId actor,out int slot,out CharacterCold cold)
    {
        slot=-1;cold=null!;actor=w.LastingIds.Find(new(stable));
        if(actor.IsNone||!w.Characters.TryResolveNext(actor,out slot)||!w.Characters.IsAlive(actor)||
           w.Characters.Cold(slot) is not {Medical:{Dead:false,Incapacitated:false},Inventory:{}} c||c.IsPlayer!=player||c.LastingId.Value!=stable||
           c.InCombat||c.Fleeing||c.IsImprisoned||!c.Carrying.IsNone||!c.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,slot))return false;
        cold=c;return true;
    }
    Balance? Read(World w,TradeView view,WarehouseOnlyQuote.Offer frozen,ulong selectedPorter)
    {
        if(!Actor(w,frozen.BuyerStable,true,out var buyer,out var bi,out var b)||buyer!=view.Customer||
           !Actor(w,frozen.SellerStable,false,out var seller,out var si,out var s)||seller!=view.Trader||
           !Actor(w,selectedPorter,false,out var porter,out var pi,out var c)||!config.AuthorizedPorters.Contains(selectedPorter)||
           w.SaveFields.String(buyer,CharacterSaveRecord.Stats,Fence) is not null||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} activeZones||w.LoadedZones is not {} loaded||w.RequestedZones is not {} requested||
           w.Buildings.Find(config.WarehouseSite) is not {Complete:true,Destroyed:false} site||
           p.FactionId(site.Owner)!=config.OwnerRecord||!activeZones.Contains(site.Zone)||!loaded.Contains(site.Zone)||!requested.Contains(site.Zone)||
           w.Machines.Find(config.WarehouseSite) is not {Data.IsStorage:true,ShopStock:false,Storage:{} source} machine||
           !machine.Data.TakesByHand(frozen.Variant.Record,frozen.Variant.Type)||!NativeCustodyScan.CanEnterUnguardedPorterInventory(p,c,frozen.Variant)||
           c.Faction!=site.Owner||s.Faction!=site.Owner||c.OrderQueue.Count!=0||c.Jobs.Count!=0||c.Operating||c.Age<.9f||c.NpcClass.ToString()!="Civilian"||
           w.Squads.Find(c.SquadId) is not {} porterTeam||porterTeam.Ai?.Contract is not null||!porterTeam.Members.Contains(porter)||porterTeam.Faction!=site.Owner||
           w.Squads.Find(s.SquadId) is not {} sellerTeam||sellerTeam.Leader!=seller||sellerTeam.Faction!=site.Owner||sellerTeam.Shop?.Building!=config.CounterKey||
           w.Squads.All.Count(x=>x.Shop?.Building==config.CounterKey)!=1||
           b.Inventory is not {} buyerBag||c.Inventory is not {} porterBag||ReferenceEquals(source,buyerBag)||ReferenceEquals(source,porterBag)||ReferenceEquals(buyerBag,porterBag)||
           ReferenceEquals(buyerBag.Backpack?.Contents,source)||ReferenceEquals(porterBag.Backpack?.Contents,source)||
           w.Squads.All.Any(x=>ReferenceEquals(x.Shop?.Stock,source)||x.Shop?.Containers.Any(k=>ReferenceEquals(w.Fixtures.Find(k)?.Contents,source))==true))return null;
        bool ReadyAt(int i){var at=w.Characters.Next[i].Position;var zone=WorldLayout.ZoneOf(at.X,at.Z);return float.IsFinite(at.X)&&float.IsFinite(at.Y)&&float.IsFinite(at.Z)&&activeZones.Contains(zone)&&loaded.Contains(zone)&&requested.Contains(zone)&&!w.Walkability.AwaitsMesh(at.X,at.Z);}
        var from=w.Characters.Next[pi].Position;
        if(!ReadyAt(pi)||!ReadyAt(bi)||!ReadyAt(si)||Vector3.DistanceSquared(from,site.Position)>55*55||MathF.Abs(from.Y-site.Position.Y)>18||
           !string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(site.Position,8),StringComparison.Ordinal))return null;
        long Count(Inventory g)=>g.Items.Where(x=>string.IsNullOrEmpty(x.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace))&&PlainGoodsIdentity.CanCompare(frozen.Variant,x)).Sum(x=>(long)x.Quantity);
        if(Count(source)<frozen.Units||PlainGoodsIdentity.CopyExact(frozen.Variant) is not {} detached||
           !porterBag.Copy().Add(detached.WithQuantity(frozen.Units)))return null; // detached feasibility only
        var shelf=JsonSerializer.Serialize(view.Stock.Select(x=>new{x.Record,x.Material,x.Quantity,x.UnitPrice,x.Charge}));
        return new(source,buyerBag,porterBag,w.Player.Money,sellerTeam.Money,porterTeam.Money,Count(source),Count(buyerBag),Count(porterBag),shelf);
    }
    public void SlowWorld(World w)
    {
        if(!active||terminal)return;
        if(w.Characters.Phase!=TablePhase.SlowWorld||w.Settings.Server is not null||w.PerPlayerVendorCats||w.Players.Seats.Count!=1||w.Players.Seats[0].Held is not null||
           !string.Equals(w.Start.SaveFolder,Canon(config.SaveFolder),Pc)||w.SystemOf<TradeSystem>() is not {} trade||trade.PublishTrade() is not {} view)
        {catalogue.Invalidate();Reset("no exact live trade window");return;}
        long epoch=NativeWarehouseUi052.Epoch;
        if(catalogue.Sample(w,rights,epoch,true) is not {Generation:>0,Rows.Count:>0} frame||frame.Buyer!=view.Customer||frame.Seller!=view.Trader)
        {Reset("no attested physical warehouse-only offer");return;}
        double seconds=w.GameHours*3600.0;if(!double.IsFinite(seconds)||seconds<0||seconds>long.MaxValue-3600){Reset("logical clock invalid");return;}long now=(long)Math.Floor(seconds);
        if(binding is {} bound&&scope is {} exactScope&&request is {} native&&original is {} initial)
        {
            if(frame.Generation!=bound.Prompt.RowRevision||frame.Epoch!=bound.Prompt.Window.WindowEpoch||w.Tick>=bound.Prompt.QuoteExpires||
               Read(w,view,bound.Frozen,bound.Pending.Porter)!=initial||!WarehouseOnlyQuote.StillAuthorized(w,rights,bound.Frozen,epoch,true))
            {Reset("native modal quote invalidated by revision, window, expiry, contact, quantity or cash");return;}
            var response=WarehouseNativeModal052.Mailbox.Take();if(response is null)return;
            if(response.Issued!=native||!response.Yes){Reset("native NO, close or stale receipt; no order");return;}
            consent.Publish(bound.Prompt.Window,frame.Generation);
            if(!consent.Reply(native.Nonce,bound.Prompt.Window,true,frame.Generation,w.Tick)||consent.TakeAccepted() is not {} ack||
               PreparedNativeQuoteBinding.VerifyReply(w,exactScope,rights,bound,ack,epoch,frame.Generation,now) is not {} row||Read(w,view,bound.Frozen,row.Porter)!=initial)
            {Reset("native YES declined during exact serial binding");return;}
            terminal=true;
            Reset(FormattableString.Invariant($"NATIVE_MODAL_RECEIPT nonce={native.Nonce:N} proposed={row.Offer.Order:N} buyer={row.Offer.Buyer} seller={row.Offer.Seller} porter={row.Porter} sku={row.Offer.Record} units={row.Offer.Units} unit={row.Offer.UnitPrice} total={bound.Frozen.Total} buyerCats={initial.BuyerCats} sellerCats={initial.SellerCats} depot={initial.SourceUnits} unchanged=True journal=False reservation=False paid=False"));
            return;
        }
        var first=frame.Rows[0];if(first.Units<config.Units){Reset("exact SKU quantity below requested audit amount");return;}
        var displayed=new NativeWarehouseUi052.Offer(frame.Buyer,frame.Seller,frame.Epoch,frame.Generation,first.Token,"Проверка склада (без оплаты)",(int)Math.Min(first.Units,1_000_000L));
        NativeWarehouseUi052.Publish(displayed);
        if(NativeWarehouseUi052.TakePick(displayed) is null)return;
        if(catalogue.Resolve(w,rights,first.Token,epoch,frame.Generation,config.Units,w.Tick+450,true) is not {} frozen||w.Player.Money<frozen.Total)
        {Reset("native preview stale or insufficient funds");return;}
        var possible=config.AuthorizedPorters.Where(id=>id!=frozen.BuyerStable&&id!=frozen.SellerStable).Select(id=>(id,balance:Read(w,view,frozen,id))).Where(x=>x.balance is not null).Take(2).ToArray();
        if(possible is not [{id:var porter,balance:{} balances}]){Reset("no unique authorized durable porter in native contact with valid stock");return;}
        var candidateScope=new BusinessCustodyEnvelope.Scope("receipt:"+config.PreparedSaveSha256+":"+config.Business,frozen.BuyerStable,
            [new(config.Business,config.CounterKey,config.OwnerRecord,config.WarehouseSite,frozen.SellerStable)]);
        if(PreparedNativeQuoteBinding.Prepare(w,candidateScope,rights,frozen,first.Token,frame.Generation,porter,now,now+3600) is not {} prepared)
        {Reset("exact native quote binding refused");return;}
        consent.Publish(prepared.Prompt.Window,frame.Generation);
        if(consent.Offer(prepared.Prompt,w.Tick) is not {} dialog){Reset("one-use prompt refused");return;}
        var modal=new WarehouseModalMailbox052.Request(dialog.Nonce,view.Customer,view.Trader,epoch,frame.Generation,
            FormattableString.Invariant($"ТЕСТ ПРЕДПРОСМОТРА. {frozen.Variant.Name}: {frozen.Units} × {frozen.Unit} = {frozen.Total} кат. (базовая цена). Подтвердить только проверку? Покупки, списания и перемещения НЕ БУДЕТ."));
        if(!WarehouseNativeModal052.Mailbox.Publish(modal)){Reset("native UI modal mailbox occupied");return;}
        binding=prepared;scope=candidateScope;request=modal;original=balances;
        NativeWarehouseUi052.Publish(null);Trace("NATIVE_MODAL_REQUEST nonce="+dialog.Nonce.ToString("N"));
    }
}
#endif
