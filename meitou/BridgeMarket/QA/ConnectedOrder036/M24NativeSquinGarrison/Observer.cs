using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

public sealed class M24SquinGarrisonQa : IMod
{
 const string Seed="8B29A700445E169A5C994A68B38171FC6FA4F4A62C69C879EEF1861FEB008889",
 ZoneSha="2F37FFEE6893806519F80EFC627D7472FEDACA0E820EF30546677D067EBA00B9",
 PlatoonSha="7B1B70895E86F61BBF00C42F2A6E3FC84D4132FF020526CE49957C3AF3A35A2E",
 Town="1079-gamedata.base",Owner="11624-Dialogue (10).mod",Template="11627-Dialogue (10).mod",
 Home="18.35:29-rebirth-INGAME",Building="4104-D-TwoStorey.mod",Record="11623-Dialogue (10).mod",
 Raw="Shek Kingdom_8.platoon",Mode="m24_squin_garrison_readonly";
 const string Safety="observerOnly=True noActions=True noForcedAppetite=True noAttack=True noIdentityMint=True noHydration=True priorityRankingInferred=False";
 static string Sha(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
 static bool Exact(string path){
   try{return Sha(Path.Combine(path,"quick.save"))==Seed&&Sha(Path.Combine(path,"zone","zone.18.35.zone"))==ZoneSha&&Sha(Path.Combine(path,"platoon",Raw))==PlatoonSha;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
 }
 static bool FileMatch(string? f)=>Path.GetFileName(f)==Raw||Path.GetFileName(f)==Path.GetFileNameWithoutExtension(Raw);
 static SaveCharacter[]? Archived(string path){
   try{
     if(!Exact(path))return null;
     var arc=SaveGame.Load(path);
     if(arc.RejectedFiles.Count!=0)return null;
     var platoon=arc.Platoons.Where(p=>FileMatch(p.FileName)).ToArray();
     if(platoon is not [var group]||!group.IsLoaded||group.Characters.Count!=4||group.SquadTemplate!=Template||group.FactionId!=Owner||
        group.Characters.Count(x=>x.IsLeader&&x.RecordId==Record)!=1)return null;
     var native=arc.Zones.Where(z=>z.Key.ToString()=="18.35").SelectMany(z=>(z.Value.BuildingList?.Instances??[])
        .Where(b=>b.Id=="29-rebirth-INGAME"&&b.Target==Building)
        .SelectMany(b=>z.Value.File.Records.Where(x=>b.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.GamestateBuilding))).ToArray();
     if(native is not [var state]||state.Strings.GetValueOrDefault("owner faction ID")!=Owner)return null;
     foreach(var k in new[]{"C","CS","I","S","TYPE"}){
       if(!group.Record.Ints.TryGetValue("homebuilding"+k,out var h)||!state.Ints.TryGetValue("handle"+k,out var sh)||h!=sh||
          !group.Record.Ints.TryGetValue("handle"+k,out var ph)||!state.Ints.TryGetValue("residents"+k,out var sr)||ph!=sr)return null;
     }
     var handles=arc.BuildHandles();
     if(group.Characters.Any(x=>x.OwnerFactionId!=Owner||!ReferenceEquals(x,handles.Character(x.Handle))||
        arc.Platoons.SelectMany(p=>p.Characters).Count(y=>y.Handle==x.Handle)!=1))return null;
     return group.Characters.ToArray();
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){return null;}
 }
 public void Initialize(ModContext ctx){
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!=Mode)return;
   var profile=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(profile is null||save is null||!Path.IsPathFullyQualified(profile)||!Path.IsPathFullyQualified(save)||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(profile))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(profile)))!.StartsWith("tz06-m24-squin-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(profile,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase))return;
   var archive=Archived(save);
   if(archive is null){ctx.Log("M24_GARRISON_END archiveScope=False "+Safety);return;}
   ctx.Log($"M24_GARRISON_ARCHIVE sha={Seed} rawFile={Raw} exactMembers={archive.Length} home={Home} loadedOnDiskOnly=True {Safety}");
   ctx.AddSystem(Mode,_=>new Probe(save,archive,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,SaveCharacter[] archive,Action<string> log):ITickSystem
 {
   sealed record Row(CharacterId Id,object Cold,object Link,SaveCharacter Source,int Hunger,int Fed,string Behaviour,string RowType);
   readonly Dictionary<Hand,Row> pins=new();
   World? bound; object? boundSquad;
   long start=-1,next=500;
   double hours=double.NaN;
   int scans,changedHunger,changedFed,changedAi;
   bool done;
   void Note(string code,string text)=>log($"M24_GARRISON_{code} {text} {Safety}");
   public void SlowWorld(World w){
     if(done||w.Tick<500)return;
     if(w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats){End("wrong-native-world");return;}
     if(w.Tick>20000){End(start<0?"exact-current-garrison-unattested":"bounded-window");return;}
     if(w.Characters.Phase!=TablePhase.SlowWorld||w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active){Miss("phase-population-or-zone-unready");return;}
     var sites=p.Data.Sites.Where(s=>s.Town.Id==Town).Take(2).ToArray();
     if(sites is not [var town]||p.StatusOf(town.Index).ToString()!="Loaded"||!active.Contains(WorldLayout.ZoneOf(town.Position.X,town.Position.Z))){Miss("squin-not-loaded-active");return;}
     var places=town.Buildings.Where(x=>x.Key==Home).Take(2).ToArray();
     if(places is not [var home]||home.BuildingId!=Building||w.Fixtures.IsDestroyed(home)||!active.Contains(home.Zone)){Miss("authored-home-missing");return;}
     int own=p.Data.LevelOwnerOf(home,p.Data.FactionOfSite(town.Index));
     if(p.Data.FactionId(own)!=Owner||own==w.Player.Faction){Miss("owner-mismatch");return;}
     var squads=w.Squads.All.Where(s=>s.HomeBuilding?.Key==Home&&s.TemplateId==Template&&s.Town==town.Index&&s.Faction==own&&s.Shop is null).Take(2).ToArray();
     if(squads is not [var squad]||squad.Members.Distinct().Count()!=archive.Length){Miss("native-garrison-roster-missing-or-aliased");return;}
     if(start>=0&&(!ReferenceEquals(bound,w)||!ReferenceEquals(boundSquad,squad))){End("garrison-reference-lost");return;}
     var rows=new Dictionary<Hand,Row>();
     foreach(var id in squad.Members){
       if(!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||w.Characters.Cold(slot) is not { IsPlayer:false,Medical:{Dead:false} m,Save:{} link } c||
          c.Faction!=own||link.Source is not {} src||!FileMatch(src.Platoon.FileName)||src.Platoon.SquadTemplate!=Template||src.OwnerFactionId!=Owner||
          c.RecordId!=src.RecordId||src.IsLeader!=(squad.Leader==id)||!archive.Any(d=>d.Handle==src.Handle&&d.RecordId==src.RecordId&&d.IsLeader==src.IsLeader)||
          !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[slot].Position.X,w.Characters.Next[slot].Position.Z))||
          !float.IsFinite(m.Hunger)||!float.IsFinite(m.Fed)){
          Miss("one-or-more-exact-live-member-or-medical-values-unattested");return;
       }
       var row=new Row(id,c,link,src,BitConverter.SingleToInt32Bits(m.Hunger),BitConverter.SingleToInt32Bits(m.Fed),
          c.Ai?.Behaviour.ToString()??"unknown",c.Running?.Row.ToString()??"none");
       if(!rows.TryAdd(src.Handle,row)){Miss("duplicate-live-hand");return;}
     }
     if(rows.Count!=archive.Length){Miss("member-count-mismatch");return;}
     if(start<0){
       start=w.Tick;hours=w.GameHours;bound=w;boundSquad=squad;
       Note("BOUND",$"tick={w.Tick} hours={w.GameHours:R} exactNativeSite={Home} roles={Template} members={rows.Count} archivedSourceMatch=True");
     }
     if(!double.IsFinite(w.GameHours)||w.GameHours<hours){End("native-time-invalid");return;}
     bool emit=w.Tick>=next;
     foreach(var (hand,row) in rows){
       if(pins.TryGetValue(hand,out var old)){
         if(row.Id!=old.Id||!ReferenceEquals(row.Cold,old.Cold)||!ReferenceEquals(row.Link,old.Link)||!ReferenceEquals(row.Source,old.Source)){End("character-rebind");return;}
         if(row.Hunger!=old.Hunger)changedHunger++;
         if(row.Fed!=old.Fed)changedFed++;
         if(row.Behaviour!=old.Behaviour||row.RowType!=old.RowType){
           changedAi++;Note("AI_CHANGE",$"tick={w.Tick} actor={row.Id} behaviour={old.Behaviour}->{row.Behaviour} selectedRow={old.RowType}->{row.RowType} appetiteCauseUnknown=True");
         }
       }
       pins[hand]=row;
       if(emit)Note("SAMPLE",$"tick={w.Tick} actor={row.Id} hand={hand} record={row.Source.RecordId} hungerBits={row.Hunger} fedBits={row.Fed} behaviour={row.Behaviour} selectedRow={row.RowType} measuredEatingNotInferred=True");
     }
     scans++;if(emit)next=w.Tick+300;
     if(w.GameHours-hours>=4d)End("four-native-hours");
     void Miss(string why){if(start>=0){End(why);return;}if(w.Tick>=next){next=w.Tick+300;Note("WAIT",$"tick={w.Tick} reason={why} unknownNotZero=True");}}
     void End(string why){done=true;Note("END",$"tick={w.Tick} reason={why} attestedLiveScans={scans} hungerChanges={changedHunger} fedChanges={changedFed} nativeAiChanges={changedAi} archiveHashesSame={Exact(save)} causalPriorityUnknown=True notStarvationOrSiegeProof=True");}
   }
 }
}
