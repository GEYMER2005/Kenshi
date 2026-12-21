using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Meitou.Data.Save;using Meitou.Simulation.Locks;using Meitou.Simulation.Construction;using Meitou.Data.Gameplay.Construction;using Meitou.Data.Gameplay;using Meitou.Data.Gameplay.Ai;using Meitou.Simulation.Movement;using Meitou.Simulation.Factions;using Meitou.Simulation.Saving;using Meitou.Simulation.Items;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;

public sealed class RestedNativeHandObserverQa:IMod
{
 const string ExpectedSha="2080DB97958F511E409B596C5ABC22A18BE89971A4622175374A67CB93A612AC";
 const string Record="14862-Dialogue.mod", Owner="11624-Dialogue (10).mod";
 const string Context="readOnly=True noWakeOrSleepOrders=True noIdentityMint=True noAppointment=True noWorkObserved=True noWrite=True";
 static readonly Hand ExpectedHand=new(1,12,-720063905,2,722499491);
 static bool SameSeed(string save){
   try{
     var file=Path.Combine(save,"quick.save");
     if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return false;
     using var input=File.OpenRead(file);
     return Convert.ToHexString(SHA256.HashData(input))==ExpectedSha;
   }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 public void Initialize(ModContext ctx){
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var data=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="native_rested_hand_observe"||save is null||data is null||
      !Path.IsPathFullyQualified(save)||!Path.IsPathFullyQualified(data)||Path.GetFileName(save)!="Bridge-QA-Limits"||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(data))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(data)))!.StartsWith("tz06-rested-hand-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(data,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase)||
      !SameSeed(save))return;
   try{
     var disk=SaveGame.Load(save).BuildHandles().Character(ExpectedHand);
     if(disk is null||disk.Handle!=ExpectedHand||disk.RecordId!=Record){
       ctx.Log($"RESTED_HAND_END pass=False archivedHandRoundTrip=False {Context}");return;
     }
   }catch(Exception e) when(e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException){
       ctx.Log($"RESTED_HAND_END pass=False archivedHandFailure={e.GetType().Name} {Context}");return;
   }
   ctx.AddSystem("native-rested-hand-observe",_=>new Probe(save,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   long nextFind,first=-1,last=-1, nextVerify;
   double then, lastHours;
   string? bed;
   CharacterId bound=CharacterId.None;
   CharacterCold? identity;
   bool ended;
   public void SlowWorld(World w){
     if(ended||w.Tick<500||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active)return;
     if(w.Tick>35000){End(false,$"bounded observation expired bound={!bound.IsNone} bedStart={first} bedLast={last}");return;}
     if(bound.IsNone){
       if(w.Tick<nextFind)return;nextFind=w.Tick+30;
       var rows=LiveHand().Take(2).ToArray();
       if(rows.Length>1){End(false,"multiple live actors for archived hand");return;}
       if(rows is not [var row])return;
       if(!Ready(row.slot,row.c))return;
       bound=row.id;identity=row.c;
       log($"RESTED_HAND_BOUND tick={w.Tick} stable={identity.LastingId.Value} runtime={bound} exactHand=1/12/-720063905/2/722499491 record={Record} archiveRoundTrip=True {Context}");
     }
     if(!w.Characters.TryResolveNext(bound,out var slot)||w.Characters.Cold(slot) is not {} c||
        !ReferenceEquals(c,identity)||!HasHand(c)||!Ready(slot,c)||!w.Characters.IsAlive(bound)){
       End(false,"native handle, actor, role or active zone ceased to match; no rebind");return;
     }
     if(w.Tick>=nextVerify){
       nextVerify=w.Tick+120;
       if(!UniqueCurrent()){End(false,"native hand uniqueness/roundtrip lost");return;}
     }
     double hours=w.GameHours;
     if(!double.IsFinite(hours)||hours<0||(first>=0&&hours<lastHours)){End(false,"native world clock invalid or regressed");return;}
     bool sleep=CarrySystem.Asleep(w.Characters,slot);
     bool inBed=c.InSomething==HeldState.Bed&&sleep;
     if(inBed){
       string? key=c.InWhat;
       if(string.IsNullOrWhiteSpace(key)){if(first>=0)End(false,"bed identity became unknown");return;}
       if(first<0){
          if(!UniqueCurrent()){End(false,"native bed actor ambiguous");return;}
          first=w.Tick;then=hours;bed=key;
          log($"RESTED_HAND_BED tick={first} hour={then:R} actor={bound} nativeBed={bed} nativeActivity={c.Running?.Row} heldBed=True asleep=True {Context}");
       }else if(key!=bed||w.Tick-last>25){End(false,"native bed changed or sample gap broke continuity");return;}
       last=w.Tick;lastHours=hours;
       return;
     }
     if(first<0)return;
     if(sleep||c.InSomething!=HeldState.None||w.Tick-last>25||last-first<120||hours<then||!UniqueCurrent()){
       End(false,$"did not witness contiguous qualified native wake held={c.InSomething} asleep={sleep} heldTicks={last-first} gap={w.Tick-last}");return;
     }
     End(true,$"nativeSleepWakeOnly=True sameNativeHand=True archiveRoundTrip=True stable={c.LastingId.Value} actor={bound} record={Record} bed={bed} bedStart={first} bedLast={last} wake={w.Tick} firstHour={then:R} wakeHour={hours:R} wakeRole={c.Running?.Row} preCycleQuickSHA={ExpectedSha}");

     bool UniqueCurrent(){var exact=LiveHand().Take(2).ToArray();return exact is [var row]&&row.id==bound&&ReferenceEquals(row.c,identity);}
     bool HasHand(CharacterCold row)=>row.RecordId==Record&&row.Save?.Source is {} source&&source.Handle==ExpectedHand&&source.RecordId==Record;
     bool Ready(int idx,CharacterCold row){
       var at=w.Characters.Next[idx].Position;
       return !row.IsPlayer&&p.Data.FactionId(row.Faction)==Owner&&row.Medical is {Dead:false,Incapacitated:false}&&
              !row.IsImprisoned&&!row.InCombat&&row.OrderQueue.Count==0&&
              active.Contains(WorldLayout.ZoneOf(at.X,at.Z));
     }
     System.Collections.Generic.IEnumerable<(CharacterId id,CharacterCold c,int slot)> LiveHand(){
       foreach(var id in w.Squads.All.SelectMany(s=>s.Members).Distinct()){
         if(!w.Characters.TryResolveNext(id,out var i)||!w.Characters.IsAlive(id)||w.Characters.Cold(i) is not {} row||!HasHand(row))continue;
         if(row.LastingId.Value!=0&&w.LastingIds.Find(row.LastingId)!=id)continue;
         yield return(id,row,i);
       }
     }
     void End(bool ok,string state){
       ended=true;
       bool exact=SameSeed(save);
       log($"RESTED_HAND_END pass={ok&&exact} quickShaMatches={exact} {state} {Context}");
     }
   }
 }
}
