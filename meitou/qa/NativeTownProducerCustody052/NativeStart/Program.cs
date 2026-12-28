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
Read(lab);
[MethodImpl(MethodImplOptions.NoInlining)]
static void Read(string lab)
{
    var install=GameInstall.Open(Path.Combine(lab,"game"));
    var order=LoadOrder.BaseGame(install);
    var db=GameDatabase.Load(order);
    const string source="1533659-rebirth.mod", townId="964-gamedata.base", startId="18205291-LEBTownProducerCustody052QA.mod";
    var before=WorldLevelData.Load(install,order,true);
    var town=before.Towns().Single(t=>t.TownId==townId);
    if(town.InstanceId!="158-rebirth-INGAME" || db.Find(townId)?.Name!="Eyesocket")throw new InvalidOperationException("Wrong authored town");
    var clone=(db.Find(source)??throw new InvalidOperationException()).ToFcsRecord();
    if(clone.RecordType!=FcsRecordType.NewGameStartoff || clone.Name!="Empire Citizen" ||
       clone.Bools["force start pos"] || clone.References["squad"].Single().TargetStringId!="1533660-rebirth.mod" ||
       clone.References["town"].Single().TargetStringId!="55651-rebirth.mod" || db.Find(startId)!=null)
        throw new InvalidOperationException("Wrong clone template");
    var patch=new FcsFile{FileType=(FcsFileType)16,Version=1,Author="LEB QA",Description="Isolated Eyesocket start; player only",NextId=18205292};
    clone.Id=18205291;clone.StringId=startId;clone.Name="LEB QA Eyesocket Start";
    var original=clone.References["town"].Single();
    clone.References["town"][0]=original with {TargetStringId=townId};
    patch.Records.Add(clone);
    var pkg=Path.Combine(lab,"TownCustody052-Package-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
    var modDir=Path.Combine(pkg,"LEBTownProducerCustody052QA");
    var mod=Path.Combine(modDir,"LEBTownProducerCustody052QA.mod");
    if(Directory.Exists(pkg))throw new InvalidOperationException("Nonvirgin package");
    Directory.CreateDirectory(modDir);
    FcsWriter.WriteFile(patch,mod);
    var serialized=FcsReader.ReadFile(mod).Records.Single();
    if(serialized.RecordType!=FcsRecordType.NewGameStartoff||serialized.StringId!=startId||serialized.References["town"].Single().TargetStringId!=townId)
        throw new InvalidOperationException("Unexpected FCS start");
    order.Entries.Add(new LoadOrderEntry(Path.GetFileName(mod),mod));
    var afterDb=GameDatabase.Load(order);
    var after=WorldLevelData.Load(install,order,true);
    if(!before.Towns().SequenceEqual(after.Towns())||!before.Buildings().SequenceEqual(after.Buildings())||
       afterDb.Find(source)?.ToFcsRecord().References["town"].Single().TargetStringId!="55651-rebirth.mod")
        throw new InvalidOperationException("Unexpected native world layout drift");
    Console.WriteLine($"PASS exact authored town {town.InstanceId}/{town.TownId} {town.Position}, independent clone {serialized.StringId}, unchanged vanilla site/building positions; {modDir}");
}
