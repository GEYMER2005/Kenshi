using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Real existing business readiness. Config chooses authority and existing roles, never SKU,
/// stock/money set-up or a town record. Deliberately remains observation-only.
internal static class LiveBusinessReadiness
{
    internal const string ConfigName="connected-order-pilot-readiness.json";
    sealed record Licence(int Schema,string Mode,string SaveFolder,string Lineage,string Business,string CounterKey,
          string OwnerRecord,string DepotKey,ulong Seller,ulong Porter,ulong JournalAnchor,bool PermitBasePrices);
    static bool Text(string? s)=>s is {Length:>0 and <=240}&&s.Trim()==s&&!s.Any(char.IsControl);
    internal static void Register(ModContext c,string path)
    {
       try {
         if(new FileInfo(path).Length is <=0 or >8192)throw new InvalidDataException("readiness config length");
         using var node=JsonDocument.Parse(File.ReadAllBytes(path),new JsonDocumentOptions{MaxDepth=4});
         if(node.RootElement.ValueKind!=JsonValueKind.Object||
            node.RootElement.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(x=>x.Count()!=1))
             throw new InvalidDataException("readiness duplicate or non-object config");
         var cfg=node.RootElement.Deserialize<Licence>(new JsonSerializerOptions{
            RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
         if(cfg is not {Schema:1,Mode:"observe-existing-business",PermitBasePrices:true}||
            RetailScope.Normalize(cfg.SaveFolder) is not {} save||
            !Text(cfg.Lineage)||!Text(cfg.Business)||!Text(cfg.CounterKey)||!Text(cfg.OwnerRecord)||!Text(cfg.DepotKey)||
            cfg.CounterKey==cfg.DepotKey||cfg.Seller==0||cfg.Porter==0||cfg.JournalAnchor==0||
            cfg.Seller==cfg.Porter||cfg.Seller==cfg.JournalAnchor||cfg.Porter==cfg.JournalAnchor)
             throw new InvalidDataException("configuration does not authorize an exact native business and three distinct roles");
         c.AddSystem("connected-order-live-pilot-readiness",_=>new Check(cfg with {SaveFolder=save},c.Log),SystemAnchor.End);
       }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
       {c.LogError("CONNECTED_PILOT_READINESS refused: "+e.GetType().Name);}
    }
    sealed class Check(Licence cfg,Action<string> log):ITickSystem
    {
       string? prior;
       long next;
       void Report(string value){
          if(value==prior)return;prior=value;
          log("CONNECTED_PILOT_READINESS "+value+" observationOnly=True");
       }
       public void SlowWorld(World w)
       {
          if(w.Tick<300||w.Tick<next)return;next=w.Tick+60;
          if(w.Settings.Server is not null||w.PerPlayerVendorCats||w.Players.Seats.Count!=1||
             !string.Equals(RetailScope.Normalize(w.Start.SaveFolder),cfg.SaveFolder,
                 OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
             w.SystemOf<PopulationSystem>()?.Data is not {} p){Report("not-ready exact save or single-seat scope");return;}
          if(w.Buildings.Find(cfg.DepotKey) is not {Complete:true,Destroyed:false} depot||
             w.ActiveZones?.Contains(depot.Zone)!=true||p.FactionId(depot.Owner)!=cfg.OwnerRecord||
             w.Machines.Find(cfg.DepotKey) is not {Storage:{},Data.IsStorage:true,ShopStock:false}){
                Report("not-ready exact active owner-approved native depot unavailable (not zero stock)");return;
          }
          var keeper=w.LastingIds.Find(new(cfg.Seller));var loader=w.LastingIds.Find(new(cfg.Porter));var anchor=w.LastingIds.Find(new(cfg.JournalAnchor));
          var shop=w.Squads.All.Where(x=>x.Shop?.Building==cfg.CounterKey).Take(2).ToArray();
          if(shop.Length!=1||shop[0].Leader!=keeper||shop[0].Faction!=depot.Owner||
             !Actor(keeper,false,out _)||!Actor(loader,false,out var carrier)||!Actor(anchor,true,out _)||
             carrier is not {Inventory:{},InCombat:false,Fleeing:false,IsImprisoned:false}||
             !carrier.Carrying.IsNone||!carrier.CarriedBy.IsNone){
                 Report("not-ready exact live appointed seller porter or player not verified");return;
          }
          var licence=new ManagedBusinessStock.Authority(cfg.Business,cfg.CounterKey,cfg.OwnerRecord,[cfg.DepotKey],[]);
          var snapshot=ManagedBusinessStock.Read(w,licence);
          if(!snapshot.Attested||snapshot.Stock is not {} stock){Report("not-ready physical catalogue is not attested");return;}
          int combinations=stock.Rows.Count(row=>row.Shelf>0&&row.Depot>0&&
               NativeCustodyScan.CanEnterUnguardedPorterInventory(p,carrier,row.Variant));
          Report($"ready catalogueVariants={stock.Rows.Count} passiveShelfAndDepotVariants={combinations} noPilotAuthorityGranted");
          bool Actor(CharacterId id,bool isPlayer,out CharacterCold? cold){
              cold=null;
              if(id.IsNone||!w.Characters.TryResolveNext(id,out var i)||!w.Characters.IsAlive(id)||
                 w.Characters.Cold(i) is not {Medical:{Dead:false,Incapacitated:false}} candidate||candidate.IsPlayer!=isPlayer||
                 !isPlayer&&candidate.Faction!=depot.Owner||CarrySystem.Asleep(w.Characters,i))return false;
              cold=candidate;return true;
          }
       }
    }
}
