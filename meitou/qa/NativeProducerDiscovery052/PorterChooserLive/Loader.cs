using System;
using System.IO;
using System.Linq;
using System.Numerics;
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

namespace LebProducerDiscovery052;
public sealed class PorterWitness : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_PORTER_CHOOSER_"+k);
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
    const string Fixture="LEBCityPorter052QA", StartDir="LEBCityPorterStart052QA", Observer="LEBCityPorterChooser052QA";
    public void Initialize(ModContext ctx)
    {
        if(Env("OPT")!="EXACT-AUTHORED-PORTER-NO-CUSTODY"||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} game||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} profile)return;
        try
        {
            if(!Path.IsPathFullyQualified(game)||!Path.IsPathFullyQualified(profile)||
               Path.GetDirectoryName(profile) is not {} run||Path.GetDirectoryName(run)!=Lab||
               !Regex.IsMatch(Path.GetFileName(run),@"^CityPorterChooser052-Run-[0-9]{8}-[0-9]{9}$")||
               Path.GetFileName(profile)!="profile"||game!=Path.Combine(run,"game")||
               !new[]{run,profile,game}.All(Plain)||!VerifiedAssets(game,run))return;
            string save=Path.Combine(profile,"save");
            if(Directory.Exists(save)||File.Exists(save))return;
            var args=Environment.GetCommandLineArgs();
            if(args.Count(a=>a=="--new-game")!=1||args.Contains("--load")||args.Contains("--server")||!args.Contains("--no-gpu")||
               Array.IndexOf(args,"--new-game")+1>=args.Length||args[Array.IndexOf(args,"--new-game")+1]!="LEB QA City Porter Scout")return;
            string mods=Path.Combine(game,"mods"),fixture=Path.Combine(mods,Fixture),start=Path.Combine(mods,StartDir),observer=Path.Combine(mods,Observer);
            if(!new[]{mods,fixture,Path.Combine(fixture,"leveldata"),start,observer}.All(Plain)||
               !string.Equals(Path.GetFullPath(ctx.Folder),observer,PathCompare)||
               !Directory.EnumerateFileSystemEntries(mods).Select(Path.GetFileName).Order(StringComparer.Ordinal)
                    .SequenceEqual(new[]{Fixture,StartDir,Observer}.Order(StringComparer.Ordinal))||
               Directory.EnumerateFileSystemEntries(fixture).Count()!=2||
               Directory.EnumerateFileSystemEntries(Path.Combine(fixture,"leveldata")).Count()!=2||
               Directory.EnumerateFileSystemEntries(start).Count()!=1||
               Directory.EnumerateFileSystemEntries(observer).Count()!=3||
               !Sha(Path.Combine(fixture,Fixture+".mod"),"C1096CB0AD1B081DA79D109634956AD6F077479D61F7DFEEC457CE0B729E69E1")||
               !Sha(Path.Combine(fixture,"leveldata","leveldata.level"),"173D6CBE6DD7DF629B41FE9C1EFFD32CAE15239CA7CE71DFA8169C7570764574")||
               !Sha(Path.Combine(fixture,"leveldata","zone.44.11.zone"),"CEAC73AE46B70B2103D85C774B81BFDCFEF86856F0620ED9467F5DBA034DE29B")||
               !Sha(Path.Combine(start,StartDir+".mod"),"4AB9C69401EA6ADFD4BE7EA67B87409319822353F88DC7E41B6C4A2D34C03297"))return;
            ctx.AddGoalType(PorterChooser.Goal,"QA native porter admission only");
            ctx.AddSystem("leb-city-porter-chooser",_=>new PorterChooser(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {ctx.Log("PORTER052_REFUSED exact offline D profile guard");}
    }
}
