using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Qa;

/// Read-only, commercial wheat stock witness; this never grants permission to take.
public sealed class NativeFlourDonorWitness052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Slot="Bridge-QA-FlourInput052";
    const string Town="155-rebirth-INGAME", Owner="defaultEmpireFactionSID";
    const string Source="43.11:12-Newwworld-INGAME", SourceRecord="4028-TwoStorey.mod";
    const string Team="56137-rebirth.mod", Baker="56138-rebirth.mod";
    const string Wheat="1913-gamedata.base", Flour="1932-gamedata.base", Silo="1930-gamedata.base";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_FLOUR_DONOR_"+k);
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Child(string? p,string root)=>p is not null&&Path.GetFullPath(p).StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    static StringComparison PathCompare=>StringComparison.OrdinalIgnoreCase;
    const uint OpenReparseDirectory=0x02200000, QueryReparse=0x000900A8, MountPointTag=0xA0000003;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint control,IntPtr input,uint inputLen,[Out] byte[] output,uint outputLen,out uint actual,IntPtr overlapped);
    static bool VerifiedJunction(string point,string exact)
    {
        if(!Directory.Exists(point)||!Plain(exact))return false;
        var path=new DirectoryInfo(point);
        // Inspect only the first target; reject symlinks and every chain.
        if(path.ResolveLinkTarget(returnFinalTarget:false) is not DirectoryInfo direct||
           !string.Equals(Path.TrimEndingDirectorySeparator(direct.FullName),exact,PathCompare)||
           !Plain(direct.FullName))return false;
        using var h=CreateFileW(point,0,7,IntPtr.Zero,3,OpenReparseDirectory,IntPtr.Zero);
        byte[] tag=new byte[16384];
        return !h.IsInvalid&&DeviceIoControl(h,QueryReparse,IntPtr.Zero,0,tag,(uint)tag.Length,out uint size,IntPtr.Zero)&&
            size>=8&&BitConverter.ToUInt32(tag)==MountPointTag;
    }
    static bool Sha(string path,string? expected)
    {
        if(expected is null||!Regex.IsMatch(expected,@"^[A-F0-9]{64}$")||!File.Exists(path)||
           (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream))==expected;
    }
    static bool VerifiedAssets(string game,string run)
    {
        if(!OperatingSystem.IsWindows())return false;
        // The only permitted reparse nodes point straight at the audited physical D copy.
        // No path below Steam (including an indirectly relocated D symlink) can pass.
        var labGame=Path.Combine(Lab,"game");
        var checkpoint=Path.Combine(Lab,"checkpoint");
        var marker=Path.Combine(checkpoint,"test-file-fingerprints.json");
        var exe=Environment.ProcessPath;
        if(!Plain(Path.GetPathRoot(Lab)!)||!Plain(Lab)||!Plain(labGame)||!Plain(checkpoint)||!File.Exists(marker)||
           (File.GetAttributes(marker)&FileAttributes.ReparsePoint)!=0||new FileInfo(marker).Length is <=0 or >8192||
           !Plain(Path.Combine(run,"client"))||exe is null||!Child(exe,Path.Combine(run,"client")))return false;
        foreach(var asset in new[]{"data","locale"})
        {
            var expected=Path.Combine(labGame,asset);
            if(!VerifiedJunction(Path.Combine(game,asset),expected))return false;
        }
        try
        {
            using var json=JsonDocument.Parse(File.ReadAllText(marker));
            if(json.RootElement.ValueKind!=JsonValueKind.Object)return false;
            string? Entry(string key)=>json.RootElement.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
            return Sha(Path.Combine(labGame,"data","gamedata.base"),Entry("steamGameData"))&&
                   Sha(Path.Combine(labGame,"kenshi_x64.exe"),Entry("steamExecutable"))&&
                   Sha(Path.Combine(game,"kenshi_x64.exe"),Entry("steamExecutable"))&&
                   Sha(exe,Entry("testClient"));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {return false;}
    }
    public void Initialize(ModContext ctx)
    {
        if(Env("OPT")!="OBSERVE-EXACT-COMMERCIAL-DONOR"||Env("PRODUCER") is not {} producer||
           !Regex.IsMatch(producer,@"^[A-Za-z0-9.:-]{1,150}$")||producer==Source||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||!Path.IsPathFullyQualified(rawProfile)||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||!Path.IsPathFullyQualified(rawGame))return;
        try
        {
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile));
            string game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame));
            if(Path.GetDirectoryName(profile) is not {} run||!string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)||
               !Regex.IsMatch(Path.GetFileName(run),@"^Flour052-Run-[0-9]{8}-[0-9]{9}-(control|active|donor)$")||
               !string.Equals(profile,Path.Combine(run,"profile"),PathCompare)||
               !string.Equals(game,Path.Combine(run,"game"),PathCompare)||
               !string.Equals(Path.GetFullPath(ctx.Folder),Path.Combine(game,"mods","LEBFlourDonorWitness052QA"),PathCompare)||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)||!VerifiedAssets(game,run))return;
            string saveRoot=Path.Combine(profile,"save"),save=Path.Combine(saveRoot,Slot);
            if(!Plain(saveRoot)||!Plain(save)||!Sha(Path.Combine(save,"quick.save"),Env("SEED_SHA256")))return;
            ctx.AddSystem("leb052-exact-flour-donor-read-only",_=>new Watch(ctx.Log,save,producer),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("FLOUR_DONOR052 invalid D isolate: "+ex.GetType().Name);}
    }
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static bool ReadyZone(World w,Vector3 v)=>Finite(v)&&w.ActiveZones?.Contains(WorldLayout.ZoneOf(v.X,v.Z))==true&&
        w.LoadedZones?.Contains(WorldLayout.ZoneOf(v.X,v.Z))==true;
    static bool PlainWheat(ItemInstance i)=>i.Record==Wheat&&i.Type==FcsRecordType.Item&&i.ItemFunction==0&&
        !i.Death&&!i.Unique&&!i.IsLocked&&!i.LockedOn&&i.Lock is null&&i.Contents is null&&i.Quantity>0&&
        i.Mark.Equals(StolenMark.None)&&i.Charges==1&&i.MaxCharges==1&&i.ChargeFraction is null&&
        i.LimbDamage==0&&i.LimbWear==0&&i.LimbStun==0&&float.IsFinite(i.Quality);
    static string Variant(ItemInstance i)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new{i.Record,i.Type,i.ItemFunction,i.Quality,i.Level,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,
            i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Width,i.Height,i.StackLimit,i.Charges,i.MaxCharges})));
    sealed class Watch(Action<string> log,string save,string producer):ITickSystem,IWorldReady
    {
        long next,deadline,boundTick;
        bool active,done;
        string? blocked,gridSignature;
        CharacterId seller=CharacterId.None;
        int sellerSquad=-1;
        Machine? boundProducer;
        Inventory[]? boundGrids;
        ItemInstance[]? boundLots;
        void Note(string code,object value)=>log("FLOUR_DONOR052 "+code+" "+JsonSerializer.Serialize(value));
        void Missing(string why,long tick)
        {
            if(blocked!=why){blocked=why;Note("WAIT",new{tick,why});}
            if(boundGrids is not null){done=true;Note("STOP",new{tick,why,samples=1,authority=false});}
        }
        public void Ready(World w,bool fromSave)
        {
            active=fromSave&&string.Equals(w.Start.SaveFolder,save,PathCompare)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            deadline=w.Tick+9000;
            if(active)Note("ARMED",new{producer,source=Source,readOnly=true});
        }
        public void SlowWorld(World w)
        {
            if(!active||done||w.Tick<next)return;
            next=w.Tick+150;
            if(w.Tick>deadline){done=true;Note("STOP",new{w.Tick,why=blocked??"no-second-native-sample",authority=false});return;}
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [var town])
            {Missing("wrong-world-or-town",w.Tick);return;}
            int owner=p.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction||p.FactionId(owner)!=Owner||
               town.Buildings.Where(x=>x.Key==Source&&x.BuildingId==SourceRecord).Take(2).ToArray() is not [var home]||
               !home.IsShop||home.ResidentsTemplate!=Team||p.LevelOwnerOf(home,owner)!=owner||
               w.Fixtures.IsDestroyed(home)||!ReadyZone(w,home.Position))
            {Missing("exact-authored-bakery-owner-template-or-zone-absent",w.Tick);return;}
            bool SameHome(string? key)=>key is not null&&(key==Source||key==home.RuntimeKey);
            var team=w.Squads.All.Where(x=>x.TemplateId==Team&&x.Faction==owner&&x.Town==town.Index&&
                x.HomeBuilding is {} h&&h.Key==Source&&SameHome(x.Shop?.Building)).Take(2).ToArray();
            if(team is not [var holder]||holder.Shop is not {UsesBags:false} shop||
               !holder.Members.Contains(holder.Leader)||!w.Characters.IsAlive(holder.Leader)||
               !w.Characters.TryResolveNext(holder.Leader,out int i)||
               w.Characters.Cold(i) is not {RecordId:Baker,IsPlayer:false,InCombat:false,IsImprisoned:false,
                   Medical:{Dead:false,Incapacitated:false}} baker||baker.Faction!=owner||baker.SquadId!=holder.Id||
               !ReadyZone(w,w.Characters.Next[i].Position))
            {Missing("exact-existing-native-baker-not-loaded",w.Tick);return;}
            var declarations=home.Fixtures.Where(f=>f.HoldsShopStock).OrderBy(f=>f.Id,StringComparer.Ordinal).ToArray();
            if(declarations.Length==0||declarations.Select(d=>d.Id).Distinct().Count()!=declarations.Length)
            {Missing("no-unambiguous-authored-shop-stock-fixture",w.Tick);return;}
            var physical=declarations.Select(d=>w.Fixtures.Find(d.Id)).ToArray();
            if(physical.Where((f,j)=>f?.Contents is null||f.RecordId!=declarations[j].RecordId||
                f.Owner!=owner||!ReadyZone(w,f.Position)||f.Floor is not {} floor||!SameHome(floor.Building)).Any())
            {Missing("authored-shop-fixture-not-materialized-or-not-owned-by-exact-town",w.Tick);return;}
            var grids=physical.Select(f=>f!.Contents!).ToArray();
            if(grids.Distinct(System.Collections.Generic.ReferenceEqualityComparer.Instance).Count()!=grids.Length||
               grids.Any(g=>ReferenceEquals(g,shop.Stock)||ReferenceEquals(g,baker.Inventory)||ReferenceEquals(g,baker.Inventory?.Backpack?.Contents)))
            {Missing("physical-shop-grid-alias",w.Tick);return;}
            var lots=grids.SelectMany((g,j)=>g.Items.Where(x=>x.Record==Wheat).Select(x=>(index:j,item:x))).ToArray();
            if(lots.Length==0||lots.Any(x=>!PlainWheat(x.item))||
               lots.Select(x=>x.item).Distinct(System.Collections.Generic.ReferenceEqualityComparer.Instance).Count()!=lots.Length)
            {Missing("no-distinct-clean-authored-physical-wheat",w.Tick);return;}
            if(w.Buildings.Find(producer) is not {TownBuilt:true,Complete:true,Destroyed:false,Stowed:false} b||
               b.Record!=Silo||b.Owner!=owner||b.TownSiteIndex!=town.Index||!ReadyZone(w,b.Position)||
               w.Machines.Find(producer) is not {Data:{IsProducer:true,IsAutomatic:false},Farm:null,Craft:null,Inputs.Length:1,
                   Output:{} output} m||m.Inputs[0].Item!=Wheat||m.Inputs[0].Rate<=0||output.Recipe.Item!=Flour||
               grids.Any(g=>ReferenceEquals(g,m.Storage)))
            {Missing("exact-separate-native-producer-not-materialized",w.Tick);return;}
            var rows=lots.Select(x=>new{fixture=declarations[x.index].Id,x.item.X,x.item.Y,x.item.Quantity,digest=Variant(x.item)})
                .OrderBy(x=>x.fixture,StringComparer.Ordinal).ThenBy(x=>x.X).ThenBy(x=>x.Y).ToArray();
            string signature=JsonSerializer.Serialize(rows);
            if(boundGrids is null)
            {
                boundTick=w.Tick;seller=holder.Leader;sellerSquad=holder.Id;boundProducer=m;boundGrids=grids;
                boundLots=lots.Select(x=>x.item).ToArray();gridSignature=signature;
            }
            else if(seller!=holder.Leader||sellerSquad!=holder.Id||!ReferenceEquals(boundProducer,m)||
               gridSignature!=signature||!grids.SequenceEqual(boundGrids,ReferenceEqualityComparer.Instance)||
               !lots.Select(x=>x.item).SequenceEqual(boundLots!,ReferenceEqualityComparer.Instance))
            {Missing("holder-stock-or-producer-changed-between-samples",w.Tick);return;}
            var at=w.Characters.Next[i].Position;
            Note(w.Tick==boundTick?"SAMPLE":"STABLE",new{w.Tick,town=Town,owner=Owner,source=Source,seller=seller.ToString(),
               lasting=baker.LastingId.Value>0?(ulong?)baker.LastingId.Value:null,sellerSquad,x=at.X,y=at.Y,z=at.Z,
               sellerObservedInterior=w.Walkability.InteriorNear(at,1f),
               slots=physical.Select((f,j)=>new{id=declarations[j].Id,locked=f!.Lock?.EffectivelyLocked==true}),
               access="commercial sale only; no door or physical pickup permission inferred",rows,
               producer,producerProvenance="QA placed",recipeSlot=0,rate=m.Inputs[0].Rate,
               capacity=m.Inputs[0].Recipe.Capacity,input=m.Inputs[0].Count,flour=output.Count,
               authority=false,procurement=false,observerMutated=false});
            if(w.Tick!=boundTick)done=true;
        }
    }
}
