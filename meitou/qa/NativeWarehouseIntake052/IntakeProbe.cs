using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LivingEconomyBridge.ConnectedOrder;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Trading;

namespace LebQa.NativeWarehouseIntake052;

// The only caller of Reply is the real second hit captured by the installed native
// adapter. The receipt is ephemeral: no journal host, engine commands or writes.
public sealed class IntakeProbe : IMod
{
    const string Mode="LEB052-QA-NATIVE-INTAKE-ONLY";
    const string Slot="Bridge-QA-NativeIntake052";
    const string FenceKey="leb-connected-custody-epoch";
    static readonly StringComparison PathCmp=StringComparison.OrdinalIgnoreCase;
    public sealed record Fixture(string PreparedSaveSha256,string Counter,string Depot,string Owner,string Record,
        ulong Buyer,ulong Seller,ulong Porter,int Units,long BaseUnit,bool ExplicitBaseNativePreview);

    static bool Key(string? x)=>x is {Length:>0 and <=200} && x.Trim()==x && !x.Any(char.IsControl);
    static string Canonical(string path)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    static bool Dir(string path)=>Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
    static bool FileHere(string path)=>File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_NATIVE_INTAKE_MODE")!=Mode ||
            Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile ||
            Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame ||
            !Path.IsPathFullyQualified(rawProfile) || !Path.IsPathFullyQualified(rawGame)) return;
        try
        {
            string profile=Canonical(rawProfile),game=Canonical(rawGame);
            string? root=Path.GetDirectoryName(profile);
            if(root is null || !Regex.IsMatch(Path.GetFileName(root),@"^Kenshi-NativeIntake052-Run-[0-9]{8}-[0-9]{9}$") ||
               !string.Equals(Path.GetDirectoryName(root),Canonical(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),PathCmp) ||
               !string.Equals(profile,Path.Combine(root,"profile"),PathCmp) ||
               !string.Equals(game,Path.Combine(root,"game"),PathCmp) ||
               !string.Equals(Canonical(ctx.Folder),Path.Combine(game,"mods","LEBNativeIntake052"),PathCmp)) return;
            string saveRoot=Path.Combine(profile,"save"),slot=Path.Combine(saveRoot,Slot);
            string quick=Path.Combine(slot,"quick.save"),input=Path.Combine(profile,"native-intake-052.json");
            if(!new[]{root,profile,game,Path.Combine(game,"mods"),ctx.Folder,saveRoot,slot}.All(Dir) ||
               !FileHere(quick) || !FileHere(input) || new FileInfo(input).Length is <=0 or >4096) return;
            using var json=JsonDocument.Parse(File.ReadAllBytes(input),new JsonDocumentOptions { MaxDepth=3 });
            if(json.RootElement.ValueKind!=JsonValueKind.Object ||
               json.RootElement.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(g=>g.Count()!=1)) return;
            var options=new JsonSerializerOptions {RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
            if(json.RootElement.Deserialize<Fixture>(options) is not {ExplicitBaseNativePreview:true} f ||
                f.PreparedSaveSha256 is not {Length:64} || !f.PreparedSaveSha256.All(Uri.IsHexDigit) ||
                !Key(f.Counter)||!Key(f.Depot)||!Key(f.Owner)||!Key(f.Record)||f.Counter==f.Depot||
                f.Buyer==0||f.Seller==0||f.Porter==0||f.Buyer==f.Seller||f.Buyer==f.Porter||f.Porter==f.Seller||
                f.Units is <1 or >99 || f.BaseUnit is <1 or >1_000_000) return;
            using(var fs=File.OpenRead(quick))
                if(!string.Equals(Convert.ToHexString(SHA256.HashData(fs)),f.PreparedSaveSha256,PathCmp)) return;
            if(!NativeWarehouseUi052.Install(ctx)) return;
            ctx.AddSystem("leb-native-click-intake-052",_=>new Check(ctx.Log,slot,f),SystemAnchor.End);
            ctx.Log("LEB_INTAKE052 mounted; no journal, payment or inventory writes");
        }
        catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException or JsonException)
        {ctx.LogError("LEB_INTAKE052 exact scope refused: "+e.GetType().Name);}
    }

    sealed class Check : ITickSystem,IWorldReady
    {
        readonly string exact;
        readonly Fixture f;
        readonly Action<string> log;
        readonly ManagedBusinessStock.Authority rights;
        readonly BusinessCustodyEnvelope.Scope scope;
        readonly WarehouseCatalogPublisher catalogue=new();
        readonly WarehouseConsentBridge bridge=new();
        bool eligible,done;
        string? last;
        NativeWarehouseUi052.Offer? shown;
        PreparedNativeQuoteBinding.Bound? bound;
        WarehouseConsentBridge.Dialog? dialog;
        Balance? first;
        long pickedAt;
        sealed record Balance(long Cash,long SellerCash,long PorterCash,long BuyerUnits,long DepotUnits,long PorterUnits,
            long StockRows,string CounterSnapshot);
        internal Check(Action<string> log,string exact,Fixture f)
        {
            this.log=log;this.exact=exact;this.f=f;
            rights=new("native-intake-052",f.Counter,f.Owner,[f.Depot],[]);
            scope=new("isolated-native-intake-052",f.Buyer,[new(rights.Business,f.Counter,f.Owner,f.Depot,f.Seller)]);
        }

        public void Ready(World w,bool fromSave)
        {
            eligible=fromSave && string.Equals(w.Start.SaveFolder,exact,PathCmp);
            if(eligible) Trace("loaded exact QA slot; open native prepared seller and click the two distinct controls");
        }

        private void Trace(string message)
        {
            if(last==message)return;
            last=message;log("LEB_INTAKE052 "+message);
        }

        private void Cancel(string reason)
        {
            shown=null;bound=null;dialog=null;first=null;
            NativeWarehouseUi052.Publish(null);
            bridge.Publish(null,-1);
            // Any consumed modal response is in-memory only.
            bridge.TakeAccepted();
            Trace(reason);
        }

        private bool Actor(World w,ulong stable,bool player,out CharacterId actor,out Inventory bag)
        {
            bag=null!;
            actor=w.LastingIds.Find(new(stable));
            if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var i)||!w.Characters.IsAlive(actor)||
                w.Characters.Cold(i) is not {Medical:{Dead:false,Incapacitated:false},Inventory:{} actual} cold||
                cold.IsPlayer!=player||cold.LastingId.Value!=stable)return false;
            bag=actual;return true;
        }

        private long Count(Inventory inventory)=>inventory.All().Where(x=>x.Record==f.Record).Sum(x=>(long)x.Quantity);
        private Balance? Snapshot(World w,TradeView view)
        {
            if(!Actor(w,f.Buyer,true,out var buyer,out var buyerBag) || buyer!=view.Customer ||
                w.SaveFields.String(buyer,CharacterSaveRecord.Stats,FenceKey) is not null ||
                !Actor(w,f.Seller,false,out var seller,out _) || seller!=view.Trader ||
                !Actor(w,f.Porter,false,out var porter,out var porterBag) ||
                w.SystemOf<PopulationSystem>()?.Data is not {} p ||
                w.Machines.Find(f.Depot) is not {Data.IsStorage:true,ShopStock:false,Storage:{} depot}) return null;
            var shops=w.Squads.All.Where(x=>x.Leader==seller&&x.Shop?.Building==f.Counter).Take(2).ToArray();
            var staff=w.Squads.All.Where(x=>x.Members.Contains(porter)).Take(2).ToArray();
            if(shops.Length!=1||staff.Length!=1||p.FactionId(shops[0].Faction)!=f.Owner||
               p.FactionId(staff[0].Faction)!=f.Owner||
               ReferenceEquals(depot,buyerBag)||ReferenceEquals(depot,porterBag)||ReferenceEquals(buyerBag,porterBag))return null;
            string rows=JsonSerializer.Serialize(view.Stock.Select(x=>new {x.Index,x.Record,x.Material,x.Quantity,x.UnitPrice,x.Charge}));
            return new(w.Player.Money,shops[0].Money,staff[0].Money,Count(buyerBag),Count(depot),Count(porterBag),view.Stock.Count,rows);
        }

        public void SlowWorld(World w)
        {
            if(!eligible||done)return;
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
                w.Characters.Phase!=TablePhase.SlowWorld||w.Players.Seats[0].Held is not null||
                w.SystemOf<TradeSystem>() is not {} trade||trade.PublishTrade() is not {} view)
            {catalogue.Invalidate();Cancel("waiting for exact live native window");return;}
            long epoch=NativeWarehouseUi052.Epoch;
            var frame=catalogue.Sample(w,rights,epoch,true);
            if(frame is not {Generation:>0} || frame.Buyer!=view.Customer||frame.Seller!=view.Trader||
                frame.Rows.Where(x=>x.Record==f.Record).Take(2).ToArray() is not [var row] ||
                row.BaseUnit!=f.BaseUnit||row.Units<f.Units)
            {Cancel("prepared SKU, base price or quantity not present in the exact physical catalogue");return;}
            long time=(long)Math.Floor(w.GameHours*3600);
            if(time<0||Snapshot(w,view) is not {} balances)
            {Cancel("no exact virgin native buyer, seller, porter or stock witness");return;}

            if(bound is {} b && dialog is {} d && first is {} initial && shown is {} confirmation)
            {
                if(confirmation.Epoch!=epoch||confirmation.Revision!=frame.Generation||
                   b.Prompt.RowToken!=row.Token||w.Tick>=b.Prompt.QuoteExpires||balances!=initial)
                {Cancel("confirmation invalidated by window, rows, expiration, money or stock");return;}
                bridge.Publish(b.Prompt.Window,frame.Generation);
                NativeWarehouseUi052.Publish(confirmation);
                if(NativeWarehouseUi052.TakePick(confirmation) is null)return;
                if(w.Tick<=pickedAt||confirmation.Token!=d.Nonce||
                   !bridge.Reply(d.Nonce,b.Prompt.Window,true,frame.Generation,w.Tick)||
                   bridge.TakeAccepted() is not {} ack||
                   PreparedNativeQuoteBinding.VerifyReply(w,scope,rights,b,ack,epoch,frame.Generation,time) is not {} exactRow ||
                   exactRow.Consent!=d.Nonce || exactRow.Offer.Units!=f.Units || exactRow.Offer.UnitPrice!=f.BaseUnit ||
                   Snapshot(w,view)!=initial)
                {Cancel("real QA confirmation hit refused during serial revalidation");return;}
                // Stop intentionally before EnrollVirgin / Accept / PickUp / Settle.
                done=true;
                Cancel($"QA_INERT_RECEIPT clicks=2 epoch={epoch} revision={frame.Generation} token={row.Token:N} " +
                    $"nonce={d.Nonce:N} proposed={exactRow.Offer.Order:N} buyer={f.Buyer} seller={f.Seller} sku={f.Record} " +
                    $"qty={f.Units} unit={f.BaseUnit} total={b.Frozen.Total} buyerCats={initial.Cash} sellerCats={initial.SellerCash} " +
                    $"porterCats={initial.PorterCash} depot={initial.DepotUnits} buyerUnits={initial.BuyerUnits} porterUnits={initial.PorterUnits} " +
                    "unchanged=True journal=False reservation=False paid=False");
                return;
            }

            var display=new NativeWarehouseUi052.Offer(view.Customer,view.Trader,epoch,frame.Generation,row.Token,
                FormattableString.Invariant($"QA quote {f.Units} x {f.BaseUnit}"),(int)Math.Min(row.Units,1_000_000L));
            NativeWarehouseUi052.Publish(display);
            Trace($"READY epoch={epoch} revision={frame.Generation} token={row.Token:N} sku={f.Record} baseUnit={f.BaseUnit}");
            if(NativeWarehouseUi052.TakePick(display) is null)return;
            var physical=catalogue.Resolve(w,rights,row.Token,epoch,frame.Generation,f.Units,w.Tick+450,true);
            if(physical is null||physical.BuyerStable!=f.Buyer||physical.SellerStable!=f.Seller||
                physical.Unit!=f.BaseUnit||physical.Units!=f.Units||physical.Total!=f.BaseUnit*f.Units||
                PreparedNativeQuoteBinding.Prepare(w,scope,rights,physical,row.Token,frame.Generation,f.Porter,time,time+3600) is not {} prepared)
            {Cancel("real quote hit did not bind the exact current physical price/quantity");return;}
            bridge.Publish(prepared.Prompt.Window,frame.Generation);
            if(bridge.Offer(prepared.Prompt,w.Tick) is not {} issued || Snapshot(w,view)!=balances)
            {Cancel("quote issuance refused or native balances changed");return;}
            bound=prepared;dialog=issued;first=balances;pickedAt=w.Tick;
            shown=new(view.Customer,view.Trader,epoch,frame.Generation,issued.Nonce,
                FormattableString.Invariant($"QA YES {f.Units}x{f.BaseUnit}={physical.Total}"),f.Units);
            NativeWarehouseUi052.Publish(shown);
            Trace($"QUOTE_CLICK epoch={epoch} revision={frame.Generation} token={row.Token:N} nonce={issued.Nonce:N} " +
                  $"sku={f.Record} qty={f.Units} unit={f.BaseUnit} total={physical.Total} unchanged=True");
        }
    }
}
