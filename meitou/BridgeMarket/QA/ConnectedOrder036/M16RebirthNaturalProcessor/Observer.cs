using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed class RebirthNaturalProcessorQa : IMod
{
 const string Mode="native_rebirth_fresh_processor_readonly";
 const string Town="18921-Newwworld.mod", Key="21.19:3512-rebirth-INGAME", Processor="1863-gamedata.base", Stone="1515-gamedata.base", Material="580-gamedata.base";
 const string Flags="readOnly=True noMount=True noActions=True noFeed=True noPowerChanges=True noRights=True noArchive=True";
 public void Initialize(ModContext ctx){
   var guard=Environment.GetEnvironmentVariable("LEB_QA_REBIRTH_PROFILE");var profile=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!=Mode||guard is null||profile is null||
       !Path.IsPathFullyQualified(guard)||!Path.IsPathFullyQualified(profile)||
       !string.Equals(Path.GetFullPath(guard),Path.GetFullPath(profile),StringComparison.OrdinalIgnoreCase)||
       Path.GetFileName(Path.TrimEndingDirectorySeparator(guard))!="profile"||
       !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(guard)))!.StartsWith("tz06-rebirth-natural-",StringComparison.Ordinal))return;
   var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"--new-game");
   if(at<0||at+1>=args.Length||args[at+1]!="The Slaves"||args.Count(x=>x=="--new-game")!=1||
       args.Any(x=>x is "--load" or "--continue" or "--no-population" or "--sandbox"))return;
   ctx.AddSystem(Mode,_=>new Probe(ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log):ITickSystem
 {
   sealed record Sample(Machine Machine,CharacterId Actor,object Cold,object Ai,double Input,int Output,double Progress,long Tick);
   Sample? baseline,prior,readyIdle;
   long? firstWindow,lastWindow; string? lastGate; bool done;
   int windows, mounted, operating, recipe;
   static string Site=>ProductionSystem.TownWorkPrefix+Key;
   void Emit(string msg)=>log("REBIRTH_PROCESSOR_"+msg+" "+Flags);
   public void SlowWorld(World w){
     if(done||w.Tick<500||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
       w.Start.Kind!=WorldStartKind.NewGame||w.Start.SaveFolder is not null||w.Characters.Phase!=TablePhase.SlowWorld)return;
     var hours=w.GameHours;
     if(!double.IsFinite(hours)||hours<0){End("clock-invalid");return;}
     var window=(long)Math.Floor(hours/6d);
     if(lastWindow.HasValue&&window<lastWindow){End("clock-rewound");return;}
     if(firstWindow.HasValue&&window-firstWindow>=5||w.Tick>=140000){End("bounded-observation-no-proof");return;}
     if(w.SystemOf<PopulationSystem>() is not {} p||w.SystemOf<ProductionSystem>() is not {} production||w.ActiveZones is not {} active){Gate("world-unready");return;}
     var sites=p.Data.Sites.Where(s=>s.Town.Id==Town).Take(2).ToArray();
     if(sites is not [var site]||p.StatusOf(site.Index).ToString()!="Loaded"||!active.Contains(WorldLayout.ZoneOf(site.Position.X,site.Position.Z))){Gate("exact-rebirth-not-loaded-active");return;}
     firstWindow??=window;
     var places=site.Buildings.Where(x=>x.Key==Key).Take(2).ToArray();
     if(places is not [var place]||place.BuildingId!=Processor||w.Fixtures.IsDestroyed(place)||!active.Contains(place.Zone)){Gate("authored-exact-processor-mismatch");return;}
     int owner=p.Data.LevelOwnerOf(place,p.Data.FactionOfSite(site.Index));string? ownerRecord=p.Data.FactionId(owner);
     if(owner<0||owner==w.Player.Faction||string.IsNullOrEmpty(ownerRecord)){Gate("exact-native-npc-owner-unknown");return;}
     var m=w.Machines.Find(Site);
     if(m is null){Gate("authored-only-no-live-machine");return;}
     if(m.Site!=Site||m.Data.Id!=Processor||m.ShopStock||w.Machines.Find(Key) is not null||
         Vector3.DistanceSquared(m.Position,place.Position)>0.25f||production.OwnTownMachineOf(w,Key,owner)!=Site){Gate("live-identity-owner-or-world-alias");return;}
     mounted++;
     if(m.Inputs.Length!=1||!m.Inputs[0].Takes(Stone)||m.Inputs[0].Rate!=2||m.Output is not {} o||o.Recipe.Item!=Material){Gate("live-recipe-mismatch");return;}
     recipe++;
     // Native TownWorkers uses this AI lane plus local Work/AtTownWork/Live/power;
     // require single reported machine operator, no pretend or competing actual actor.
     CharacterId candidate=CharacterId.None;object? cold=null,aiRef=null;int exact=0;
     for(int slot=0;slot<w.Characters.Next.Length;slot++){
       var hot=w.Characters.Next[slot];
       if(!hot.Alive||w.Characters.Cold(slot) is not {Operating:true} c)continue;
       var id=new CharacterId(slot,hot.Generation);
       if(!w.Characters.TryResolveNext(id,out var resolved)||resolved!=slot||!w.Characters.IsAlive(id))continue;
       if(c.Ai is not {} a||a.WorkOperate is not {} work||work.Key!=Key||work.BuildingId!=Processor){
          if(c.OperateSite==Site||c.Running?.Site==Site){Gate("competing-directed-or-player-operator");return;}
          continue;
       }
       if(c.IsPlayer||c.Medical is not {Dead:false}||c.InCombat||a.Behaviour.ToString()!="Work"||a.WorkOwner!=owner||
          a.PretendAt is not null||!active.Contains(WorldLayout.ZoneOf(hot.Position.X,hot.Position.Z))||
          Math.Abs(hot.Position.Y-m.Position.Y)>=35f||
          Vector2.DistanceSquared(new(hot.Position.X,hot.Position.Z),new(m.Position.X,m.Position.Z))>36f*36f){
          Gate("work-target-matches-but-actor-not-exact-active-npc");return;}
       exact++;candidate=id;cold=c;aiRef=a;
     }
     var input=m.Inputs[0];
     var row=new Sample(m,candidate,cold!,aiRef!,input.Count+(double)input.Level,o.Count,o.Progress,w.Tick);
     if(exact!=1||m.Operators!=1){Gate($"no-single-exact-active-native-operator operators={m.Operators} exact={exact} in={row.Input:R} output={row.Output}"); if(exact==0&&m.Operators==0&&double.IsFinite(row.Input)&&row.Input>=2&&row.Progress>=0&&row.Progress<=0.00001)readyIdle=row;return;}
     operating++;
     bool same=prior is {} last&&ReferenceEquals(last.Machine,row.Machine)&&last.Actor==row.Actor&&
       ReferenceEquals(last.Cold,row.Cold)&&ReferenceEquals(last.Ai,row.Ai)&&row.Tick==last.Tick+1&&
       row.Input<=last.Input+0.00005&&row.Output>=last.Output&&row.Output<=last.Output+1;
     if(!same){baseline=null;if(readyIdle is {} pre&&row.Tick==pre.Tick+1&&ReferenceEquals(pre.Machine,row.Machine)&&row.Input<=pre.Input+0.00005&&row.Output>=pre.Output&&row.Output<=pre.Output+1){baseline=pre;same=true;}} readyIdle=null;
     if(!double.IsFinite(row.Input)||!double.IsFinite(row.Progress)||row.Input<0||row.Progress<0){Gate("invalid-live-recipe-state");return;}
     if(baseline is {} b&&same&&row.Output==b.Output+1&&b.Input-row.Input>=1.999&&
         Math.Abs((b.Input-row.Input)-2d*(1d+row.Progress-b.Progress))<0.015){
       Emit($"PASS tick={w.Tick} hours={hours:R} site={Site} authoredOwner={ownerRecord} actor={row.Actor} firstTick={b.Tick} input={b.Input:R}->{row.Input:R} output={b.Output}->{row.Output} outputProgress={b.Progress:R}->{row.Progress:R} sameSingleNativeTownWorkOperator=True directPerActorProduceEvent=False nativeStockProgressEvidence=True noColdOrWageClaim=True");
       done=true;return;
     }
     if(baseline is {} start&&row.Output!=start.Output)baseline=null;
     if(baseline is null&&row.Progress<=0.00001&&row.Input>=2)baseline=row;
     prior=row;
     Report($"active-native-operator actor={candidate} in={row.Input:R} output={row.Output}", "active-native-operator");
     void Gate(string reason){baseline=null;prior=null;readyIdle=null;Report(reason,reason.Split(' ')[0]);}
     void Report(string detail,string gate){
       bool newer=firstWindow.HasValue&&window!=lastWindow;
       if(newer){lastWindow=window;windows++;}
       if(newer||gate!=lastGate){lastGate=gate;Emit($"WINDOW tick={w.Tick} hours={hours:R} window={window} gate={detail} unknownNotZero=True");}
     }
     void End(string reason){done=true;Emit($"END tick={w.Tick} pass=False reason={reason} windows={windows} mountedSamples={mounted} exactRecipeSamples={recipe} exactOperatorSamples={operating} noNegativeUniversalClaim=True");}
   }
 }
}
