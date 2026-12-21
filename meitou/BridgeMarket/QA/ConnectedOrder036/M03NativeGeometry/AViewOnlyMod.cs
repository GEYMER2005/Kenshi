using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace BridgeMarket.QA;

public sealed class AViewOnlyMod : IMod
{
    const string Seed="CD07C5A5F8CB1CB71EE0D109DF360B6F2E062551052A388172CF109781747CD2";
    static string? Exact(string? path)=>path is null||!Path.IsPathFullyQualified(path)?null:
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_A_DETACHED_CAPACITY_ONLY")!="1"||
           !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||
           !Environment.GetCommandLineArgs().Contains("--control-dir",StringComparer.Ordinal))return;
        try{
            if(Exact(Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE")) is not {} save||
               Path.GetFileName(save)!="Bridge-QA-Limits")return;
            using var stream=File.OpenRead(Path.Combine(save,"quick.save"));
            if(Convert.ToHexString(SHA256.HashData(stream))!=Seed){ctx.LogError("QA_A_VIEW_DISARMED seed-mismatch");return;}
            var probe=new Observer(save,ctx.Log);
            ctx.AddSystem("bridge-qa-m03-a-detached-fit-only",_=>probe,SystemAnchor.End);
            ctx.Log("QA_A_VIEW_INSTALLED seed=CD07 passive=True noOpen=True noHydration=True noPurchase=True");
        }catch(Exception e){ctx.LogError("QA_A_VIEW_DISARMED "+e.GetBaseException().GetType().Name);}
    }
    sealed class Observer(string path,Action<string> log):ITickSystem
    {
        const string Counter="18.35:15-rebirth-INGAME",Owner="11624-Dialogue (10).mod",Depot="3-zone18.35-INGAME",Product="583-gamedata.base";
        const ulong Seller=3681820066925510661,Buyer=3681820066925510659;
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly FieldInfo? Windows=typeof(TradeSystem).GetField("_windows",Any);
        static readonly MethodInfo? RosterPurse=typeof(PlayerRoster).GetMethod("OfCharacter",Any,null,[typeof(CharacterCold)],null);
        HashSet<string> states=new(StringComparer.Ordinal);
        long next;
        bool done;
        void Note(string code,string text){if(states.Count<24&&states.Add(code))log(text);}
        void Wait(string sub,long tick)=>Note(sub,$"QA_A_VIEW_WAIT tick={tick} reason={sub} noWrites=True");
        public void SlowWorld(World w)
        {
            if(done||w.Tick<300||w.Tick<next)return;
            next=w.Tick+30;
            try{
                if(!string.Equals(Exact(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase)||w.Settings.Server is not null||
                   w.Players.Seats.Count!=1||w.PerPlayerVendorCats){Wait("exact-clone-or-solo-seat",w.Tick);return;}
                var seat=w.Players.Seats[0];
                if(seat.Id!=0||seat.Held is not null){Wait("seat-or-held",w.Tick);return;}
                if(w.SystemOf<PopulationSystem>()?.Data is not {} data||w.ActiveZones is not {} active){Wait("population-or-active-zones",w.Tick);return;}
                var buyer=w.LastingIds.Find(new(Buyer));var seller=w.LastingIds.Find(new(Seller));
                if(buyer.IsNone||seller.IsNone||buyer==seller||
                   !w.Characters.TryResolveNext(buyer,out int bi)||!w.Characters.TryResolveNext(seller,out int si)||
                   w.Characters.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}} bc||
                   w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} sc||
                   bc.LastingId.Value!=Buyer||sc.LastingId.Value!=Seller){Wait("exact-live-actors",w.Tick);return;}
                var sellerPosition=w.Characters.Next[si].Position;
                var buyerPosition=w.Characters.Next[bi].Position;
                if(!active.Contains(WorldLayout.ZoneOf(sellerPosition.X,sellerPosition.Z))||
                   !active.Contains(WorldLayout.ZoneOf(buyerPosition.X,buyerPosition.Z))){Wait("actors-outside-active-zones",w.Tick);return;}
                var shops=w.Squads.All.Where(x=>x.Shop?.Building==Counter).Take(2).ToArray();
                if(shops is not [var owned]||owned.Leader!=seller||owned.Id!=sc.SquadId||owned.Faction!=sc.Faction||
                   data.FactionId(owned.Faction)!=Owner||owned.Shop is not {} shop){Wait("exact-counter-faction-or-squad",w.Tick);return;}
                var sellerOwner=data.FactionId(sc.Faction);var buyerOwner=data.FactionId(bc.Faction);
                if(RosterPurse?.ReturnType!=typeof(PlayerFaction)||Harmony.GetPatchInfo(RosterPurse) is not null){
                    Wait("native-buyer-purse-shape",w.Tick);return;
                }
                var rosterPurse=RosterPurse.Invoke(w.Players,[bc]);
                if(rosterPurse is not null&&!ReferenceEquals(rosterPurse,seat.Faction)){
                    Wait("native-buyer-purse-own-seat",w.Tick);return;
                }
                // The native PurseOf IL has this exact fallback for an actual
                // mounted window; verify the true method again once mounted.
                var purse=seat.Faction;
                var depot=w.Buildings.Find(Depot) is {Complete:true,Destroyed:false} site&&active.Contains(site.Zone)&&
                    data.FactionId(site.Owner)==Owner&&w.Machines.Find(Depot) is {Data.IsStorage:true,Storage:{},ShopStock:false}?
                    "present-unbound":"unavailable";
                Note("actor:"+seller,$"QA_A_VIEW_ACTORS tick={w.Tick} counter={Counter} seller={seller} sellerStable={Seller} sellerFaction={sellerOwner} buyer={buyer} buyerStable={Buyer} buyerFaction={buyerOwner} buyerCats={purse.Money} sellerCats={owned.Money} depotState={depot} noDepotAuthority=True noOpen=True");
                if(w.SystemOf<TradeSystem>() is not {} trade||trade.PublishTrade() is not {} view){Wait("no-native-trade-mounted",w.Tick);return;}
                if(view.Customer!=buyer||view.Trader!=seller||view.Held is not null){Wait("mounted-different-actors-or-held",w.Tick);return;}
                if(Windows?.GetValue(trade) is not IList windows||windows.Count!=1||windows[0] is not {} win){Wait("native-window-object",w.Tick);return;}
                var kind=win.GetType();var winSeat=kind.GetProperty("Seat",Any);
                var winOpen=kind.GetProperty("Open",Any);var winView=kind.GetProperty("View",Any);
                if(winSeat?.GetValue(win) is not PlayerSeat exactSeat||!ReferenceEquals(exactSeat,seat)||
                   winOpen?.GetValue(win) is not true||!ReferenceEquals(winView?.GetValue(win),view)){
                    Wait("exact-native-window-seat-or-view",w.Tick);return;
                }
                var nativePurse=typeof(TradeSystem).GetMethod("PurseOf",BindingFlags.Static|BindingFlags.NonPublic,null,
                    [typeof(World),kind,typeof(CharacterCold)],null);
                if(nativePurse?.ReturnType!=typeof(PlayerFaction)||Harmony.GetPatchInfo(nativePurse) is not null||
                   !ReferenceEquals(nativePurse.Invoke(null,[w,win,bc]),purse)){Wait("mounted-native-purse-unverified",w.Tick);return;}
                if(view.PlayerMoney!=purse.Money||view.ShopMoney!=owned.Money){Wait("purses-not-native-parity",w.Tick);return;}
                var observedFixtures=new List<Inventory>();
                foreach(var k in shop.Containers){
                    if(w.Fixtures.Find(k) is not {Contents:{} g} f||!active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||f.Owner>=0&&data.FactionId(f.Owner)!=Owner){Wait("detached-fit-native-fixtures-unknown",w.Tick);return;}
                    observedFixtures.Add(g);
                }
                done=true; // single passive sweep per exact mounted fixture
                var rows=view.Stock.Where(x=>x.Record==Product).Take(2).ToArray();
                if(rows is not [var row]){Wait(rows.Length==0?"native-583-not-present":"native-583-ambiguous",w.Tick);return;}
                if(row.Quantity!=1||row.UnitPrice<=0||row.Buyback||row.BuybackUnits!=0||
                   row.Index<0||row.Index>=shop.Stock.Items.Count||shop.Stock.Items[row.Index] is not {} projected||
                   !Matches(row,projected)){Wait("native-583-projection-unverified",w.Tick);return;}
                Note("native-row",$"QA_A_VIEW_NATIVE_ROW tick={w.Tick} seller={seller} buyer={buyer} row={row.Index} record={row.Record} item={row.Name} nativeQty={row.Quantity} nativeUnitPrice={row.UnitPrice} buyerCats={view.PlayerMoney} sellerCats={view.ShopMoney} affordable={view.PlayerMoney>=row.UnitPrice} depotState={depot} noDepotAuthority=True noWrites=True noPurchase=True");
                if(!TryShelf(w,data,shop,active,projected,out long shelf)){Wait("physical-shelf-unknown",w.Tick);return;}
                bool exact=shelf==1&&row.UnitPrice==3206&&view.PlayerMoney==897&&view.ShopMoney==17435;
                if(exact&&!row.Stolen&&!row.Unique&&!row.Container&&row.Lock is null&&view.Stock.Count(x=>x.Token==row.Token||x.Index==row.Index)==1)
                    NativeGeometryQa.Observe(bc,projected,shop.Stock,observedFixtures,w.Tick,()=>ReferenceEquals(trade.PublishTrade(),view)&&
                       ReferenceEquals(winView.GetValue(win),view)&&winOpen.GetValue(win) is true&&ReferenceEquals(winSeat.GetValue(win),seat)&&
                       seat.Held is null&&view.Held is null&&view.PlayerMoney==897&&purse.Money==897&&view.ShopMoney==17435&&owned.Money==17435&&
                       row.Index>=0&&row.Index<shop.Stock.Items.Count&&ReferenceEquals(shop.Stock.Items[row.Index],projected)&&Matches(row,projected)&&
                       TryShelf(w,data,shop,active,projected,out long currentShelf)&&currentShelf==1,log);
                else Wait("geometry-exact-native-single-row",w.Tick);
                log($"QA_A_VIEW_QUOTE tick={w.Tick} exactExpected={exact} counter={Counter} seller={seller} sellerStable={Seller} sellerFaction={sellerOwner} buyer={buyer} buyerStable={Buyer} row={row.Index} record={row.Record} item={row.Name} nativeQty={row.Quantity} physicalShelf={shelf} nativeUnitPrice={row.UnitPrice} buyerCats={view.PlayerMoney} sellerCats={view.ShopMoney} affordable={view.PlayerMoney>=row.UnitPrice} depotState={depot} noDepotAuthority=True noWrites=True noPurchase=True");
                done=true;
            }catch(Exception e){Wait("observer:"+e.GetBaseException().GetType().Name,w.Tick);}
        }
        static bool Matches(TradeItemView r,ItemInstance v)=>r.Record==v.Record&&r.Material==v.MaterialId&&r.Quantity==v.Quantity&&
            r.Section==v.Section&&r.X==v.X&&r.Y==v.Y&&r.Rotated==v.Rotated&&r.Charges==v.Charges&&
            r.MaxCharges==v.MaxCharges&&r.Quality==v.Quality&&r.Level==v.Level&&string.IsNullOrEmpty(v.Tags)&&
            v.Mark==StolenMark.None&&v.Contents is null&&!v.Unique&&!v.Death&&v.Lock is null;
        static bool SameVariant(ItemInstance a,ItemInstance b)=>a.Record==b.Record&&a.MaterialId==b.MaterialId&&a.Type==b.Type&&
            a.CompanyId==b.CompanyId&&a.ColourId==b.ColourId&&a.ModTag==b.ModTag&&a.Quality==b.Quality&&a.Level==b.Level&&
            a.Crafter==b.Crafter&&a.CrafterClan==b.CrafterClan&&a.CrafterPlayers==b.CrafterPlayers&&a.Uniform==b.Uniform&&
            a.Charges==b.Charges&&a.MaxCharges==b.MaxCharges&&a.LimbDamage==b.LimbDamage&&a.LimbWear==b.LimbWear&&
            a.LimbStun==b.LimbStun&&a.ItemFunction==b.ItemFunction&&a.Quantity>0&&!a.Unique&&!a.Death&&
            a.Lock is null&&a.Contents is null&&a.Mark==b.Mark&&a.Tags==b.Tags;
        // Active physical fixtures are counted independently of the trade projection.
        static bool TryShelf(World w,Meitou.Simulation.Population.PopulationData data,Shop shop,
            IReadOnlyCollection<ZoneCoordinate> active,ItemInstance projected,out long amount)
        {
            amount=0;
            if(shop.Containers.Count is <1 or >1024)return false;
            var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance){shop.Stock};
            foreach(var key in shop.Containers){
                if(w.Fixtures.Find(key) is not {Contents:{} g} f||!seen.Add(g)||
                   f.Owner>=0&&data.FactionId(f.Owner)!=Owner||!active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||
                   g.Items.Count>4096)return false;
                foreach(var item in g.Items.Where(x=>x.Record==Product)){
                    if(!SameVariant(item,projected))return false;
                    amount+=item.Quantity;
                }
            }
            return true;
        }
    }
}
