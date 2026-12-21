using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Collections.Generic;
using Meitou.Modding;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Production;

public sealed class M18WorkshopPairObserverV2Qa : IMod
{
 const string Seed="4FF4C3DE59FCABD3BEDA3D0DCD0F7876573A7FDADFF7D08848300A21142E6444", Site="3-zone18.35-INGAME",
              Producer="65084-Moisture Farming.mod", Water="1914-gamedata.base";
 const string NoAuthority="observerOnly=True noActions=True npcWork=False noHydration=True stagedHistoricalFixture=True";
 static bool Manifest(string save){
   try {
     for(DirectoryInfo? info=new(save);info is not null;info=info.Parent)if((info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
     using var reader=new StreamReader(typeof(M18WorkshopPairObserverV2Qa).Assembly.GetManifestResourceStream("M18.Seed.sha256")!);
     var expected=new Dictionary<string,string>(StringComparer.Ordinal);
     while(reader.ReadLine() is {} line){
       if(line.Length<=65||line[64]!=' '||!expected.TryAdd(line[65..],line[..64]))return false;
     }
     if(expected.Count!=66||!expected.TryGetValue("quick.save",out var quick)||quick!=Seed)return false;
     var pending=new Stack<string>();pending.Push(save);
     while(pending.TryPop(out var dir)){
       foreach(var child in Directory.EnumerateFileSystemEntries(dir)){
         var attributes=File.GetAttributes(child);
         if((attributes&FileAttributes.ReparsePoint)!=0)return false;
         if((attributes&FileAttributes.Directory)!=0){pending.Push(child);continue;}
         string key=Path.GetRelativePath(save,child).Replace('\\','/');
         if(!expected.Remove(key,out var sha))return false;
         using var stream=File.OpenRead(child);
         if(Convert.ToHexString(SHA256.HashData(stream))!=sha)return false;
       }
     }
     return expected.Count==0;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
 }
 public void Initialize(ModContext ctx){
   if(ctx.Id is not ("bridge-tz06-m18-workshop-near-v2-readonly" or "bridge-tz06-m18-workshop-far-v2-readonly")||
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m18_workshop_pair_v2_readonly")return;
   var lane=Environment.GetEnvironmentVariable("LEB_QA_M18_LANE");
   var profile=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(lane is not ("near" or "far")||ctx.Id!=$"bridge-tz06-m18-workshop-{lane}-v2-readonly"||profile is null||save is null||!Path.IsPathFullyQualified(profile)||!Path.IsPathFullyQualified(save)||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(profile))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(profile)))!.StartsWith("tz06-m18-"+lane+"-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(profile,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase)){
     ctx.Log("M18_PAIR_REFUSE profile-or-lane-invalid "+NoAuthority);return;
   }
   if(!Manifest(save)){ctx.Log("M18_PAIR_REFUSE exact66FileManifest=False "+NoAuthority);return;}
   ctx.Log($"M18_PAIR_ARCHIVE lane={lane} seed={Seed} exact66FileManifest=True {NoAuthority}");
   ctx.AddSystem("m18-workshop-pair-v2-readonly",_=>new Probe(save,lane,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,string lane,Action<string> log):ITickSystem
 {
   const long Arm=500, From=2600, To=5500, Limit=22000;
   sealed record Snapshot(long Tick,double Hours,int Output,double Progress);
   World? bound;Machine? pinned;object? outputRef;
   Snapshot? initial,from,prior;
   bool done,farSeen,compared;
   int compareSamples;
   long farStart=-1,firstReturn=-1,secondDepart=-1;
   string? lastFlags;
   CharacterId? originalActor;
   static string N(double value)=>value.ToString("R",CultureInfo.InvariantCulture);
   void Note(string code,string text)=>log($"M18_PAIR_{code} lane={lane} {text} {NoAuthority}");
   void Fail(string reason,long tick){done=true;Note("END",$"pass=False reason={reason} tick={tick}");}
   public void SlowWorld(World w){
     if(done||w.Tick<Arm)return;
     if(w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
       w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats){Fail("scope-not-exact-solo-load",w.Tick);return;}
     if(w.Tick>Limit){Fail("return-window-expired",w.Tick);return;}
     if(w.Buildings.Find(Site) is not {Complete:true,Destroyed:false,Record:Producer} building||building.Owner!=w.Player.Faction||
        w.Machines.Find(Site) is not {Site:Site,Data:{Id:Producer,Unattended:true},ShopStock:false,Inputs.Length:0,Operators:0,Output:{}} machine||
        machine.Output is not {} state||state.Recipe.Item!=Water||machine.Power!=1||
        w.ActiveZones is not {} active||w.LoadedZones is not {} loaded||w.RequestedZones is not {} requested){
        Fail("exact-powered-autonomous-machine-state-unknown",w.Tick);return;
     }
     bool a=active.Contains(building.Zone),l=loaded.Contains(building.Zone),r=requested.Contains(building.Zone);
     bool near=a&&l&&r,far=!a&&!l&&!r;
     var actors=w.Squads.All.SelectMany(q=>q.Members).Distinct().Where(id=>w.Characters.TryResolveNext(id,out var idx)&&
        w.Characters.Cold(idx) is {IsPlayer:true} &&w.Characters.IsAlive(id)).Take(2).ToArray();
     if(actors is not [var actor]||!w.Characters.TryResolveNext(actor,out var i)||
        (originalActor is {} exactActor&&actor!=exactActor)){
        Fail("single-native-qa-player-not-exact",w.Tick);return;
     }
     originalActor=actor;
     var position=w.Characters.Next[i].Position;
     var flags=(a?"1":"0")+(l?"1":"0")+(r?"1":"0");
     if(lastFlags!=flags){
        lastFlags=flags;
        Note("FLAGS",FormattableString.Invariant($"tick={w.Tick} hours={w.GameHours:R} flags={flags} actor={actor} actorPosition={position.X:R}/{position.Y:R}/{position.Z:R} actorZone={WorldLayout.ZoneOf(position.X,position.Z)} physicsSpeed={w.PhysicsSpeed:R}"));
     }
     var snap=new Snapshot(w.Tick,w.GameHours,state.Count,state.Progress);
     if(!double.IsFinite(snap.Hours)||!double.IsFinite(snap.Progress)||snap.Progress<0||snap.Progress>=1||snap.Output<0){Fail("native-snapshot-invalid",w.Tick);return;}
     if(initial is null){
       if(snap.Tick!=Arm||!near||snap.Output!=0){Fail("common-baseline-not-attested",w.Tick);return;}
       initial=snap;bound=w;pinned=machine;outputRef=state;
       Note("ARM",$"tick={snap.Tick} hours={N(snap.Hours)} output={snap.Output} progress={N(snap.Progress)} active=True loaded=True requested=True site={Site} power=1 operators=0 absoluteFixedClip={From}:{To}");
     }
     else if(!ReferenceEquals(bound,w)||!ReferenceEquals(pinned,machine)||!ReferenceEquals(outputRef,state)||
             prior is not {} pre||pre.Tick+1!=snap.Tick||pre.Hours>snap.Hours||pre.Output>snap.Output){
       Fail("runtime-ref-tick-or-quantity-continuity-lost",w.Tick);return;
     }
     prior=snap;
     if(lane=="near"&&!near){Fail("near-control-left-fully-present-zone",w.Tick);return;}
     if(lane=="far"&&!farSeen&&far){farSeen=true;farStart=w.Tick;Note("DEPART",$"tick={w.Tick} hours={N(snap.Hours)} active=False loaded=False requested=False output={snap.Output}");}
     if(lane=="far"&&farSeen&&!compared&&!far){Fail("far-clip-left-before-fixed-end",w.Tick);return;}
     if(w.Tick>=From&&w.Tick<=To){
       if(lane=="far"&&(!far||farStart<Arm||farStart>=From)){Fail("far-clip-not-fully-unrequested-before-anchor",w.Tick);return;}
       compareSamples++;
       if(w.Tick==From)from=snap;
       if(w.Tick==To){
         if(from is not {} start||compareSamples!=To-From+1){Fail("unequal-observed-interval",w.Tick);return;}
         compared=true;
         Note("CLIP",$"startTick={start.Tick} endTick={snap.Tick} samples={compareSamples} startHours={N(start.Hours)} endHours={N(snap.Hours)} startOutput={start.Output} endOutput={snap.Output} startProgress={N(start.Progress)} endProgress={N(snap.Progress)} flags={(near?"111":"000")} operators=0 power=1 inputSlots=0");
         if(lane=="near"){Finish(false);return;}
         Note("AWAIT_RETURN",$"tick={w.Tick} externalActionInvoked=False");
       }
     }
     if(lane=="far"&&compared&&w.Tick>To){
       if(firstReturn<0&&near){
          firstReturn=w.Tick;
          Note("RETURN",$"cycle=1 tick={snap.Tick} hours={N(snap.Hours)} flags=111 output={snap.Output} sameMachine=True");
          Note("AWAIT_SECOND_DEPART",$"tick={w.Tick} prerequisite=first-native-111 complete=True externalActionInvoked=False");
       }
       else if(firstReturn>=0&&secondDepart<0&&far){
          secondDepart=w.Tick;
          Note("SECOND_DEPART",$"cycle=2 tick={snap.Tick} hours={N(snap.Hours)} flags=000 output={snap.Output} sameMachine=True");
          Note("AWAIT_SECOND_RETURN",$"tick={w.Tick} prerequisite=second-native-000 complete=True externalActionInvoked=False");
       }
       else if(secondDepart>=0&&near){
          Note("SECOND_RETURN",$"cycle=2 tick={snap.Tick} hours={N(snap.Hours)} flags=111 output={snap.Output} sameMachine=True");
          Finish(true);
       }
     }     void Finish(bool returned){
       done=true;
       bool exact=Manifest(save);
       Note("END",$"pass={exact} tick={w.Tick} exact66FileManifest={exact} pairedClipObserved=True departureTick={farStart} returned={returned} firstReturnTick={firstReturn} secondDepartTick={secondDepart} completeCycles={(returned?2:0)} nativeOnly=True noColdInference=True");
     }
   }
 }
}
