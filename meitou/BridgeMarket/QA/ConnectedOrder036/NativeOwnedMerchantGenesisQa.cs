using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using LivingEconomyBridge.ConnectedOrder;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(mode is not ("merchant_birth_exact" or "merchant_birth_cold")||
      Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is not {} save||
      !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits")return;
   var gate=OwnedMerchantGenesis.Install(c,save);
   if(gate is null){c.LogError("MERCHANT_BIRTH_END unsupported native edition");return;}
   c.AddSystem("spec4-owned-merchant-birth",_=>new Probe(save,mode=="merchant_birth_cold",gate,c.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,bool cold,OwnedMerchantGenesis gate,Action<string> log):ITickSystem,IModSaveData
 {
   sealed record Persisted(Guid Id,RestockAuthority.Ledger Row,OwnedMerchantGenesis.Witness Stock,string Template,int Faction);
   Persisted? data;
   public void Read(Stream input)
   {
     try{data=JsonSerializer.Deserialize<Persisted>(input);}
     catch(JsonException){data=null;}
     if(data is {} r&&!gate.Restore(r.Row,r.Stock))data=null;
   }
   public void Write(Stream output)=>JsonSerializer.Serialize(output,data);
   Guid nonce;
   int id=-1;
   long start,forced;
   string? template;
   int owner=-1;
   bool done;
   void End(string s){log("MERCHANT_BIRTH_END "+s);done=true;}
   public void SlowWorld(World w)
   {
       if(done||w.Tick<700||w.Settings.Server is not null||w.Players.Seats.Count!=1||
          !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
          w.SystemOf<PopulationSystem>() is not {} population)return;
       var p=population.Data;
       var who=w.Players.Seats[0].Selection.FirstOrDefault();
       if(!w.Characters.TryResolveNext(who,out int observer))return;
       var focus=w.Characters.Next[observer].Position;
       var q=new Vector2(focus.X,focus.Z);
       if(cold)
       {
           if(data is not {} persisted){End("pass=False exact durable genesis receipt missing");return;}
           var p0=w.Platoons.FindByTag(OwnedMerchantGenesis.Origin,persisted.Stock.Proof);
           if(p0 is null||!p0.ModSpawned){End("pass=False no restored exact merchant marker");return;}
           var still=w.Squads.Find(p0.SquadId);
           if(still?.Shop is not {} savedShop)return;
           bool pass=still.TemplateId==persisted.Template&&still.Faction==persisted.Faction&&
              savedShop.Fills==persisted.Row.FillWitness&&savedShop.Stock.Items.Sum(i=>i.Quantity)==persisted.Stock.Quantity&&
              still.Money==persisted.Stock.NativePurse;
           End($"cold pass={pass} sameNativeMarker={persisted.Stock.Proof} fills={savedShop.Fills} stock={savedShop.Stock.Items.Sum(i=>i.Quantity)} cats={still.Money}");
           return;
       }
       if(id<0)
       {
           var allowed=NativeWanderingMerchants.Read(w);
           var biome=p.BiomeGroupAt(q);
           var templates=allowed.Entries.Where(r=>r.Source=="positive-native-homeless").OrderByDescending(x=>x.Origin==biome)
                         .ThenByDescending(r=>r.Weight).ThenBy(r=>r.Template,StringComparer.Ordinal).ToArray();
           foreach(var entry in templates)
           {
              if(p.Db.Find(entry.Template)is not {} raw)continue;
              var choice=SquadTemplate.From(raw);
              if(!choice.HasShop||choice.Slaves.Count!=0||choice.Prisoners.Count!=0||choice.Housemates.Count!=0)continue;
              int faction=p.SpawnFactionOf(choice);
              if(faction<0||p.PlayerFactionsOf(w).Contains(faction))continue;
              var home=p.Sites.Where(s=>p.FactionOfSite(s.Index)==faction)
                 .OrderBy(t=>Vector2.DistanceSquared(q,new(t.Position.X,t.Position.Z))).FirstOrDefault();
              if(home is null)continue;
              nonce=Guid.NewGuid();
              if(!gate.Precommit(w,nonce,"isolated-freight-research-v1")){End("pass=False prior durable grant not prepared");return;}
              // Explicit QA caraven birth: user permits one initial native spawn, not making freight when no carrier is qualified.
              id=population.SpawnPlatoon(w,faction,entry.Template,home.Index,q,190,360,money:120,maxMembers:4);
              if(id<0){End("pass=False native spawn refused walkability or plan");return;}
              if(!gate.BindNew(w,id,nonce)){End("pass=False new unloaded actor could not be tied to the exact nonce");return;}
              start=w.Tick;template=entry.Template;owner=faction;
              log($"MERCHANT_BIRTH_PRECOMMITTED id={id} template={template} faction={owner} nativeHome={home.Index} seedBudgetCats=120 nativeBiome={entry.Origin} noClaimOfNaturalBirth=True");
              return;
           }
           End("pass=False no compatible native merchant template with an owned home");
           return;
       }
       if(w.Tick-start>4700){End("pass=False exact fresh trader never got a native fill or lost its manifestation");return;}
       if(gate.Receipt(nonce) is not {} witness||w.Platoons.Find(id)is not {} platoon||
          w.Squads.Find(platoon.SquadId) is not {} squad||squad.Shop is not {} shop)return;
       if(forced==0)
       {
         forced=w.Tick;
         shop.NextRestockTick=w.Tick+2; // QA-only timing control; nothing is manually replenished.
         log($"MERCHANT_BIRTH_QA_DUE tick={w.Tick} fills={shop.Fills} next={shop.NextRestockTick} actualStock={shop.Stock.Items.Sum(i=>i.Quantity)}");
         return;
       }
       if(w.Tick-forced<90)return;
       bool stable=shop.Fills==1&&shop.Stock.Items.Sum(i=>i.Quantity)==witness.Proof.Quantity&&squad.Money==witness.Proof.NativePurse;
       if(stable&&template is not null)data=new(nonce,witness.Row,witness.Proof,template,owner);
       End($"birth pass={stable} exactNonce={witness.Proof.Proof} fills={shop.Fills} stock={shop.Stock.Items.Sum(i=>i.Quantity)} cats={squad.Money} noRecurrentGrant=True nativeNewSpawnQa=True");
   }
 }
}