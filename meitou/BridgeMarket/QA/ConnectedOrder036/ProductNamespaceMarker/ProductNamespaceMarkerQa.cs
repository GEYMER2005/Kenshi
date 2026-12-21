using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Linq;
using System.Threading;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Qa;

/// Isolated overlay only; no default caller or custody state. One named QA
/// marker section in the actual product namespace; this is not the future key.
internal static class ProductNamespaceMarkerQa
{
    internal const string Section="connected-business-custody-probe-v1";
    const string Container="bridge-connected-order-036.dat";
    static readonly byte[] Sentinel="LEB QA namespace probe v1; no custody authority"u8.ToArray();
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags Self=BindingFlags.Static|BindingFlags.NonPublic;
    sealed record Scope(string Phase,string Source,string Target,string SourceQuickSha,Action<string> Log);
    static Scope? config;
    static int writes;
    sealed record CapturePermit(World World,Scope Scope);
    [ThreadStatic] static CapturePermit? permit;
    static bool Eq(string? a,string? b)=>a is not null&&b is not null&&string.Equals(a,b,
       OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    static string? Canon(string? p)=>p is not null&&Path.IsPathFullyQualified(p)&&
       p==Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))?p:null;
    static bool Sha(string? s)=>s is {Length:64}&&s.All(x=>x is >= 'A' and <= 'F' or >= '0' and <= '9');
    static bool Plain(string p){
       for(string? x=p;x is not null;x=Path.GetDirectoryName(x))
           if((File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0)return false;
       return true;
    }
    static bool Absent(string p){
       try{_ = File.GetAttributes(p);return false;}
       catch(FileNotFoundException){return true;}catch(DirectoryNotFoundException){return true;}
    }
    static bool SafeAbsentProduct(string slot)
    {
       var mods=Path.Combine(slot,"meitou-mods");
       if(Absent(mods))return true;
       return Plain(mods)&&Absent(Path.Combine(mods,Container));
    }
    static string ContainerOf(string slot)=>Path.Combine(slot,"meitou-mods",Container);
    static bool Slot(string p)
    {
       var saves=Directory.GetParent(p);var profile=saves?.Parent;var run=profile?.Parent;
       var root=run?.Parent;
       if(root is null)return false;
       var qamarker=Path.Combine(root.FullName,".bridge-market-qa");
       if(!File.Exists(qamarker)||!Plain(qamarker)||new FileInfo(qamarker).Length is <1 or >64||
          File.ReadAllText(qamarker,System.Text.Encoding.ASCII).Trim()!="BRIDGE-MARKET-QA/1")return false;
       return saves?.Name=="save"&&profile?.Name=="profile"&&
          run?.Name.StartsWith("tz06-m01-product-marker-",StringComparison.Ordinal)==true&&
          run.Parent?.Name=="Kenshi-Dot-QA-Market036-1219";
    }
    static bool ExactQuick(string slot,string sha)
    {
       string path=Path.Combine(slot,"quick.save");
       if(!Plain(path))return false;
       using var input=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
       return input.Length is >0 and <=16777216&&Convert.ToHexString(SHA256.HashData(input))==sha;
    }
    static bool ExactColdProduct(string slot)
    {
       var path=ContainerOf(slot);
       if(!Plain(path)||new FileInfo(path).Length is <1 or >512)return false;
       using var ms=new MemoryStream();using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
           if(f.Length is <1 or >512)return false;f.CopyTo(ms);
       }
       using var expected=new MemoryStream();
       using(var w=new BinaryWriter(expected,System.Text.Encoding.UTF8,true)){
           w.Write("MTMD"u8);w.Write(1);w.Write(1);w.Write(Section);w.Write(Sentinel.Length);w.Write(Sentinel);
       }
       return ms.ToArray().AsSpan().SequenceEqual(expected.ToArray());
    }
    // Called only by the explicit QA overlay entry, never by the main mod path.
    internal static bool Install(ModContext c)
    {
        try{
           var stage=Environment.GetEnvironmentVariable("LEB_QA_PRODUCT_MARKER_PHASE");
           var source=Canon(Environment.GetEnvironmentVariable("LEB_QA_PRODUCT_MARKER_SOURCE"));
           var sha=Environment.GetEnvironmentVariable("LEB_QA_PRODUCT_MARKER_SOURCE_SHA");
           var target=Canon(Environment.GetEnvironmentVariable("LEB_QA_PRODUCT_MARKER_OUTPUT"));
           if(c.Id!="bridge-connected-order-036"||config is not null||stage is not ("seed" or "cold")||source is null||target is null||sha is null||
              !Sha(sha)||!Slot(source)||!Slot(target)||
              !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!ExactQuick(source,sha))return false;
           if(stage=="seed"){
              if(Eq(source,target)||!Eq(Path.GetDirectoryName(source),Path.GetDirectoryName(target))||
                 !Path.GetFileName(target).StartsWith("product-marker-qa-",StringComparison.Ordinal)||
                 !Plain(Path.GetDirectoryName(target)!)||!SafeAbsentProduct(source)||!Absent(target))return false;
              var a=typeof(ModContext).Assembly;
              var quick=a.GetType("Meitou.Game.Host.GameSaves")?.GetMethod("QuickSaveNow",Any,null,[typeof(string),typeof(bool)],null);
              var collect=a.GetType("Meitou.Modding.ModHost")?.GetMethod("CaptureSaveData",Any,null,[typeof(World),typeof(System.Collections.Generic.IDictionary<string,byte[]>)],null);
              if(quick is null||collect?.ReturnType!=typeof(void)||Harmony.GetPatchInfo(quick) is not null||
                  Harmony.GetPatchInfo(collect) is not null)return false;
              HarmonyMethod H(string n)=>new(typeof(ProductNamespaceMarkerQa).GetMethod(n,Self)!);
              c.Harmony.Patch(quick,prefix:H(nameof(Begin)),finalizer:H(nameof(End)));
              c.Harmony.Patch(collect,prefix:H(nameof(Collect)),finalizer:H(nameof(CollectEnd)));
           }else if(!Eq(source,target)||!ExactColdProduct(source))return false;
           var cfg=new Scope(stage,source,target,sha,c.Log);
           config=cfg;
           c.AddSystem(Section,_=>new Marker(cfg),SystemAnchor.End);
           c.Log($"PRODUCT_MARKER installed=True phase={stage} observationalOnly=True");
           return true;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or HarmonyException){
           c.LogError("PRODUCT_MARKER refused "+e.GetType().Name);return false;
        }
    }
    [ThreadStatic] static Scope? named;
    static void Begin(string? __0,bool __1,out Scope? __state){
        __state=named;named=null;
        if(__state is null&&!__1&&config is {Phase:"seed"} c&&Eq(Canon(__0),c.Target))named=c;
    }
    static void End(Scope? __state){named=__state;permit=null;}
    static bool WorldScope(World w,Scope c)=>Eq(Canon(w.Start.SaveFolder),c.Source)&&
       w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&
       w.Start.Kind==WorldStartKind.Load;
    static void Collect(World __0,out CapturePermit? __state)
    {
       __state=permit;permit=null;
       if(__state is null&&named is {} c&&WorldScope(__0,c))permit=new(__0,c);
    }
    static void CollectEnd(CapturePermit? __state)=>permit=__state;
    sealed class Marker(Scope c):ITickSystem,IModSaveData
    {
       int reads,valid;
       World? world;
       bool announced;
       public void SlowWorld(World w)
       {
           if(WorldScope(w,c)){
               world=w;
               if(!announced){announced=true;c.Log($"PRODUCT_MARKER worldReady=True phase={c.Phase} tick={w.Tick}");}
           }else world=null;
       }
       public void Read(Stream from)
       {
           int count=Interlocked.Increment(ref reads);
           Span<byte> actual=stackalloc byte[Sentinel.Length];
           bool exact=false;
           try{from.ReadExactly(actual);exact=actual.SequenceEqual(Sentinel)&&from.ReadByte()==-1;}catch(IOException){}
           if(c.Phase=="cold"&&count==1&&exact)Interlocked.Exchange(ref valid,1);
           else Interlocked.Exchange(ref valid,0);
           c.Log($"PRODUCT_MARKER read={count} sentinelExact={exact} coldProof={Volatile.Read(ref valid)==1}");
       }
       public void Write(Stream to)
       {
           try{
               if(c.Phase=="seed"&&ReferenceEquals(config,c)&&permit is {} capture&&ReferenceEquals(capture.Scope,c)&&ReferenceEquals(named,c)&&
                  world is {} exactWorld&&ReferenceEquals(capture.World,exactWorld)&&WorldScope(exactWorld,c)&&Volatile.Read(ref reads)==0&&ExactQuick(c.Source,c.SourceQuickSha)&&
                  SafeAbsentProduct(c.Source)&&Absent(c.Target)&&Interlocked.CompareExchange(ref writes,1,0)==0){
                  to.Write(Sentinel);
                  c.Log("PRODUCT_MARKER wroteSentinel=True exactNamedQaCapture=True noCustodyAuthority=True");
                  return;
               }
           }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){
               c.Log("PRODUCT_MARKER writeGuardException="+e.GetType().Name);
           }
           c.Log($"PRODUCT_MARKER writeGuardDenied=True phase={c.Phase}");
           throw new IOException("Product namespace QA marker not authorized at this native capture");
       }
    }
}
