using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

// Isolated gameplay probe: two seeded containers are declared test inputs, not production behavior.
internal sealed class PorterLossProbe(Action<string> log,string save,string chest) : ITickSystem, IModSaveData
{
    const string Item="209-gamedata.base", Shop="18.35:17-rebirth-INGAME";
    const int Faction=23, Town=247;
    const float Reach=52;
    string? counter,store;
    int squadId=-1;
    ulong porterId,sellerIdentity,buyerIdentity;
    bool replaying;
    sealed record TransitStamp(ulong Porter,ulong Seller,ulong Buyer,long Money,long Merchant,long Initial,long Quote,byte[] Ledger);
    TransitStamp? savedTransit;
    ShopPorterLedger? savedLedger;
    string? recovery;
    long lossTick;
    bool ordered,packed,done;
    long money,merchant,initial,lastPosition;
    string? last;
    ScopedShopPorter? worker;
    ShopPorterStatus? status;
    PorterOrderCommand? original;

    internal static void Register(ModContext c)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_PORTER_FIXTURE") is not {Length:>0} p ||
           !Path.IsPathFullyQualified(p) || !Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
           Environment.GetEnvironmentVariable("BRIDGE_QA_PORTER_CHEST") is not {Length:>0} fcs)return;
        c.AddSystem("porter-gameplay-proof",_=>new PorterLossProbe(c.Log,p,fcs),SystemAnchor.End);
    }

    static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Item).Sum(i=>(long)i.Quantity);
    static ItemInstance Seed(int n)=>new(){Record=Item,Quantity=n,Width=2,Height=1,StackLimit=1,Section="main"};
    void Say(string why)
    {
        if(last==why)return;
        last=why;log("QA_PORTER_LIVE_GATE "+why);
    }
    void Fail(string why){done=true;log("QA_PORTER_LIVE_END pass=False "+why);}

    public void Write(Stream stream)
    {
        using var output=new BinaryWriter(stream,System.Text.Encoding.UTF8,leaveOpen:true);
        if(!ordered || !packed || done || worker is null || original is null){output.Write((byte)0);return;}
        using var payload=new MemoryStream();
        worker.Write(payload);
        var bytes=payload.ToArray();
        output.Write((byte)1); output.Write(porterId);output.Write(sellerIdentity);output.Write(buyerIdentity);
        output.Write(money);output.Write(merchant);output.Write(initial);output.Write(original.Quote);
        output.Write(bytes.Length);output.Write(bytes);
    }

    public void Read(Stream stream)
    {
        using var input=new BinaryReader(stream,System.Text.Encoding.UTF8,leaveOpen:true);
        try
        {
            if(input.ReadByte()!=1)return;
            var porter=input.ReadUInt64();var seller=input.ReadUInt64();var buyer=input.ReadUInt64();
            var money=input.ReadInt64();var merchant=input.ReadInt64();var initial=input.ReadInt64();var quote=input.ReadInt64();
            int len=input.ReadInt32();
            if(porter==0 || seller==0 || buyer==0 || money<25 || merchant<0 || initial<0 || quote<0 ||
               len is <1 or >4096 || input.ReadBytes(len) is not {} bytes || bytes.Length!=len || stream.ReadByte()!=-1)
            {Fail("invalid saved QA order metadata");return;}
            savedTransit=new(porter,seller,buyer,money,merchant,initial,quote,bytes);
        }
        catch(EndOfStreamException){Fail("truncated saved QA order metadata");}
    }

    public void SlowWorld(World w)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_COLD_BOX") is {Length:>0} key) {
            if(done || !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase) || w.Tick<180 || w.Machines.Find(key) is not {Storage:{} grid})return;
            var kits=grid.Items.Where(i=>i.Record==Item).ToArray();
            bool pass=kits.Length==2 && kits.All(i=>i.Quantity==1 && i.Charges==1 && i.MaxCharges==150) && (kits[0].X,kits[0].Y)!=(kits[1].X,kits[1].Y);
            done=true; log($"QA_COLD_KIT_END pass={pass} sameBox={key} qty={kits.Sum(i=>i.Quantity)} charges={string.Join(",",kits.Select(i=>i.Charges))}");return;
        }
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase) ||
           w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<ConstructionSystem>() is not {} build ||
           w.SystemOf<ProductionSystem>() is not {} prod)return;
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_PORTER_RESUME")=="1" && savedTransit is null){Fail("saved QA order block missing; refused to seed stock");return;}
        var seller=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Shop);
        if(seller is not {Faction:Faction} || !w.Characters.TryResolveNext(seller.Leader,out int merchantSlot))return;
        if(w.Players.Seats[0].Selection.Distinct().ToArray() is not [var player] ||
           !w.Characters.TryResolveNext(player,out int playerSlot) ||
           w.Characters.Cold(playerSlot) is not {IsPlayer:true,Inventory:{} bag}){Say("select exactly one QA buyer");return;}
        var sellerPosition=w.Characters.Next[merchantSlot].Position;
        if(savedTransit is null && Vector3.Distance(w.Characters.Next[playerSlot].Position,sellerPosition)>Reach){Say($"buyer far from Ribs x={sellerPosition.X} z={sellerPosition.Z}");return;}
        if(savedTransit is {} checkpoint && worker is null)
        {
            if(w.LastingIds.Find(new LastingId(checkpoint.Seller))!=seller.Leader ||
               w.LastingIds.Find(new LastingId(checkpoint.Buyer))!=player){Fail("buyer or seller identity changed");return;}
            var who=w.LastingIds.Find(new LastingId(checkpoint.Porter));
            if(!w.Characters.TryResolveNext(who,out int carrierSlot) ||
               w.Characters.Cold(carrierSlot) is not {IsPlayer:false,Faction:Faction,Inventory:{} carried} ||
               w.Squads.Find(w.Characters.Cold(carrierSlot)!.SquadId) is not {} group ||
               group.Leader!=who || w.Platoons.Find(group.PlatoonId) is not {ModSpawned:true,State:PlatoonState.Loaded,HoldOwner:"living-economy-bridge"} resumed){Say("resume waiting for stable porter");return;}
            counter="1-zone18.35-INGAME";store="2-zone18.35-INGAME";
            if(w.Buildings.Find(counter) is not {Complete:true,TownBuilt:true,Owner:Faction,TownSiteIndex:Town} rb1 ||
               w.Buildings.Find(store) is not {Complete:true,TownBuilt:true,Owner:Faction,TownSiteIndex:Town} rb2){
                Say("resume waiting for exact owned bins");return;}
            if(prod.Ensure(w,rb1) is not {Storage:{} nowShelf} || prod.Ensure(w,rb2) is not {Storage:{} nowStore}){
                Say("resume waiting for native containers");return;}
            if(Count(carried)!=2 || Count(nowShelf)!=0 || Count(nowStore)!=0 || Count(bag)!=checkpoint.Initial+3 ||
               w.Player.Money!=checkpoint.Money-15 || seller.Money!=checkpoint.Merchant+15){Fail("native cargo/stock or wallet differs after restart");return;}
            porterId=checkpoint.Porter;sellerIdentity=checkpoint.Seller;buyerIdentity=checkpoint.Buyer; squadId=resumed.Id;
            money=checkpoint.Money;merchant=checkpoint.Merchant;initial=checkpoint.Initial;status=new();
            savedLedger=new ShopPorterLedger(Item,porterId,3,0);
            worker=new(new ShopPorterSettings(save,counter,store,Item,porterId,3,0,3,Reach,sellerIdentity,5),
                savedLedger,status,log);
            using(var ledger=new MemoryStream(checkpoint.Ledger,writable:false))worker.Read(ledger);
            worker.Ready(w,true);
            original=new(player,5,3,2,checkpoint.Quote,counter){Tick=w.Tick};
            packed=ordered=replaying=true;
            log(FormattableString.Invariant($"QA_PORTER_OBSERVER counterX={rb1.Position.X} counterZ={rb1.Position.Z} sellerX={sellerPosition.X} sellerZ={sellerPosition.Z}"));
            log($"QA_PORTER_COLD_READY same={porterId} cargo={Count(carried)} stock={Count(nowStore)} buyerDelta={Count(bag)-initial} debit={money-w.Player.Money}");
            return;
        }
        if(counter is null || store is null)
        {
            Vector3 buyerPosition=w.Characters.Next[playerSlot].Position;
            var center=new Vector2(buyerPosition.X,buyerPosition.Z);
            var positions=new System.Collections.Generic.List<Vector3>();
            foreach(float distance in new[]{12f,24f,42f,65f,95f,130f,155f})
                for(int direction=0;direction<16;direction++)
                {
                    float angle=direction*MathF.Tau/16;
                    var point=center+new Vector2(MathF.Cos(angle),MathF.Sin(angle))*distance;
                    if(WalkableSpots.Nearest(w.Walkability,point,out var at,25) &&
                       WalkableSpots.GroundLevel(w.Walkability,at) is {} y)
                    {
                        var result=new Vector3(at.X,y,at.Y);
                        if(!positions.Any(x=>Vector3.DistanceSquared(x,result)<4))positions.Add(result);
                    }
                }
            var pairs=(from first in positions where Vector3.Distance(first,buyerPosition)<Reach-5 &&
                      Vector3.Distance(first,sellerPosition)<Reach-5
                       from second in positions let distance=Vector3.Distance(first,second)
                       where distance>2*Reach+5 && distance<Reach+86 && MathF.Abs(first.Y-second.Y)<20
                       orderby distance, Vector3.DistanceSquared(first,buyerPosition)
                       select (first,second)).Take(1).ToArray();
            if(pairs is not [(var ca,var cb)]){Say($"no walkable QA container pair candidates={positions.Count}");return;}
            var aa=new Vector2(ca.X,ca.Z);
            log($"QA_PORTER_POS picked {ca} and {cb} distance={Vector3.Distance(ca,cb)}");
            var prior=w.Buildings.All.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            build.Inputs(w,[new DebugPlacePlayerBuildings([
                 new PlannedBuilding(chest,ca,Quaternion.Identity){TownOwned=true},
                 new PlannedBuilding(chest,cb,Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
            var sites=w.Buildings.All.Where(x=>!prior.Contains(x.Id) && x.TownBuilt && x.Complete &&
                 x.Owner==Faction && x.TownSiteIndex==Town && x.Record==chest).OrderBy(x=>Vector3.DistanceSquared(x.Position,ca)).ToArray();
            if(sites is not [var shelfSite,var depotSite]){Fail("not exactly two native town-owned storage candidates");return;}
            counter=shelfSite.Id;store=depotSite.Id;
            if(prod.Ensure(w,shelfSite) is not {Storage:{} sh} sm || !sm.Data.IsStorage || !sm.Data.Accepts(Item,FcsRecordType.Item) ||
               prod.Ensure(w,depotSite) is not {Storage:{} ds} dm || !dm.Data.IsStorage || !dm.Data.Accepts(Item,FcsRecordType.Item) ||
               ReferenceEquals(sh,ds) || Count(sh)!=0 || Count(ds)!=0){Fail("physical bandage fixture rejected");return;}
            squadId=pop.SpawnPlatoon(w,Faction,"51321-rebirth.mod",Town,aa,6,16,money:0,maxMembers:1);
            if(squadId<0){Fail("native porter spawn refused");return;}
            log($"QA_PORTER_FIXTURE counter={counter} warehouse={store} empty={Count(sh)}+{Count(ds)} native={squadId}");
            return;
        }
        if(w.Machines.Find(counter) is not {Storage:{} shelf} ||
           w.Machines.Find(store) is not {Storage:{} warehouse} ||
           w.Platoons.Find(squadId) is not {State:PlatoonState.Loaded} p ||
           w.Squads.Find(p.SquadId) is not {} squad || !w.Characters.TryResolveNext(squad.Leader,out int slot) ||
           w.Characters.Cold(slot) is not {Inventory:{} cargo})return;
        if(worker is null)
        {
            if(!PopulationSystem.HoldPlatoon(w,p.Id,"living-economy-bridge",true)){Fail("cannot claim dedicated QA porter; existing owner untouched");return;}
            var sellerId=w.LastingIds.GetOrGive(seller.Leader).Value; sellerIdentity=sellerId; buyerIdentity=w.LastingIds.GetOrGive(player).Value;
            porterId=w.LastingIds.GetOrGive(squad.Leader).Value;
            status=new();
            worker=new(new ShopPorterSettings(save,counter,store,Item,porterId,3,0,3,Reach,sellerId,5),
                new ShopPorterLedger(Item,porterId,3,0),status,log);
            worker.Ready(w,true);
            money=w.Player.Money;merchant=seller.Money;initial=Count(bag);
            var capacity=bag.Copy();
            bool buyerFits=true;
            for(int i=0;i<5;i++)buyerFits &= capacity.Add(Seed(1));
            long starting=Count(cargo);
            log($"QA_PORTER_CAPACITY buyerWallet={money} buyerFits={buyerFits} carrierStarter={starting} buyerStarter={initial}");
            if(money<25 || !buyerFits || starting>3){Fail("buyer funds/capacity or unsupported porter starter count");return;}
            if(Count(shelf)!=0 || Count(warehouse)!=0){Fail("test storage was populated by another source");return;}
            // QA setup only: the newly spawned porter contributes starting medkits to the seeded counter,
            // so no personal kit remains in the designated carrier's working inventory during the test.
            foreach(var lot in cargo.Items.Where(x=>x.Record==Item).ToArray())
                if(!InventoryTransfer.TryMove(cargo,lot,shelf,lot.Quantity)){Fail("starter kit could not be moved to test stock");return;}
            for(int i=(int)starting;i<3;i++)if(!shelf.Add(Seed(1))){Fail("counter seed failed");return;}
            for(int i=0;i<2;i++)if(!warehouse.Add(Seed(1))){Fail("warehouse seed failed");return;}
            if(Count(shelf)!=3 || Count(warehouse)!=2 || Count(cargo)!=0){Fail("test inventory totals differ");return;}
            log($"QA_PORTER_SEEDED shelf={Count(shelf)} warehouse={Count(warehouse)} cleanCarrier={Count(cargo)}");
        }
        if(replaying)
        {
            if(recovery is null)
            {
                var current=w.Characters.Next[slot].Position;
                var planned=new Vector2(current.X+28,current.Z+23);
                if(!WalkableSpots.Nearest(w.Walkability,planned,out var spot,38) ||
                   WalkableSpots.GroundLevel(w.Walkability,spot) is not {} y)return;
                var beforeSites=w.Buildings.All.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
                build.Inputs(w,[new DebugPlacePlayerBuildings([
                    new PlannedBuilding(chest,new Vector3(spot.X,y,spot.Y),Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
                var box=w.Buildings.All.SingleOrDefault(x=>!beforeSites.Contains(x.Id)&&x.Record==chest&&x.TownBuilt&&
                    x.Owner==Faction&&x.TownSiteIndex==Town&&x.Complete);
                if(box is null || prod.Ensure(w,box) is not {Storage:{}} || box.Id==counter || box.Id==store)
                    {Fail("independent empty recovery box not available");return;}
                recovery=box.Id;
                return;
            }
            if(w.Machines.Find(recovery) is not {Storage:{} recovered} || savedLedger is null)return;
            if(lossTick==0)
            {
                if(Count(cargo)!=2 || Count(recovered)!=0 || Count(shelf)!=0 || Count(warehouse)!=0)
                    {Fail("saved loss fixture started with wrong cargo");return;}
                var physical=cargo.Items.Where(x=>x.Record==Item).ToArray();
                var setupBefore=Count(recovered);
                foreach(var lot in physical)
                {
                    int units=lot.Quantity;long fromBefore=Count(cargo),toBefore=Count(recovered);
                    var copy=recovered.Copy();var unit=lot.Copy();unit.Section="main";unit.Quantity=units;
                    bool trial=copy.Add(unit);
                    var direct=recovered.Copy();bool addTo=direct.AddTo("main",lot.Copy());
                    string Describe(Inventory inv)=>string.Join("|",inv.Items.Select(i=>$"{i.Record} q={i.Quantity} sec={i.Section} pos={i.X},{i.Y} max={i.StackLimit} charges={i.Charges}/{i.MaxCharges} lock={i.IsLocked} owner={i.Owner}"));
                    log($"QA_PORTER_TRANSFER_TRIAL lot={lot.Record} stack={lot.StackLimit} charges={lot.Charges}/{lot.MaxCharges} returned={trial} copyCount={Count(copy)} direct={addTo}/{Count(direct)} actualBefore=[{Describe(recovered)}] copy=[{Describe(copy)}] direct=[{Describe(direct)}]");
                    bool moved=InventoryTransfer.TryMove(cargo,lot,recovered,units);
                    log($"QA_PORTER_TRANSFER_AFTER source=[{Describe(cargo)}] actualAfter=[{Describe(recovered)}]");
                    log($"QA_PORTER_LOSS_MOVE moved={moved} requested={units} carrier={fromBefore}->{Count(cargo)} recovery={toBefore}->{Count(recovered)} size={lot.Width}x{lot.Height}");
                    if(!moved){Fail("physical loss transfer rejected");return;}
                }
                long nested=cargo.Backpack?.Contents?.Items.Where(x=>x.Record==Item).Sum(x=>(long)x.Quantity)??0;
                long recNested=recovered.Backpack?.Contents?.Items.Where(x=>x.Record==Item).Sum(x=>(long)x.Quantity)??0;
                if(Count(cargo)!=0 || nested!=0 || Count(recovered)+recNested!=setupBefore+2)
                    {Fail($"physical loss not measured main={Count(cargo)} backpack={nested} escrow={Count(recovered)} escrowBackpack={recNested}");return;}
                lossTick=w.Tick;
                log($"QA_PORTER_LOST_CARGO worker={porterId} box={recovery} carrier=2->0 independentBox=0->2 debitBefore={money-w.Player.Money}");
            }
            worker.SlowWorld(w);
            if(w.Tick-lossTick<900)return;
            if(original is not null)worker.Inputs(w,[original]);
            bool pending=savedLedger.Save().Active.Any(x=>x.AtCounter>0||x.AtWarehouse>0||x.InTransit>0);
            bool ok=!pending && Count(recovered)==2 && Count(cargo)==0 && Count(warehouse)==0 && Count(shelf)==0 &&
                 Count(bag)==initial+3 && w.Player.Money==money-15 && seller.Money==merchant+15;
            done=true;log($"QA_PORTER_LOSS_END pass={ok} same={porterId} recovered={Count(recovered)} stock={Count(warehouse)} cargo={Count(cargo)} buyerDelta={Count(bag)-initial} debit={money-w.Player.Money} credit={seller.Money-merchant} pending={pending}");
            return;
        }
        if(packed && !replaying)return;
        worker.SlowWorld(w);
        if(!ordered && status?.Offer is {Stock:{AtCounter:3,AtWarehouse:2},Revision:var rev})
        {
            original=new(player,5,3,2,rev,counter){Tick=w.Tick};
            worker.Inputs(w,[original]);ordered=true;
            bool ok=Count(shelf)==0 && Count(bag)==initial+3 && Count(warehouse)==2 && Count(cargo)==0 &&
                 w.Player.Money==money-15 && seller.Money==merchant+15;
            log($"QA_PORTER_NOW pass={ok} purchased={Count(bag)-initial} debit={money-w.Player.Money} credit={seller.Money-merchant}");
            if(!ok){Fail("first physical handoff missing");return;}
        }
        if(ordered && !packed && Count(cargo)==2 && Count(warehouse)==0)
        {
            packed=true;
            bool ok=Count(bag)==initial+3 && w.Player.Money==money-15;
            log($"QA_PORTER_PACKED pass={ok} porter={porterId} cargo={Count(cargo)} debit={money-w.Player.Money} position={w.Characters.Next[slot].Position}");
            if(!ok){Fail("charged in transit");return;}
        }
        if(ordered && w.Tick-lastPosition>=1500)
        {
            lastPosition=w.Tick;
            log($"QA_PORTER_ROUTE tick={w.Tick} npc={w.Characters.Next[slot].Position} cargo={Count(cargo)} stock={Count(warehouse)} playerDelta={Count(bag)-initial} debit={money-w.Player.Money}");
        }
        if(packed && Count(bag)==initial+5)
        {
            worker.Inputs(w,[original!]);
            bool ok=Count(bag)==initial+5 && Count(warehouse)==0 && Count(shelf)==0 && Count(cargo)==0 &&
                 w.Player.Money==money-25 && seller.Money==merchant+25;
            done=true;log($"QA_PORTER_LIVE_END pass={ok} identity={porterId} physicalTotal=5 counter={Count(shelf)} warehouse={Count(warehouse)} cargo={Count(cargo)} debit={money-w.Player.Money} credit={seller.Money-merchant} replayed=true");
        }
    }
}
