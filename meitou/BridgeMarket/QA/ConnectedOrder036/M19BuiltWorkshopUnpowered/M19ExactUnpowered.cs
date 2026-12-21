using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed class M19ExactUnpowered : IMod
{
    const string Site="1-zone17.36-INGAME",Definition="65084-Moisture Farming.mod",Output="1914-gamedata.base";
    const string Manifest="426A3123694CDBB11155BD65FFCB6292872733CA88E4172C4E5E12D6619C9B42";
    const string Quick="C16BFB2A280F989F3BF364C55D550E035D7C71BFB6D758C3DD312735DAAF56F9";
    const int Span=5100;
    static StringComparison Compare=>OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
    static bool Exact(string? a,string? b)=>a is not null&&b is not null&&string.Equals(a,b,Compare);
    static string HashFile(string path){using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);return Convert.ToHexString(SHA256.HashData(stream));}
    static bool Plain(string p){
        for(string? x=p;x is not null;x=Path.GetDirectoryName(x))
            if((File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    static string? Seal(string save)
    {
       try {
         if(!Plain(save)||HashFile(Path.Combine(save,"quick.save"))!=Quick)return null;
         var rows=new SortedDictionary<string,string>(StringComparer.Ordinal);
         var stack=new Stack<string>();stack.Push(save);
         while(stack.TryPop(out var dir)){
            foreach(var path in Directory.GetFileSystemEntries(dir)){
               var a=File.GetAttributes(path);
               if((a&FileAttributes.ReparsePoint)!=0)return null;
               if((a&FileAttributes.Directory)!=0){stack.Push(path);continue;}
               var relative=Path.GetRelativePath(save,path).Replace((char)92,(char)47);
               if(rows.Count>=79||relative.Any(char.IsControl))return null;
               rows.Add(relative,relative+(char)9+new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture)+(char)9+HashFile(path)+(char)10);
            }
         }
         return rows.Count==79?Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(rows.Values)))):null;
       }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return null;}
    }
    public void Initialize(ModContext ctx)
    {
       try {
         var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
         if(ctx.Id!="bridge-m19-exact-unpowered-qa"||Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m19_exact_workshop_unpowered"||
            save is null||!Path.IsPathFullyQualified(save)||save!=Path.TrimEndingDirectorySeparator(Path.GetFullPath(save))||
            !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal))return;
         var root=Directory.GetParent(save)?.Parent?.Parent;
         if(Path.GetFileName(save)!="Bridge-QA-Limits"||root?.Name.StartsWith("tz06-m19-",StringComparison.Ordinal)!=true||
            root.Parent?.Name!="Kenshi-Dot-QA-Market036-1219"||!Exact(save,Path.Combine(root.FullName,"profile","save","Bridge-QA-Limits")))return;
         var order=Path.Combine(root.FullName,"mods.cfg");
         if(!Plain(order)||new FileInfo(order).Length>256||!File.ReadAllLines(order).SequenceEqual(
                new[]{"Moisture Farming.mod","BridgeM19ExactUnpoweredQa.mod"},StringComparer.Ordinal)||Seal(save)!=Manifest){
            ctx.Log("M19_UNPOWERED_END pass=False unknown=archive-or-order");return;
         }
         ctx.Log($"M19_WORLD_HASH archiveFiles=79 worldArchiveSHA256={Manifest} quickSHA256={Quick} modOrder=Moisture_Farming,BridgeM19ExactUnpoweredQa noWrites=True");
         ctx.AddSystem("m19-exact-new-workshop-no-power",_=>new Probe(save,ctx.Log),SystemAnchor.End);
       }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){
         ctx.Log("M19_UNPOWERED_END pass=False unknown=setup-"+e.GetType().Name);
       }
    }
    sealed class Probe(string save,Action<string> log):ITickSystem
    {
       long first=-1,last=-1,observations;
       bool done;
       object? machineRef,nativeSiteRef;
       CharacterId actor;
       Vector3 origin;
       float beforeProgress;
       public void SlowWorld(World w)
       {
          if(done)return;
          if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
             w.Start.Kind!=WorldStartKind.Load||!Exact(w.Start.SaveFolder,save)){End(false,"scope");return;}
          if(w.Tick>9500){End(false,"coverage-timeout");return;}
          var p=w.SystemOf<ProductionSystem>();
          if(p?.Data(Definition) is not {IsProducer:true,Output:{} expected} recipe||
             expected.Item!=Output||recipe.Rate<=0||!float.IsFinite(recipe.Rate)||
             w.SystemOf<PopulationSystem>()?.Data.Items.Info(Output) is null){End(false,"unknown-exact-native-recipe");return;}
          if(w.Buildings.Find(Site) is not {Complete:true,Destroyed:false,Stowed:false} native||
             native.Record!=Definition||native.Owner!=w.Player.Faction||w.ActiveZones?.Contains(native.Zone)!=true||
             w.Machines.Find(Site) is not {Output:{} physical,Data.Output.Item:Output} machine){
             if(first>=0){End(false,"lost-site-machine-output");return;}
             return; // unavailable is never zero
          }
          if(!float.IsFinite(machine.Demand)||!float.IsFinite(machine.Granted)||!float.IsFinite(machine.Power)||
             !float.IsFinite(machine.Health)||machine.Health<=0||!machine.PowerOn||machine.Demand<=0||
             machine.Granted<0||machine.Granted>=machine.Demand||machine.Power<0||machine.Power>=1f)returnOrFail();
          else Observe(w,machine,physical.Count,physical.Progress,native);
          void returnOrFail(){if(first>=0)End(false,"lost-power-control-or-unknown");}
       }
       void Observe(World w,Machine machine,int count,float progress,object native)
       {
          var group=w.Players.Seats[0].Selection.Distinct().Take(2).ToArray();
          if(group is not [var id]||id.IsNone||!w.Characters.TryResolveNext(id,out var i)||
             w.Characters.Cold(i) is not {IsPlayer:true}||!w.Characters.IsAlive(id)){
             if(first>=0)End(false,"lost-origin-player");return;
          }
          var pos=w.Characters.Next[i].Position;
          if(count!=0||!float.IsFinite(progress)||progress<0){End(false,"physical-output-not-known-zero");return;}
          if(first<0){
             first=w.Tick;actor=id;origin=pos;machineRef=machine;nativeSiteRef=native;beforeProgress=progress;
             log(FormattableString.Invariant($"M19_UNPOWERED_BEGIN tick={first} site={Site} knownPhysical=0 progress={progress:R} demand={machine.Demand:R} granted={machine.Granted:R} power={machine.Power:R}"));
          }
          if(!ReferenceEquals(machineRef,machine)||!ReferenceEquals(nativeSiteRef,native)||actor!=id||
             !float.IsFinite(Vector3.Distance(pos,origin))||Vector3.Distance(pos,origin)>0.25f||
             (last>=0&&w.Tick!=last+1)||BitConverter.SingleToInt32Bits(progress)!=BitConverter.SingleToInt32Bits(beforeProgress)){
             End(false,"changed-origin-site-reference-progress-or-sample-gap");return;
          }
          last=w.Tick;observations++;
          if(last-first>=Span)End(true,$"knownPhysical=0 unchangedProgress=True stableOrigin=True samples={observations} first={first} last={last} nativeDemandGreaterThanGrant=True");
       }
       void End(bool ok,string detail){
          done=true;bool exact=Seal(save)==Manifest;
          log($"M19_UNPOWERED_END pass={ok&&exact} archiveUnchanged={exact} {detail} noEnsure=True noInventory=True noOrders=True noSaves=True");
       }
    }
}
