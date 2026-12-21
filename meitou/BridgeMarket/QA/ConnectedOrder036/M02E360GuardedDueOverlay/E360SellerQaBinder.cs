using Meitou.Modding;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;
using Lease=LivingEconomyBridge.Qa.QaArchivedSellerLease;

namespace LivingEconomyBridge.Qa;

/// Unwired E360 QA binder, no hook of its own. Existing DailyRestock prefix may
/// call Allows only after trusted early original hydration is independently proved.
internal sealed class E360SellerQaBinder
{
    internal const string Enable="LEB_E360_EXACT_HAND_QA";
    const string ManifestSha="A2890CF75A77C342946BFDAD408EE1CEF5F37208D7497E56AC78C3FD66CE6FE0";
    sealed record Lane(string Site,string Definition,string Owner,string Template,string Seller,Hand Hand,
        Lease.Hand StructuralHand,string RelativePlatoon);
    // Hand constructor order taken from verified Meitou M13: type, C, CS, I, S.
    static readonly Lane A=new("46.16:5400-rebirth-INGAME","4104-D-TwoStorey.mod","1088-gamedata.base","52330-rebirth.mod",
      "1038-gamedata.base",new(1,55,826133141,1,835834168),new(1,55,826133141,1,835834168),"platoon/Traders Guild_0.platoon");
    static readonly Lane C=new("46.16:5416-rebirth-INGAME","3384-TwoStorey.mod","50358-rebirth.mod","2240-gamedata.base",
      "1501-gamedata.base",new(1,58,-1604527461,1,1005634264),new(1,58,-1604527461,1,1005634264),"platoon/Machinists_0.platoon");
    readonly string save;
    readonly Lane lane;
    readonly Lease.License licence;
    readonly Lease.Archive disk;
    readonly Lease lease;
    readonly Func<World,CharacterId,CharacterCold,object,SaveCharacter,bool> witnessedOriginalHydration;
    E360SellerQaBinder(string path,Lane lane, object sealedManifest,
         Func<World,CharacterId,CharacterCold,object,SaveCharacter,bool> witness)
    {
        save=path;this.lane=lane;witnessedOriginalHydration=witness;
        licence=new(lane.Site,lane.Owner,lane.Definition,lane.Seller,lane.StructuralHand,path,lane.RelativePlatoon,ManifestSha);
        disk=new(licence,sealedManifest,true,true,true,true);lease=new(licence);
    }
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static string HashFile(string path){using var input=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);return Convert.ToHexString(SHA256.HashData(input));}
    static bool Exact(string? a,string? b)=>a is not null&&b is not null&&string.Equals(a,b,
        OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    static bool Plain(string path){
        for(string? p=path;p is not null;p=Path.GetDirectoryName(p))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    static string? Seal(string path,string namedManifest)
    {
        if(!Plain(path)||!Plain(namedManifest)||new FileInfo(namedManifest).Length is <1 or >32768)return null;
        var raw=File.ReadAllBytes(namedManifest);
        if(Hash(raw)!=ManifestSha)return null;
        var text=new UTF8Encoding(false,true).GetString(raw);
        if(!text.EndsWith((char)10)||text.Contains((char)13)||text.StartsWith((char)65279))return null;
        var rows=text.Split((char)10)[..^1];
        if(rows.Length!=140)return null;
        var expected=new Dictionary<string,string>(StringComparer.Ordinal);
        var aliases=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? prior=null;
        foreach(var row in rows){
            var pair=row.Split((char)9);
            if(pair is not [var digest,var relative]||digest.Length!=64||!digest.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F')||
                relative.Length is <1 or >300||relative.Contains((char)92)||relative.Contains((char)58)||relative.Any(char.IsControl)||
                relative.Split('/').Any(s=>s.Length==0||s is "." or ".."||s!=s.Trim())||
                !aliases.Add(relative)||prior is not null&&StringComparer.Ordinal.Compare(prior,relative)>=0)return null;
            expected.Add(relative,digest);prior=relative;
        }
        var actual=new SortedDictionary<string,string>(StringComparer.Ordinal);
        var walk=new Stack<string>();walk.Push(path);
        while(walk.TryPop(out var dir)){
            foreach(var entry in Directory.GetFileSystemEntries(dir)){
                var attrs=File.GetAttributes(entry);
                if((attrs&FileAttributes.ReparsePoint)!=0)return null;
                if((attrs&FileAttributes.Directory)!=0){walk.Push(entry);continue;}
                var name=Path.GetRelativePath(path,entry).Replace((char)92,(char)47);
                if(!expected.TryGetValue(name,out var digest)||!actual.TryAdd(name,entry)||HashFile(entry)!=digest)return null;
            }
        }
        return actual.Count==expected.Count?ManifestSha:null;
    }
    internal static E360SellerQaBinder? Open(ModContext context,string path,
        Func<World,CharacterId,CharacterCold,object,SaveCharacter,bool> originalEarlyHydration)
    {
        var externalManifest=Path.Combine(context.Folder,"E360-RouteCheckpoint.files.sha256.tsv");
        try{
            if(Environment.GetEnvironmentVariable(Enable)!="1"||originalEarlyHydration is null||!Path.IsPathFullyQualified(path)||
               path!=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))||!Path.IsPathFullyQualified(externalManifest))return null;
            var folder=Directory.GetParent(path);var profile=folder?.Parent;var run=profile?.Parent;
            if(folder?.Name!="save"||profile?.Name!="profile"||run?.Name.StartsWith("tz06-m02-",StringComparison.Ordinal)!=true||
               run.Parent?.Name!="Kenshi-Dot-QA-Market036-1219"||Path.GetFileName(path) is not ("Bridge-QA-Limits" or "Bridge-QA-RouteCheckpoint")||
               !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal))return null;
            var root=run.Parent.FullName;
            var expectedProfile=Path.GetFullPath(profile.FullName);
            var expectedMods=Path.Combine(root,"test-game","mods");
            var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
            var liveProfile=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
            var marker=Path.Combine(root,".bridge-market-qa");
            if(mode!="m02_e360_passive_shop_pair_v2"||!run.Name.StartsWith("tz06-m02-e360-guarded-due-",StringComparison.Ordinal)||
               !Exact(liveProfile,expectedProfile)||!Plain(path)||!Plain(context.Folder)||!Plain(marker)||
               !Exact(Directory.GetParent(context.Folder)?.FullName,expectedMods)||new FileInfo(marker).Length is <1 or >64||
               File.ReadAllText(marker,Encoding.ASCII).Trim()!="BRIDGE-MARKET-QA/1")return null;
            var selected=A;
            if(selected is null||Seal(path,externalManifest) is null)return null;
            var arc=SaveGame.Load(path);
            if(arc.RejectedFiles.Count!=0||Seal(path,externalManifest) is null)return null;
            var character=arc.BuildHandles().Character(selected.Hand);
            var unique=arc.Platoons.SelectMany(t=>t.Characters).Where(c=>c.Handle==selected.Hand).Take(2).ToArray();
            if(unique is not [var archived]||!ReferenceEquals(archived,character)||!ArchiveLeader(archived,selected))return null;
            var local=selected.Site[(selected.Site.IndexOf(':')+1)..];
            var buildings=arc.Zones.Where(z=>z.Key.ToString()=="46.16").SelectMany(z=>z.Value.BuildingList!.Instances
                 .Where(b=>b.Id==local&&b.Target==selected.Definition).Select(b=>(b,z.Value))).Take(2).ToArray();
            if(buildings is not [var x]||x.Value.File.Records.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding&&x.b.States.Contains(r.StringId)).Take(2).ToArray() is not [var home]||
               home.Strings.GetValueOrDefault("owner faction ID")!=selected.Owner||home.Strings.GetValueOrDefault("meitou template")!=selected.Template||
               !new[]{"C","CS","I","S","TYPE"}.All(k=>archived.Platoon.Record.Ints.GetValueOrDefault("homebuilding"+k,int.MinValue)==home.Ints.GetValueOrDefault("handle"+k,int.MaxValue)&&
                  archived.Platoon.Record.Ints.GetValueOrDefault("handle"+k,int.MinValue)==home.Ints.GetValueOrDefault("residents"+k,int.MaxValue)))return null;
            return new(path,selected,new object(),originalEarlyHydration);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NullReferenceException){return null;}
    }
    static bool ArchiveLeader(SaveCharacter src,Lane k)
        =>src.Handle==k.Hand&&src.RecordId==k.Seller&&src.OwnerFactionId==k.Owner&&src.IsLeader&&
           src.Platoon.FactionId==k.Owner&&src.Platoon.SquadTemplate==k.Template&&
           string.Equals(Path.GetFileNameWithoutExtension(src.Platoon.FileName),
               Path.GetFileNameWithoutExtension(k.RelativePlatoon),StringComparison.Ordinal);
    internal bool Allows(World w,Shop shop)
    {
        if(shop.Building!=lane.Site)return false;
        if(!Exact(w.Start.SaveFolder,save)||w.Start.Kind!=WorldStartKind.Load||w.Settings.Server is not null||
           w.Players.Seats.Count!=1||w.PerPlayerVendorCats){return lease.Observe(disk,null);}
        try{
            if(w.SystemOf<PopulationSystem>() is not {} pop||pop.Data.Sites.Where(s=>s.Town.Id=="1078-gamedata.base").Take(2).ToArray() is not [var town]||
               pop.StatusOf(town.Index).ToString()!="Loaded"||
               w.Squads.All.Where(s=>s.HomeBuilding?.Key==lane.Site||s.Shop?.Building==lane.Site).Take(2).ToArray() is not [var squad]||
               !ReferenceEquals(squad.Shop,shop)||squad.HomeBuilding is not {} home||home.Key!=lane.Site||squad.ShopOwner is not null||
               squad.Town!=town.Index||squad.TemplateId!=lane.Template||pop.Data.FactionId(squad.Faction)!=lane.Owner||squad.Faction==w.Player.Faction||
               town.Buildings.Where(x=>x.Key==lane.Site).Take(2).ToArray() is not [var authored]||authored.BuildingId!=lane.Definition||
               pop.Data.LevelOwnerOf(authored,pop.Data.FactionOfSite(town.Index))!=squad.Faction||w.Fixtures.IsDestroyed(authored)||
               w.ActiveZones?.Contains(WorldLayout.ZoneOf(home.Position.X,home.Position.Z))!=true)
               return lease.Observe(disk,null);
            var actor=squad.Leader;
            if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var slot)||!w.Characters.IsAlive(actor)||
               w.Characters.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} cold||cold.DiedTick>=0||
               cold.Faction!=squad.Faction||cold.RecordId!=lane.Seller||cold.LastingId.Value!=0||
               cold.Save is not {} record||record.Source is not {} src||!ArchiveLeader(src,lane))return lease.Observe(disk,null);
            var hits=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(id=>w.Characters.TryResolveNext(id,out var at)&&
                w.Characters.Cold(at)?.Save?.Source is {} candidate&&candidate.Handle==lane.Hand).Take(2).ToArray();
            if(hits is not [var unique]||unique!=actor)return lease.Observe(disk,null);
            // Do not box native value-type identity and mistake it for stable reference.
            if(home.GetType().IsValueType||record.GetType().IsValueType)return lease.Observe(disk,null);
            bool original=lease.State==Lease.Stage.Unknown&&witnessedOriginalHydration(w,actor,cold,record,src);
            return lease.Observe(disk,new(licence,w,squad,shop,home,cold,record,src,actor.Slot,actor.Generation,0,true,true,true,original,true));
        }catch(Exception e)when(e is InvalidOperationException or ArgumentException or NullReferenceException){return lease.Observe(disk,null);}
    }
}
