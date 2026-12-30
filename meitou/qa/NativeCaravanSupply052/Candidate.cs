using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LebQa.Caravan;
internal static class Candidate
{
    internal sealed record Town(string Instance,string Record,string Owner,int Index);
    internal sealed record Scope(string Lineage,string Generation,string CarrierOwner,Town Origin,Town Destination,
        string Recipient,string RecipientOwner,string Sku,bool CrossOwnerConsent,bool Enabled=false);
    internal sealed record Member(CharacterId Id,CharacterCold Cold,Vector3 Position,bool Qualified);
    internal sealed record Row(Member Member,Inventory Grid,ItemInstance Item,int Qty,int X,int Y,string Variant);
    internal sealed record RowKey(ulong Packer,string Record,int Qty,int X,int Y,string Variant);
    internal sealed record Frame(Squad Crew,Platoon? Platoon,Member Leader,Member[] Members,Row[] Rows,
        string Owner,string Template,string Package,int BoardVersion,long Tick,long Money,int Geo,int Status,int InTown,int Left,int Target,int TraderState,
        bool NativeWild,bool Durable);
    internal sealed record Demand(Town Town,string Owner,string Site,string Data,string Sku,int Room,int Slot,
        object Native,object SlotNative,long Tick,long Version,string Kind,ItemInstance? WitnessLot=null);
    internal sealed record RouteProposal(Town Origin,Town Destination,string CarrierOwner,string[] SkuCandidates,long Tick);
    internal sealed record Offer(Scope Scope,Frame Origin,Frame Travel,Demand Need,int Available,int Proposed,bool Durable);
    internal sealed record ColdSeal(string Lineage,string Generation,string TreeSha,string CarrierOwner,string Template,string Package,
        ulong Leader,ulong[] Members,RowKey[] Cargo,long Money,Town Origin,Town Destination,string Recipient,string Sku);
    internal sealed record Rebind(bool PhysicalCargo,bool FreshNativeRoute,string Reason);
    static bool Text(string x)=>!string.IsNullOrWhiteSpace(x);
    static float TravelXZ(Frame a,Frame b)=>Vector2.Distance(new(a.Leader.Position.X,a.Leader.Position.Z),new(b.Leader.Position.X,b.Leader.Position.Z));
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static bool Unique<T>(IEnumerable<T> rows)=>rows.Distinct().Count()==rows.Count();
    static bool SameTown(Town a,Town b)=>a.Instance==b.Instance&&a.Record==b.Record&&a.Owner==b.Owner;
    static int NativeTown(CampaignTown t)=>t.PlayerTown==0&&t.Nest==0?t.Site:-1;
    static string Variant(ItemInstance i)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new{i.Record,i.Type,i.ItemFunction,i.Quality,i.Level,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,
            markFaction=i.Mark.Faction,markOwner=i.Mark.Owner.ToString(),markSquad=i.Mark.Squad,i.Charges,i.MaxCharges,i.Unique,i.IsLocked,i.Death,i.Rotated,i.Width,i.Height})));
    static bool PlainCargo(ItemInstance i)=>i.Section=="main"&&i.Quantity>0&&!i.Unique&&!i.Death&&!i.IsLocked&&i.Mark.Faction<0&&i.Mark.Owner.IsNone&&i.Mark.Squad<0&&i.Contents is null&&
        i.Type==FcsRecordType.Item&&float.IsFinite(i.Quality)&&float.IsFinite(i.Charges)&&float.IsFinite(i.MaxCharges);

    // actual native objects passed from serial Read; detached tests exercise the
    // same native Blackboard/Squad/Inventory references without creating a world.
    internal static Frame? Observe(Squad crew,Platoon? platoon,Member[] members,string owner,int geographicTown,long tick,bool nativeWild)
    {
        if(!Text(owner)||tick<0||crew.Faction<0||crew.Money<0||crew.Dead||crew.Pinned||crew.HomeBuilding is not null||crew.ShopOwner is not null||
           crew.Shop is not {UsesBags:true,Building:null}||crew.Ai is not {CurrentClass:PackageClass.WanderingTrader,Current:{} pkg,Contract:null} board||
           crew.Withheld.Count!=0||crew.Members.Count is <1 or >64||members.Length!=crew.Members.Count||
           !Unique(crew.Members)||!Unique(members.Select(m=>m.Id))||!crew.Members.All(id=>members.Any(m=>m.Id==id))||
           members.Where(m=>m.Id==crew.Leader).ToArray() is not [var leader]||
           members.Any(m=>!m.Qualified||!Finite(m.Position)||m.Cold.SquadId!=crew.Id||m.Cold.Faction!=crew.Faction||m.Cold.IsPlayer||m.Cold.SlaveState!=0||m.Cold.SlaveOwner>=0||m.Cold.IsImprisoned||
              m.Cold.InCombat||m.Cold.Fleeing||m.Cold.InSomething!=Meitou.Simulation.Locks.HeldState.None||
              !m.Cold.Carrying.IsNone||!m.Cold.CarriedBy.IsNone||m.Cold.OrderQueue.Count!=0))return null;
        if(nativeWild ? platoon is not null||crew.PlatoonId>=0 :
           platoon is null||crew.PlatoonId!=platoon.Id||platoon.SquadId!=crew.Id||platoon.State!=PlatoonState.Loaded||
           platoon.TemplateId!=crew.TemplateId||platoon.Faction!=crew.Faction||platoon.Pinned||platoon.Held||
           platoon.HoldOwner is not null||platoon.ModSpawned||platoon.Campaign is not null||platoon.ModTags.Count!=0||platoon.Guest)return null;
        // Never mistake a window copy, a bag carried in inventory or an aggregate
        // commercial stock total for physical worn-pack cargo.
        var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
        var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
        var rows=new List<Row>();
        foreach(var member in members.OrderBy(m=>m.Id.ToString(),StringComparer.Ordinal))
        {
            if(member.Cold.Inventory is not {} inventory)continue;
            if(inventory.Items.Count(i=>i.Section=="backpack_attach")>1)return null;
            if(inventory.Backpack?.Contents is not {} grid)continue;
            if(ReferenceEquals(grid,crew.Shop.Stock)||!grids.Add(grid))return null;
            if(!Unique(grid.Items.Select(i=>(i.Section,i.X,i.Y))))return null;
            foreach(var item in grid.Items)
            {
                if(!items.Add(item)||item.Quantity<=0||item.Contents is not null||rows.Count>=512)return null;
                rows.Add(new(member,grid,item,item.Quantity,item.X,item.Y,Variant(item)));
            }
        }
        if(!rows.Any(r=>PlainCargo(r.Item)))return null;
        var ids=members.Select(m=>m.Cold.LastingId.Value).ToArray();
        bool durable=!nativeWild&&ids.All(x=>x!=0)&&Unique(ids);
        return new(crew,platoon,leader,members,rows.ToArray(),owner,crew.TemplateId,pkg.Id,board.Version,tick,crew.Money,
            geographicTown,NativeTown(leader.Cold.StatusTown),NativeTown(board.InTown),NativeTown(board.TraderLeft),NativeTown(board.Destination),board.TraderState,nativeWild,durable);
    }
    static bool ValidScope(Scope s)=>s.Enabled&&Text(s.Lineage)&&Text(s.Generation)&&Text(s.CarrierOwner)&&
        Text(s.Origin.Instance)&&Text(s.Origin.Record)&&Text(s.Origin.Owner)&&Text(s.Destination.Instance)&&Text(s.Destination.Record)&&
        Text(s.Destination.Owner)&&s.Origin.Instance!=s.Destination.Instance&&s.Origin.Index!=s.Destination.Index&&
        s.Origin.Index>=0&&s.Destination.Index>=0&&Text(s.Recipient)&&Text(s.RecipientOwner)&&Text(s.Sku)&&
        s.RecipientOwner==s.Destination.Owner&&(s.CrossOwnerConsent||s.CarrierOwner==s.Origin.Owner&&s.CarrierOwner==s.Destination.Owner);

    internal static bool OriginEligible(Scope s,Frame f)=>ValidScope(s)&&f.Owner==s.CarrierOwner&&
        f.Geo==s.Origin.Index&&f.Status==s.Origin.Index&&f.InTown==s.Origin.Index&&
        f.Rows.Any(r=>r.Item.Record==s.Sku&&PlainCargo(r.Item));

    static bool SameCargo(Frame a,Frame b)=>ReferenceEquals(a.Crew,b.Crew)&&ReferenceEquals(a.Platoon,b.Platoon)&&
        a.Owner==b.Owner&&a.Template==b.Template&&a.Package==b.Package&&a.BoardVersion==b.BoardVersion&&a.Money==b.Money&&
        ReferenceEquals(a.Leader.Cold,b.Leader.Cold)&&a.Members.Select(m=>m.Id).SequenceEqual(b.Members.Select(m=>m.Id))&&
        a.Members.Zip(b.Members).All(x=>ReferenceEquals(x.First.Cold,x.Second.Cold))&&
        a.Rows.Length==b.Rows.Length&&a.Rows.Zip(b.Rows).All(x=>
            x.First.Member.Id==x.Second.Member.Id&&ReferenceEquals(x.First.Grid,x.Second.Grid)&&ReferenceEquals(x.First.Item,x.Second.Item)&&
            x.First.Qty==x.Second.Qty&&x.First.X==x.Second.X&&x.First.Y==x.Second.Y&&x.First.Variant==x.Second.Variant);

    // Caller samples every native tick and passes confound=true for any observed
    // trade/refill or discontinuity; the function is a candidate, never a dispatch.
    internal static Offer? Bind(Scope s,Frame origin,Frame travel,Demand need,bool continuousNativeEvidence,bool confound)
    {
        if(!OriginEligible(s,origin)||!continuousNativeEvidence||confound||!SameCargo(origin,travel)||travel.Tick<=origin.Tick||TravelXZ(origin,travel)<=1||
           travel.Left!=s.Origin.Index||travel.Target!=s.Destination.Index||travel.TraderState!=0||
           travel.Geo>=0||travel.Status>=0||travel.InTown>=0||
           !SameTown(need.Town,s.Destination)||need.Town.Index!=s.Destination.Index||need.Owner!=s.RecipientOwner||
           need.Site!=s.Recipient||need.Sku!=s.Sku||need.Tick!=travel.Tick||need.Room<=0||
           need.Version<0||need.Kind is not ("recipe" or "shop")||ReferenceEquals(need.Native,travel.Crew)||ReferenceEquals(need.Native,travel.Crew.Shop)||
           travel.Rows.Any(r=>ReferenceEquals(r.Grid,need.SlotNative)))return null;
        var lots=travel.Rows.Where(r=>r.Item.Record==s.Sku).ToArray();
        if(lots.Length==0||lots.Any(r=>!PlainCargo(r.Item))||lots.Select(r=>r.Variant).Distinct().Count()!=1||
           need.Kind=="shop"&&(need.WitnessLot is null||!lots.Any(r=>ReferenceEquals(r.Item,need.WitnessLot))))return null;
        long total=lots.Sum(r=>(long)r.Qty);
        if(total<=0||total>int.MaxValue)return null;
        return new(s,origin,travel,need,(int)total,Math.Min(need.Room,(int)total),travel.Durable);
    }

    // Read-only candidate suggestion from observed native route, not a permit,
    // continuous movement receipt or transaction. Exact scope selected afterward.
    internal static RouteProposal? Propose(Town originTown,Town destinationTown,Frame origin,Frame departure)
    {
        if(originTown.Instance==destinationTown.Instance||originTown.Index==destinationTown.Index||
           origin.Geo!=originTown.Index||origin.Status!=originTown.Index||origin.InTown!=originTown.Index||
           departure.Tick<=origin.Tick||TravelXZ(origin,departure)<=1||!SameCargo(origin,departure)||departure.Geo>=0||departure.Status>=0||
           departure.InTown>=0||departure.Left!=originTown.Index||departure.Target!=destinationTown.Index||departure.TraderState!=0)return null;
        var sku=departure.Rows.GroupBy(r=>r.Item.Record,StringComparer.Ordinal).Where(g=>g.All(r=>PlainCargo(r.Item))&&
            g.Select(r=>r.Variant).Distinct().Count()==1).Select(g=>g.Key).Order(StringComparer.Ordinal).ToArray();
        return sku.Length is >0 and <=128?new(originTown,destinationTown,departure.Owner,sku,departure.Tick):null;
    }
    // Persistent only within one current live World. No post-cold reuse;
    // all actual native ticks must be adjacent and no trade/refill event may
    // have occurred. A changed native route/roster/stock closes this witness.
    internal sealed class Journey(Scope scope)
    {
        Frame? origin,last; bool departed,closed;
        public string Reason{get;private set;}="await-native-origin";
        public bool Step(Frame? frame,bool confound)
        {
            if(closed)return false;
            if(confound||frame is null){closed=true;Reason="native-frame-or-trade-refill-confound";return false;}
            if(origin is null)
            {
                if(!OriginEligible(scope,frame))return false;
                origin=last=frame;Reason="exact-native-origin-witness";return true;
            }
            if(last is null||frame.Tick!=last.Tick+1||TravelXZ(last,frame)>20||!SameCargo(origin,frame))
            {closed=true;Reason="native-identity-stock-or-tick-gap";return false;}
            bool inOrigin=frame.Geo==scope.Origin.Index&&frame.Status==scope.Origin.Index&&frame.InTown==scope.Origin.Index;
            bool outside=frame.Geo<0&&frame.Status<0&&frame.InTown<0&&frame.Left==scope.Origin.Index&&
                frame.Target==scope.Destination.Index&&frame.TraderState==0;
            if(!departed&&inOrigin){last=frame;return true;}
            if(!outside){closed=true;Reason="native-route-or-intermediate-town";return false;}
            departed=true;last=frame;Reason="exact-native-departure";return true;
        }
        public Offer? Nominate(Demand need)=>!closed&&departed&&origin is {} a&&last is {} b?Bind(scope,a,b,need,true,false):null;
    }
    internal static Demand? Recipe(Town town,string owner,string site,Machine m,string sku,long tick,long version)
    {
        if(owner!=town.Owner||m.Site!=site||m.Data.IsStorage||m.Storage is not null||m.Inputs.Length==0||tick<0||version<0)return null;
        var indexed=m.Inputs.Select((x,i)=>(x,i)).Where(v=>v.x.Item==sku).ToArray();
        if(indexed is not [var exact]||!exact.x.Takes(sku)||!m.FillOrder.Any(x=>ReferenceEquals(x,exact.x))||
            !float.IsFinite(exact.x.Rate)||exact.x.Rate<=0||!float.IsFinite(exact.x.Level)||exact.x.Level<0||
            exact.x.Count<0||exact.x.StrayCount!=0||exact.x.FillRoom<=0||exact.x.Count>exact.x.Recipe.Capacity)return null;
        return new(town,owner,site,m.Data.Id,sku,exact.x.FillRoom,exact.i,m,exact.x,tick,version,"recipe");
    }

    // Only after separately verified unique actual native durable route+receipt.
    // Lasting IDs are read, never allocated. A wild direct squad is not durable.
    internal static ColdSeal? Seal(Offer offer,string sha,bool archiveVerified)
    {
        var f=offer.Travel;
        if(!offer.Durable||!archiveVerified||sha.Length!=64||!sha.All(char.IsAsciiHexDigit))return null;
        var keys=Keys(f);
        return new(offer.Scope.Lineage,offer.Scope.Generation,sha,f.Owner,f.Template,f.Package,f.Leader.Cold.LastingId.Value,
            f.Members.Select(m=>m.Cold.LastingId.Value).Order().ToArray(),keys,f.Money,offer.Scope.Origin,offer.Scope.Destination,offer.Scope.Recipient,offer.Scope.Sku);
    }
    static RowKey[] Keys(Frame f)=>f.Rows.Select(r=>new RowKey(r.Member.Cold.LastingId.Value,r.Item.Record,r.Qty,r.X,r.Y,r.Variant))
        .OrderBy(x=>x.Packer).ThenBy(x=>x.X).ThenBy(x=>x.Y).ThenBy(x=>x.Record,StringComparer.Ordinal).ToArray();
    internal static Rebind Restore(ColdSeal seal,Frame candidate,string lineage,string generation,string reviewedSha,Town actualOrigin,Town actualDestination,bool archiveVerified)
    {
        if(!archiveVerified||!Text(generation)||!candidate.Durable||lineage!=seal.Lineage||generation==seal.Generation||reviewedSha!=seal.TreeSha||
           candidate.Owner!=seal.CarrierOwner||candidate.Template!=seal.Template||candidate.Package!=seal.Package||
           candidate.Leader.Cold.LastingId.Value!=seal.Leader||candidate.Money!=seal.Money||
           !candidate.Members.Select(m=>m.Cold.LastingId.Value).Order().SequenceEqual(seal.Members)||
           !Keys(candidate).SequenceEqual(seal.Cargo)||!SameTown(actualOrigin,seal.Origin)||!SameTown(actualDestination,seal.Destination))
            return new(false,false,"native-custody-identity-or-seal-refused");
        // TraderLeft is explicitly not saved. Even if current blackboard
        // happens to agree, cold cannot prove continuity of the old native leg.
        return new(true,false,"physical-cargo-rebound-fresh-native-origin-required");
    }
}
