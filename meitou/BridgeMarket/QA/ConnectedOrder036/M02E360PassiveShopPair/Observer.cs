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
using Meitou.Simulation.Trading;

public sealed class M02E360PassiveShopPairV2Qa : IMod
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
    public void Initialize(ModContext ctx){
        var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
        if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m02_e360_passive_shop_pair_v2"||string.IsNullOrEmpty(save)||
           !Path.IsPathFullyQualified(save)||Path.GetFileName(save) is not ("Bridge-QA-Limits" or "Bridge-QA-RouteCheckpoint")||
           Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
           !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Exact(save))return;
        ctx.AddSystem("m02-e360-exact-two-live-shops-and-seller-hands-readonly",_=>new Probe(save,ctx.Log),SystemAnchor.End);
    }
    sealed record ArchivedSeller(SaveCharacter Character,string File,string Sha,ulong? Stable);
    sealed record Live(Key K, Squad Squad,Shop Shop,CharacterId Actor,ulong? Stable,string HandProof,string[] Keys,Inventory[] Grids,ItemInstance[] Lots,string Digest,long Units);
    sealed class Probe(string save,Action<string> log):ITickSystem
    {
        bool started,done;
        readonly Dictionary<string,ArchivedSeller> sellerProof=new(StringComparer.Ordinal);
        long next;
        int reads,changes,waits;
        string? previous,lastWait;
        int? firstA,firstC;
        int demonstratedC;
        void Note(string line)=>log(line+" readOnly=True noHydration=True noStableMint=True");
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
            if(hits is not [var unique]||!ReferenceEquals(unique,raw)||!ReferenceEquals(resolved,raw)||!ReferenceEquals(raw.Platoon,p))return;
            var entries=SaveLastingIds.Read(arc.LastingIds)?.Entries;
            var ids=entries?.Where(x=>x.Hand==raw.Handle).Take(2).ToArray();
            ulong? id=ids is [var x]&&x.Record==k.Seller&&x.Id!=0&&entries!.Count(y=>y.Id==x.Id)==1?x.Id:null;
            sellerProof[k.Site]=new(raw,k.File,k.FileSha,id);
          }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or KeyNotFoundException){}
        }
        string Attest(World w,Key k,CharacterId id,CharacterCold c){
            if(!sellerProof.TryGetValue(k.Site,out var disk))return "unknown-archive-seller-hand";
            if(c.RecordId!=k.Seller||c.Save?.Source is not {} src||src.Handle!=disk.Character.Handle||
               src.RecordId!=disk.Character.RecordId||src.OwnerFactionId!=k.Owner||!src.IsLeader||
               src.Platoon.FactionId!=k.Owner||src.Platoon.SquadTemplate!=k.Template||
               !string.Equals(Path.GetFileNameWithoutExtension(src.Platoon.FileName),Path.GetFileNameWithoutExtension(disk.File),StringComparison.Ordinal))
                return "unknown-live-source-hand-record-or-file";
            var matches=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(x=>w.Characters.TryResolveNext(x,out var at)&&
                w.Characters.Cold(at)?.Save?.Source is {} candidate&&candidate.Handle==disk.Character.Handle).Take(2).ToArray();
            if(matches is not [var unique]||unique!=id)return "unknown-live-source-hand-not-unique";
            return $"matched nativeHand={src.Handle} liveSellerRecord={c.RecordId} sellerArchiveFile={disk.File.Replace(' ','_')} sellerArchiveSHA={disk.Sha} archiveStable={disk.Stable?.ToString()??"unknown"}";
        }
        (Live? State,string Why) Read(World w,PopulationSystem pop,int town,Key k){
            var matched=w.Squads.All.Where(s=>s.HomeBuilding?.Key==k.Site||s.Shop?.Building==k.Site).Take(2).ToArray();
            if(matched is not [var q])return(null,"missing-or-ambiguous-home-shop");
            if(q.HomeBuilding is not {} h||h.Key!=k.Site||q.Shop is not {} shop||shop.Building!=k.Site||q.ShopOwner is not null||
               q.Town!=town||q.TemplateId!=k.Template||pop.Data.FactionId(q.Faction)!=k.Owner||q.Faction==w.Player.Faction||
               w.ActiveZones?.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))!=true)return(null,"scope-or-zone");
            var authored=pop.Data.Sites.Single(s=>s.Index==town).Buildings.Where(x=>x.Key==k.Site).Take(2).ToArray();
            if(authored is not [var home]||home.BuildingId!=k.Definition||pop.Data.LevelOwnerOf(home,pop.Data.FactionOfSite(town))!=q.Faction||
               w.Fixtures.IsDestroyed(home))return(null,"native-home-owner-definition");
            var id=q.Leader;
            if(id.IsNone||!w.Characters.TryResolveNext(id,out var slot)||w.Characters.Cold(slot) is not
               {IsPlayer:false,Medical:{Dead:false}} c||c.DiedTick>=0||!w.Characters.IsAlive(id)||c.Faction!=q.Faction)return(null,"native-seller-not-alive");
            var expectedInfo=pop.Data; // Live template/home/ownership establish acting native leader; no record-name matching.
            ulong? stable=c.LastingId.Value>0&&w.LastingIds.Find(c.LastingId)==id?c.LastingId.Value:null;
            var keys=shop.Containers.Order(StringComparer.Ordinal).ToArray();
            if(keys.Length is <1 or >128||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length)return(null,"native-container-list");
            var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
            var lots=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
            var rows=new List<string>();
            long units=0;
            foreach(var key in keys){
              if(!key.StartsWith(k.Site+"/",StringComparison.Ordinal)||w.Fixtures.Find(key) is not {Contents:{} g} f||f.Owner!=q.Faction||
                 w.ActiveZones?.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))!=true||g.Backpack is not null||
                 ReferenceEquals(g,shop.Stock)||!grids.Add(g))return(null,"native-grid-missing-owner-alias");
              foreach(var i in g.Items){
                if(i.Quantity<=0||i.Contents is not null||!lots.Add(i)||lots.Count>8192||expectedInfo.Items.Info(i.Record) is null||
                   !float.IsFinite(i.Quality)||!float.IsFinite(i.Charges)||!float.IsFinite(i.MaxCharges)||
                   !float.IsFinite(i.LimbDamage)||!float.IsFinite(i.LimbWear)||!float.IsFinite(i.LimbStun))return(null,"native-lot-unknown");
                rows.Add(JsonSerializer.Serialize(new object?[]{key,i.Section,i.X,i.Y,i.Record,i.MaterialId,i.CompanyId,i.ColourId,
                    i.Tags,i.Quantity,i.Quality,i.Charges,i.MaxCharges,i.Mark,i.Unique,i.Level,i.Width,i.Height,i.Rotated,i.StackLimit,
                    i.Type,i.ItemFunction,i.ModTag,i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.LimbDamage,i.LimbWear,i.LimbStun,i.Death,i.IsLocked}));
                units+=i.Quantity;
              }
            }
            rows.Sort(StringComparer.Ordinal);
            return(new(k,q,shop,id,stable,Attest(w,k,id,c),keys,grids.ToArray(),lots.ToArray(),Digest(JsonSerializer.Serialize(new[]{keys,rows.ToArray()})),units),"ok");
        }
        public void SlowWorld(World w){
            if(done||w.Tick<240||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
               w.Characters.Phase!=TablePhase.SlowWorld||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+Step;
            if(!started){started=true;if(!Archive()){Note("M02_E360_PAIR_END archiveExact=False liveUnknown=True");done=true;return;}}
            if(w.SystemOf<PopulationSystem>() is not {} pop){Wait(w,"population");return;}
            var towns=pop.Data.Sites.Where(s=>s.Town.Id==Town).Take(2).ToArray();
            if(towns is not [var town]||pop.StatusOf(town.Index).ToString()!="Loaded"){Wait(w,"native-town-not-loaded");return;}
            var (a,wa)=Read(w,pop,town.Index,Expected[0]);var (c,wc)=Read(w,pop,town.Index,Expected[1]);
            if(a is null||c is null){Wait(w,"A="+wa+" C="+wc);return;}
            if(ReferenceEquals(a.Shop,c.Shop)||ReferenceEquals(a.Shop.Stock,c.Shop.Stock)||a.Actor==c.Actor||
               (a.Stable is >0&&a.Stable==c.Stable)||a.Keys.Intersect(c.Keys,StringComparer.Ordinal).Any()||
               a.Grids.Intersect(c.Grids,ReferenceEqualityComparer.Instance).Any()||a.Lots.Intersect(c.Lots,ReferenceEqualityComparer.Instance).Any()||
               a.Grids.Any(x=>ReferenceEquals(x,c.Shop.Stock))||c.Grids.Any(x=>ReferenceEquals(x,a.Shop.Stock))){
                Wait(w,"cross-pair-alias");return;}
            reads++;
            firstA??=a.Shop.Fills;firstC??=c.Shop.Fills;
            demonstratedC=Math.Max(demonstratedC,c.Shop.Fills-firstC.Value);
            string state=$"{a.Digest}|{c.Digest}|{a.Shop.Fills}|{c.Shop.Fills}|{a.Shop.NextRestockTick}|{c.Shop.NextRestockTick}|{a.Squad.Money}|{c.Squad.Money}|{a.Actor}|{c.Actor}|{a.Stable}|{c.Stable}|{a.HandProof}|{c.HandProof}";
            if(state!=previous&&changes++<16){Emit(w,a,town.Index);Emit(w,c,town.Index);}
            previous=state;
            if(w.Tick>=Cap){Note($"M02_E360_PAIR_END tick={w.Tick} simultaneousNativeReads={reads} observationsChanged={changes} firstA={firstA} lastA={a.Shop.Fills} firstC={firstC} lastC={c.Shop.Fills} observedCPositiveFillDelta={demonstratedC} noRefillCauseClaim=True");done=true;}
        }
        void Wait(World w,string why){
            if(why!=lastWait&&waits++<8){lastWait=why;Note($"M02_E360_PAIR_WAIT tick={w.Tick} reason={why} liveUnknown=True");}
            if(w.Tick>=Cap){Note($"M02_E360_PAIR_END tick={w.Tick} simultaneousNativeReads={reads} finalLiveUnknown=True reason={why}");done=true;}
        }
        void Emit(World w,Live s,int town)=>Note($"M02_E360_LIVE tick={w.Tick} lane={s.K.Lane} site={s.K.Site} town={town} owner={s.K.Owner} template={s.K.Template} runtimeSeller={s.Actor} stableSeller={s.Stable?.ToString()??"unknown"} sellerHandProof={s.HandProof} purse={s.Squad.Money} fills={s.Shop.Fills} nextRestock={s.Shop.NextRestockTick} actualNativeGrids={s.Keys.Length} stacks={s.Lots.Length} units={s.Units} exactPhysicalDigest={s.Digest} pairDistinct=True");
    }
}
