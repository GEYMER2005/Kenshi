using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      mode is "town_full" or "town_short" or "town_reload")
      c.AddSystem("civic-limits-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string Mine="1509-gamedata.base", Mat="580-gamedata.base";
   static int Count(Inventory b)=>b.Items.Where(i=>i.Record==Mat).Sum(i=>i.Quantity)+(b.Backpack?.Contents?.Items.Where(i=>i.Record==Mat).Sum(i=>i.Quantity)??0);
   string? site;
   long begin, nextLog;
   CharacterId builder=CharacterId.None;
   ulong stable;
   bool done;
   void End(string s){log("QANEXT_TOWN_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<ConstructionSystem>() is not {} construction||w.SystemOf<PopulationSystem>()?.Data is not {} pd)return;
     // Clone fixtures only: bind to the real static town and faction, not player.
     var town=pd.Sites.SingleOrDefault(t=>string.Equals(t.Record.Name,"Squin",StringComparison.OrdinalIgnoreCase));
     if(town is null){End("no exact Squin town record");return;}
     var owner=pd.FactionOfSite(town.Index);
     if(owner<0||owner==w.Player.Faction){End($"not an NPC-owned town owner={owner}");return;}
     if(mode=="town_reload")
     {
       var prior=w.Buildings.All.Where(s=>s.LevelPlacement is null && s.Record==Mine && s.TownBuilt && s.TownSiteIndex==town.Index).ToArray();
       if(prior.Length==1) End($"mode={mode} tick={w.Tick} hours={w.GameHours:F5} owner={prior[0].Owner} expectedOwner={owner} town={prior[0].TownSiteIndex} id={prior[0].Id} progress={prior[0].Progress} complete={prior[0].Complete} mats={prior[0].Materials[0].Delivered}/{prior[0].Materials[0].Required}");
       else End($"mode={mode} fixture_count={prior.Length}");
       return;
     }
     if(begin==0)
     {
       if(w.Tick<3000||w.ActiveZones?.Contains(town.Zone)!=true){if(w.Tick>=4200)End("town did not activate");return;}
       if(pd.LevelBuildingIds is null || construction.Data(Mine) is not {Target:>0} k || k.Materials.Count!=1 || k.Materials[0].Item!=Mat || k.Materials[0].Required!=3){End("no exact three-unit mine or level id index");return;}
       if(w.Buildings.All.Any(s=>s.LevelPlacement is null && s.Record==Mine && s.TownBuilt && s.TownSiteIndex==town.Index)){End("collision with another experimental site");return;}
       var q = mode=="town_full"?3:2;
       int saw=0,space=0,plots=0;
       var candidates=w.Squads.All.Where(s=>s.Shop is null).SelectMany(s=>s.Members).Distinct();
       foreach(var id in candidates)
       {
         if(!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
           w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Inventory:{} bag} cold||cold.Faction!=owner||Count(bag)!=0)continue;
         var here=w.Characters.Next[slot].Position;
         if(Vector3.Distance(here,town.Position)>950)continue;
         ++saw;
         if(pd.Items.Create(Mat,q) is not {} kit || !bag.Copy().Add(kit))continue;
         ++space;
         var centre=new Vector2(here.X,here.Z);
         foreach(var d in new[]{90f,145f,210f,290f,380f})
         foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
         {
           if(!WalkableSpots.Nearest(w.Walkability,centre+d*axis,out var near,14) ||
              WalkableSpots.GroundLevel(w.Walkability,near) is not {} y ||
              w.Buildings.All.Any(s=>Vector2.DistanceSquared(new(s.Position.X,s.Position.Z),near)<85*85) ||
              Vector2.DistanceSquared(near,new(town.Position.X,town.Position.Z))>900*900 ||
              w.ActiveZones?.Contains(WorldLayout.ZoneOf(near.X,near.Y))!=true)continue;
           ++plots;
           if(pd.Items.Create(Mat,q) is not {} fresh || !bag.Add(fresh) || Count(bag)!=q){End("fixture seed did not fit exactly");return;}
           var b=new BuildSite{
             Id=w.Buildings.NewId(WorldLayout.ZoneOf(near.X,near.Y),pd.LevelBuildingIds),
             Record=k.Id,Name=k.Name,Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,
             LevelTown=town.Town,Owner=owner,TownBuilt=true,TownSiteIndex=town.Index,Town=0,
             ForeignTown=Hand.NoTown,InNoTown=true,Target=k.Target,Rate=k.Rate,
             Materials=k.Materials.Select(m=>new MaterialSlot(m.Item,m.Required)).ToArray()
           };
           w.Buildings.Add(b);
           site=b.Id;builder=id;stable=w.LastingIds.GetOrGive(id).Value;begin=w.Tick;
           var engineering=construction.EngineerWork(w,slot)?.Id;
           var admit=w.GiveOrder(id,TaskType.Build,site:site);
           log($"QANEXT_TOWN_START mode={mode} tick={begin} owner={b.Owner} faction={cold.Faction} playerFaction={w.Player.Faction} town={b.TownSiteIndex} id={site} actor={stable} bag={Count(bag)} task={admit} picked={engineering} from={here} position={b.Position}");
           return;
         }
       }
       if(w.Tick>=4200)End($"mode={mode} candidates={saw} space={space} plots={plots}");
       return;
     }
     if(w.Tick<nextLog||site is null)return;
     nextLog=w.Tick+600;
     if(w.Buildings.Find(site) is not {} cur){End("lost site");return;}
     string npc="unresolved";
     if(w.Characters.TryResolveNext(builder,out var bs)&&w.Characters.Cold(bs) is {Inventory:{} bbag} bc)
       npc=$"actor={stable} faction={bc.Faction} player={bc.IsPlayer} bag={Count(bbag)} dist={Vector3.Distance(w.Characters.Next[bs].Position,cur.Position):F1} running={bc.Running?.Row} working={bc.BuildSite}";
     var sample=$"mode={mode} tick={w.Tick} delta={w.Tick-begin} owner={cur.Owner} id={cur.Id} complete={cur.Complete} progress={cur.Progress} materials={cur.Materials[0].Delivered}/{cur.Materials[0].Required} {npc}";
     if(w.Tick-begin>=4800||cur.Complete)End(sample);else log("QANEXT_TOWN_SAMPLE "+sample);
   }
 }
}
