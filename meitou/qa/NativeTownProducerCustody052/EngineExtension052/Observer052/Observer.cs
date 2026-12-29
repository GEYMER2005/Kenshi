using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Qa.DryWorkshop;
public sealed class Observer:IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test";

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
    const string Mod="LEBDryWorkshopStart052QA", Fixture="LEBDryWorkshop052QA";
    const string Town="18205330-LEBDryWorkshop052QA-INGAME", TownRecord="18205331-LEBDryWorkshop052QA.mod";
    const string Owner="18205332-LEBDryWorkshop052QA.mod", Actor="18205335-LEBDryWorkshop052QA.mod", Squad="18205336-LEBDryWorkshop052QA.mod";
    const string Donor="44.11:18205333-LEBDryWorkshop052QA-INGAME", Target="44.11:18205334-LEBDryWorkshop052QA-INGAME";
    const string NativeDll="3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4";
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_DRY_WORKSHOP")!="OBSERVE-QUARRY-ONLY"||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||
           !Path.IsPathFullyQualified(rawProfile)||!Path.IsPathFullyQualified(rawGame))return;
        try
        {
            var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile));
            var game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame));
            if(Path.GetDirectoryName(profile) is not {} run||!string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)||
               !Regex.IsMatch(Path.GetFileName(run),@"^DryWorkshop052-Run-[0-9]{8}-[0-9]{9}$")||
               !string.Equals(profile,Path.Combine(run,"profile"),PathCompare)||
               !string.Equals(game,Path.Combine(run,"game"),PathCompare)||
               !string.Equals(Path.GetFullPath(ctx.Folder),Path.Combine(game,"mods",Mod),PathCompare)||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder,Path.Combine(game,"mods",Fixture),Path.Combine(game,"mods",Fixture,"leveldata")}.All(Plain)||
               !VerifiedAssets(game,run)||!Sha(Path.Combine(run,"client","Meitou.Simulation.dll"),NativeDll))return;
            ctx.AddSystem("leb-dry-workshop-052-observe-only",_=>new Watch(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("WORKSHOP052 refused isolation: "+ex.GetType().Name);}
    }
    sealed class Watch(Action<string> log):ITickSystem,IWorldReady
    {
        bool enabled,done,initialized,exactOperation,sourceRegistered;
        long start,next;
        int previous;
        void Note(string code,object v)=>log("WORKSHOP052 "+code+" "+JsonSerializer.Serialize(v));
        void End(World w,string outcome,bool pass=false){done=true;Note("END",new{w.Tick,outcome,pass,readOnly=true,ordersIssued=0,transfers=0,stockStaged=0});}
        public void Ready(World w,bool fromSave)
        {
            enabled=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            start=w.Tick;
            if(enabled)Note("ARMED",new{w.Tick,town=Town,owner=Owner,donor=Donor,target=Target,readOnly=true});
        }
        public void SlowWorld(World w)
        {
            if(!enabled||done)return;
            if(w.Tick-start>18000){End(w,!initialized?"no-empty-witness":!exactOperation?"no-native-civilian-operation":"no-native-output");return;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==Town&&t.Town.Id==TownRecord).Take(2).ToArray() is not [var site]||
               p.FactionOfSite(site.Index) is not (>=0 and var owner)||p.FactionId(owner)!=Owner||owner==w.Player.Faction||
               site.Buildings.Where(x=>x.Key==Donor).Take(2).ToArray() is not [var source]||
               site.Buildings.Where(x=>x.Key==Target).Take(2).ToArray() is not [var target]||
               source.IsShop||target.IsShop||p.LevelOwnerOf(source,owner)!=owner||p.LevelOwnerOf(target,owner)!=owner||
               w.Fixtures.IsDestroyed(source)||w.Fixtures.IsDestroyed(target))return;
            bool Loaded(TownBuilding x)
            {
                var q=x.Position;var z=WorldLayout.ZoneOf(q.X,q.Z);
                return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(q.X,q.Z);
            }
            if(!Loaded(source)||!Loaded(target))return;
            var mine=ProductionSystem.TownWorkOf(w,source);var mill=ProductionSystem.TownWorkOf(w,target);
            if(mine is not {Site:"townwork:"+Donor,Data.Id:"2073-gamedata.base",Output:{Recipe.Item:"1515-gamedata.base"} ore}||
               mill is not {Site:"townwork:"+Target,Data.Id:"1863-gamedata.base",Inputs:[var input],Output:{Recipe.Item:"580-gamedata.base"} output})return;
            if(input.Item!="1515-gamedata.base"||input.Count!=0||input.Level!=0||input.StrayCount!=0||output.Count!=0||mill.Operators!=0)
            {End(w,"virgin-refinery-changed");return;}
            var squads=w.Squads.All.Where(s=>s.TemplateId==Squad&&s.Town==site.Index&&s.Faction==owner&&s.Shop is null&&s.Ai?.Contract is null).Take(2).ToArray();
            if(squads is not [var team]||team.Members.Take(2).ToArray() is not [var who]||
               !w.Characters.TryResolveNext(who,out var slot)||w.Characters.Cold(slot) is not
               {IsPlayer:false,RecordId:Actor,Age:>=.9f,SlaveState:0,SlaveOwner:<0,IsImprisoned:false,InCombat:false,Fleeing:false,
                   Medical:{Dead:false,Incapacitated:false}} c||
               c.NpcClass.ToString()!="Civilian"||c.Faction!=owner||c.SquadId!=team.Id||c.OrderQueue.Count!=0||c.Guarding||
               !c.Carrying.IsNone||!c.CarriedBy.IsNone)return;
            bool operating=c.Ai?.WorkOperate?.Key==Donor&&c.Ai.Step==TaskType.OperateMachinery&&c.Operating&&mine.Operators==1;
            if(!initialized)
            {
                if(ore.Count!=0){End(w,"initial-source-stock-not-zero");return;}
                initialized=true;sourceRegistered=true;previous=0;
                Note("EMPTY",new{w.Tick,quarry=ore.Count,refineryInput=input.Count,refineryOutput=output.Count,fixtureTown=Town,readOnly=true});
            }
            if(mine.Operators>0&&!operating){End(w,"unexpected-quarry-operator");return;}
            if(operating&&!exactOperation)
            {
                exactOperation=true;
                Note("OPERATOR",new{w.Tick,actor=who.ToString(),record=Actor,squad=Squad,post=Donor,nativeClass="Civilian",orders=c.OrderQueue.Count,readOnly=true});
            }
            if(w.Tick>=next){next=w.Tick+900;Note("STATE",new{w.Tick,sourceRegistered,quarry=ore.Count,ore.Progress,operating,refineryInput=input.Count,refineryOutput=output.Count});}
            if(ore.Count<previous||ore.Count>ore.Recipe.Capacity){End(w,"quarry-count-discontinuity");return;}
            if(ore.Count>previous)
            {
                if(!operating||!exactOperation){End(w,"unattributed-native-stock");return;}
                Note("QUARRY",new{w.Tick,actor=who.ToString(),source=Donor,before=previous,stock=ore.Count,raw=ore.Recipe.Item,
                    refineryInput=input.Count,refineryOutput=output.Count,readOnly=true});
                End(w,"native-quarry-output-only",true);
            }
            previous=ore.Count;
        }
    }
}