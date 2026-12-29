using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Qa.DryWorkshopHost;
public sealed class Loader:IMod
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
    private const string Host="LEBDryWorkshopHost052QA", Fixture="LEBDryWorkshop052QA", Start="LEBDryWorkshopStart052QA";
    public void Initialize(ModContext ctx)
    {
        var mode=Environment.GetEnvironmentVariable("LEB052_DRY_MODE");
        if(mode is not ("control" or "active" or "diagnose" or "active-two" or "control-two")||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||
           !Path.IsPathFullyQualified(rawProfile)||!Path.IsPathFullyQualified(rawGame))return;
        try
        {
            var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile));
            var game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame));
            if(Path.GetDirectoryName(profile) is not {} run||!string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)||
               !Regex.IsMatch(Path.GetFileName(run),@"^DryWorkshop052-Paired-[0-9]{8}-[0-9]{9}-"+mode+"$")||
               !string.Equals(profile,Path.Combine(run,"profile"),PathCompare)||
               !string.Equals(game,Path.Combine(run,"game"),PathCompare))return;
            var mods=Path.Combine(game,"mods");
            var host=Path.Combine(mods,Host);
            var fixture=Path.Combine(mods,Fixture);
            var start=Path.Combine(mods,Start);
            var engine=Path.Combine(run,"client","Meitou.Simulation.dll");
            var args=Environment.GetCommandLineArgs();
            if(!string.Equals(Path.GetFullPath(ctx.Folder),host,PathCompare)||
               !new[]{run,profile,game,mods,host,fixture,start,Path.Combine(fixture,"leveldata")}.All(Plain)||
               !Directory.EnumerateFileSystemEntries(mods).Select(Path.GetFileName).Order(StringComparer.Ordinal)
                   .SequenceEqual(new[]{Host,Fixture,Start}.Order(StringComparer.Ordinal))||
               !VerifiedAssets(game,run)||!Sha(engine,EnginePin.Sha256)||
               !string.Equals(typeof(ProductionSystem).Assembly.Location,engine,PathCompare)||
               !Sha(Path.Combine(fixture,Fixture+".mod"),"0B15A611A2D72FFBD8C8184939E61E629190C40E10886A6DD961B4D3CCB42790")||
               !Sha(Path.Combine(fixture,"leveldata","leveldata.level"),"CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6")||
               !Sha(Path.Combine(fixture,"leveldata","zone.44.11.zone"),"B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F")||
               !Sha(Path.Combine(start,Start+".mod"),"488AF3791119C6649F8C712D3F3F625163562E48193F8C6BB2B2184415C09FF5")||
               args.Count(x=>x=="--new-game")!=1||args.Contains("--load")||args.Contains("--server")||!args.Contains("--no-gpu")||
               Array.IndexOf(args,"--new-game")+1>=args.Length||args[Array.IndexOf(args,"--new-game")+1]!="LEB QA Dry Workshop Scout"||
               Directory.Exists(Path.Combine(profile,"save"))&&Directory.EnumerateFileSystemEntries(Path.Combine(profile,"save")).Any())
                return;
            int horizon=0;
            if(mode=="control-two"&&(!int.TryParse(Environment.GetEnvironmentVariable("LEB052_DRY_TWO_HORIZON"),out horizon)||
               horizon is <7000 or >36000))return;
            if(mode is "active" or "active-two")
            {
                ctx.AddGoalType(ProductionSystem.DryCarryGoal,"QA dry workshop carry");
                ctx.AddGoalType(ProductionSystem.DryCarryWalk,"QA dry workshop walk");
                ctx.AddGoalType(DryQaCarryHost.WaitRow,"QA dry workshop wait");
            }
            ctx.AddSystem("leb-dry-workshop-private-host",_=>new DryQaCarryHost(
                mode switch {"active"=>DryQaCarryHost.Mode.Active,"active-two"=>DryQaCarryHost.Mode.ActiveTwo,"control-two"=>DryQaCarryHost.Mode.ControlTwo,"diagnose"=>DryQaCarryHost.Mode.Diagnose,_=>DryQaCarryHost.Mode.Disabled},true,ctx.Log,horizon),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("DRY_CARRY052 refused physical stage: "+ex.GetType().Name);}
    }
}