using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;

const string BaseFile="gamedata.base",CoreHash="5C6244F767033A678A2DB0DB0AEF09808B1DEAABEB8BFCCD728DE59E7706E063";
const string DataHash="F4F9E91B342E460626E9F6E997E25CA01D77E95427C7F67AD7163845CEB6051C";
const string ModName="Moisture Farming.mod",ModHash="90A32BC393D41CAE7EFF60B737E05FFEA374C1F8AAC8E827428153B8FE8682D7";
if(args.Length!=2)throw new ArgumentException("isolated Kenshi QA game root; exact Moisture Farming .mod path");
string root=Path.GetFullPath(args[0]), file=Path.GetFullPath(args[1]);
if(Path.GetFileName(root)!="test-game"||File.ReadAllText(Path.Combine(Path.GetDirectoryName(root)!,".bridge-market-qa")).Trim()!="BRIDGE-MARKET-QA/1"||
   file!=Path.Combine(root,"mods","Moisture Farming",ModName)||Path.GetExtension(file)!=".mod")throw new InvalidDataException("not exact isolated data source");
RejectReparse(root);RejectReparse(file);
if(typeof(GameDatabase).Assembly.GetName().Version?.ToString()!="0.39.0.0"||typeof(GameInstall).Assembly.GetName().Version?.ToString()!="0.39.0.0"||
   Hash(typeof(GameDatabase).Assembly.Location)!=DataHash||Hash(typeof(GameInstall).Assembly.Location)!=CoreHash||Hash(file)!=ModHash)
  throw new InvalidDataException("native or mod data hash changed");

var ctor=typeof(GameInstall).GetConstructor(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,[typeof(string)],null);
if(ctor?.Invoke([root]) is not GameInstall install)throw new InvalidOperationException("native install shape");
string[] expectedNames=[BaseFile,"Newwworld.mod","Dialogue.mod","rebirth.mod"];
string[] baseHashes=["EA6130F4B0D973862D4DD84E26F1B2FC6202212C64A61F267FC6F151F07319D4",
"34BF2754933BAC39870DCB09B826E1AE0AB896B23092C2FFB99918CFE4FFD211","323E129649994C05E02CB93FA2E258BAF31EADA53487DB790767D1AC6EA20FA1",
"23B4A8CC214BADBB04C3E28C1A082F20E759C96510CC2A7FFD6FF2663E849689"];
LoadOrder Order(int placement){
    var order=LoadOrder.BaseGame(install);
    if(!order.Entries.Select(x=>x.Name).SequenceEqual(expectedNames,StringComparer.Ordinal)||
       !order.Entries.Select(x=>Hash(x.Path)).SequenceEqual(baseHashes,StringComparer.Ordinal))throw new InvalidDataException("base order/hash changed");
    foreach(var e in order.Entries){RejectReparse(e.Path);}
    if(placement>0)order.Entries.Add(new(ModName,file));
    else if(placement<0)order.Entries.Insert(0,new(ModName,file));
    return order;
}
var orderA=Order(0);var orderB=Order(1);var orderC=Order(-1);
var a=GameDatabase.Load(orderA);var b=GameDatabase.Load(orderB);var c=GameDatabase.Load(orderC);
Report(orderA,a,"base");Report(orderB,b,"append");Report(orderC,c,"prepend");
if(a.NotLoaded.Count+b.NotLoaded.Count+c.NotLoaded.Count!=0)return 2;
var added=b.Records.Keys.Except(a.Records.Keys,StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
var removed=a.Records.Keys.Except(b.Records.Keys,StringComparer.Ordinal).ToArray();
var touched=b.Records.Values.Where(r=>a.Records.ContainsKey(r.StringId)&&
    (r.ModifiedBy.Contains(ModName,StringComparer.Ordinal)||r.DefinedBy==ModName)).Select(r=>r.StringId).Order(StringComparer.Ordinal).ToArray();
bool orderSame=b.Records.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(c.Records.Keys);
Console.WriteLine($"DELTA added={string.Join("|",added)} removed={string.Join("|",removed)} preexistingModTouched={string.Join("|",touched)} sameIdsAppendPrepend={orderSame}");
var stationary=a.OfType(FcsRecordType.Building).ToArray();
var changed=stationary.Where(q=>Describe(a,q.StringId)!=Describe(b,q.StringId)).Select(x=>x.StringId).ToArray();
Console.WriteLine($"EXISTING_STATIONS compared={stationary.Length} rawSelectedAndEffectiveChanged={changed.Length} ids={string.Join("|",changed)}");
foreach(var id in added){
   string after=Describe(b,id),before=Describe(a,id),inverse=Describe(c,id);
   Console.WriteLine($"RECORD id={id} base={before} append={after} prependSame={after==inverse} effectiveSHA={Digest(after)}");
   orderSame &= after==inverse;
}
Console.WriteLine($"END orderSameForNewRecords={orderSame} nativeDataOnly=True noModAssemblyLoad=True noWorld=True noProductionAttestation=True");
return orderSame&&added.Length==5&&removed.Length==0&&touched.Length==0&&changed.Length==0?0:3;

static string Hash(string p){using var input=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(input));}
static string Digest(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
static void RejectReparse(string p){
    for(string? next=Path.GetFullPath(p);next is not null;next=Path.GetDirectoryName(next)){
      if((File.GetAttributes(next)&FileAttributes.ReparsePoint)!=0)throw new IOException("linked data path");
    }
}
static void Report(LoadOrder o,GameDatabase g,string k)=>Console.WriteLine($"LOAD lane={k} order={string.Join(" -> ",o.Entries.Select(x=>x.Name))} records={g.Records.Count} buildings={g.OfType(FcsRecordType.Building).Count()} skipped={g.NotLoaded.Count}");
static string Describe(GameDatabase db,string id)
{
    if(db.Find(id) is not {} q)return "absent";
    string[] filter=["power output","power capacity","function","flags","stat used","max operators","tech level","world resource mining","time","level"];
    string[] floatFilter=["production mult","output rate","use range"];
    var rs=new[]{"functionality","consumes","produces","construction","upgrades to","enable buildings","requirements"}
       .SelectMany(k=>q.GetReferences(k).Select(a=>new {Key=k, a.TargetStringId,a.Values.Value0,a.Values.Value1,a.Values.Value2,Resolved=db.Find(a.TargetStringId) is not null})).ToArray();
    var m=q.Type==FcsRecordType.Building?MachineData.From(db,q):null;
    return JsonSerializer.Serialize(new{q.Type,q.Name,q.DefinedBy,
       I=q.Ints.Where(i=>filter.Contains(i.Key,StringComparer.Ordinal)).OrderBy(i=>i.Key,StringComparer.Ordinal),
       F=q.Floats.Where(i=>floatFilter.Contains(i.Key,StringComparer.Ordinal)).OrderBy(i=>i.Key,StringComparer.Ordinal),Refs=rs,
       Typed=m is null?null:new{m.Function,m.Functionality,m.FunctionFlags,m.PowerOutput,m.PowerCapacity,m.PowerOperators,m.PowersEmitterEachFrame,
          m.IsProducer,m.IsConsumer,m.IsAutomatic,m.IsHauledAutomatic,m.IsCrafting,m.IsResearch,m.Unattended,m.MaxOperators,m.Stat,m.Rate,
          m.OutputRate,m.OutputValue, Inputs=m.Inputs.Select(x=>new{x.Item,x.Rate}),Output=m.Output is {} o?new{o.Item,o.Capacity}:null,
          HasFarm=m.Farm is not null,NativeCraftKeys=m.Craft?.Options.Select(x=>x.Key).ToArray() }});
}
