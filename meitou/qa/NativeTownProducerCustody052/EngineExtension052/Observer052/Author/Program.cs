using System.Numerics;
using System.Security.Cryptography;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Simulation.Population;

const string Lab=@"D:\Kenshi-LEB-Test";
const string Town="18205330-LEBDryWorkshop052QA-INGAME", TownRecord="18205331-LEBDryWorkshop052QA.mod";
const string Mod="LEBDryWorkshopStart052QA", Start="18205339-LEBDryWorkshopStart052QA.mod";
const string Name="LEB QA Dry Workshop Scout";
const string Fixture="LEBDryWorkshop052QA";
if(args.Length!=1)throw new ArgumentException("Expected fresh D start overlay output.");
var output=Path.GetFullPath(args[0]);
var game=Path.Combine(Lab,"game");
var donor=Path.Combine(Lab,@"DryWorkshop052-Package-20261229-043121753",Fixture);
if(!OperatingSystem.IsWindows()||Path.GetDirectoryName(output)!=Lab||Path.Exists(output)||
   !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(output),@"^DryWorkshop052-Observer-[0-9]{8}-[0-9]{9}$"))
    throw new InvalidOperationException("Needs fresh physical D QA package.");
foreach(var p in new[]{Lab,game,Path.GetDirectoryName(donor)!,donor,Path.Combine(donor,"leveldata")})
    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Redirected QA inputs.");
var hashes=new Dictionary<string,string>{
    [Fixture+".mod"]="163155B8748300BD0DEC7045B111EF82B7A947438E5E45644CD3D82A238C4342",
    [@"leveldata\leveldata.level"]="CF559175E04F31DC91CED873056BEFCCFA6381182E11D67F4AC351E838DBDDC6",
    [@"leveldata\zone.44.11.zone"]="B8B990BDCD0AF56139F414F16283127BED194FE990AEE53527B8D843D117294F"};
foreach(var f in hashes)
{
    var p=Path.Combine(donor,f.Key);
    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0||Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)))!=f.Value)
        throw new InvalidOperationException("Unexpected fixed fixture bytes.");
}
var install=GameInstall.Open(game);
var order=LoadOrder.BaseGame(install);
var fixture=Path.Combine(donor,Fixture+".mod");
order.Entries.Add(new(Path.GetFileName(fixture),fixture));
var data=GameDatabase.Load(order);
var baseWorld=WorldLevelData.Load(install,order,true);
if(data.Find(Start)!=null||baseWorld.Towns().Single(t=>t.TownId==TownRecord).InstanceId!=Town)throw new InvalidOperationException("Wrong authored town or ID conflict.");
const string template="1533659-rebirth.mod", squad="1533660-rebirth.mod", actor="1533661-rebirth.mod";
var clone=data.Find(template)!.ToFcsRecord();
if(clone.Name!="Empire Citizen"||clone.RecordType!=FcsRecordType.NewGameStartoff||clone.Bools["force start pos"]||
   clone.References["squad"].Single().TargetStringId!=squad||data.Find(squad)?.GetReferences("squad").Single().TargetStringId!=actor)
    throw new InvalidOperationException("Wrong native spectator source.");
clone.Id=18205339;clone.StringId=Start;clone.Name=Name;
foreach(var k in clone.References.Keys.Where(k=>k!="squad").ToArray())clone.References.Remove(k);
clone.Bools["force start pos"]=false;
clone.Ints.Remove("start pos X");clone.Ints.Remove("start pos Z");clone.Ints["money"]=0;
clone.References.Add("town",[new(TownRecord,0,0,0)]);
var package=Path.Combine(output,Mod);
Directory.CreateDirectory(package);
var startFile=Path.Combine(package,Mod+".mod");
var fcs=new FcsFile{FileType=(FcsFileType)16,Author="LEB QA",Description="Isolated dry workshop read-only spectator start",Version=1,NextId=18205340};
fcs.Records.Add(clone);FcsWriter.WriteFile(fcs,startFile);
order.Entries.Add(new(Path.GetFileName(startFile),startFile));
var after=GameDatabase.Load(order);
var world=WorldLevelData.Load(install,order,true);
if(!world.Towns().SequenceEqual(baseWorld.Towns())||!world.Buildings().SequenceEqual(baseWorld.Buildings()))
    throw new InvalidOperationException("Start changed fixture/world geometry.");
var start=NewGameStart.From(after.Find(Start)!);
if(start.ForceStartPos||start.Towns is not [{Id:TownRecord}])throw new InvalidOperationException("Not a native unforced start.");
var pop=PopulationData.Create(after,world.Towns());
foreach(ulong seed in new ulong[]{0,1,7,23})
{
    var site=PopulationSystem.StartPlace(pop,seed,start);
    if(site.Missing||site.Town?.InstanceId!=Town||site.Centre!=new Vector2(56300,-94020))
        throw new InvalidOperationException("Native StartPlace did not select exact authored town.");
}
var stagedFixture=Path.Combine(output,Fixture);
Directory.CreateDirectory(Path.Combine(stagedFixture,"leveldata"));
foreach(var f in hashes)File.Copy(Path.Combine(donor,f.Key),Path.Combine(stagedFixture,f.Key));
Console.WriteLine($"PASS exact native StartPlace x=56300 z=-94020 seeds 0/1/7/23, no forced position, base fixture unchanged; {output}");
