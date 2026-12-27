using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Meitou;

// Isolated fixture preparation, not a feature. One authorized native genesis attempt;
// selecting a source, spawning a group and moving existing cargo are separate witnesses.
internal sealed class BornFreightCourier052(Action<string> log)
{
    internal const string Mode = "LEB052-QA-ONE-NATIVE-COURIER";
    internal int PlatoonId { get; private set; } = -1;
    internal bool Attempted { get; private set; }
    internal bool Refused { get; private set; }
    private int sourceSquad = -1;
    private string? sourceBuilding,sourceGrid;
    private ItemInstance? sourceVariant;
    private ulong stable;
    internal sealed record Source(int Squad, string Building, string Grid, Inventory Stock, ItemInstance Variant, long Units);

    internal static Source? ObserveSource(World w, PopulationSystem pop, int faction, int town, string item, int units,int? onlySquad=null,string? onlyGrid=null,ItemInstance? onlyVariant=null)
    {
        if (w.ActiveZones is not { } zones ||
            pop.Data.Sites.FirstOrDefault(x => x.Index == town) is not { } nativeTown) return null;
        foreach (var group in w.Squads.All.Where(x=>x.Faction==faction && (onlySquad is null || x.Id==onlySquad)).Take(1000))
        {
            if (group.Shop is not {Building:{} building} shop || shop.Terms.Site!=town ||
                !nativeTown.Buildings.Any(x=>x.Key==building || x.RuntimeKey==building) ||
                !w.Characters.TryResolveNext(group.Leader,out int leader) || !w.Characters.IsAlive(group.Leader) ||
                w.Characters.Cold(leader) is not { IsPlayer:false } actor || actor.Faction!=faction) continue;
            var at=w.Characters.Next[leader].Position;
            if (!zones.Contains(WorldLayout.ZoneOf(at.X,at.Z))) continue;
            var checkedBags=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
            foreach (var (key,inventory) in Grids(w,shop.Stock,shop.Containers))
            {
                if ((onlyGrid is not null && key!=onlyGrid) || !checkedBags.Add(inventory)) continue;
                var variants=inventory.Items.Where(x=>x.Record==item && x.Section=="main" &&
                    x.Mark==StolenMark.None && PlainGoodsIdentity.Eligible(x)).ToArray();
                foreach(var row in variants)
                {
                    if (PlainGoodsIdentity.CopyExact(row) is not { } exemplar ||
                        (onlyVariant is not null && !PlainGoodsIdentity.CanCompare(exemplar,onlyVariant))) continue;
                    long amount=VariantUnits(inventory,exemplar);
                    if (amount>=units) return new(group.Id,building,key,inventory,exemplar,amount);
                }
            }
        }
        return null;
    }

    private static IEnumerable<(string,Inventory)> Grids(World w,Inventory? counter,IEnumerable<string> keys)
    {
        if(counter is not null) yield return ("counter",counter);
        foreach (string key in keys)
            if (w.Fixtures.Find(key)?.Contents is { } bag) yield return (key,bag);
    }

    internal string TryBirth(World w,PopulationSystem pop,int faction,int town,Vector3 city,Vector3 dock,
        Source observed,int units)
    {
        if (Attempted) return "native genesis attempt is spent";
        if (w.ActiveZones is not { } zones) return "active zone witness missing";
        var nearby=w.Squads.All.Where(q=>q.Faction==faction && q.Town==town && q.Shop is null &&
                q.Ai?.Contract is null && !string.IsNullOrWhiteSpace(q.TemplateId))
            .SelectMany(q=>q.Members.Select(id=>(Group:q,Id:id)))
            .Where(x=>w.Characters.TryResolveNext(x.Id,out int i) && w.Characters.IsAlive(x.Id) &&
                w.Characters.Cold(i) is {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                    Medical:{Dead:false,Incapacitated:false},Jobs.Count:0} c && c.Faction==faction &&
                c.OrderQueue.Count==0 && c.Carrying.IsNone && c.CarriedBy.IsNone && !CarrySystem.Asleep(w.Characters,i) &&
                c.Running?.Row.ToString() is ("RelaxInTownPackage" or "Shopping" or "StayInHome") &&
                Vector3.DistanceSquared(w.Characters.Next[i].Position,city)<1800*1800)
            .OrderBy(x=>x.Group.TemplateId,StringComparer.Ordinal).ThenBy(x=>x.Group.Id).ToArray();
        if (nearby.Length==0) return "no witnessed exact-town civic nonshop template";
        var representative=nearby[0];

        Vector2? spawn=null;
        foreach(float radius in new[]{570f,750f,920f})
        {
            for(int i=0;i<16;i++)
            {
                var a=i*MathF.PI/8;
                var proposed=new Vector2(dock.X+MathF.Cos(a)*radius,dock.Z+MathF.Sin(a)*radius);
                if (!WalkableSpots.Nearest(w.Walkability,proposed,out var actual,20) ||
                    !zones.Contains(WorldLayout.ZoneOf(actual.X,actual.Y)) ||
                    WalkableSpots.GroundLevel(w.Walkability,actual) is not {} y ||
                    !float.IsFinite(y) || MathF.Abs(y-dock.Y)>25 ||
                    w.Walkability.InteriorNear(new(actual.X,y,actual.Y),8) is not null ||
                    w.Buildings.All.Any(b=>Vector2.DistanceSquared(new(b.Position.X,b.Position.Z),actual)<52*52)) continue;
                spawn=actual; break;
            }
            if(spawn is not null) break;
        }
        if(spawn is not {} position) return "no currently loaded walkable outdoor spawn footprint";
        if (w.Squads.Find(observed.Squad) is not {} sourceGroup || sourceGroup.Shop?.Building!=observed.Building ||
            VariantUnits(observed.Stock,observed.Variant)!=observed.Units || observed.Units<units)
            return "native source row changed before genesis";
        long player=w.Player.Money, seller=sourceGroup.Money;
        var beforeIds=w.Platoons.All.Select(x=>x.Id).ToHashSet();
        Attempted=true;
        PlatoonId=pop.SpawnPlatoon(w,representative.Group.Faction,representative.Group.TemplateId,town,position,8,22,money:0,maxMembers:1);
        sourceSquad=observed.Squad;
        sourceBuilding=observed.Building;sourceGrid=observed.Grid;sourceVariant=observed.Variant;
        log("FREIGHT052_QA_BIRTH "+JsonSerializer.Serialize(new{tick=w.Tick,platoon=PlatoonId,faction,town,
            template=representative.Group.TemplateId,nativeExemplar=representative.Id.ToString(),x=position.X,z=position.Y,
            configuredMoney=0,configuredMaxMembers=1,source=observed.Building,sku=observed.Variant.Record,
            stockBefore=observed.Units,stockAfter=VariantUnits(observed.Stock,observed.Variant),sellerBefore=seller,sellerAfter=sourceGroup.Money,
            playerBefore=player,playerAfter=w.Player.Money,qaPrepared=true,naturalEmergence=false}));
        if (PlatoonId<0 || beforeIds.Contains(PlatoonId) || player!=w.Player.Money ||
            seller!=sourceGroup.Money || observed.Units!=VariantUnits(observed.Stock,observed.Variant))
        { Refused=true; return "native birth refused, collided, or changed source balances"; }
        return "one native birth requested; await exact live witness";
    }

