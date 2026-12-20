using System;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;
namespace LivingEconomyBridge.Market;
internal sealed class JointFreightSeed(Action<string> log,string save):ITickSystem
{
    const string A="1-zone12.35-INGAME",B="2-zone12.35-INGAME",Supplier="18.35:17-rebirth-INGAME";
    const string Material="12617-nodes_otto.mod",Water="1914-gamedata.base";
    int stage,carrierGroup=-1,porterGroup=-1;
    ulong carrier,porter,seller;
    Vector3 adMerchant,source;
    string? merchantHome;
    string? last;
    void Note(string s){if(last!=s){last=s;log(s);}}
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_JOINT_QA_SEED")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal))return;
        c.AddSystem("joint-freight-seed",_=>new JointFreightSeed(c.Log,p),SystemAnchor.End);
    }
    void Fail(string s){stage=99;log("QA_JOINT_FIXTURE_END pass=False "+s);}
    public void SlowWorld(World w)
    {
        if(stage>=99 || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<TradeSystem>() is not {} trade)return;
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var bi) || w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag})return;
        Vector3 player=w.Characters.Next[bi].Position;
        long Count(Inventory g,string item)=>NativeFreightRoute.Units(g,item);
        if(stage==0)
        {
            var supply=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Supplier && x.Faction==23);
            if(supply?.Shop is not {} merchant || !w.Characters.TryResolveNext(supply.Leader,out var mi) || !w.Characters.IsAlive(supply.Leader))return;
            source=w.Characters.Next[mi].Position;
            if(Vector3.Distance(player,source)>185){Note("QA_JOINT_FIXTURE_WAIT player not at supplier");return;}
            if(carrierGroup<0){
                var spot=Vector3.Lerp(source,player,0.28f);
                carrierGroup=pop.SpawnPlatoon(w,23,"51321-rebirth.mod",247,new Vector2(spot.X,spot.Z),8,22,money:200,maxMembers:1);
                if(carrierGroup<0)Fail("native freight spawner refused");return;
            }
            if(w.Platoons.Find(carrierGroup) is not {State:PlatoonState.Loaded} cp || w.Squads.Find(cp.SquadId) is not {} freight ||
               !w.Characters.TryResolveNext(freight.Leader,out var ci) || !w.Characters.IsAlive(freight.Leader) ||
               w.Characters.Cold(ci) is not {IsPlayer:false,Faction:23,Inventory:{} cargo})return;
            var waters=PhysicalLots036.Of(w,trade,merchant,supply.HomeInteriorShown,Water,1);
            var mats=PhysicalLots036.Of(w,trade,merchant,supply.HomeInteriorShown,Material,1);
            if(waters.Count==0||mats.Sum(x=>(long)x.Lot.Quantity)<2){Note("QA_JOINT_FIXTURE_WAIT supplier stock not available");return;}
            if(Count(cargo,Material)!=0||freight.Money!=200){Fail("freight actor fake or already has target cargo");return;}
            var lot=waters[0];
            long pre=Count(bag,Water);
            if(!InventoryTransfer.TryMove(lot.Grid,lot.Lot,bag,1)||Count(bag,Water)!=pre+1){Fail("existing native water move refused");return;}
            carrier=w.LastingIds.GetOrGive(freight.Leader).Value;
            stage=1;log(FormattableString.Invariant($"QA_JOINT_SQUIN_READY carrier={carrier} shipWallet={freight.Money} supplyWallet={supply.Money} sourceX={source.X} sourceZ={source.Z}"));return;
        }
        if(stage==1)
        {
            if(w.Buildings.Find(A) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:244} warehouseSite ||
               w.Buildings.Find(B) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:244} counterSite ||
               w.Machines.Find(A) is not {Storage:{} warehouse} || w.Machines.Find(B) is not {Storage:{} counter} ||
               Vector3.Distance(player,warehouseSite.Position)>250)return;
            if(Count(warehouse,Material)!=2||Count(counter,Material)!=1||Count(warehouse,Water)!=0||Count(counter,Water)!=0)
            {Fail($"Admag physical inputs changed {Count(warehouse,Material)} {Count(counter,Material)}");return;}
            var closest=w.Squads.All.Where(x=>x.Faction==23 && x.Shop is not null && w.Characters.IsAlive(x.Leader))
               .Select(x=>(Squad:x,Slot:w.Characters.TryResolveNext(x.Leader,out int i)?i:-1))
               .Where(t=>t.Slot>=0&&Vector3.Distance(w.Characters.Next[t.Slot].Position,counterSite.Position)<150)
               .OrderBy(t=>Vector3.DistanceSquared(w.Characters.Next[t.Slot].Position,counterSite.Position)).FirstOrDefault();
            if(closest.Squad?.Shop is not {} shop){Note("QA_JOINT_FIXTURE_WAIT no native Admag seller close to depot");return;}
            if(porterGroup<0){
                porterGroup=pop.SpawnPlatoon(w,23,"51321-rebirth.mod",244,new Vector2(warehouseSite.Position.X,warehouseSite.Position.Z),8,22,money:0,maxMembers:1);
                if(porterGroup<0)Fail("native porter spawner refused");return;
            }
            if(w.Platoons.Find(porterGroup) is not {State:PlatoonState.Loaded} pp || w.Squads.Find(pp.SquadId) is not {} worker ||
               !w.Characters.TryResolveNext(worker.Leader,out var pi) || !w.Characters.IsAlive(worker.Leader) ||
               w.Characters.Cold(pi) is not {IsPlayer:false,Faction:23,Inventory:{} pbag})return;
            if(Count(pbag,Material)!=0 || Count(pbag,Water)!=0){Fail("porter starts with a managed item");return;}
            var found=bag.Items.FirstOrDefault(x=>x.Record==Water&&x.Quantity>0);
            if(found is null || !InventoryTransfer.TryMove(bag,found,warehouse,1) || Count(warehouse,Water)!=1)
            {Fail("test water could not be transferred into warehouse");return;}
            adMerchant=w.Characters.Next[closest.Slot].Position;
            merchantHome=shop.Building;
            seller=w.LastingIds.GetOrGive(closest.Squad.Leader).Value;
            porter=w.LastingIds.GetOrGive(worker.Leader).Value;
            if(seller==0||porter==0||seller==porter||porter==carrier||seller==carrier||merchantHome==Supplier)
            {Fail("joint role and source identities overlap");return;}
            stage=2;log(FormattableString.Invariant($"QA_JOINT_ADMAG_READY seller={seller} porter={porter} merchant={merchantHome} merchantX={adMerchant.X} merchantZ={adMerchant.Z} warehouse=2/1 counter=1/0"));return;
        }
        if(stage==2)
        {
            if(Vector3.Distance(player,source)>185)return;
            var id=w.LastingIds.Find(new LastingId(carrier));
            if(!w.Characters.TryResolveNext(id,out var ci)||!w.Characters.IsAlive(id)||w.Characters.Cold(ci) is not {Inventory:{} cargo})return;
            float radius=Vector3.Distance(w.Characters.Next[ci].Position,source);
            if(radius>95||Count(cargo,Material)!=0){Fail($"freight carrier wandered outside supplier scope ({radius})");return;}
            stage=99;log(FormattableString.Invariant($"QA_JOINT_FIXTURE_END pass=True seller={seller} porter={porter} carrier={carrier} merchant={merchantHome} merchantX={adMerchant.X} merchantZ={adMerchant.Z} freightRange={radius} wallet={w.Player.Money}"));
        }
    }
}
