using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class PeriodicAbcWitness : IMod
{
    const string Owner="11624-Dialogue (10).mod";
    static readonly (string Key,ulong Seller)[] Scope=[("18.35:17-rebirth-INGAME",3681820066925510657UL),
       ("18.35:11-rebirth-INGAME",3681820066925510662UL),("18.35:15-rebirth-INGAME",3681820066925510661UL)];
    public void Initialize(ModContext c)
    {
       string? path=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
       string? mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
       string? warm=Environment.GetEnvironmentVariable("BRIDGE_QA_ABC_BASELINE");
       if(path is null||!Path.IsPathFullyQualified(path)||Path.GetFileName(path)!="Bridge-QA-Limits"||
          mode is not ("m02_abc_warm" or "m02_abc_cold")||
          mode=="m02_abc_cold"&&(warm is null||warm.Length>1000||warm.Any(char.IsControl)))return;
       c.AddSystem("tz06-restock-abc-witness",_=>new Probe(path,mode,warm,c.Log),SystemAnchor.End);
    }

    sealed record Row(string Key,ulong Seller,object Till,Shop Shop,object Projection,Dictionary<string,Inventory> Actual,
          string Hash,long Cats,long Fills,long Due);
    static string Canonical(Row[] values,long buyer)=>string.Join(";",values.Select(v=>
        FormattableString.Invariant($"{v.Key},{v.Seller},{v.Hash},{v.Cats},{v.Fills}")))+
        FormattableString.Invariant($";buyer,{buyer}");
    static bool Distinct(Row[] rows,object player)
    {
       var tills=new HashSet<object>(ReferenceEqualityComparer.Instance){player};
       var grids=new HashSet<object>(ReferenceEqualityComparer.Instance);
       var names=new HashSet<string>(StringComparer.Ordinal);
       foreach(var r in rows)
           if(!tills.Add(r.Till)||!grids.Add(r.Projection)||
              r.Actual.Any(x=>!names.Add(x.Key)||!grids.Add(x.Value)))return false;
       return true;
    }

    sealed class Probe(string save,string mode,string? warm,Action<string> log):ITickSystem
    {
       long armed,buyer;
       Row[]? first;
       bool terminal;
       void Stop(string why){terminal=true;log("TZ06_M02_ABC_END pass=False reason="+why);}
       public void SlowWorld(World w)
       {
          if(terminal||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
             !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
             w.SystemOf<PopulationSystem>() is not {} p)return;
          var current=Scope.Select(x=>Read(w,p,x.Key,x.Seller)).OfType<Row>().ToArray();
          if(current.Length!=3||!Distinct(current,w.Player)){
             if(w.Tick>3500)Stop("exact-three-native-sources-unavailable");
             return;
          }
          if(first is null){
             var manifest=Canonical(current,w.Player.Money);
             log($"TZ06_M02_ABC_PRE mode={mode} snapshot={manifest}");
             if(mode=="m02_abc_cold"&&manifest!=warm){Stop("cold-native-snapshot-drift");return;}
             first=current;buyer=w.Player.Money;armed=w.Tick+1;
             foreach(var row in current)row.Shop.NextRestockTick=armed;
             log($"TZ06_M02_ABC_TIMERS armed={armed} timerOnly=True");
             return;
          }
          if(w.Tick<armed)return;
          if(w.Player.Money!=buyer){Stop("buyer-wallet-drift");return;}
          for(int i=0;i<2;i++){
              var old=first[i];var now=current[i];
              if(!ReferenceEquals(old.Till,now.Till)||!ReferenceEquals(old.Shop,now.Shop)||now.Hash!=old.Hash||
                 now.Cats!=old.Cats||now.Fills!=old.Fills||now.Due!=armed){
                 Stop($"protected-{i}-stock-purse-fills-due-drift");return;
              }
          }
          var c=current[2];var initial=first[2];
          if(!ReferenceEquals(c.Till,initial.Till)||!ReferenceEquals(c.Shop,initial.Shop)){Stop("control-seller-changed");return;}
          if(c.Fills==initial.Fills){
             if(w.Tick>armed+2300)Stop("unlicensed-control-never-refilled");
             return;
          }
          if(c.Fills!=initial.Fills+1||c.Due<=armed||c.Hash==initial.Hash){Stop("unlicensed-control-no-single-physical-refill");return;}
          terminal=true;
          log($"TZ06_M02_ABC_POST mode={mode} snapshot={Canonical(current,w.Player.Money)}");
          log($"TZ06_M02_ABC_END pass=True protectedTwo=True controlFills={initial.Fills}->{c.Fills} controlPhysicalChanged=True buyerUnchanged=True");
       }
       static Row? Read(World w,PopulationSystem p,string key,ulong stable)
       {
          var candidates=w.Squads.All.Where(x=>x.Shop?.Building==key).Take(2).ToArray();
          if(candidates is not [var native]||native.Shop is not {Fills:>0} shop||native.HomeBuilding?.Key!=key||
             w.LastingIds.Find(new(stable))!=native.Leader||native.Leader.IsNone||!w.Characters.IsAlive(native.Leader)||
             p.Data.FactionId(native.Faction)!=Owner||shop.Containers.Count is <1 or >1024)return null;
          var boxes=new Dictionary<string,Inventory>(StringComparer.Ordinal);
          var parts=new List<string>();
          foreach(var k in shop.Containers){
             if(w.Fixtures.Find(k) is not {Contents:{} inv}||!boxes.TryAdd(k,inv))return null;
             parts.Add("container:"+k);
             foreach(var i in inv.All())
                parts.Add(FormattableString.Invariant($"{k}:{i.Record}:{i.MaterialId}:{i.ColourId}:{i.Section}:{i.X}:{i.Y}:{i.Quantity}:{i.Quality:R}:{i.Charges:R}"));
          }
          string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",parts.Order(StringComparer.Ordinal)))));
          return new(key,stable,native,shop,shop.Stock,boxes,hash,native.Money,shop.Fills,shop.NextRestockTick);
       }
    }
}
