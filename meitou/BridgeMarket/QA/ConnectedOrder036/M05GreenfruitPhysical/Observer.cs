using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

public sealed class M05E360GreenfruitPhysicalQa:IMod
{
 const string Seed="E360D605292EF3109B200085AD58A2C28DA84FA369612F99387E32CED83E52B4";
 const string ZoneFile="571CE4C9A1DFA897E0EC668E8034B3555170AB392E40A946D53599F3C029C02F";
 const string ActorFile="platoon/Free Traders_0.platoon", ActorHash="461473BBBDB48B5A80C42F8FECE118BB209723CADD92D1169CE3486E01E2FA53";
 const string Site="46.16:3-Newwworld-INGAME", Local="3-Newwworld-INGAME", Definition="3384-TwoStorey.mod", Owner="1229-gamedata.base";
 const string Template="53642-rebirth.mod", ActorRecord="1189-gamedata.base", TownId="1078-gamedata.base";
 const string Item="42309-changes_otto.mod", Material="42305-changes_otto.mod";
 static readonly Hand ActorHand=new(1,63,-1874304959,1,941563369);
 static string H(string p){using var s=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(s));}
 static string D(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
 static bool Exact(string path){
   try{return H(Path.Combine(path,"quick.save"))==Seed&&H(Path.Combine(path,"zone","zone.46.16.zone"))==ZoneFile&&H(Path.Combine(path,ActorFile))==ActorHash;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
 }
 public void Initialize(ModContext c){
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m05_e360_greenfruit_physical_observe"||string.IsNullOrEmpty(save)||
      !Path.IsPathFullyQualified(save)||Path.GetFileName(save) is not ("Bridge-QA-Limits" or "Bridge-QA-RouteCheckpoint")||
      Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
      !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Exact(save))return;
   c.AddSystem("m05-e360-greenfruit-physical-shop-readonly",_=>new Probe(save,c.Log),SystemAnchor.End);
 }
 static bool Empty(string? s)=>string.IsNullOrEmpty(s);
 static bool Candidate(ItemInstance i)=>i.Record==Item&&i.MaterialId==Material&&i.Quality==1&&i.Level==0&&i.Charges==1&&
   Empty(i.CompanyId)&&Empty(i.ColourId)&&!i.Unique&&!i.Death&&!i.IsLocked&&i.Lock is null&&i.Contents is null&&
   i.Mark==StolenMark.None&&i.LimbDamage==0&&i.LimbWear==0&&i.LimbStun==0&&(int)i.ItemFunction==0;
 static string Variant(ItemInstance i)=>JsonSerializer.Serialize(new object?[]{i.Record,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.Quality,
   i.Level,i.Charges,i.MaxCharges,i.Mark,i.Unique,i.Type,i.ItemFunction,i.ModTag,i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,
   i.Death,i.IsLocked,i.LimbDamage,i.LimbWear,i.LimbStun,i.Width,i.Height,i.Rotated,i.StackLimit});
 sealed class Probe(string save,Action<string> log):ITickSystem{
   bool begun,done;long next;string? state;int notices=8;
   readonly Dictionary<int,long> archiveCounts=[];
   void Msg(string s)=>log(s+" readOnly=True noActions=True noHydration=True noStableMint=True");
   bool Archive(){
    try{
       if(!Exact(save))return false;
       var g=SaveGame.Load(save);
       if(g.RejectedFiles.Count!=0||g.Zones.Where(z=>z.Key.ToString()=="46.16").Select(x=>x.Value).ToArray() is not [var z]||
          z.BuildingList?.Instances.Where(b=>b.Id==Local&&b.Target==Definition).ToArray() is not [var home]||
          home.States.Distinct(StringComparer.Ordinal).Count()!=home.States.Count||
          z.File.Records.Where(f=>f.RecordType==FcsRecordType.GamestateBuilding&&home.States.Contains(f.StringId)).ToArray() is not [var native]||
          native.Strings.GetValueOrDefault("owner faction ID")!=Owner||native.Strings.GetValueOrDefault("meitou template")!=Template||
          g.Platoons.Where(p=>p.FactionId==Owner&&p.SquadTemplate==Template&&p.Record.Strings.ContainsKey("meitou shop")&&
            new[]{"C","CS","I","S","TYPE"}.All(k=>p.Record.Ints.GetValueOrDefault("homebuilding"+k,int.MinValue)==native.Ints.GetValueOrDefault("handle"+k,int.MaxValue)&&
                  p.Record.Ints.GetValueOrDefault("handle"+k,int.MinValue)==native.Ints.GetValueOrDefault("residents"+k,int.MaxValue))).ToArray() is not [var squad]||
          squad.Characters.Where(c=>c.IsLeader&&c.OwnerFactionId==Owner&&c.RecordId==ActorRecord&&c.Handle==ActorHand).ToArray() is not [var actor]||
          !ReferenceEquals(g.BuildHandles().Character(ActorHand),actor)||g.Platoons.SelectMany(p=>p.Characters).Count(c=>c.Handle==ActorHand)!=1||
          squad.FileName!=ActorFile)return false;
       var physical=native.Strings.Where(s=>s.Key.StartsWith("meitou container ",StringComparison.Ordinal)).ToArray();
       int stacks=0;
       foreach(var grid in physical){
          if(!int.TryParse(grid.Key.AsSpan(17),out int slot))return false;
          using var doc=JsonDocument.Parse(grid.Value);
          var coords=new HashSet<(int,int)>();
          long units=0;
          foreach(var i in doc.RootElement.EnumerateArray()){
             int count=i.GetProperty("Q").GetInt32();
             if(count<=0||!coords.Add((i.GetProperty("X").GetInt32(),i.GetProperty("Y").GetInt32())))return false;
             if(i.GetProperty("R").GetString()!=Item||i.GetProperty("M").GetString()!=Material||i.GetProperty("Ql").GetDouble()!=1||
                i.GetProperty("Lv").GetInt32()!=0||i.GetProperty("Ch").GetDouble()!=1||i.GetProperty("C").GetString()!=""||
                i.GetProperty("I").ValueKind!=JsonValueKind.Null||i.GetProperty("Co").ValueKind!=JsonValueKind.Null||
                i.EnumerateObject().Count()!=12)continue;
             units+=count;stacks++;
          }
          if(units>0)archiveCounts.Add(slot,units);
       }
       if(archiveCounts.Count!=20||archiveCounts.Values.Sum()!=55)return false;
       Msg($"M05_E360_ARCHIVE site={Site} nativeRecord={native.StringId} owner={Owner} sellerRecord={ActorRecord} actorFileSHA={ActorHash} sku={Item} material={Material} units=55 stacks={stacks} positiveGrids=20 diskOnly=True");
       return true;
    }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or KeyNotFoundException){return false;}
   }
   public void SlowWorld(World w){
     if(done||w.Tick<240||w.Tick<next||w.Characters.Phase!=TablePhase.SlowWorld||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        w.PerPlayerVendorCats||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     next=w.Tick+90;
     if(!begun){begun=true;if(!Archive()){Stop(w,"archive-lineage-unknown");return;}}
     if(w.SystemOf<PopulationSystem>() is not {} p){Wait(w,"population");return;}
     var towns=p.Data.Sites.Where(t=>t.Town.Id==TownId).Take(2).ToArray();
     if(towns is not [var town]||p.StatusOf(town.Index).ToString()!="Loaded"||w.ActiveZones is not {} active){Wait(w,"town-not-loaded");return;}
     var homes=town.Buildings.Where(h=>h.Key==Site).Take(2).ToArray();
     var squads=w.Squads.All.Where(s=>s.HomeBuilding?.Key==Site||s.Shop?.Building==Site).Take(2).ToArray();
     if(homes is not [var h]||h.BuildingId!=Definition||w.Fixtures.IsDestroyed(h)||
        p.Data.FactionId(p.Data.LevelOwnerOf(h,p.Data.FactionOfSite(town.Index)))!=Owner||
        !active.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))||
        squads is not [var q]||q.HomeBuilding?.Key!=Site||q.Town!=town.Index||q.TemplateId!=Template||q.ShopOwner is not null||
        q.Faction==w.Player.Faction||p.Data.FactionId(q.Faction)!=Owner||q.Shop is not {Building:Site} shop){Wait(w,"exact-live-home-shop-or-owner");return;}
     var id=q.Leader;
     if(id.IsNone||!w.Characters.TryResolveNext(id,out var at)||w.Characters.Cold(at) is not {IsPlayer:false,Medical:{Dead:false}} seller||
        seller.Faction!=q.Faction||seller.DiedTick>=0||!w.Characters.IsAlive(id)||seller.RecordId!=ActorRecord||
        seller.Save?.Source is not {} source||source.Handle!=ActorHand||source.RecordId!=ActorRecord||source.OwnerFactionId!=Owner||
        !source.IsLeader||source.Platoon.FileName!=ActorFile||
        w.Squads.All.SelectMany(s=>s.Members).Distinct().Count(x=>w.Characters.TryResolveNext(x,out int a)&&
           w.Characters.Cold(a)?.Save?.Source?.Handle==ActorHand)!=1){Wait(w,"exact-original-native-seller-unknown");return;}
     var liveGrids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
     var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
     var rows=new List<(int Slot,string Variant,ItemInstance Native)>();
     var keys=shop.Containers.ToArray();
     if(keys.Length is <1 or >128||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length){Wait(w,"container-list-unknown");return;}
     foreach(var key in keys){
       if(!key.StartsWith(Site+"/",StringComparison.Ordinal)||!int.TryParse(key.AsSpan(Site.Length+1),out int box)||
          w.Fixtures.Find(key) is not {Contents:{} g} f||f.Owner!=q.Faction||!active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||
          ReferenceEquals(g,shop.Stock)||g.Backpack is not null||!liveGrids.Add(g)){
          Wait(w,"physical-grid-unknown-alias-or-owner");return;}
       foreach(var i in g.Items){
         if(i.Quantity<=0||!items.Add(i)||items.Count>8192){Wait(w,"lot-unknown-or-alias");return;}
         if(Candidate(i))rows.Add((box,Variant(i),i));
       }
     }
     if(rows.Count==0){Stop(w,"no-live-archive-compatible-SKU-variant");return;}
     var groups=rows.GroupBy(x=>x.Variant,StringComparer.Ordinal).Select(g=>(Variant:g.Key, Rows:g.ToArray())).ToArray();
     foreach(var group in groups.OrderByDescending(g=>g.Rows.Sum(x=>(long)x.Native.Quantity)).Take(12)){
       var lot=group.Rows[0].Native;
       long units=group.Rows.Sum(x=>(long)x.Native.Quantity);
       var slots=group.Rows.GroupBy(x=>x.Slot).ToDictionary(g=>g.Key,g=>g.Sum(x=>(long)x.Native.Quantity));
       bool slotMatch=archiveCounts.Count==slots.Count&&archiveCounts.All(x=>slots.GetValueOrDefault(x.Key,-1)==x.Value);
       string ids=seller.LastingId.Value>0&&w.LastingIds.Find(seller.LastingId)==id?seller.LastingId.Value.ToString():"unknown";
       Msg($"M05_E360_LIVE tick={w.Tick} site={Site} owner={Owner} seller={id} sellerOriginalHandle={ActorHand} stable={ids} physicalGrids={liveGrids.Count} compatibleLiveVariantGroups={groups.Length} exactLiveVariantHash={D(group.Variant)} units={units} sku={Item} material={Material} positiveGrids={slots.Count} archivedPerSlotQtyMatch={slotMatch} stack={lot.StackLimit} dimensions={lot.Width}x{lot.Height} warehouse=unknown keeper=unknown porter=unknown capacity=unmeasured noProof50From100=True");
     }
     done=true;
   }
   void Wait(World w,string why){
     if(state!=why&&notices-->0){state=why;Msg($"M05_E360_WAIT tick={w.Tick} reason={why} liveUnknown=True");}
     if(w.Tick>=9500)Stop(w,why);
   }
   void Stop(World w,string why){done=true;Msg($"M05_E360_END tick={w.Tick} reason={why} warehouse=unknown keeper=unknown porter=unknown capacity=unmeasured noProof50From100=True");}
 }
}
