using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data.Fcs;
using Meitou.Data.Save;

try
{
    if(args.Length!=4)throw new ArgumentException("qa-root fixture-json prepared-slot completed-slot");
    var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[0]));
    var compare=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
    RejectLink(root);
    var marker=InRoot(root,Path.Combine(root,".bridge-market-qa"),compare);
    if(File.ReadAllText(marker).Trim()!="BRIDGE-MARKET-QA/1")throw new InvalidDataException("missing isolated QA root marker");
    var fixture=InRoot(root,args[1],compare);
    var start=InRoot(root,args[2],compare);
    var finish=InRoot(root,args[3],compare);
    if(string.Equals(start,finish,compare))throw new InvalidDataException("archives must be distinct");
    foreach(var dir in new[]{start,finish}){
        if(!Directory.Exists(dir))throw new DirectoryNotFoundException("QA slot absent");
        if(!File.Exists(InRoot(root,Path.Combine(dir,"quick.save"),compare)))throw new InvalidDataException("quick.save absent");
        GuardContents(dir);
    }
    if(new FileInfo(fixture).Length is <1 or >4096)throw new InvalidDataException("invalid fixture length");
    var f=JsonSerializer.Deserialize<Fixture>(File.ReadAllText(fixture),new JsonSerializerOptions{
        RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
    if(f is null||f.Carrier==0||f.ProducerSite==f.DepotSite||
       new[]{f.ProducerSite,f.ProducerRecord,f.DepotSite,f.DepotRecord,f.Product}
        .Any(s=>string.IsNullOrWhiteSpace(s)||s.Length>256||s.Trim()!=s||s.Any(char.IsControl)))
        throw new InvalidDataException("invalid fixture identity");
    var before=Read(start,f);
    var after=Read(finish,f);
    bool pass=before.Counts==(1,0,0)&&after.Counts==(0,0,1)&&before.Faction==after.Faction&&before.ActorRecord==after.ActorRecord;
    Console.WriteLine($"WORKSHOP_ARCHIVE_END pass={pass} prepared={before.Counts} completed={after.Counts} readOnly=True");
    return pass?0:2;
}
catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException or InvalidOperationException or JsonException or UnauthorizedAccessException or OverflowException)
{
    Console.Error.WriteLine("WORKSHOP_ARCHIVE_REFUSED "+e.Message);
    return 2;
}

static void RejectLink(string path)
{
    if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("linked QA path");
}
static string InRoot(string root,string path,StringComparison comparison)
{
    var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    if(!full.StartsWith(root+Path.DirectorySeparatorChar,comparison))
        throw new InvalidDataException("path outside isolated QA root");
    for(var next=full;!string.Equals(next,root,comparison);next=Path.GetDirectoryName(next)!)
       RejectLink(next);
    return full;
}
static void GuardContents(string path)
{
    // Do not recurse into a link found in an otherwise valid archive.
    var pending=new Stack<string>();
    pending.Push(path);
    while(pending.TryPop(out var dir)){
        foreach(var entry in Directory.EnumerateFileSystemEntries(dir)){
           RejectLink(entry);
           if(Directory.Exists(entry))pending.Push(entry);
        }
    }
}
static List<SaveItem> Stock(SaveGame g,string id,string template,string player)
{
    var (z,i)=g.Zones.Values.Where(z=>z.BuildingList is not null).SelectMany(z=>
       z.BuildingList!.Instances.Where(i=>i.Id==id&&i.Target==template).Select(i=>(z,i))).Single();
    var records=z.File.Records.Where(r=>i.States.Contains(r.StringId)).ToArray();
    var building=records.Single(r=>r.RecordType==FcsRecordType.GamestateBuilding);
    if(building.Strings.GetValueOrDefault("owner faction ID")!=player)
        throw new InvalidDataException("not exact player building");
    return SaveInventory.Read(z.File,records.Single(r=>r.RecordType==FcsRecordType.InventoryState));
}
static long Count(IEnumerable<SaveItem> xs,string item,bool recurse)
{
    long sum=0;
    foreach(var x in xs){
       if(x.BaseId==item)sum=checked(sum+(x.Quantity>0?x.Quantity:throw new InvalidDataException("invalid native stack")));
       if(recurse&&x.Contents is {} children)sum=checked(sum+Count(children,item,true));
    }
    return sum;
}
static Witness Read(string path,Fixture f)
{
    var g=SaveGame.Load(path);
    var player=g.PlayerFaction?.Id??throw new InvalidDataException("player faction missing");
    var ids=SaveLastingIds.Read(g.LastingIds)??throw new InvalidDataException("missing lasting ids");
    var entry=ids.Entries.Single(e=>e.Id==f.Carrier);
    if(ids.Entries.Count(e=>e.Hand==entry.Hand)!=1)throw new InvalidDataException("ambiguous actor handle");
    var actor=g.BuildHandles().Character(entry.Hand)??throw new InvalidDataException("actor absent");
    if(actor.RecordId!=entry.Record)throw new InvalidDataException("actor native record differs from lasting witness");
    var bag=SaveInventory.Read(actor.Platoon.File??throw new InvalidDataException("actor platoon file absent"),
       actor.Inventory??throw new InvalidDataException("native inventory unknown"));
    var source=Stock(g,f.ProducerSite,f.ProducerRecord,player);
    var outOnly=Count(source.Where(x=>x.Section=="out"),f.Product,false);
    if(Count(source,f.Product,true)!=outOnly)
       throw new InvalidDataException("product appears outside exact outgoing section");
    var depot=Stock(g,f.DepotSite,f.DepotRecord,player);
    return new Witness((outOnly,Count(bag,f.Product,true),Count(depot,f.Product,true)),player,entry.Record);
}

sealed record Fixture(string ProducerSite,string ProducerRecord,string DepotSite,string DepotRecord,string Product,ulong Carrier);
sealed record Witness((long,long,long) Counts,string Faction,string ActorRecord);
