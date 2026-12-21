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

public sealed class M24HubHungerQa : IMod
{
 const string Seed="7AF247C8D9CFCBADD4EAF9392A8C1BD01DDD631333ADCFD2D45136A2CA15F7B5",
 Seal="E127FBB2594915434FCD0B9C950F32E101692642017E41772C34E56BA5FCFC71", PlatoonSha="CE6217BD3EA66BB0D016CE90944A52F9C93D551840F3B8990C26F2C29A6D5538",
 QaRoot=@"D:\Kenshi-Dot-QA-Market036-1219",
 Town="18919-Newwworld.mod",Owner="42022-rebirth.mod",Template="44426-rebirth.mod", Record="42059-rebirth.mod",
 Raw="Holy Nation Outlaws_2.platoon",Mode="m24_hub_hunger_readonly",LeaderHand="Character[C6/-620705688 I1 S1182491224]";
 const string Safety="observerOnly=True noActions=True noForcedAppetite=True noAttack=True noIdentityMint=True noHydration=True notGarrisonOrArmy=True fedIsNotEatingProof=True";
 static string Sha(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
 static bool NoLink(string path)=>!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
 static bool Exact(string path){
   try{
     var saveDir=Directory.GetParent(path)!;var profile=saveDir.Parent!;var lane=profile.Parent!;
     if(!string.Equals(lane.Parent?.FullName,QaRoot,StringComparison.OrdinalIgnoreCase)||
        !(new[]{QaRoot,lane.FullName,profile.FullName,saveDir.FullName,path}).All(NoLink))return false;
     string marker=Path.Combine(lane.FullName,".bridge-m24-hub-hunger-qa");
     if(!NoLink(marker)||new FileInfo(marker).Length>128||File.ReadAllText(marker).Trim()!="BRIDGE-M24-HUB-HUNGER/1 "+Seal)return false;
     using var sr=typeof(M24HubHungerQa).Assembly.GetManifestResourceStream("Hub.Seal");
     if(sr is null)return false;
     using var bytes=new MemoryStream();sr.CopyTo(bytes);
     if(Convert.ToHexString(SHA256.HashData(bytes.ToArray()))!=Seal)return false;
     bytes.Position=0;using var reader=new StreamReader(bytes);
     var manifest=new Dictionary<string,string>(StringComparer.Ordinal);
     while(reader.ReadLine() is {} line){var fields=line.Split('\t');if(fields.Length!=2||!manifest.TryAdd(fields[1],fields[0]))return false;}
     if(manifest.Count!=21||manifest.GetValueOrDefault("quick.save")!=Seed||manifest.GetValueOrDefault("platoon/"+Raw)!=PlatoonSha)return false;
     var todo=new Stack<string>();todo.Push(path);int dirs=0;
     while(todo.TryPop(out var dir)){
       if(++dirs>8)return false;
       foreach(var file in Directory.EnumerateFileSystemEntries(dir)){
         if(!NoLink(file))return false;
         if(Directory.Exists(file)){todo.Push(file);continue;}
         var rel=Path.GetRelativePath(path,file).Replace('\\','/');
         if(!manifest.Remove(rel,out var hash)||Sha(file)!=hash)return false;
       }
     }
     return manifest.Count==0;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidOperationException){return false;}
 }
 static bool FileMatch(string? f)=>Path.GetFileName(f)==Raw||Path.GetFileName(f)==Path.GetFileNameWithoutExtension(Raw);
 static SaveCharacter[]? Archived(string path){
   try{
     if(!Exact(path))return null;
     var arc=SaveGame.Load(path);
     if(arc.RejectedFiles.Count!=0)return null;
     var groups=arc.Platoons.Where(p=>FileMatch(p.FileName)).ToArray();
     if(groups is not [var group]||!group.IsLoaded||group.Characters.Count!=2||group.SquadTemplate!=Template||group.FactionId!=Owner||
        group.Characters.Count(x=>x.IsLeader&&x.RecordId==Record&&x.Handle.ToString()==LeaderHand)!=1)return null;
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
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(profile)))!.StartsWith("tz06-m24-hub-hunger-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(profile,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase))return;
   var args=Environment.GetCommandLineArgs(); int load=Array.IndexOf(args,"--load");
   if(load<0||load+1>=args.Length||args.Count(x=>x=="--load")!=1||args[load+1]!=save||args.Any(x=>x is "--new-game" or "--continue" or "--import" or "--sandbox" or "--duel" or "--battle" or "--no-population" or "--reset-squad-positions" or "--listen" or "--join"))return;
   var archive=Archived(save);
   if(archive is null){ctx.Log("M24_HUB_HUNGER_END archiveScope=False "+Safety);return;}
   ctx.Log($"M24_HUB_HUNGER_ARCHIVE sha={Seed} rawFile={Raw} exactMembers={archive.Length} leader={LeaderHand} loadedOnDiskOnly=True {Safety}");
   ctx.AddSystem(Mode,_=>new Probe(save,archive,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,SaveCharacter[] archive,Action<string> log):ITickSystem
 {
   sealed record Row(CharacterId Id,object Cold,object Link,SaveCharacter Source,int Hunger,int Fed,string Behaviour,string RowType);
   readonly Dictionary<Hand,Row> pins=new();
   World? bound; object? boundSquad;
   long start=-1,next=500;
   double hours=double.NaN;
   int scans,changedHunger,changedFed,changedAi,decreases,decreasesUnfed;
   bool done;
   void Note(string code,string text)=>log($"M24_HUB_HUNGER_{code} {text} {Safety}");
   public void SlowWorld(World w){
     if(done||w.Tick<500)return;
     if(w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats){End("wrong-native-world");return;}
     if(w.Tick>20000){End(start<0?"exact-current-cohort-unattested":"bounded-window");return;}
     if(w.Characters.Phase!=TablePhase.SlowWorld||w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active){Miss("phase-population-or-zone-unready");return;}
     var sites=p.Data.Sites.Where(s=>s.Town.Id==Town).Take(2).ToArray();
     if(sites is not [var town]||p.StatusOf(town.Index).ToString()!="Loaded"||!active.Contains(WorldLayout.ZoneOf(town.Position.X,town.Position.Z))){Miss("hub-not-loaded-active");return;}
     var ownS=p.Data.Sites.Where(s=>s.Index==town.Index).Take(2).ToArray(); if(ownS.Length!=1){Miss("duplicate-town");return;}

     if(w.LoadedZones?.Contains(WorldLayout.ZoneOf(town.Position.X,town.Position.Z))!=true){Miss("hub-zone-not-loaded");return;}

     var squads=w.Squads.All.Where(s=>s.TemplateId==Template&&s.Town==town.Index&&s.Faction!=w.Player.Faction&&p.Data.FactionId(s.Faction)==Owner&&s.Shop is null&&w.Characters.TryResolveNext(s.Leader,out var leaderSlot)&&w.Characters.Cold(leaderSlot)?.Save?.Source is {} leaderSource&&FileMatch(leaderSource.Platoon.FileName)&&leaderSource.Handle.ToString()==LeaderHand).Take(2).ToArray();
     if(squads is not [var squad]||squad.Members.Distinct().Count()!=archive.Length){Miss("native-cohort-roster-missing-or-aliased");return;}
     if(start>=0&&(!ReferenceEquals(bound,w)||!ReferenceEquals(boundSquad,squad))){End("cohort-reference-lost");return;}
     var rows=new Dictionary<Hand,Row>();
     foreach(var id in squad.Members){
       if(!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||w.Characters.Cold(slot) is not { IsPlayer:false,Medical:{Dead:false} m,Save:{} link } c||
          c.Faction!=squad.Faction||c.FedTo is not null||c.IsImprisoned||(int)c.SlaveState!=0||link.Source is not {} src||!FileMatch(src.Platoon.FileName)||src.Platoon.SquadTemplate!=Template||src.OwnerFactionId!=Owner||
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
       Note("BOUND",$"tick={w.Tick} hours={w.GameHours:R} exactTown={Town} roles={Template} members={rows.Count} archivedSourceMatch=True");
     }
     if(!double.IsFinite(w.GameHours)||w.GameHours<hours){End("native-time-invalid");return;}
     bool emit=w.Tick>=next;
     foreach(var (hand,row) in rows){
       if(pins.TryGetValue(hand,out var old)){
         if(row.Id!=old.Id||!ReferenceEquals(row.Cold,old.Cold)||!ReferenceEquals(row.Link,old.Link)||!ReferenceEquals(row.Source,old.Source)){End("character-rebind");return;}
         if(row.Hunger!=old.Hunger)changedHunger++;
         float before=BitConverter.Int32BitsToSingle(old.Hunger),after=BitConverter.Int32BitsToSingle(row.Hunger);
         if(after<before){
           decreases++;
           if(old.Fed==0&&row.Fed==0)decreasesUnfed++;
           if(decreases<=8)Note("DECREASE",$"tick={w.Tick} actor={row.Id} hand={hand} before={before:R} after={after:R} oldFedBits={old.Fed} newFedBits={row.Fed} currentAi={row.Behaviour}/{row.RowType}");
         }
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
     void End(string why){done=true;Note("END",$"tick={w.Tick} reason={why} attestedLiveScans={scans} result={(decreasesUnfed>0&&why=="four-native-hours"&&Exact(save)?"natural-decrease-observed":scans==0?"unmounted-or-unattested":"no-qualified-decrease-or-incomplete-window")} hungerChanges={changedHunger} hungerDecreases={decreases} hungerDecreasesUnfed={decreasesUnfed} fedChanges={changedFed} nativeAiChanges={changedAi} archiveHashesSame={Exact(save)} causalPriorityUnknown=True notStarvationOrSiegeProof=True");}
   }
 }
}