    internal bool ConfirmEmptyOrigin(World w,int id,int squadId,ulong lastingId,Inventory cargo,string sku)
    {
        if (!Attempted || Refused || PlatoonId!=id ||
            w.Platoons.Find(id) is not {ModSpawned:true,State:PlatoonState.Loaded} p || p.SquadId!=squadId ||
            w.Squads.Find(squadId) is not { Shop:null,Money:0 } group || group.Members.Count!=1 ||
            lastingId==0 || AllSkuUnits(cargo,sku)!=0) return false;
        if(stable==lastingId) return true;
        if(stable!=0) return false;
        stable=lastingId;
        log("FREIGHT052_QA_BIRTH_WITNESS "+JsonSerializer.Serialize(new{tick=w.Tick,platoon=id,stable=lastingId.ToString(),
            members=group.Members.Count,selectedSku=sku,selectedCargoBefore=0,carrierMoney=group.Money,qaPrepared=true}));
        return true;
    }

    internal Source? SameOrigin(World w,PopulationSystem pop,int faction,int town,string sku,int units)
    {
        var current=ObserveSource(w,pop,faction,town,sku,units,sourceSquad,sourceGrid,sourceVariant);
        return current is not null && current.Squad==sourceSquad && current.Building==sourceBuilding ? current:null;
    }

    internal static bool MoveObserved(Source s,Inventory carrier,int units)
    {
        if (units<=0 || ReferenceEquals(s.Stock,carrier) ||
            ReferenceEquals(s.Stock,carrier.Backpack?.Contents) || AllSkuUnits(carrier,s.Variant.Record)!=0 ||
            VariantUnits(s.Stock,s.Variant)!=s.Units) return false;
        var planned=new List<(ItemInstance Row,int Qty)>();
        int remainder=units;
        var preview=carrier.Copy();
        foreach(var lot in s.Stock.Items.Where(x=>x.Section=="main"&&PlainGoodsIdentity.CanCompare(x,s.Variant)).ToArray())
        {
            if(PlainGoodsIdentity.CopyExact(lot) is not { } copy) continue;
            int n=Math.Min(remainder,lot.Quantity);
            copy.Quantity=n;
            if(!preview.Add(copy)) return false;
            planned.Add((lot,n));
            remainder-=n;
            if(remainder==0) break;
        }
        if(remainder!=0) return false;
        foreach(var (lot,qty) in planned)
            if(!InventoryTransfer.TryMove(s.Stock,lot,carrier,qty)) return false;
        return VariantUnits(s.Stock,s.Variant)==s.Units-units && VariantUnits(carrier,s.Variant)==units &&
               AllSkuUnits(carrier,s.Variant.Record)==units;
    }

    internal static long VariantUnits(Inventory bag,ItemInstance example)=>bag.All()
        .Where(x=>PlainGoodsIdentity.CanCompare(x,example)).Sum(x=>(long)x.Quantity);
    internal static long AllSkuUnits(Inventory inventory,string sku)=>inventory.All()
        .Where(x=>x.Record==sku).Sum(x=>(long)Math.Max(0,x.Quantity));
}
