using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items; using Meitou.Simulation.Locks;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;using Meitou.Simulation.Bodies;using Meitou.Simulation.Saving;

namespace LivingEconomyBridge.Qa;

internal sealed class E360ArchivedLoadProofCandidate
{
    const string Seed="E360D605292EF3109B200085AD58A2C28DA84FA369612F99387E32CED83E52B4";
    const string ZoneDigest="571CE4C9A1DFA897E0EC668E8034B3555170AB392E40A946D53599F3C029C02F";
    const string Town="1078-gamedata.base";
    const int Cap=56000, Step=120;
    sealed record Key(string Lane,string Site,string Definition,string Owner,string Template,string Seller,string File,string FileSha,int ArchiveGrids,int ArchiveStacks,long ArchiveUnits);
    static readonly Key[] Expected=[
        new("A","46.16:5400-rebirth-INGAME","4104-D-TwoStorey.mod","1088-gamedata.base","52330-rebirth.mod","1038-gamedata.base","Traders Guild_0.platoon","644EFA2ADCC0115F58B76917D3184DC5F3B53FBCBEC1DB225894D02B1D85E9F1",26,276,372),
        new("C","46.16:5416-rebirth-INGAME","3384-TwoStorey.mod","50358-rebirth.mod","2240-gamedata.base","1501-gamedata.base","Machinists_0.platoon","A414E8219E857532C584F569CAED064F579D7B0F40C53E1B565B8CBC3CED6DA6",17,99,186)];
    static string Hash(string path){using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));}
    static string Digest(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    static bool Exact(string path){
        try{return Hash(Path.Combine(path,"quick.save"))==Seed&&Hash(Path.Combine(path,"zone","zone.46.16.zone"))==ZoneDigest;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
    }
    readonly Probe probe;
    E360ArchivedLoadProofCandidate(Probe probe)=>this.probe=probe;
    internal static E360ArchivedLoadProofCandidate? Open(string save,Action<string> log)
    {
        if(Environment.GetEnvironmentVariable("LEB_E360_EXACT_HAND_QA")!="1"||
           !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||
           !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits")return null;
        var saveDir=Directory.GetParent(save);
        var profile=saveDir?.Parent;
        var lane=profile?.Parent;
        var root=lane?.Parent;
        if(saveDir?.Name!="save"||profile?.Name!="profile"||root?.Name!="Kenshi-Dot-QA-Market036-1219"||
           lane?.Name.StartsWith("tz06-m02-e360-guarded-due-cold-birth-",StringComparison.Ordinal)!=true||
           !string.Equals(profile.FullName,Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"),StringComparison.OrdinalIgnoreCase))return null;
        var marker=Path.Combine(root.FullName,".bridge-market-qa");
        try{
            for(string? p=save;p is not null;p=Path.GetDirectoryName(p))
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return null;
            if((File.GetAttributes(marker)&FileAttributes.ReparsePoint)!=0||new FileInfo(marker).Length is <1 or >64||
               File.ReadAllText(marker,Encoding.ASCII).Trim()!="BRIDGE-MARKET-QA/1")return null;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return null;}
        var probe=new Probe(save,log);
        return probe.Prepare()?new(probe):null;
    }
    internal void Mount(ModContext ctx)=>ctx.AddSystem("m02-e360-early-native-seller-proof",_=>probe,SystemAnchor.End);
    internal bool WitnessedOriginalA(World w,CharacterId id,CharacterCold cold,object link,SaveCharacter source)
        =>probe.WitnessedOriginalA(w,id,cold,link,source);
    sealed record ArchivedSeller(SaveCharacter Character,string File,string Sha,ulong? Stable);
    sealed record Pin(World World,CharacterId Id,int Slot,CharacterCold Cold,SavedCharacterLink Link,SaveCharacter Source,long EventTick,long WorldTick,string Phase);
    sealed record Seen(long Tick,string Phase,bool Next,bool Previous,bool NextCold,bool PreviousCold,bool NextSave,bool PreviousSave,bool NextSource,bool PreviousSource);
    sealed class Probe(string save,Action<string> log):ITickSystem,ICharacterLoadedObserver,ICharacterRemovedObserver
    {
        readonly Dictionary<string,ArchivedSeller> sellerProof=new(StringComparer.Ordinal);
        readonly Dictionary<string,Pin> pins=new(StringComparer.Ordinal);
        readonly Dictionary<CharacterId,Seen> firstEvents=new();
        readonly HashSet<string> confirmed=new(StringComparer.Ordinal), invalid=new(StringComparer.Ordinal), late=new(StringComparer.Ordinal);
        bool done,overflow;
        long nextWait;
        void Note(string line)=>log(line+" readOnly=True noHydration=True noStableMint=True observerNoMutation=True");
        public bool Prepare(){
           if(!Archive()||sellerProof.Count!=2){Note("M02_E360_LOAD_END pass=False archiveOriginalRoundTrip=False");return false;}
           foreach(var k in Expected)Note($"M02_E360_LOAD_ORIGINAL lane={k.Lane} rawFile={k.File} sha={k.FileSha} hand={sellerProof[k.Site].Character.Handle}");
           return true;
        }

        readonly Dictionary<string,(Squad Squad,Shop Shop,object Home)> roles=new(StringComparer.Ordinal);
        internal bool WitnessedOriginalA(World w,CharacterId id,CharacterCold cold,object link,SaveCharacter source)
            =>done&&!overflow&&confirmed.Count==2&&!invalid.Contains("A")&&
              pins.TryGetValue("A",out var a)&&ReferenceEquals(a.World,w)&&a.Id==id&&a.EventTick>=0&&
              ReferenceEquals(a.Cold,cold)&&ReferenceEquals(a.Link,link)&&ReferenceEquals(a.Source,source)&&
              CurrentPin(w,"A",a);
        bool CurrentPin(World w,string lane,Pin p)
        {
            if(!Scope(w)||!ReferenceEquals(w,p.World)||!roles.TryGetValue(lane,out var role)||
               !w.Characters.TryResolveNext(p.Id,out var slot)||slot!=p.Slot||!w.Characters.IsAlive(p.Id)||
               !ReferenceEquals(w.Characters.Cold(slot),p.Cold)||p.Cold.DiedTick>=0||
               !ReferenceEquals(p.Cold.Save,p.Link)||!ReferenceEquals(p.Link.Source,p.Source)||
               w.Squads.Find(p.Cold.SquadId) is not {} squad||!ReferenceEquals(squad,role.Squad)||
               !ReferenceEquals(squad.Shop,role.Shop)||!ReferenceEquals(squad.HomeBuilding,role.Home)||squad.Leader!=p.Id||
               squad.HomeBuilding is not {} home||w.ActiveZones?.Contains(WorldLayout.ZoneOf(home.Position.X,home.Position.Z))!=true)
                return false;
            return true;
        }
        bool Archive(){
          try{
            if(!Exact(save))return false;
            var arc=SaveGame.Load(save);
            if(arc.RejectedFiles.Count!=0)return false;
            foreach(var k in Expected){
                var local=k.Site[(k.Site.IndexOf(':')+1)..];
                var candidates=arc.Zones.Where(z=>z.Key.ToString()=="46.16").SelectMany(z=>z.Value.BuildingList!.Instances
                    .Where(b=>b.Id==local&&b.Target==k.Definition).Select(b=>(b,z.Value))).ToArray();
                if(candidates is not [var x]||x.b.States.Distinct(StringComparer.Ordinal).Count()!=x.b.States.Count||
                   x.Value.File.Records.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding&&x.b.States.Contains(r.StringId)).ToArray() is not [var native]||
                   native.Strings.GetValueOrDefault("owner faction ID")!=k.Owner||native.Strings.GetValueOrDefault("meitou template")!=k.Template)return false;
                var platoons=arc.Platoons.Where(p=>p.FactionId==k.Owner&&p.SquadTemplate==k.Template&&
                    new[]{"C","CS","I","S","TYPE"}.All(a=>p.Record.Ints.GetValueOrDefault("homebuilding"+a,int.MinValue)==native.Ints.GetValueOrDefault("handle"+a,int.MaxValue)&&
                        p.Record.Ints.GetValueOrDefault("handle"+a,int.MinValue)==native.Ints.GetValueOrDefault("residents"+a,int.MaxValue))).ToArray();
                if(platoons is not [var p]||p.Characters.Count(c=>c.IsLeader&&c.RecordId==k.Seller&&c.OwnerFactionId==k.Owner)!=1)return false;
                ArchiveSeller(arc,p,k);
                var grids=native.Strings.Where(s=>s.Key.StartsWith("meitou container ",StringComparison.Ordinal)).OrderBy(s=>s.Key,StringComparer.Ordinal).ToArray();
                long units=0;int stacks=0;
                foreach(var grid in grids){
                    using var json=JsonDocument.Parse(grid.Value);
                    var coords=new HashSet<(int X,int Y)>();
                    foreach(var lot in json.RootElement.EnumerateArray()){
                        var q=lot.GetProperty("Q").GetInt32();
                        if(q<=0||string.IsNullOrWhiteSpace(lot.GetProperty("R").GetString())||
                           !coords.Add((lot.GetProperty("X").GetInt32(),lot.GetProperty("Y").GetInt32())))return false;
                        units+=q;stacks++;
                    }
                    if(coords.Count==0)return false;
                }
                if(grids.Length!=k.ArchiveGrids||stacks!=k.ArchiveStacks||units!=k.ArchiveUnits)return false;
                Note($"M02_E360_ARCHIVE lane={k.Lane} site={k.Site} definition={k.Definition} owner={k.Owner} template={k.Template} sellerRecord={k.Seller} nativeState={native.StringId} archivedFills={p.Record.Ints.GetValueOrDefault("meitou shop fills",-1)} savedGrids={grids.Length} savedStacks={stacks} savedUnits={units} archiveVariantDigest={Digest(JsonSerializer.Serialize(grids))} archivedSellerHand={(sellerProof.TryGetValue(k.Site,out var seller)?seller.Character.Handle.ToString():"unknown")} archivePlatoonFile={k.File.Replace(' ','_')} archivePlatoonSHA={(sellerProof.ContainsKey(k.Site)?k.FileSha:"unknown")} diskOnly=True");
            }
            return true;
          }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or KeyNotFoundException or JsonException){return false;}
        }
        void ArchiveSeller(SaveGame arc,SavePlatoon p,Key k){
          try{
            var expectedPath=Path.Combine(save,"platoon",k.File);
            if(!string.Equals(Path.GetFileNameWithoutExtension(p.FileName),Path.GetFileNameWithoutExtension(k.File),StringComparison.Ordinal)||
               (File.GetAttributes(expectedPath)&FileAttributes.ReparsePoint)!=0||Hash(expectedPath)!=k.FileSha)return;
            var raw=p.Characters.Single(c=>c.IsLeader&&c.RecordId==k.Seller&&c.OwnerFactionId==k.Owner);
            var resolved=arc.BuildHandles().Character(raw.Handle);
            var hits=arc.Platoons.SelectMany(q=>q.Characters).Where(c=>c.Handle==raw.Handle).Take(2).ToArray();
            if(raw.Handle!=(k.Lane=="A"?new Hand(1,55,826133141,1,835834168):new Hand(1,58,-1604527461,1,1005634264))||hits is not [var unique]||!ReferenceEquals(unique,raw)||!ReferenceEquals(resolved,raw)||!ReferenceEquals(raw.Platoon,p))return;
            var entries=SaveLastingIds.Read(arc.LastingIds)?.Entries;
            var ids=entries?.Where(x=>x.Hand==raw.Handle).Take(2).ToArray();
            ulong? id=ids is [var x]&&x.Record==k.Seller&&x.Id!=0&&entries!.Count(y=>y.Id==x.Id)==1?x.Id:null;
            sellerProof[k.Site]=new(raw,k.File,k.FileSha,id);
          }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or KeyNotFoundException){}
        }
        bool Scope(World w)=>w.Settings.Server is null&&w.Start.Kind==WorldStartKind.Load&&
          string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
        bool Match(Key k,CharacterCold c,SaveCharacter src)=>sellerProof.TryGetValue(k.Site,out var disk)&&
           !c.IsPlayer&&c.RecordId==k.Seller&&src.Handle==disk.Character.Handle&&src.RecordId==k.Seller&&src.IsLeader&&
           src.OwnerFactionId==k.Owner&&src.Platoon.FactionId==k.Owner&&src.Platoon.SquadTemplate==k.Template&&
           (Path.GetFileName(src.Platoon.FileName)==k.File||Path.GetFileName(src.Platoon.FileName)==Path.GetFileNameWithoutExtension(k.File));
        public void Loaded(World w,in CharacterLoaded notice){
          if(done)return;
          if(!Scope(w))return;
          var t=w.Characters;var id=notice.Character;
          // IsAlive validates range, alive and generation against Previous; _next is not the committed buffer Outside.
          bool next=t.TryResolveNext(id,out var nextSlot),prev=t.IsAlive(id);
          var nc=next?t.Cold(nextSlot):null;
          var pc=prev?t.Cold(id.Slot):null;
          var phase=t.Phase.ToString();
          if(firstEvents.Count>=1024&&!firstEvents.ContainsKey(id)){overflow=true;return;}
          bool first=firstEvents.TryAdd(id,new(notice.Tick,phase,next,prev,nc is not null,pc is not null,nc?.Save is not null,pc?.Save is not null,nc?.Save?.Source is not null,pc?.Save?.Source is not null));
          // Only the observed native Outside dispatch is a valid witness here. Other phases stay diagnostic.
          bool appropriate=t.Phase==TablePhase.Outside&&prev&&(!next||nextSlot==id.Slot&&ReferenceEquals(nc,pc));
          int slot=id.Slot;
          var c=appropriate?pc:null;var link=c?.Save;var src=link?.Source;
          if(c is null||link is null||src is null)return;
          var match=Expected.Where(k=>sellerProof[k.Site].Character.Handle==src.Handle).Take(2).ToArray();
          if(match is not [var key])return;
          if(!first||!Match(key,c,src)||!w.Characters.IsAlive(notice.Character)||pins.ContainsKey(key.Lane)||
             c.LastingId.Value!=0&&w.LastingIds.Find(c.LastingId)!=notice.Character){
             invalid.Add(key.Lane);Note($"M02_E360_LOAD_EVENT lane={key.Lane} accepted=False firstCallback={first} eventTick={notice.Tick} phase={phase} originalProofNotEstablished=True");return;
          }
          pins.Add(key.Lane,new(w,notice.Character,slot,c,link,src,notice.Tick,w.Tick,phase));
          Note($"M02_E360_LOAD_EVENT lane={key.Lane} accepted=True eventTick={notice.Tick} worldTick={w.Tick} nativeActor={notice.Character} phase={phase} slot={slot} hand={src.Handle} authoritative=Previous nextResolved={next} previousResolved={prev} nextCold={nc is not null} previousCold={pc is not null} nextSave={nc?.Save is not null} previousSave={pc?.Save is not null} nextSource={nc?.Save?.Source is not null} previousSource={pc?.Save?.Source is not null} sourceAtCallback=True stable={c.LastingId.Value} initialConstructionNotAsserted=True");
        }
        public void Removed(World w,in CharacterRemoved removed){
          if(!Scope(w))return;
          var id=removed.Character;
          foreach(var pair in pins.Where(x=>x.Value.Id==id).ToArray()){
             invalid.Add(pair.Key);Note($"M02_E360_LOAD_REMOVED lane={pair.Key} eventTick={removed.Tick} dead={removed.Dead} continuityLost=True");
          }
        }
        public void SlowWorld(World w){
          if(!Scope(w)||w.Characters.Phase!=TablePhase.SlowWorld||w.Players.Seats.Count!=1||w.PerPlayerVendorCats)return;
          if(done)
          {
             foreach(var row in pins)
                 if(confirmed.Contains(row.Key)&&!invalid.Contains(row.Key)&&!CurrentPin(w,row.Key,row.Value)){
                    invalid.Add(row.Key);Note($"M02_E360_LOAD_INVALIDATED lane={row.Key} tick={w.Tick}");
                 }
             return;
          }
          if(w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active)return;
          var towns=p.Data.Sites.Where(s=>s.Town.Id==Town).Take(2).ToArray();
          if(towns is [var town]&&p.StatusOf(town.Index).ToString()=="Loaded")
          foreach(var key in Expected){
            if(invalid.Contains(key.Lane))continue;
            var rows=w.Squads.All.Where(s=>s.HomeBuilding?.Key==key.Site||s.Shop?.Building==key.Site).Take(2).ToArray();
            if(rows is not [var q]||q.HomeBuilding is not {} home||home.Key!=key.Site||q.Shop is not {} shop||
              shop.Building!=key.Site||q.Town!=town.Index||q.TemplateId!=key.Template||p.Data.FactionId(q.Faction)!=key.Owner||
              q.Faction==w.Player.Faction||q.ShopOwner is not null||!active.Contains(WorldLayout.ZoneOf(home.Position.X,home.Position.Z)))continue;
            var authored=town.Buildings.Where(x=>x.Key==key.Site).Take(2).ToArray();
            if(authored is not [var native]||native.BuildingId!=key.Definition||p.Data.LevelOwnerOf(native,p.Data.FactionOfSite(town.Index))!=q.Faction||w.Fixtures.IsDestroyed(native))continue;
            var id=q.Leader;
            if(id.IsNone||!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
               w.Characters.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false},Save:{} link} current||current.Faction!=q.Faction||
               link.Source is not {} src||!Match(key,current,src))continue;
            if(!pins.TryGetValue(key.Lane,out var pin)){
               if(late.Add(key.Lane)){var obs=firstEvents.GetValueOrDefault(id);Note($"M02_E360_LOAD_LATE lane={key.Lane} actor={id} hand={src.Handle} earlierCallback={(obs is not null)} eventTick={obs?.Tick} phase={obs?.Phase} nextResolved={obs?.Next} previousResolved={obs?.Previous} nextCold={obs?.NextCold} previousCold={obs?.PreviousCold} nextSave={obs?.NextSave} previousSave={obs?.PreviousSave} nextSource={obs?.NextSource} previousSource={obs?.PreviousSource} eventContinuityUnknown=True");}
               continue;
            }
            if(w.Tick<=pin.WorldTick)continue;
            if(!ReferenceEquals(pin.World,w)||pin.Id!=id||pin.Slot!=slot||!ReferenceEquals(pin.Cold,current)||
              !ReferenceEquals(pin.Link,link)||!ReferenceEquals(pin.Source,src)||
              current.LastingId.Value!=0&&w.LastingIds.Find(current.LastingId)!=id){
                invalid.Add(key.Lane);Note($"M02_E360_LOAD_BIND lane={key.Lane} pass=False reason=callback-to-next-slowworld-ref-mismatch");continue;
            }
            var aliases=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(x=>w.Characters.TryResolveNext(x,out var at)&&
              w.Characters.Cold(at)?.Save?.Source is {} c&&c.Handle==src.Handle).Take(2).ToArray();
            if(aliases is not [var one]||one!=id){invalid.Add(key.Lane);continue;}
            if(!roles.ContainsKey(key.Lane))roles.Add(key.Lane,(q,shop,home));
            if(confirmed.Add(key.Lane))Note($"M02_E360_LOAD_BIND lane={key.Lane} pass=True callbackTick={pin.EventTick} callbackPhase={pin.Phase} firstAttestedLaterSlowWorldTick={w.Tick} actor={id} sameRefs=True exactNativeLeaderHomeShop=True rawOriginal={key.File} stable={current.LastingId.Value} beforeAnyGuardInThisBench=True notBirthProof=True");
          }
          if(confirmed.Count==2||w.Tick>=3600||overflow){
            done=true;
            bool hashes=false;try{hashes=Exact(save)&&Expected.All(k=>Hash(Path.Combine(save,"platoon",k.File))==k.FileSha);}catch(IOException){}catch(UnauthorizedAccessException){}
            Note($"M02_E360_LOAD_END pass={confirmed.Count==2&&invalid.Count==0&&!overflow&&hashes} aConfirmed={confirmed.Contains("A")} cConfirmed={confirmed.Contains("C")} invalid={string.Join(",",invalid)} overflow={overflow} archiveHashesSame={hashes} callbackDispatchNotBirth=True");return;
          }
          if(w.Tick>=nextWait){nextWait=w.Tick+300;Note($"M02_E360_LOAD_WAIT tick={w.Tick} capturedCallbacks={firstEvents.Count} confirmed={confirmed.Count}");}
        }
    }
}
