using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class NativeOrderCold052 : IMod
{
    const string SlotName = "Bridge-QA-OrderCold052";
    const string Marker = PreparedNativeCarriedSettlement.CustodyNamespace;

    public sealed record Fixture(string Counter, string Depot, string Owner, string Record,
                                  ulong Buyer, ulong Seller, ulong Porter, int Units);

    public void Initialize(ModContext ctx)
    {
        var stage=Environment.GetEnvironmentVariable("LEB052_ORDER_STAGE");
        if (stage is not ("pickup" or "return" or "replay" or "prequalify") ||
            Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not { } raw ||
            !Path.IsPathFullyQualified(raw)) return;
        try
        {
            string profile = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            string? parent = Path.GetDirectoryName(profile);
            string local = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            bool prequal=stage=="prequalify";
            bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
            if(prequal)
            {
                if(raw!=profile||
                   DOrderPrequalScope.Check(Environment.GetEnvironmentVariable("LEB052_ORDER_PREQUAL_ROOT"),profile,
                       Environment.GetEnvironmentVariable("KENSHI_PATH"),Plain) is null)return;
            }
            else if(Path.GetFileName(profile)!="profile"||parent is null||
                    !Path.GetFileName(parent).StartsWith("Kenshi-OrderCold052-Run-",StringComparison.Ordinal)||
                    !string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase))return;
            if(parent is null)return;
            string saveRoot=Path.Combine(profile,"save"), slot=Path.Combine(saveRoot,SlotName);
            string input = Path.Combine(profile,"order-cold-052.json");
            string nativeSave=Path.Combine(slot,"quick.save");
            if (!new[]{parent,profile,saveRoot,slot}.All(p=>Directory.Exists(p) &&
                    (File.GetAttributes(p)&FileAttributes.ReparsePoint)==0) ||
                !new[]{input,nativeSave}.All(p=>File.Exists(p) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)==0) ||
                new FileInfo(input).Length is <=0 or >4096) return;
            var options = new JsonSerializerOptions {
                RespectRequiredConstructorParameters=true, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
            };
            var f = JsonSerializer.Deserialize<Fixture>(File.ReadAllText(input),options);
            if (f is null || f.Units is <1 or >1000 || f.Buyer==0 || f.Seller==0 || f.Porter==0 ||
                f.Buyer==f.Seller || f.Buyer==f.Porter || f.Seller==f.Porter || f.Counter==f.Depot ||
                new[]{f.Counter,f.Depot,f.Owner,f.Record}.Any(s=>string.IsNullOrWhiteSpace(s)||s.Length>256||s.Any(char.IsControl))) return;
            if(prequal)
            {
                if(f.Record!="1913-gamedata.base"||f.Counter=="43.11:12-Newwworld-INGAME"||f.Units!=1)return;
                ctx.AddSystem("leb-order-d-prequal-052",_=>new DPrequal(ctx.Log,slot,f),SystemAnchor.End);
                return;
            }
            ctx.AddSystem("leb-order-cold-052",_=>new Check(ctx.Log,slot,stage,f),SystemAnchor.End);
        }
        catch(Exception e) when(e is IOException or ArgumentException or JsonException or UnauthorizedAccessException)
        { ctx.Log("LEB_ORDER_COLD052 config refused: "+e.GetType().Name); }
    }

    sealed class DPrequal(Action<string> log,string slot,Fixture f):ITickSystem,IWorldReady
    {
        bool enabled;
        long next,until;
        public void Ready(World w,bool fromSave)
        {
            enabled=fromSave&&string.Equals(w.Start.SaveFolder,slot,StringComparison.OrdinalIgnoreCase);
            next=w.Tick;until=w.Tick+3600;
        }
        public void SlowWorld(World w)
        {
            if(!enabled||w.Tick<next||w.Characters.Phase!=TablePhase.SlowWorld)return;
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
               w.Players.Seats[0].Held is not null||
               !string.Equals(w.Start.SaveFolder,slot,StringComparison.OrdinalIgnoreCase)){enabled=false;return;}
            next=w.Tick+300;
            var authority=new ManagedBusinessStock.Authority("isolated-shop",f.Counter,f.Owner,[f.Depot],[]);
            var catalog=ManagedBusinessStock.Read(w,authority);
            var depot=w.Machines.Find(f.Depot);
            var sample=depot?.Storage?.Items.FirstOrDefault(x=>x.Record==f.Record&&PlainGoodsIdentity.Eligible(x));
            var quote=sample is null?null:WarehouseOnlyQuote.Read(w,authority,sample,1,1,w.Tick+240,true);
            bool Live(ulong id,bool player)
            {
                var actor=w.LastingIds.Find(new(id));
                return !actor.IsNone&&w.Characters.IsAlive(actor)&&w.Characters.TryResolveNext(actor,out var i)&&
                       w.Characters.Cold(i) is {Medical:{Dead:false,Incapacitated:false}} c&&
                       c.IsPlayer==player&&c.LastingId.Value==id;
            }
            var actorIds=Live(f.Buyer,true)&&Live(f.Seller,false)&&Live(f.Porter,false);
            var exact=quote is not null&&quote.BuyerStable==f.Buyer&&quote.SellerStable==f.Seller;
            log("LEB_ORDER_COLD052 PREQUAL "+JsonSerializer.Serialize(new{tick=w.Tick,
                f.Counter,f.Depot,f.Owner,f.Record,actorIds,catalogAttested=catalog.Attested,plainWheat=sample is not null,
                nativeWarehouseOnlyQuote=exact,stage=actorIds&&exact?"read-only-stock-and-quote":"not-qualified",
                porterContactProved=false,paidProvenanceProved=false,writes=false}));
            if(actorIds&&exact||w.Tick>=until)enabled=false;
        }
    }
    sealed class Check : ITickSystem, IModSaveData, IWorldReady
    {
        readonly Action<string> log;
        readonly string exactSlot, mode;
        readonly Fixture f;
        readonly ManagedBusinessStock.Authority rights;
        readonly BusinessCustodyEnvelope.Scope scope;
        readonly FencedBusinessTransactions host;
        byte[]? pending;
        bool fromExactSave, done, canWrite;
        long next;

        internal Check(Action<string> log,string exactSlot,string mode,Fixture f)
        {
            this.log=log;this.exactSlot=exactSlot;this.mode=mode;this.f=f;
            rights=new("isolated-shop",f.Counter,f.Owner,[f.Depot],[]);
            scope=new("isolated-order-cold052",f.Buyer,[new(rights.Business,f.Counter,f.Owner,f.Depot,f.Seller)]);
            host=new(exactSlot,scope);
        }
        public void Ready(World w,bool fromSave) => fromExactSave = fromSave &&
            string.Equals(w.Start.SaveFolder,exactSlot,StringComparison.OrdinalIgnoreCase);
        public void Read(Stream inStream)
        {
            using var buffer = new MemoryStream();
            byte[] chunk=new byte[4096];
            for(int n;(n=inStream.Read(chunk,0,chunk.Length))>0;)
            {
                if(buffer.Length+n>CustodySaveFence.Limit) throw new InvalidDataException("oversize isolated order journal");
                buffer.Write(chunk,0,n);
            }
            pending=buffer.ToArray();
        }
        public void Write(Stream to)
        {
            if(canWrite){host.Write(to);return;}
            if(pending is not null){to.Write(pending);return;}
            throw new InvalidDataException("QA must arm the exact copied slot before saving");
        }

        bool Native(World w,ulong last,out CharacterId actor,out Inventory bag)
        {
            bag=null!;
            actor=w.LastingIds.Find(new(last));
            if(actor.IsNone || !w.Characters.TryResolveNext(actor,out var i) || !w.Characters.IsAlive(actor) ||
               w.Characters.Cold(i) is not {Inventory:{} actual} cold || cold.LastingId.Value!=last) return false;
            bag=actual;
            return true;
        }

        void End(string s){done=true;log("LEB_ORDER_COLD052 "+s);}
        long Count(Inventory g)=>g.All().Where(x=>x.Record==f.Record).Sum(x=>(long)x.Quantity);
        static long Tagged(Inventory g,string token) => g.All().Where(x=>x.TagOf(Marker)==token).Sum(x=>(long)x.Quantity);

        public void SlowWorld(World w)
        {
            if(done || !fromExactSave || w.Tick<next || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
               w.Characters.Phase!=TablePhase.SlowWorld || w.PerPlayerVendorCats || w.Players.Seats[0].Held is not null) return;
            next=w.Tick+30;
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p ||
               !Native(w,f.Buyer,out _,out var buyerBag) || !Native(w,f.Seller,out var seller,out _) ||
               !Native(w,f.Porter,out _,out var porterBag) ||
               w.Machines.Find(f.Depot) is not {Data.IsStorage:true,ShopStock:false,Storage:{} depot}) return;
            var shops=w.Squads.All.Where(x=>x.Leader==seller&&x.Shop?.Building==f.Counter).Take(2).ToArray();
            if(shops.Length!=1 || p.FactionId(shops[0].Faction)!=f.Owner) return;
            var shop=shops[0];
            long cash=w.Player.Money,purse=shop.Money,owned=Count(buyerBag),cargo=Count(porterBag),stock=Count(depot);
            long now=(long)Math.Floor(w.GameHours*3600);
            if(now<0) return;
            if(mode=="pickup")
            {
                if(pending is not null || host.Phase!=PreparedCustodyJournal.Phase.WaitingForNative)
                { End("FAIL pickup requires a virgin copy of the exact slot");return; }
                var sample=depot.Items.FirstOrDefault(x=>x.Record==f.Record && PlainGoodsIdentity.Eligible(x));
                if(sample is null) return;
                var native=WarehouseOnlyQuote.Read(w,rights,sample,f.Units,1,w.Tick+240,true);
                if(native is null) return;
                var binding=PreparedNativeQuoteBinding.Prepare(w,scope,rights,native,Guid.NewGuid(),0,f.Porter,now,now+3600);
                if(binding is null) return;
                var bridge=new WarehouseConsentBridge();
                bridge.Publish(binding.Prompt.Window,0);
                // Scripted QA consent, intentionally not a graphical callback.
                var dialog=bridge.Offer(binding.Prompt,w.Tick);
                if(dialog is null || !bridge.Reply(dialog.Nonce,binding.Prompt.Window,true,0,w.Tick) ||
                   bridge.TakeAccepted() is not {} ack ||
                   PreparedNativeQuoteBinding.VerifyReply(w,scope,rights,binding,ack,1,0,now) is not {} row)
                { End("FAIL scripted acknowledgement did not bind native quote");return; }
                var reservation=new PreparedNativeCarriedReservation(w);
                var terms=new PreparedNativeCarriedReservation.Terms(
                    new(exactSlot,scope.Lineage,rights.Business,f.Counter,f.Owner,[f.Depot]),
                    f.Depot,row.Offer,binding.Frozen.Variant,f.Porter,now,row.PickupDeadline);
                if(reservation.Preview(terms,now,true).Outcome!=PreparedNativeCarriedReservation.Outcome.Prepared) return;
                if(!host.EnrollVirgin(w,true)){End("FAIL virgin native fence");return;}
                canWrite=true;
                if(!host.Accept(w,row,ack,now,true) || w.Player.Money!=cash || shop.Money!=purse ||
                   Count(depot)!=stock || Count(porterBag)!=cargo || Count(buyerBag)!=owned)
                { End("FAIL acceptance changed money or inventories");return; }
                var outcome=host.PickUp(w,reservation,row.Offer.Order,binding.Frozen.Variant,now);
                var observed=host.ReadBound(w);
                if(outcome!=PreparedNativeCarriedReservation.Outcome.Reserved || observed is not {Revision:2} ||
                    observed.Orders.SingleOrDefault() is not {Phase:BusinessCustodyEnvelope.Stage.InTransit,Physical:{} carried} ||
                    stock-Count(depot)!=f.Units || Count(porterBag)-cargo!=f.Units || Tagged(porterBag,carried.Tag)!=f.Units ||
                    w.Player.Money!=cash || shop.Money!=purse || Count(buyerBag)!=owned)
                { End($"FAIL pickup result={outcome} phase={host.Phase}");return; }
                End($"PASS pickup order={row.Offer.Order:N} revision=2 stock={stock}->{Count(depot)} cargo={cargo}->{Count(porterBag)} tagged={f.Units} cats={cash}/{purse} owned={owned} nativePrice={native.Unit}");
                return;
            }
            if(pending is null && !canWrite){End("FAIL cold payload missing");return;}
            if(!canWrite)
            {
                using var input=new MemoryStream(pending!,false);
                host.Read(input);canWrite=true;
            }
            var bound=host.ReadBound(w);
            if(bound?.Orders.SingleOrDefault() is not {Physical:{} physical} existing ||
                existing.OriginalDepot!=f.Depot || existing.Offer.Record!=f.Record || existing.Offer.Units!=f.Units ||
                existing.Porter!=f.Porter || now<physical.Tick)
            { End($"FAIL cold identity, revision or clock phase={host.Phase}");return; }
            var id=existing.Offer.Order;
            if(mode=="return")
            {
                if(bound.Revision!=2 || existing.Phase!=BusinessCustodyEnvelope.Stage.InTransit ||
                    Tagged(porterBag,physical.Tag)!=f.Units || Tagged(depot,physical.Tag)!=0)
                { End("FAIL cold cargo does not match in-transit ledger");return; }
                var result=host.ReturnCarried(w,id,now,true);
                if(result==PreparedNativeCargoReturn.Outcome.AwaitingContact) return;
                if(result!=PreparedNativeCargoReturn.Outcome.Returned || Count(depot)-stock!=f.Units ||
                   cargo-Count(porterBag)!=f.Units || Tagged(porterBag,physical.Tag)!=0 || Tagged(depot,physical.Tag)!=0 ||
                   w.Player.Money!=cash || shop.Money!=purse || Count(buyerBag)!=owned ||
                   host.ReadBound(w) is not {Revision:3,Orders:[{Phase:BusinessCustodyEnvelope.Stage.Returned}]})
                { End($"FAIL return result={result} phase={host.Phase}");return; }
                End($"PASS return order={id:N} revision=3 stock={stock}->{Count(depot)} cargo={cargo}->{Count(porterBag)} cats={cash}/{purse} owned={owned}");
                return;
            }
            if(bound.Revision!=3 || existing.Phase!=BusinessCustodyEnvelope.Stage.Returned ||
                Tagged(porterBag,physical.Tag)!=0 || Tagged(depot,physical.Tag)!=0 ||
                host.ReturnCarried(w,id,now,true)!=PreparedNativeCargoReturn.Outcome.Refused ||
                host.Settle(w,id,now,true)!=NativeDeliverySettlement.Outcome.Refused ||
                host.ReadBound(w)?.Revision!=3 || Count(depot)!=stock || Count(porterBag)!=cargo ||
                w.Player.Money!=cash || shop.Money!=purse || Count(buyerBag)!=owned)
            { End("FAIL terminal return/payment replay");return; }
            End($"PASS replay order={id:N} revision=3 stock={stock} cargo={cargo} cats={cash}/{purse} owned={owned}");
        }
    }
}
