using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Meitou.Simulation.Player;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

public sealed class M15ContractColdObserverQa:IMod
{
    const string Manifest="B3749E0D6E18485CD22D1B9D383CEF04268BE22194BB87A49DE85029F5BCA099";
    const string Quick="FF67BCFFB7D91BE1B2110B691AAB338018E9621E355DBB48C2BE53EA0F5BEBCB";
    const string Faction="11624-Dialogue (10).mod", Town="1079-gamedata.base", Shop="18.35:17-rebirth-INGAME", Package="5090-gamedata.base";
    const string BossRecord="51615-Dialogue.mod", WorkerRecord="19498-Dialogue.mod", BossFile="platoon/Shek Kingdom_3.platoon",WorkerFile="platoon/Shek Kingdom_12.platoon";
    const string BossTemplate="51483-rebirth.mod", WorkerTemplate="56037-Dialogue.mod";
    const ulong Boss=3681820066925510657,Worker=3681820066925510661;
    static readonly Hand BossHand=new(1,5,1983788695,1,822522818),WorkerHand=new(1,15,-920303079,1,567910398);
    static StringComparison Compare=>OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
    static string Hash(string file){using var stream=File.OpenRead(file);return Convert.ToHexString(SHA256.HashData(stream));}
    static string Digest(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    static bool Exact(string path)
    {
       try {
         for(string? p=path;p is not null;p=Path.GetDirectoryName(p))
           if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
         if(Hash(Path.Combine(path,"quick.save"))!=Quick)return false;
         var rows=new SortedDictionary<string,string>(StringComparer.Ordinal);var directories=new Stack<string>();directories.Push(path);
         while(directories.TryPop(out var dir)){
            foreach(string item in Directory.EnumerateFileSystemEntries(dir)){
               var a=File.GetAttributes(item);if((a&FileAttributes.ReparsePoint)!=0)return false;
               if((a&FileAttributes.Directory)!=0){directories.Push(item);continue;}
               string k=Path.GetRelativePath(path,item).Replace('\\','/');
               if(k.Any(char.IsControl)||rows.Count>=67||!rows.TryAdd(k,k+"\t"+new FileInfo(item).Length.ToString(CultureInfo.InvariantCulture)+"\t"+Hash(item)+"\n"))return false;
            }
         }
         return rows.Count==67&&Digest(string.Concat(rows.Values))==Manifest;
       }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
    }
    static bool Archived(string path)
    {
       var g=SaveGame.Load(path);var ids=SaveLastingIds.Read(g.LastingIds)?.Entries;
       if(g.RejectedFiles.Count!=0||ids is null)return false;
       bool Role(ulong id,Hand hand,string record,string file,string template,long cats){
          var found=ids.Where(x=>x.Id==id||x.Hand==hand).Take(2).ToArray();
          return found is [var x]&&x.Id==id&&x.Hand==hand&&x.Record==record&&
             g.BuildHandles().Character(hand) is {} a&&a.IsLeader&&a.RecordId==record&&a.OwnerFactionId==Faction&&
             a.Platoon.FileName==file&&a.Platoon.SquadTemplate==template&&a.Platoon.Money==cats&&
             a.Platoon.Record.Strings.GetValueOrDefault("basetown")==Town;
       }
       if(!Role(Boss,BossHand,BossRecord,BossFile,BossTemplate,3525)||!Role(Worker,WorkerHand,WorkerRecord,WorkerFile,WorkerTemplate,0)||
          g.BuildHandles().Character(WorkerHand) is not {} a)return false;
       var q=a.Platoon.Record;
       return q.Strings.GetValueOrDefault("contractjob")==Package&&
          q.Ints.GetValueOrDefault("mission targetTYPE")==1&&q.Ints.GetValueOrDefault("mission targetC")==5&&
          q.Ints.GetValueOrDefault("mission targetCS")==1983788695&&q.Ints.GetValueOrDefault("mission targetI")==1&&q.Ints.GetValueOrDefault("mission targetS")==822522818;
    }
    public void Initialize(ModContext ctx)
    {
       if(ctx.Id!="bridge-m15-native-contract-cold-observer"||Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m15_cold_contract_view_only"||
           !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||
           !Environment.GetCommandLineArgs().Contains("--control-dir",StringComparer.Ordinal))return;
       try{
         string? path=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
         if(path is null||!Path.IsPathFullyQualified(path)||!string.Equals(path,Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)),Compare)||
            Path.GetFileName(path)!="Bridge-QA-Limits"||Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)))!="profile"||!Exact(path)||!Archived(path)){
             ctx.Log("M15_CONTRACT_END pass=False reason=archive-proof-or-scope");return;}
         ctx.AddSystem("m15-passive-exact-contract",_=>new Probe(path,ctx.Log),SystemAnchor.End);
         ctx.Log($"M15_CONTRACT_INSTALLED archiveManifest={Manifest} nativeArchive5090=True qaIssuedLineage=True noCommands=True noSave=True");
       }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or NotSupportedException){
         ctx.Log("M15_CONTRACT_END pass=False reason=archive-"+e.GetType().Name);}
    }
    sealed record Actor(CharacterCold Cold,CharacterId Id,Squad Squad);
    static Actor? Bind(World w,ulong stable,Hand hand,string record,string file,string template,PopulationSystem pop,IReadOnlyCollection<ZoneCoordinate> active)
    {
       var id=w.LastingIds.Find(new(stable));
       if(id.IsNone||!w.Characters.TryResolveNext(id,out int slot)||!w.Characters.IsAlive(id)||
          w.Characters.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},Inventory:{},Save.Source:{}} cold||
          cold.LastingId.Value!=stable||cold.RecordId!=record||cold.Save!.Source!.Handle!=hand||
          cold.Save.Source.RecordId!=record||cold.Save.Source.Platoon.FileName!=file||!cold.Save.Source.IsLeader||
          w.Squads.Find(cold.SquadId) is not {} squad||squad.Leader!=id||squad.TemplateId!=template||squad.Town!=247||
          !squad.Members.Contains(id)||pop.Data.FactionId(squad.Faction)!=Faction||cold.Faction!=squad.Faction||
          !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[slot].Position.X,w.Characters.Next[slot].Position.Z)))return null;
       var counts=w.Squads.All.SelectMany(x=>x.Members).Distinct().Count(x=>w.Characters.TryResolveNext(x,out int i)&&w.Characters.Cold(i)?.Save?.Source?.Handle==hand);
       return counts==1?new(cold,id,squad):null;
    }
    static FieldInfo? Raw(string key)=>typeof(OrderEntry).GetField("<"+key+">k__BackingField",BindingFlags.Instance|BindingFlags.NonPublic);
    static readonly FieldInfo? Route=Raw("MoveRoute"), Await=Raw("Awaits"), SeatField=Raw("Seat"), Interrupt=Raw("Interrupts"), Forced=Raw("Forced");
    static string Queue(CharacterCold c,out bool complete)
    {
       complete=false;
       if(c.OrderQueue.Count>32||c.Jobs.Count>64)return "bounded-denial";
       var entries=new List<object>();
       foreach(var e in c.OrderQueue){
          if(e.Detail is not null||Await is null||Await.GetValue(e) is not null||Route?.FieldType!=typeof(byte[])||Route.GetValue(e) is not (null or byte[])||Route.GetValue(e) is byte[] bytes&&bytes.Length>4096||SeatField?.GetValue(e) is not int seat||Interrupt?.GetValue(e) is not bool interrupt||Forced?.GetValue(e) is not bool forced)return "opaque-queue-payload";
          entries.Add(new { Row=e.Row.ToString(),Owner=e.Owner.GetType().FullName,Target=e.Target.ToString(),e.Site,
             Point=new[]{e.Point.X,e.Point.Y,e.Point.Z}, TaskPoint=new[]{e.TaskPoint.X,e.TaskPoint.Y,e.TaskPoint.Z},
             e.Facing,Route=Route.GetValue(e) is byte[] route?Convert.ToBase64String(route):null,e.Reach,Seat=seat,e.Started,e.Tried,
             e.RowRuns,Planned=e.Planned?.ToString(),e.Spent,e.Ran,Interrupts=interrupt,Forced=forced,Detail=(string?)null,Awaiting=(string?)null });
       }
       complete=true;
       return JsonSerializer.Serialize(new{Queue=entries,Jobs=c.Jobs.Select(j=>new{Type=j.Type.ToString(),j.Site,Character=j.Character.ToString(),j.HaulReach,Saved=j.Saved.ToString()}),Running=c.Running?.Row.ToString()});
    }
    sealed record Stock(Inventory[] Grids,ItemInstance[] Lots,string Digest);
    static Stock? ReadCustody(World w,Actor boss,Actor worker,IReadOnlyCollection<ZoneCoordinate> active)
    {
       var gs=new List<Inventory>();var ls=new List<ItemInstance>();
       var lists=new HashSet<object>(ReferenceEqualityComparer.Instance);var seen=new HashSet<object>(ReferenceEqualityComparer.Instance);
       var lines=new List<string>();
       bool Read(Inventory g,string role,int depth){
          if(depth>3||!seen.Add(g)||!lists.Add(g.Items)||gs.Count>=128||g.Items.Count>512)return false;
          gs.Add(g);lines.Add($"{role}/{depth}/{g.Width}/{g.Height}/{g.Items.Count}");
          for(int i=0;i<g.Items.Count;i++){
             var v=g.Items[i];
             if(v is null||!seen.Add(v)||ls.Count>=4096||v.Quantity<1||v.TagOf("connected-order-custody") is {Length:>0})return false;
             ls.Add(v);lines.Add(JsonSerializer.Serialize(new object?[]{v.Record,v.MaterialId,v.CompanyId,v.ColourId,v.Tags,v.Section,v.X,v.Y,v.Width,v.Height,
                  v.Quantity,v.Quality,v.Level,v.Charges,v.MaxCharges,v.Rotated,v.Unique,v.Death,v.IsLocked,v.Contents is not null}));
             if(v.Contents is {} inv&&!Read(inv,role+"/"+i,depth+1))return false;
          }
          return true;
       }
       if(boss.Cold.Inventory is not {} a||worker.Cold.Inventory is not {} b||
          boss.Cold.Mouth is not null||worker.Cold.Mouth is not null||!boss.Cold.Carrying.IsNone||!worker.Cold.Carrying.IsNone||
          !boss.Cold.CarriedBy.IsNone||!worker.Cold.CarriedBy.IsNone||w.Players.Seats[0].Held is not null||
          boss.Squad.Shop is not {} shop||!Read(a,"employer",0)||!Read(b,"worker",0)||shop.Containers.Count is <1 or >64)return null;
       foreach(var k in shop.Containers){
          if(w.Fixtures.Find(k) is not {Contents:{} g} f||f.Owner!=boss.Squad.Faction||
            !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||ReferenceEquals(g,shop.Stock)||
            !Read(g,k,0))return null;
       }
       return new(gs.ToArray(),ls.ToArray(),Digest(string.Join("\n",lines)));
    }
    sealed class Probe(string save,Action<string> log):ITickSystem
    {
       Actor? firstBoss,firstWorker;Stock? firstStock;World? world;long first,next;
       string? reason;bool done;
       void End(bool ok,string why,long tick){done=true;log($"M15_CONTRACT_END pass={ok} tick={tick} {why} qaIssuedLineage=True noNativeActions=True noMoves=True noWrites=True noSuccession=True noResettlement=True");}
       void Delay(World w,string why){if(firstStock is not null){End(false,"lost-baseline:"+why,w.Tick);return;}if(reason!=why){reason=why;log($"M15_CONTRACT_WAIT tick={w.Tick} reason={why}");}}
       public void SlowWorld(World w)
       {
          if(done||w.Tick<1200||w.Tick<next)return;next=w.Tick+30;
          if(w.Tick>3500){End(false,"bounded-read-timeout",w.Tick);return;}
          try{
             if(w.Start.Kind!=WorldStartKind.Load||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
                !string.Equals(w.Start.SaveFolder,save,Compare)||w.SystemOf<PopulationSystem>() is not {} pop||w.ActiveZones is not {} zones||
                pop.Data.Sites.Where(s=>s.Index==247&&s.Town.Id==Town).Take(2).Count()!=1||pop.Data.FactionId(pop.Data.FactionOfSite(247))!=Faction||
                pop.StatusOf(247).ToString()!="Loaded"){Delay(w,"exact-world-town-or-owner");return;}
             var boss=Bind(w,Boss,BossHand,BossRecord,BossFile,BossTemplate,pop,zones);
             var worker=Bind(w,Worker,WorkerHand,WorkerRecord,WorkerFile,WorkerTemplate,pop,zones);
             if(boss is null||worker is null||boss.Id==worker.Id||boss.Squad.Id==worker.Squad.Id||boss.Squad.Faction!=worker.Squad.Faction||
                boss.Squad.HomeBuilding?.Key!=Shop||boss.Squad.Shop?.Building!=Shop||worker.Squad.HomeBuilding is not null||worker.Squad.Shop is not null||
                worker.Squad.Ai?.Contract?.Id!=Package||worker.Squad.Ai.MissionTarget!=boss.Id||
                boss.Squad.Money!=3525||worker.Squad.Money!=0){Delay(w,"live-actor-home-contract-or-purses");return;}
             string qb=Queue(boss.Cold,out bool bOK),qw=Queue(worker.Cold,out bool wOK);
             if(!bOK||!wOK||ReadCustody(w,boss,worker,zones) is not {} stock){Delay(w,"unknown-queue-or-custody");return;}
             if(firstStock is null){
                first=w.Tick;world=w;firstBoss=boss;firstWorker=worker;firstStock=stock;
                log($"M15_CONTRACT_BASELINE tick={first} boss={boss.Id} worker={worker.Id} employerHome={Shop} workerHome=none town=247 faction={Faction} purse=3525/0 employerQueue={qb} workerQueue={qw}");
                return;
             }
             if(!ReferenceEquals(world,w)||firstBoss is not {} b0||firstWorker is not {} w0||
                boss.Id!=b0.Id||worker.Id!=w0.Id||!ReferenceEquals(boss.Cold,b0.Cold)||!ReferenceEquals(worker.Cold,w0.Cold)||
                !ReferenceEquals(boss.Squad,b0.Squad)||!ReferenceEquals(worker.Squad,w0.Squad)||
                stock.Digest!=firstStock.Digest||!stock.Grids.SequenceEqual(firstStock.Grids,ReferenceEqualityComparer.Instance)||
                !stock.Lots.SequenceEqual(firstStock.Lots,ReferenceEqualityComparer.Instance)||!Exact(save)){
                End(false,"cash-or-custody-or-provenance-drift",w.Tick);return;}
             End(true,$"baseline={first} nativeContract={Package} exactMissionTarget=True actualOwner=True employer={Boss} worker={Worker} home={Shop}/none purse=3525/0 unchangedCustody=True exactArchive=True employerQueue={qb} workerQueue={qw}",w.Tick);
          }catch(Exception e)when(e is IOException or InvalidOperationException or ArgumentException or JsonException or NotSupportedException){
             Delay(w,"read-"+e.GetBaseException().GetType().Name);}
       }
    }
}
