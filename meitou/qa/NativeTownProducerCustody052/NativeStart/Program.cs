using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.World;
var lab=@"D:\Kenshi-LEB-Test";
var client=Path.Combine(lab,@"client\0.52.0");
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{var file=Path.Combine(client,n.Name+".dll");return File.Exists(file)?ctx.LoadFromAssemblyPath(file):null;};
if(args.Length>1||(args.Length==1&&args[0] is not ("--holy-prequalify" or "--dry-stone-camp" or "--audit-dry-fixture")))throw new InvalidOperationException("Unknown authoring mode.");
Read(lab,args.SingleOrDefault());
[MethodImpl(MethodImplOptions.NoInlining)]
static void Read(string lab,string? mode)
{
    bool holy=mode=="--holy-prequalify",dry=mode=="--dry-stone-camp";
    var install=GameInstall.Open(Path.Combine(lab,"game"));
    var order=LoadOrder.BaseGame(install);
    var db=GameDatabase.Load(order);
    if(mode=="--audit-dry-fixture"){DryFixtureAudit.Check(install,order,db);return;}
    var source=holy?"1533582-rebirth.mod":"1533659-rebirth.mod";
    var townId=dry?"1785-gamedata.base":holy?"18024-Newwworld.mod":"964-gamedata.base";
    int privateId=dry?18205310:holy?18205293:18205291;
    var startId=$"{privateId}-LEBTownProducerCustody052QA.mod";
    var before=WorldLevelData.Load(install,order,true);
    var instanceId=dry?"187-rebirth-INGAME":holy?"7-Newwworld-INGAME":"158-rebirth-INGAME";
    var town=before.Towns().Single(t=>t.TownId==townId&&t.InstanceId==instanceId);
        if(db.Find(townId)?.Name!=(dry?"Stone Camp":holy?"Holy Farm":"Eyesocket"))throw new InvalidOperationException("Wrong authored town");
    if(dry&&(before.Towns().Count(t=>t.TownId==townId)!=1||db.Find(townId)?.FirstTarget("faction")!="1084-gamedata.base"||
        before.Buildings().Count(b=>b.Key=="42.13:366-Newwworld-INGAME")==0||
        before.Buildings().Count(b=>b.Key=="42.13:370-Newwworld-INGAME")==0))
        throw new InvalidOperationException("Wrong dry native layout/owner");
    var clone=(db.Find(source)??throw new InvalidOperationException()).ToFcsRecord();
    var originals=clone.References["town"].Select(x=>x.TargetStringId).ToArray();
    var squad=holy?"1534417-rebirth.mod":"1533660-rebirth.mod";
    var leader=holy?"1534418-rebirth.mod":"1533661-rebirth.mod";
    if(clone.RecordType!=FcsRecordType.NewGameStartoff || clone.Name!=(holy?"Holy Nation Citizen":"Empire Citizen") ||
       clone.Bools["force start pos"] || clone.References["squad"].Single().TargetStringId!=squad ||
       (dry?db.Find(squad)?.GetReferences("squad").Select(x=>x.TargetStringId).SequenceEqual(new[]{leader})!=true:db.Find(squad)?.FirstTarget("leader")!=leader) ||
       !originals.SequenceEqual(holy?new[]{"18021-Newwworld.mod","18925-Newwworld.mod"}:new[]{"55651-rebirth.mod"}) || db.Find(startId)!=null)
        throw new InvalidOperationException("Wrong clone template");
    var patch=new FcsFile{FileType=(FcsFileType)16,Version=1,Author="LEB QA",Description=dry?"Isolated Stone Camp diagnostic; player only":holy?"Isolated Holy Farm scout; player only":"Isolated Eyesocket start; player only",NextId=privateId+1};
    clone.Id=privateId;clone.StringId=startId;clone.Name=dry?"LEB QA Stone Camp Scout":holy?"LEB QA Holy Farm Scout":"LEB QA Eyesocket Start";
    var original=clone.References["town"][0];
    clone.References["town"].Clear();
    clone.References["town"].Add(original with {TargetStringId=townId});
    if(holy)
    {
        // The same TownId has multiple placements. Fix initial native generation to
        // the intended site in the clone, never teleport after world boot.
        clone.Bools["force start pos"]=true;
        clone.Ints["start pos X"]=-36360;
        clone.Ints["start pos Z"]=-30060;
    }
    patch.Records.Add(clone);
    var pkg=Path.Combine(lab,"TownCustody052-Package-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
    var modDir=Path.Combine(pkg,"LEBTownProducerCustody052QA");
    var mod=Path.Combine(modDir,"LEBTownProducerCustody052QA.mod");
    if(Directory.Exists(pkg))throw new InvalidOperationException("Nonvirgin package");
    Directory.CreateDirectory(modDir);
    FcsWriter.WriteFile(patch,mod);
    var serialized=FcsReader.ReadFile(mod).Records.Single();
    if(serialized.RecordType!=FcsRecordType.NewGameStartoff||serialized.StringId!=startId||serialized.References["town"].Single().TargetStringId!=townId||
       (holy&&(!serialized.Bools["force start pos"]||serialized.Ints["start pos X"]!=-36360||serialized.Ints["start pos Z"]!=-30060)))
        throw new InvalidOperationException("Unexpected FCS start");
    order.Entries.Add(new LoadOrderEntry(Path.GetFileName(mod),mod));
    var afterDb=GameDatabase.Load(order);
    var after=WorldLevelData.Load(install,order,true);
    if(!before.Towns().SequenceEqual(after.Towns())||!before.Buildings().SequenceEqual(after.Buildings())||
       afterDb.Find(source)?.ToFcsRecord().References["town"].Select(x=>x.TargetStringId).SequenceEqual(originals)!=true)
        throw new InvalidOperationException("Unexpected native world layout drift");
    Console.WriteLine($"PASS exact authored town {town.InstanceId}/{town.TownId} {town.Position}, independent clone {serialized.StringId}, unchanged vanilla site/building positions; {modDir}");
}
