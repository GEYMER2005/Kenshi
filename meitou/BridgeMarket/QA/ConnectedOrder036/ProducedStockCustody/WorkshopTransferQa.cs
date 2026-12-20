using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

public sealed class WorkshopTransferQa : IMod
{
    sealed record Fixture(string ProducerSite,string ProducerRecord,string DepotSite,string DepotRecord,string Product,ulong Carrier);
    public void Initialize(ModContext ctx)
    {
        var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
        if(mode is not ("workshop_transfer" or "workshop_transfer_empty" or "workshop_transfer_cold" or "workshop_transfer_empty_cold")||
           Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is not {} save||
           !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits")return;
        try{
            var path=Path.Combine(ctx.Folder,"workshop-transfer-fixture.json");
            if(!File.Exists(path)||new FileInfo(path).Length is <=0 or >4096)
                throw new InvalidDataException("missing or oversized fixture");
            var f=JsonSerializer.Deserialize<Fixture>(File.ReadAllText(path),new JsonSerializerOptions{
                RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
            if(f is null||f.Carrier==0||f.ProducerSite==f.DepotSite||
               new[]{f.ProducerSite,f.ProducerRecord,f.DepotSite,f.DepotRecord,f.Product}
                 .Any(x=>string.IsNullOrWhiteSpace(x)||x.Length>256||x.Any(char.IsControl)||x!=x.Trim()))
                throw new InvalidDataException("invalid exact fixture identity");
            ctx.AddSystem("workshop-output-physical-transfer-qa",_=>new Probe(save,mode,f,ctx.Log),SystemAnchor.End);
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException){
            ctx.LogError("WORKSHOP_TRANSFER_END pass=False invalid fixture: "+e.Message);
        }
    }

    sealed class Probe(string save,string mode,Fixture f,Action<string> log):ITickSystem
    {
        enum Phase { Initial, Withdraw, Travel, Deposit }
        Phase phase;
        bool ended;
        long issuedAt,nextWalk,start=-1;
        long wallet, squadWallet;
        ItemInstance? tracedItem;
        void End(bool ok,string detail){ended=true;log($"WORKSHOP_TRANSFER_END pass={ok} {detail}");}
        static bool Near(World w,Vector3 from,Vector3 to)=>
            Vector3.Distance(from,to)<=42&&MathF.Abs(from.Y-to.Y)<=16&&
            string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(to,8),StringComparison.Ordinal);
        public void SlowWorld(World w)
        {
            if(ended||w.Tick<150||w.Settings.Server is not null||w.Players.Seats.Count!=1||
               !string.Equals(w.Start.SaveFolder,save,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return;
            if(start<0)start=w.Tick;
            if(w.Tick-start>8500){End(false,"timed out without mutating stock directly");return;}
            var actor=w.LastingIds.Find(new(f.Carrier));
            if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var i)||
               w.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false},InCombat:false,Inventory:{} bag} c||
               w.Squads.Find(c.SquadId) is not {} squad||
               w.Buildings.Find(f.ProducerSite) is not {Complete:true,Destroyed:false} producer||
               w.Buildings.Find(f.DepotSite) is not {Complete:true,Destroyed:false} depot||
               w.Machines.Find(f.ProducerSite) is not {Craft:null,Data.Unattended:true,Output:{} output,PowerOn:false} machine||
               w.Machines.Find(f.DepotSite) is not {Data.IsStorage:true,ShopStock:false,Storage:{} store} depotMachine)return;
            if(producer.Record!=f.ProducerRecord||depot.Record!=f.DepotRecord||
               producer.Owner!=w.Player.Faction||depot.Owner!=w.Player.Faction||c.Faction!=w.Player.Faction||
               ReferenceEquals(machine,depotMachine)||ReferenceEquals(store,bag)||ReferenceEquals(store,bag.Backpack?.Contents)||
               output.Recipe.Item!=f.Product){
                End(false,"wrong live recipe, actor, or physical depot");return;
            }
            if(w.ActiveZones?.Contains(producer.Zone)!=true||w.ActiveZones?.Contains(depot.Zone)!=true)return;
            var here=w.Characters.Next[i].Position;
            var own=bag.All().Where(x=>x.Record==f.Product).ToArray();
            var stored=store.All().Where(x=>x.Record==f.Product).ToArray();
            var bagCount=own.Sum(x=>(long)x.Quantity);
            var depotCount=stored.Sum(x=>(long)x.Quantity);
            var counts=(output.Count,bagCount,depotCount);
            void Trace(string label)=>log($"WORKSHOP_TRANSFER {label} actor={f.Carrier} producer={producer.Id} depot={depot.Id} product={f.Product} physical={counts} wallets={w.Player.Money}/{squad.Money}");
            if(mode is "workshop_transfer_cold" or "workshop_transfer_empty_cold"){
                Trace("after-cold-live");
                End(counts==(0,0L,mode=="workshop_transfer_cold"?1L:0L),"read-only cold observation; separately check archive, variant, wallets and process provenance");
                return;
            }
            if(phase==Phase.Initial){
                if(!Near(w,here,producer.Position)){
                    var target=producer.Position;
                    if(w.Tick>=nextWalk&&c.OrderQueue.Count==0&&w.Walkability.FloorNear(target.X,target.Z,target.Y,18) is {} floor){
                        nextWalk=w.Tick+300;
                        var order=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:floor);
                        log($"WORKSHOP_TRANSFER approach-producer verdict={order.Verdict}");
                    }
                    return;
                }
                if(counts!=(mode=="workshop_transfer_empty"? (0,0L,0L):(1,0L,0L))){
                    End(false,"unexpected native starting quantities");return;
                }
                wallet=w.Player.Money;squadWallet=squad.Money;
                Trace("before-withdraw");
                w.Defer(new TakeFromMachine(actor,producer.Id,Slot:-2,Count:1){Tick=w.Tick+1});
                phase=Phase.Withdraw;issuedAt=w.Tick;return;
            }
            if(wallet!=w.Player.Money||squadWallet!=squad.Money){End(false,"purse changed");return;}
            if(phase==Phase.Withdraw){
                if(mode=="workshop_transfer_empty"){
                    if(counts!=(0,0L,0L)){End(false,"empty source unexpectedly changed native stock");return;}
                    if(w.Tick-issuedAt>=150){Trace("empty-control");End(true,"no withdrawal");}
                    return;
                }
                if(counts==(1,0L,0L)&&w.Tick-issuedAt<150)return;
                if(counts!=(0,1L,0L)||own.Length!=1||!BagCandidate(own[0],depotMachine)){
                    End(false,"native withdrawal or exact variant premise failed");return;
                }
                tracedItem=own[0];Trace("after-withdraw");phase=Phase.Travel;
            }
            if(phase==Phase.Travel){
                if(counts!=(0,1L,0L)||own.Length!=1||!ReferenceEquals(own[0],tracedItem)){
                    End(false,"in-transit lot changed");return;
                }
                if(!Near(w,here,depot.Position)){
                    var target=depot.Position;
                    if(w.Tick>=nextWalk&&c.OrderQueue.Count==0&&w.Walkability.FloorNear(target.X,target.Z,target.Y,18) is {} floor){
                        nextWalk=w.Tick+300;
                        var order=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:floor);
                        log($"WORKSHOP_TRANSFER approach verdict={order.Verdict}");
                    }
                    return;
                }
                var item=own[0];
                var token=new InventoryItemToken(-1,item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality)
                    {ModTag=item.ModTag,Tags=item.Tags};
                w.Defer(new PutInMachine(actor,token,depot.Id,Slot:-1,X:-1,Count:1){Tick=w.Tick+1});
                phase=Phase.Deposit;issuedAt=w.Tick;return;
            }
            if(counts==(0,1L,0L)&&w.Tick-issuedAt<150)return;
            Trace("after-deposit-live");
            End(counts==(0,0L,1L)&&stored.Length==1&&tracedItem is not null&&SameVariant(tracedItem,stored[0]),
                "live trace only; persist with an external QA save and verify the cold archive separately");
        }
        static bool BagCandidate(ItemInstance item,Machine depot)=>
            item.Quantity==1&&!item.Unique&&!item.IsLocked&&item.Contents is null&&string.IsNullOrEmpty(item.Tags)&&
            depot.Data.TakesByHand(item.Record,item.Type);
        static bool SameVariant(ItemInstance a,ItemInstance b)=>
            a.Record==b.Record&&a.Type==b.Type&&a.MaterialId==b.MaterialId&&a.CompanyId==b.CompanyId&&
            a.ColourId==b.ColourId&&a.Charges==b.Charges&&a.MaxCharges==b.MaxCharges&&a.Quality==b.Quality&&
            a.Tags==b.Tags&&a.Mark==b.Mark&&a.Crafter==b.Crafter&&a.Level==b.Level&&a.CrafterClan==b.CrafterClan&&
            a.CrafterPlayers==b.CrafterPlayers&&a.Uniform==b.Uniform&&a.ItemFunction==b.ItemFunction&&
            a.LimbDamage==b.LimbDamage&&a.LimbWear==b.LimbWear&&a.LimbStun==b.LimbStun&&
            a.Rotated==b.Rotated&&a.Width==b.Width&&a.Height==b.Height&&a.StackLimit==b.StackLimit;
    }
}
