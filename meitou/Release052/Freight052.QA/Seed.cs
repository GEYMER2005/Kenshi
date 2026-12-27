using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

// Fresh-world fixture only. It never writes positions, spawns NPCs, produces supplies or changes wallets.
public sealed class Freight052SeedMod : IMod
{
    public void Initialize(ModContext ctx)
    {
        if (Environment.GetEnvironmentVariable("LEB052_FREIGHT_STAGE") != "seed" ||
            Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not { } explicitData ||
            !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(explicitData)) ?? "")
                .StartsWith("Kenshi-Freight052-Run-",StringComparison.Ordinal) ||
            !Path.GetFileName(Path.TrimEndingDirectorySeparator(explicitData)).Equals("profile",StringComparison.Ordinal))
            return;
        ctx.AddSystem("freight052-fresh-seed", _ => new Seed(ctx.Log),SystemAnchor.End);
    }

    private sealed class Seed(Action<string> log) : ITickSystem, IWorldReady
    {
        private const int Qty=2;
        private bool imperialFixture;
        private const string Item="1914-gamedata.base", Building="1950-gamedata.base";
        private long next;
        private bool enabled, done;
        private string? depotId, decoyId;
        private string? last;
        public void Ready(World w,bool fromSave)
        {
            imperialFixture=Environment.GetEnvironmentVariable("LEB052_FREIGHT_CITY") == "ShoBattai";
            enabled=w.Settings.Server is null && w.Players.Seats.Count==1 &&
                (imperialFixture ? !fromSave : fromSave && Path.GetFileName(w.Start.SaveFolder) == "Bridge-QA-Freight052");
        }

        public void SlowWorld(World w)
        {
            if (!enabled || done || w.Tick < next) return;
            next=w.Tick+90;
            if (w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<ConstructionSystem>() is not {} build ||
                w.SystemOf<ProductionSystem>() is not {} production) return;
            var town=pop.Data.Sites.SingleOrDefault(x=>imperialFixture ? x.InstanceId=="155-rebirth-INGAME" : x.Index==244);
            if(town is null) { Fail("exact vanilla town is missing");return; }
            int faction=pop.Data.FactionOfSite(town.Index);
            if(faction<0 ||
                (!imperialFixture && faction!=23) || faction==w.Players.Seats[0].Faction.Index)
            { Fail("vanilla town or native owner differs from the selected fixture");return; }
            int townSite=town.Index;
            var chars=w.Characters;
            if (!Enumerable.Range(0,chars.HighWater).Any(i=>chars.Cold(i) is { IsPlayer:true } &&
                Vector2.DistanceSquared(Flat(chars.Next[i].Position),Flat(town.Position))<2000*2000)) return;
            var candidates=w.Platoons.All.Where(p=>p is { State:PlatoonState.Loaded, Pinned:false,Held:false,Campaign:null })
                .Where(p=>p.Faction==faction && !p.ModSpawned && p.SquadId>=0).ToArray();
            if (candidates.Length==0)
            {
                var local=w.Platoons.All.Where(p=>Vector2.DistanceSquared(p.Position,Flat(town.Position))<2000*2000).ToArray();
                var ownerGroups=local.Where(p=>p.Faction==faction).ToArray();
                Wait($"no naturally loaded free town platoon; nearby={local.Length}, owner={faction}, ownerGroups={ownerGroups.Length}, " +
                    $"loaded={ownerGroups.Count(p=>p.State==PlatoonState.Loaded)}, pinned={ownerGroups.Count(p=>p.Pinned)}, " +
                    $"held={ownerGroups.Count(p=>p.Held)}, campaign={ownerGroups.Count(p=>p.Campaign is not null)}, " +
                    $"mod={ownerGroups.Count(p=>p.ModSpawned)}, linked={ownerGroups.Count(p=>p.SquadId>=0)}");
                return;
            }
            if (depotId is null && !Place(w, build, town.Position, faction, townSite)) return;
            if (depotId is not {} depot || decoyId is not {} decoy ||
                w.Buildings.Find(depot) is not { Complete:true, TownBuilt:true } site || site.Owner!=faction || site.TownSiteIndex!=townSite ||
                w.Buildings.Find(decoy) is not { Complete:true, TownBuilt:true } other || other.Owner!=faction || other.TownSiteIndex!=townSite ||
                production.Ensure(w,site) is not { Indoors:false, Storage:{} target } m ||
                production.Ensure(w,other) is not { Indoors:false, Storage:{} reserve } d ||
                !m.Data.IsStorage || !d.Data.IsStorage || !m.Data.Accepts(Item,FcsRecordType.Item) || !d.Data.Accepts(Item,FcsRecordType.Item))
            { Wait("waiting for exact outdoor town warehouses");return; }

            foreach (var p in candidates.OrderBy(x=>Vector2.DistanceSquared(x.Position,Flat(site.Position))))
            {
                if (w.Squads.Find(p.SquadId) is not { Shop:null } squad || squad.Leader.IsNone ||
                    !chars.TryResolveNext(squad.Leader,out int i) || !chars.IsAlive(squad.Leader) ||
                    chars.Cold(i) is not { IsPlayer:false, InCombat:false,Fleeing:false,InSomething:HeldState.None, Inventory:{} cargo } leader ||
                    leader.Faction!=faction || leader.OrderQueue.Count!=0 ||
                    leader.Medical is { Incapacitated:true } || !leader.Carrying.IsNone || !leader.CarriedBy.IsNone) continue;
                float initial=Vector3.Distance(chars.Next[i].Position,site.Position);
                if(initial<420 || initial>1750 || Count(cargo)!=0) continue;
                // Seed using extant goods from the real town counter or another loaded native resident.
                var sources=w.Squads.All.Where(x=>x.Id!=squad.Id && x.Leader!=squad.Leader).Select(x=>x.Leader)
                    .Where(x=>chars.TryResolveNext(x,out int slot) && chars.IsAlive(x) &&
                        chars.Cold(slot) is { IsPlayer:false } localNpc && localNpc.Faction==faction &&
                        Vector2.DistanceSquared(Flat(chars.Next[slot].Position),Flat(town.Position))<1500*1500).
                    SelectMany(x=>Sources(w,x)).Where(x=>!ReferenceEquals(x.Stock,cargo)).ToArray();
                var stock=sources.FirstOrDefault(x=>Capacity(cargo,x.Stock));
                if (stock.Stock is null) { Wait("no existing water in a native same-town inventory");return; }
                var persistent=w.LastingIds.GetOrGive(squad.Leader);
                if (persistent.IsNone) { Wait("carrier has no native lasting ID");continue; }
                long before=Count(stock.Stock), wallet=squad.Money, player=w.Player.Money;
                if (!SeedCargo(stock.Stock,cargo)) { Fail("native seed transfer diverged from preflight");return; }
                if(Count(stock.Stock)!=before-Qty || Count(cargo)!=Qty || player!=w.Player.Money || wallet!=squad.Money)
                { Fail("seed inventory/cash conservation");return; }
                log("FREIGHT052_SEED " + JsonSerializer.Serialize(new
                {
                    saveName="Bridge-QA-Freight052", carrier=persistent.Value.ToString(), faction,
                    depotId=depot, depotRecord=Building, townSite, item=Item, units=Qty, batch=1,
                    x=site.Position.X,y=site.Position.Y,z=site.Position.Z, decoyDepotId=decoy,
                    target=Count(target),decoy=Count(reserve),platoon=p.Id,wallet,playerCats=player,
                    source=stock.Witness,sourceBefore=before,sourceAfter=Count(stock.Stock),
                    carrierX=chars.Next[i].Position.X,carrierZ=chars.Next[i].Position.Z,
                    distance=initial, carrierSquad=squad.Id
                }));
                done=true;
                return;
            }
            Wait("waiting for an eligible loaded carrier 420..1750 from the native dock");
        }

        private bool Place(World w,ConstructionSystem build,Vector3 city,int faction,int townSite)
        {
            var check = new [] {
               (new Vector2(280,185),new Vector2(311,212)),
               (new Vector2(-285,160),new Vector2(-326,177)),
               (new Vector2(-140,-255),new Vector2(-175,-271)),
               (new Vector2(160,-285),new Vector2(194,-296))
            };
            foreach(var (a,b) in check)
            {
                var one=Point(a); var two=Point(b);
                if (one is not {} p || two is not {} q || Vector3.DistanceSquared(p,q)<30*30) continue;
                var before=w.Buildings.All.Select(z=>z.Id).ToHashSet(StringComparer.Ordinal);
                build.Inputs(w,[new DebugPlacePlayerBuildings([
                    new PlannedBuilding(Building,p,Quaternion.Identity){TownOwned=true},
                    new PlannedBuilding(Building,q,Quaternion.Identity){TownOwned=true}
                ]) { Tick=w.Tick }]);
                var fresh=w.Buildings.All.Where(z=>!before.Contains(z.Id) && z.Record==Building &&
                    z.TownBuilt && z.Owner==faction && z.TownSiteIndex==townSite && z.Complete).ToArray();
                if (fresh.Length!=2)
                { Fail("native town build failed exact owner/site verification");return false; }
                depotId=fresh.OrderBy(z=>Vector3.DistanceSquared(z.Position,p)).First().Id;
                decoyId=fresh.Single(z=>z.Id!=depotId).Id;
                log($"FREIGHT052_SEED_DEPOTS target={depotId} decoy={decoyId}");
                return true;
            }
            Wait("waiting for walkable native dock positions");return false;

            Vector3? Point(Vector2 offset)
            {
                if(!WalkableSpots.Nearest(w.Walkability,Flat(city)+offset,out var spot,64) ||
                    WalkableSpots.GroundLevel(w.Walkability,spot) is not {} y) return null;
                if(w.Buildings.All.Any(z=>Vector2.DistanceSquared(Flat(z.Position),spot)<30*30))return null;
                return new Vector3(spot.X,y,spot.Y);
            }
        }

        private static bool Capacity(Inventory cargo,Inventory stock)
        {
            return CanMoveOrSeed(stock,cargo.Copy(),probe:true);
        }
        private static bool SeedCargo(Inventory stock,Inventory cargo)=>CanMoveOrSeed(stock,cargo,probe:false);
        private static bool CanMoveOrSeed(Inventory stock,Inventory cargo,bool probe)
        {
            int need=Qty;
            foreach(var lot in stock.Items.Where(e=>e.Record==Item && e.Quantity>0 && e.Section=="main").ToArray())
            {
                int units=Math.Min(need,lot.Quantity);
                if(probe)
                {
                    var copy=lot.Copy();copy.Quantity=units;
                    if(!cargo.Add(copy))return false;
                }
                else if(!InventoryTransfer.TryMove(stock,lot,cargo,units))return false;
                need-=units;if(need==0)return true;
            }
            return false;
        }
        private static (Inventory Stock,string Witness)[] Sources(World w,CharacterId who)
        {
            if (!w.Characters.TryResolveNext(who,out int i) || w.Characters.Cold(i) is not {} owner) return [];
            if (w.Squads.Find(owner.SquadId) is not {} squad) return [];
            if (squad.Leader==who && squad.Shop is { Stock:{} stock }) return [(stock,$"counter:{squad.Id}")];
            if (owner.Inventory is {} inv) return [(inv,$"resident:{who}")];
            return [];
        }
        private static long Count(Inventory g)=>g.All().Where(x=>x.Record==Item).Sum(x=>(long)x.Quantity);
        private static Vector2 Flat(Vector3 v)=>new(v.X,v.Z);
        private void Fail(string reason){done=true;log("FREIGHT052_SEED_FAIL "+reason);}
        private void Wait(string reason){if(last!=reason){last=reason;log("FREIGHT052_SEED_WAIT "+reason);}}
    }
}
