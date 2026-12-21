
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class M02NativeVendorServerZoneTraceQa:IMod
{
    const string Owner="11624-Dialogue (10).mod";
    static readonly string[] Homes=["18.35:11-rebirth-INGAME","18.35:17-rebirth-INGAME","18.35:15-rebirth-INGAME"];
    record Scope(World World,Squad Squad,string Home,int Town,string Template,int Faction);
    record Person(CharacterId Id,ulong Stable,bool Death,bool Alive,long DiedTick);
    record Physical(string[] Keys,Inventory[] Refs,string[] Rows,ItemInstance[] Lots,long Units);
    record Watched(Scope S,Shop Shop,Person? Seller,Physical Word);
    sealed record Resp(Scope S,Shop Shop,Person? Before,Physical? Stock,long Purse);
    sealed record Refill(Scope S,Shop Shop,string Source,Physical? Before,int Fills,long Purse,bool Remade,bool Dead);
    sealed record Make(Scope S, bool Remade,bool Death);
    sealed record Remade(World World,Squad Squad,int Town,string Home,int Faction,string Template,Person? Old);
    static string? save;static Action<string>? trace;
    static readonly Dictionary<string,Watched> observed=new(StringComparer.Ordinal);
    static readonly Dictionary<string,Person> deaths=new(StringComparer.Ordinal);
    static readonly Dictionary<Squad,Remade> remades=new(ReferenceEqualityComparer.Instance);
    [ThreadStatic] static Scope? nativeStock;
    [ThreadStatic] static Make? nativeMake;
    [ThreadStatic] static Resp? nativeRespawn;
    [ThreadStatic] static CharacterId? spawn;
    [ThreadStatic] static Person? keptMissing;
    [ThreadStatic] static string? keptHome;
    [ThreadStatic] static World? regenWorld;
    [ThreadStatic] static bool forceActive;
    static int logCount;
    static bool HostSeats(World w)=>w.Players.Bindings.Count==0&&(w.Players.Seats.Count==0||
       w.Players.Seats.Count==1&&w.Players.Seats[0] is {Id:0,PlayerId:null});
    static void Msg(string x){if(logCount++<200)trace?.Invoke(x+" observationOnly=True observerMutation=False noAuthority=True");}
    static void Safe(Action a){try{a();}catch(Exception e){Msg("M02_VENDOR_REJECT observer-exception="+e.GetType().Name);}}
    static bool IsScope(World w)=>save is not null&&w.Settings.Server is {VendorRespawn:true}&&HostSeats(w)&&!w.PerPlayerVendorCats&&
       w.Characters.Phase==TablePhase.SlowWorld&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
    static Scope? Resolve(World w,Squad q,string? shop=null){
      if(!IsScope(w)||q.HomeBuilding is not {} h||!Homes.Contains(h.Key,StringComparer.Ordinal)||
         (shop is not null&&h.Key!=shop)||q.Town!=247||q.ShopOwner is not null||
         w.SystemOf<PopulationSystem>()?.Data is not {} p||p.FactionId(q.Faction)!=Owner||
         w.ActiveZones?.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))!=true)return null;
      return new(w,q,h.Key,q.Town,q.TemplateId,q.Faction);
    }
    static bool Same(Scope a,Scope b)=>ReferenceEquals(a.World,b.World)&&a.Home==b.Home&&a.Town==b.Town&&a.Faction==b.Faction&&a.Template==b.Template;
    static Person? Actor(World w,CharacterId id,int? expected=null)
    {
       if(id.IsNone||!w.Characters.TryResolveNext(id,out var slot)||w.Characters.Cold(slot) is not
           {IsPlayer:false,Medical:{} m} c||(expected.HasValue&&c.Faction!=expected.Value))return null;
       var stable=c.LastingId;
       return new(id,stable.Value!=0&&w.LastingIds.Find(stable)==id?stable.Value:0,m.Dead&&c.DiedTick>=0,!m.Dead&&c.DiedTick<0&&w.Characters.IsAlive(id),c.DiedTick);
    }
    static Person? Missing(World w,Shop shop,int? faction=null)=>shop.MissingVendor.Value!=0?
       Actor(w,w.LastingIds.Find(shop.MissingVendor),faction):null;
    static Physical? Phys(Scope s,IReadOnlyList<string> keys,Inventory? projection)
    {
       if(keys.Count is <1 or >128||s.World.SystemOf<PopulationSystem>()?.Data is not {} p||s.World.ActiveZones is not {} active)return null;
       var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
       var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
       var rows=new List<string>();long units=0;
       var sorted=keys.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
       if(sorted.Length!=keys.Count)return null;
       var list=new List<Inventory>();
       foreach(var k in sorted){
         if(s.World.Fixtures.Find(k) is not {Contents:{} g} f||f.Owner!=s.Faction||
            !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||ReferenceEquals(g,projection)||!grids.Add(g)||g.Backpack is not null)return null;
         list.Add(g);
         foreach(var i in g.Items){
           if(i.Quantity<=0||i.Contents is not null||!items.Add(i)||items.Count>8192||p.Items.Info(i.Record) is null)return null;
           rows.Add(FormattableString.Invariant($"{k}|{i.Section}|{i.X},{i.Y}|{i.Record}|{i.MaterialId}|{i.CompanyId}|{i.ColourId}|{i.Tags}|{i.Quantity}|{i.Quality:R}|{i.Charges:R}|{i.MaxCharges:R}|{i.Mark}|{i.Unique}|{i.Level}|{i.Width}x{i.Height}|{i.Rotated}|{i.StackLimit}|{i.Type}|{i.ItemFunction}|{i.ModTag}|{i.Crafter}|{i.CrafterClan}|{i.CrafterPlayers}|{i.Uniform}|{i.LimbDamage:R}|{i.LimbWear:R}|{i.LimbStun:R}|{i.Death}|{i.IsLocked}"));
           units+=i.Quantity;
         }
       }
       rows.Sort(StringComparer.Ordinal);
       return new(sorted,list.ToArray(),rows.ToArray(),items.ToArray(),units);
    }
    static Physical? Read(Scope s,Shop shop,bool recover){
       if(shop.Containers.Count>0)return Phys(s,shop.Containers.ToArray(),shop.Stock);
       if(recover&&observed.TryGetValue(s.Home,out var old)&&Same(old.S,s))return Phys(s,old.Word.Keys,shop.Stock);
       return null;
    }
    static bool SameStock(Physical a,Physical b)=>a.Keys.SequenceEqual(b.Keys,StringComparer.Ordinal)&&
       a.Refs.SequenceEqual(b.Refs,ReferenceEqualityComparer.Instance)&&a.Rows.SequenceEqual(b.Rows,StringComparer.Ordinal)&&a.Lots.Length==b.Lots.Length&&new HashSet<ItemInstance>(a.Lots,ReferenceEqualityComparer.Instance).SetEquals(b.Lots);
    static bool SameContainers(Physical a,Physical b)=>a.Keys.SequenceEqual(b.Keys,StringComparer.Ordinal)&&
       a.Refs.SequenceEqual(b.Refs,ReferenceEqualityComparer.Instance);
    static bool DeathProof(Scope s,Person? p)=>p is {Death:true,Stable:>0}&&
       deaths.TryGetValue(s.Home,out var d)&&d.Stable==p.Stable&&d.Id==p.Id;
    static void NoteDead(Scope s,Person? p){if(p is {Death:true,Stable:>0})deaths[s.Home]=p;}
    static bool ExactSeed(string path){
       try{using var f=File.OpenRead(Path.Combine(path,"quick.save"));
         return Convert.ToHexString(SHA256.HashData(f)) is "8B29A700445E169A5C994A68B38171FC6FA4F4A62C69C879EEF1861FEB008889" or
           "B258F7C26E8EBA6B579CE999261DE768F383A14AA3CBB290B1810DFB191FA6B5";
       }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }

    static bool HostArgs(string path)
    {
       try {
         var place=Directory.GetParent(path)?.Parent?.Parent;
         var root=place?.Parent;
         if(place is null||root is null||Path.GetFileName(root.FullName)!="Kenshi-Dot-QA-Market036-1219"||
            File.ReadAllText(Path.Combine(root.FullName,".bridge-market-qa")).Trim()!="BRIDGE-MARKET-QA/1"||
            !Eq(Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"),Path.Combine(place.FullName,"profile"))||
            !Eq(Environment.GetEnvironmentVariable("KENSHI_PATH"),Path.Combine(root.FullName,"test-game"))||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MEITOU_RCON_PASSWORD"))||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MEITOU_ADMIN_PASSWORD")))return false;
         var arg=Environment.GetCommandLineArgs().Skip(1).ToArray();
         var required=new HashSet<string>(["--server","--vendor-respawn","--no-gpu","--no-steam-online","--load","--mods-cfg","--control-dir","--action-log"],StringComparer.Ordinal);
         var optional=new HashSet<string>(["--low-end","--no-audio","--nav-prebake"],StringComparer.Ordinal);
         var seen=new HashSet<string>(StringComparer.Ordinal);
         for(int i=0;i<arg.Length;i++){
           string op=arg[i];
           if(!seen.Add(op)||(!required.Contains(op)&&!optional.Contains(op)))return false;
           string? expected=op switch {
             "--load"=>path,
             "--mods-cfg"=>Path.Combine(place.FullName,"mods.cfg"),
             "--control-dir"=>Path.Combine(place.FullName,"control"),
             "--action-log"=>"off",
             "--nav-prebake"=>"none",
             _=>null};
           if(expected is not null&&(++i>=arg.Length||!(op is "--action-log" or "--nav-prebake"?arg[i]==expected:Eq(arg[i],expected))))return false;
         }
         return required.IsSubsetOf(seen);
       } catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
       static bool Eq(string? a,string b)=>a is not null&&Path.IsPathFullyQualified(a)&&
           string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),StringComparison.OrdinalIgnoreCase);
    }


    const int Squin=247;
    static readonly ZoneCoordinate Centre=WorldLayout.ZoneOf(-62595,16272);
    static World? observedWorld;
    static PopulationSystem? observedPopulation;
    static bool? lastAccepted,lastTown;
    static int zoneMessages;
    static void ZoneMsg(string x){if(zoneMessages++<120)trace?.Invoke(x+" observationOnly=True observerMutation=False noAuthority=True");}
    static long acceptedTick=-600,townTick=-600;
    static bool ScopeLoadedWorld(World w)=>save is not null&&w.Settings.Server is {VendorRespawn:true}&&HostSeats(w)&&
       !w.PerPlayerVendorCats&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
    static void AcceptedAfter(PopulationSystem __instance,World __0,ZoneCoordinate __1,bool __result)=>Safe(()=>{
       if(__1!=Centre||!ScopeLoadedWorld(__0)||!ReferenceEquals(__instance,__0.SystemOf<PopulationSystem>()))return;
       observedWorld=__0;observedPopulation=__instance;
       if(lastAccepted==__result&&__0.Tick-acceptedTick<300)return;
       lastAccepted=__result;acceptedTick=__0.Tick;
       ZoneMsg($"M02_ZONE_ACCEPTED tick={__0.Tick} zone={Centre.X}.{Centre.Y} originalReturn={__result} phase={__0.Characters.Phase} publishedBeforeReturn={ZoneBits(__0,Centre)} calledNativeAgain=False");
    });
    static void TownReadyAfter(PopulationSystem __instance,TownSite __0,bool __result)=>Safe(()=>{
       if(__0.Index!=Squin||__0.Zone!=Centre||observedWorld is not {} w||!ScopeLoadedWorld(w)||
          !ReferenceEquals(observedPopulation,__instance)||!ReferenceEquals(w.SystemOf<PopulationSystem>(),__instance))return;
       if(lastTown==__result&&w.Tick-townTick<300)return;
       lastTown=__result;townTick=w.Tick;
       ZoneMsg($"M02_TOWN_READY tick={w.Tick} town={Squin} originalReturn={__result} status={__instance.StatusOf(Squin)} examinedCoverage={__0.Coverage.Count()} calledNativeAgain=False");
    });
    static string ZoneBits(World w,ZoneCoordinate z)=>
       $"requested:{w.RequestedZones?.Contains(z).ToString()??"unknown"},loaded:{w.LoadedZones?.Contains(z).ToString()??"unknown"},active:{w.ActiveZones?.Contains(z).ToString()??"unknown"}";
    static void Publication(World w){
       if(!ScopeLoadedWorld(w)||w.SystemOf<PopulationSystem>() is not {} p||
          p.Data.Sites.FirstOrDefault(x=>x.Index==Squin&&x.Zone==Centre) is not {} site)return;
       observedWorld=w;observedPopulation=p;
       var areas=site.Coverage.Append(Centre).Distinct().OrderBy(z=>z.X).ThenBy(z=>z.Y).ToArray();
       string view=string.Join("|",areas.Take(32).Select(z=>$"{z.X}.{z.Y}={ZoneBits(w,z)}"));
       ZoneMsg($"M02_ZONE_PUBLICATION tick={w.Tick} town={Squin} status={p.StatusOf(Squin)} coverage={areas.Length} returnedAccept={lastAccepted?.ToString()??"not-observed"} returnedTownReady={lastTown?.ToString()??"not-observed"} flags={view} noHydration=True");
       foreach(string home in Homes){
         var owners=w.Squads.All.Where(q=>q.Shop?.Building==home||q.HomeBuilding?.Key==home).Take(3).ToArray();
         string reason="none";
         if(owners is not [var native])reason=owners.Length==0?"no-live-squad-for-exact-key":"ambiguous-live-squad";
         else if(native.Shop is not {} shop)reason="live-squad-no-shop";
         else if(shop.Building!=home)reason="shop-key-mismatch";
         else if(native.HomeBuilding?.Key!=home)reason="home-key-mismatch";
         else if(native.Town!=Squin)reason="town-index-mismatch";
         else if(native.ShopOwner is not null)reason="unexpected-bound-shop-owner";
         else if(p.Data.FactionId(native.Faction)!=Owner)reason="seller-faction-mismatch";
         else if(native.HomeBuilding is not {} h||w.ActiveZones?.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))!=true)reason="home-zone-not-active";
         else if(Resolve(w,native,home) is not {} exact)reason="phase-or-scope-missing";
         else if(Actor(w,native.Leader,exact.Faction) is not {Alive:true,Stable:>0})reason="leader-not-live-persistent";
         else if(Read(exact,shop,false) is null)reason="physical-fixture-manifest-not-attested";
         ZoneMsg($"M02_ZONE_SCOPE_GATE tick={w.Tick} home={home} matches={owners.Length} first={reason} zeroNotInferred=True");
       }
    }

    public void Initialize(ModContext c){
       var path=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
       if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m02_passive_vendor_server_zone_trace"||path is null||!Path.IsPathFullyQualified(path)||
          Path.GetFileName(path)!="Bridge-QA-Limits"||Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)))!="profile"||
          !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||
          !Environment.GetCommandLineArgs().Contains("--control-dir",StringComparer.Ordinal)||!ExactSeed(path)||!HostArgs(path)){c.LogError("M02_VENDOR_SERVER_REJECT non-exact-args-profile-or-fingerprint");return;}
       trace=c.Log;
       var module=typeof(TradeSystem).Module;
       (int Id,string Type,string Name,string? Prefix,string? Post,string? Final,Type Result)[] plan=[
          (0x06003b88,"ShopVendorRespawn","StartWait",null,nameof(WaitAfter),null,typeof(void)),
          (0x06003b94,"ShopVendorRespawn","Respawn",nameof(RespBefore),null,nameof(RespAfter),typeof(void)),
          (0x0600383c,"PopulationSystem","SpawnResident",null,nameof(ResidentAfter),null,typeof(CharacterId)),
          (0x06003847,"PopulationSystem","Regenerate",nameof(RegenBefore),null,nameof(RegenAfter),typeof(Squad)),
          (0x06003b95,"ShopVendorRespawn","Remade",null,nameof(RemadeAfter),null,typeof(void)),
          (0x060018ef,"TradeSystem","StockSquad",nameof(StockBefore),null,nameof(StockAfter),typeof(void)),
          (0x060018f8,"TradeSystem","MakeShop",nameof(MakeBefore),null,nameof(MakeAfter),typeof(void)),
          (0x06001912,"TradeSystem","Refill",nameof(FillBefore),null,nameof(FillAfter),typeof(void)),
          (0x06003936,"PopulationSystem","Accepted",null,nameof(AcceptedAfter),null,typeof(bool)),
          (0x06003948,"PopulationSystem","TownZonesReady",null,nameof(TownReadyAfter),null,typeof(bool))];
       try{
         var targets=plan.Select(x=>(x,M:module.ResolveMethod(x.Id) as MethodInfo)).ToArray();
         if(targets.Any(t=>t.M?.DeclaringType?.Name!=t.x.Type||t.M.Name!=t.x.Name||t.M.ReturnType!=t.x.Result||
            t.M.GetParameters().FirstOrDefault()?.ParameterType!=(t.x.Id==0x06003948?typeof(TownSite):typeof(World))||Harmony.GetPatchInfo(t.M) is not null)){
            Msg("M02_VENDOR_REJECT audited-native-signatures-or-existing-hooks");return;
         }
         static HarmonyMethod? Method(string? s)=>s is null?null:new(typeof(M02NativeVendorServerZoneTraceQa).GetMethod(s,BindingFlags.Static|BindingFlags.NonPublic));
         foreach(var t in targets)c.Harmony.Patch(t.M,prefix:Method(t.x.Prefix),postfix:Method(t.x.Post),finalizer:Method(t.x.Final));
         save=path;
         c.AddSystem("m02-vendor-lifecycle-passive",_=>new Probe(),SystemAnchor.End);
         Msg("M02_VENDOR_INSTALLED exactNativeMethods=10 noListen=True onlyZeroOrUnboundLocalSeat=True noHasten=True noSyntheticDeath=True");
       }catch(Exception e){save=null;Msg("M02_VENDOR_REJECT inspect-or-install="+e.GetType().Name);}
    }
    sealed class Probe:ITickSystem {
       long next;
       public void SlowWorld(World w){
         if(w.Tick<300||w.Tick<next)return;
       if(w.Tick<600)Msg($"M02_VENDOR_SERVER_SCOPE tick={w.Tick} server={w.Settings.Server is not null} seats={w.Players.Seats.Count} bindings={w.Players.Bindings.Count} flag={w.VendorRespawn} noForeignSeatProven={HostSeats(w)} buyerCash=unknown");
       if(!IsScope(w)){next=w.Tick+300;Msg($"M02_VENDOR_SERVER_WAIT tick={w.Tick} server={w.Settings.Server is not null} seats={w.Players.Seats.Count} flag={w.VendorRespawn} noForeignSeatProven={HostSeats(w)}");return;}
         next=w.Tick+300;
         Safe(()=>{
           Publication(w);
           foreach(var q in w.Squads.All){
             if(q.Shop is not {} shop||Resolve(w,q,shop.Building) is not {} s||shop.Building!=s.Home)continue;
             var p=Actor(w,q.Leader,s.Faction);
             NoteDead(s,p);NoteDead(s,Missing(w,shop,s.Faction));
             if(p is {Alive:true,Stable:>0}&&Read(s,shop,false) is {} physical&&!observed.ContainsKey(s.Home)){
                observed.Add(s.Home,new(s,shop,p,physical));
                Msg($"M02_VENDOR_BASE tick={w.Tick} home={s.Home} owner={Owner} leader={p.Stable} fills={shop.Fills} fixtureCount={physical.Keys.Length} units={physical.Units} sellerCash={q.Money} buyerCash=unknown respawnSetting={w.VendorRespawn}");
             }
           }
         });
       }
    }
    static void WaitAfter(World __0,Squad __1,Shop __2)=>Safe(()=>{
       if(Resolve(__0,__1,__2.Building) is not {} s||__2.Building!=s.Home||!ReferenceEquals(__1.Shop,__2))return;
       var p=Missing(__0,__2,s.Faction);
       NoteDead(s,p);
       Msg($"M02_VENDOR_WAIT tick={__0.Tick} home={s.Home} missing={__2.MissingVendor.Value} predecessorResolved={p is not null} nativeDead={p?.Death.ToString()??"unknown"} diedTick={p?.DiedTick.ToString()??"unknown"}");
    });
    static void RespBefore(World __0,Squad __1,Shop __2)=>Safe(()=>{
       nativeRespawn=null;spawn=null;
       if(Resolve(__0,__1,__2.Building) is not {} s||__2.Building!=s.Home||!ReferenceEquals(__1.Shop,__2))return;
       // Native post can respawn an absent living resident. Retain the exact previous native ID, not only the leader.
       var p=Missing(__0,__2,s.Faction);
       if(p is null&&deaths.TryGetValue(s.Home,out var old)&&old.Stable==__2.MissingVendor.Value)p=old;
       NoteDead(s,p);
       var calls=new System.Diagnostics.StackTrace(false).GetFrames().Take(14).Select(f=>f.GetMethod()).ToArray();
       forceActive=!calls.Any(f=>f?.DeclaringType?.Name=="ShopVendorRespawn"&&f.Name=="Step")||
         calls.Any(f=>f?.DeclaringType?.Name=="ShopVendorRespawn"&&f.Name.Contains("Hasten",StringComparison.Ordinal));
       nativeRespawn=new(s,__2,p,Read(s,__2,true),__1.Money);
    });
    static void ResidentAfter(World __0,Squad __1,CharacterId __result)=>Safe(()=>{
       if(nativeRespawn is {} a&&ReferenceEquals(a.S.World,__0)&&ReferenceEquals(a.S.Squad,__1)&&!__result.IsNone)
          spawn=spawn is null?__result:CharacterId.None;
    });
    static void RespAfter(Exception? __exception){
       var a=nativeRespawn;var newborn=spawn;bool forced=forceActive;nativeRespawn=null;spawn=null;forceActive=false;
       Safe(()=>{
         if(a is null||__exception is not null||newborn is not {} id||Resolve(a.S.World,a.S.Squad,a.Shop.Building) is not {} current||!Same(a.S,current))return;
         var now=Actor(current.World,id,current.Faction);var before=a.Before;
         var stock=Read(current,a.Shop,true);
         bool stockKnown=a.Stock is not null&&stock is not null&&SameContainers(a.Stock,stock);
         bool actual=now is {Stable:>0,Alive:true}&&before is {Stable:>0}&&now.Stable!=before.Stable&&now.Id!=before.Id;
         bool sameShop=ReferenceEquals(current.Squad.Shop,a.Shop);
         Msg($"M02_VENDOR_RESPAWN tick={current.World.Tick} home={current.Home} sameShop={sameShop} predecessor={before?.Stable??0} successor={now?.Stable??0} distinctPersistent={actual} predecessorNativeDead={DeathProof(current,before)} naturalStep={(!forced)} preciseDeathReplacement={actual&&sameShop&&!forced&&DeathProof(current,before)} physicalUnchanged={(stockKnown?SameStock(a.Stock!,stock!).ToString():"unknown")} buyerCash=unknown nativeSellerCashUnchanged={a.Purse==current.Squad.Money}");
       });
    }
    static void RegenBefore(World __0){regenWorld=IsScope(__0)?__0:null;keptMissing=null;keptHome=null;}
    static void RemadeAfter(World __0,Shop? __1)=>Safe(()=>{
       if(ReferenceEquals(regenWorld,__0)&&__1?.Building is {} key&&Homes.Contains(key,StringComparer.Ordinal)){
         keptHome=key;keptMissing=Missing(__0,__1);
         if(keptMissing is null&&deaths.TryGetValue(key,out var old)&&old.Stable==__1.MissingVendor.Value)keptMissing=old;
       }
    });
    static void RegenAfter(Squad? __result,Exception? __exception){
       var world=regenWorld;var predecessor=keptMissing;var priorHome=keptHome;regenWorld=null;keptMissing=null;keptHome=null;
       Safe(()=>{
         if(world is null||__result is null||__exception is not null||Resolve(world,__result) is not {} s||priorHome!=s.Home)return;
         if(remades.Count<12)remades[s.Squad]=new(world,s.Squad,s.Town,s.Home,s.Faction,s.Template,predecessor);
         var successor=Actor(world,__result.Leader,s.Faction);
         Msg($"M02_VENDOR_REMADE tick={world.Tick} home={s.Home} predecessor={predecessor?.Stable??0} successor={successor?.Stable??0} predecessorNativeDead={DeathProof(s,predecessor)} stableOwnerHomeTemplateMatch={observed.TryGetValue(s.Home,out var old)&&Same(s,old.S)}");
       });
    }
    static void StockBefore(World __0,Squad __1)=>Safe(()=>{nativeStock=Resolve(__0,__1);nativeMake=null;});
    static void StockAfter(){nativeStock=null;nativeMake=null;}
    static void MakeBefore(World __0,Squad __1)=>Safe(()=>{
       if(nativeStock is not {} f||!ReferenceEquals(f.World,__0)||!ReferenceEquals(f.Squad,__1)||__1.Shop is not null)return;
       bool exact=remades.TryGetValue(__1,out var x)&&ReferenceEquals(x.World,__0)&&x.Home==f.Home&&x.Town==f.Town&&x.Faction==f.Faction&&x.Template==f.Template;
       var now=Actor(__0,__1.Leader,f.Faction);
       bool stableChanged=exact&&now is {Stable:>0,Alive:true}&&x!.Old is {Stable:>0} before&&before.Stable!=now.Stable&&before.Id!=now.Id;
       nativeMake=new(f,exact,stableChanged&&DeathProof(f,x?.Old)&&observed.TryGetValue(f.Home,out var old)&&Same(f,old.S));
    });
    static void MakeAfter(){nativeMake=null;}
    static void FillBefore(World __0,Squad __1,Shop __2,out Refill? __state){
       Refill? state=null;
       Safe(()=>{
         if(nativeStock is not {} f||!ReferenceEquals(f.World,__0)||!ReferenceEquals(f.Squad,__1)||f.Home!=__2.Building)return;
         bool make=nativeMake is {} m&&Same(m.S,f);
         state=new(f,__2,make?"StockSquad/MakeShop":"StockSquad/existing",Read(f,__2,true),__2.Fills,__1.Money,make&&nativeMake!.Remade,make&&nativeMake!.Death);
       });
       __state=state;
    }
    static void FillAfter(Refill? __state,Exception? __exception)=>Safe(()=>{
       if(__state is not {} a||__exception is not null||Resolve(a.S.World,a.S.Squad,a.Shop.Building) is not {} s||!Same(a.S,s))return;
       var post=Read(s,a.Shop,true);
       bool known=a.Before is not null&&post is not null&&SameContainers(a.Before,post);
       string change=!known?"unknown":(SameStock(a.Before!,post!)?"unchanged":"changed");
       Msg($"M02_VENDOR_REFILL tick={s.World.Tick} home={s.Home} source={a.Source} remade={a.Remade} preciseDeathReplacement={a.Dead} fills={a.Fills}->{a.Shop.Fills} physical={change} units={a.Before?.Units.ToString()??"unknown"}->{post?.Units.ToString()??"unknown"} sellerCash={a.Purse}->{s.Squad.Money} buyerCash=unknown");
    });
}
