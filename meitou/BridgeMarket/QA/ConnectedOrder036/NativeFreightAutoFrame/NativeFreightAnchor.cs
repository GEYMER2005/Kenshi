using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data.Save;
using Meitou.Simulation;
using Meitou.Simulation.Population;using Meitou.Simulation.Factions;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single route's actual native member coordinate frame. Captures it only from
/// the live Unloaded/Stored transition and does not synthesize member positions.
/// Not registered automatically and not inferred for legacy holds.
internal static class NativeFreightAnchor
{
    const string Key="leb-native-freight-coordinate-frame-v1";
    internal sealed record Route(string Owner,string NativeRouteTag,Guid Shipment,int Faction,ulong Carrier,string Sku,int Quantity,float GoalX,float GoalZ);
    internal sealed record Frame(int Version,Route Identity,float X,float Z,long DepartureTick);
    static readonly JsonSerializerOptions Json=new(){
        MaxDepth=4,RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    static readonly MethodInfo? ReadIdentity=typeof(LastingIds).GetMethod("ForSaved",BindingFlags.Instance|BindingFlags.NonPublic,
        null,[typeof(SaveCharacter)],null);
    static bool KeyText(string? s)=>s is {Length:>0 and <=200}&&s.Trim()==s&&!s.Any(char.IsControl);
    static bool Scope(World w,Platoon p,Route r)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&
        r.Shipment!=Guid.Empty&&r.Carrier!=0&&r.Quantity is >0 and <=4096&&
        r.Faction>=0&&p.Faction==r.Faction&&p.HoldOwner==r.Owner&&p.State==PlatoonState.Unloaded&&!p.Pinned&&
        p.Campaign is null&&!p.Dead&&p.Held&&p.ModGoal is {} goal&&Finite(new(r.GoalX,r.GoalZ))&&Vector2.DistanceSquared(goal,new(r.GoalX,r.GoalZ))<=1&&KeyText(r.Owner)&&KeyText(r.NativeRouteTag)&&KeyText(r.Sku)&&
        p.ModTags.TryGetValue(r.Owner,out var id)&&id==r.NativeRouteTag;
    static bool Finite(Vector2 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&MathF.Abs(p.X)<250_000&&MathF.Abs(p.Y)<250_000;
    static Frame? Decode(string raw,Route expected)
    {
       if(raw.Length is <=0 or >4096)return null;
       try{
          using var d=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
          static bool Unique(JsonElement e)=>e.ValueKind!=JsonValueKind.Object||
             e.EnumerateObject().GroupBy(p=>p.Name,StringComparer.Ordinal).All(g=>g.Count()==1&&Unique(g.First().Value));
          if(!Unique(d.RootElement)||d.RootElement.Deserialize<Frame>(Json) is not {Version:1} f||
              f.Identity!=expected||f.DepartureTick<0||!Finite(new(f.X,f.Z)))return null;
          return f;
       }catch(JsonException){return null;}
    }
    internal static Frame? ObserveUnloaded(World w,in PlatoonNotice notice,Route authorized)
    {
       var platoon=notice.Platoon;
       if(notice.Kind!=PlatoonEvent.Unloaded||notice.Tick!=w.Tick||!Scope(w,platoon,authorized)||platoon.ModTags.ContainsKey(Key))return null;
       if(platoon.Stored is {} native&&native.StoredTick==w.Tick&&Finite(native.Anchor)){
          var carriers=native.Members.Where(c=>c.Cold.LastingId.Value==authorized.Carrier).Take(2).ToArray();
          if(carriers is not [{Leader:true,Cold:{Inventory:{} inventory,IsPlayer:false,DiedTick:<0}} member]||
             Vector2.DistanceSquared(new(member.Position.X,member.Position.Z),native.Anchor)>4||
             inventory.All().Where(x=>x.Record==authorized.Sku).Sum(x=>(long)x.Quantity)!=authorized.Quantity)return null;
          return new(1,authorized,native.Anchor.X,native.Anchor.Y,native.StoredTick);
       }
       if(platoon.Stored is not null||platoon.Saved is not {} saved||saved.StoredTick!=w.Tick||!Finite(saved.Anchor))return null;
       var joined=saved.Members.Where(c=>c.Cold?.LastingId.Value==authorized.Carrier).Take(2).ToArray();
       if(joined is not [{Gone:false,Dead:false,Leader:true,Position:{} where,Cold:{Inventory:{} grid,IsPlayer:false,DiedTick:<0}}]||
          Vector2.DistanceSquared(new(where.X,where.Z),saved.Anchor)>100*100||
          grid.All().Where(x=>x.Record==authorized.Sku).Sum(x=>(long)x.Quantity)!=authorized.Quantity)return null;
       return new(1,authorized,saved.Anchor.X,saved.Anchor.Y,saved.StoredTick);

    }
    internal static bool CommitObserved(World w,Platoon platoon,Frame observed)
    {
       if(w.Characters.Phase!=TablePhase.SlowWorld||!Scope(w,platoon,observed.Identity)||observed.Version!=1||
          (platoon.Stored?.StoredTick??platoon.Saved?.StoredTick)!=observed.DepartureTick||
          w.Tick-observed.DepartureTick is <0 or >4||(platoon.Stored?.Anchor??platoon.Saved?.Anchor)!=new Vector2(observed.X,observed.Z)||
          platoon.ModTags.ContainsKey(Key))return false;
       platoon.ModTags[Key]=JsonSerializer.Serialize(observed,Json);
       return true;
    }

    internal static bool RebindBeforeActivation(World w,Platoon platoon,Route authorized)
    {
       if(w.Characters.Phase!=TablePhase.SlowWorld||!Scope(w,platoon,authorized)||ReadIdentity?.ReturnType!=typeof(LastingId)||
          platoon.Saved is not {} saved||!platoon.ModTags.TryGetValue(Key,out var raw)||Decode(raw,authorized) is not {} verified)return false;
       var origin=new Vector2(verified.X,verified.Z);
       var members=saved.Members.Where(z=>!z.Gone&&!z.Dead).Take(257).ToArray();
       if(members.Length is <=0 or >256)return false;
       if(members.Any(z=>!Finite(new(z.Source.Position.X,z.Source.Position.Z))||
                         Vector2.DistanceSquared(new(z.Source.Position.X,z.Source.Position.Z),origin)>1500*1500))return false;
       var holders=members.Where(z=>ReadIdentity.Invoke(w.LastingIds,[z.Source]) is LastingId id&&id.Value==authorized.Carrier)
         .Take(2).ToArray();
       if(holders is not [var holder]||holder.Source.Inventory is not {} state||holder.Source.Platoon.File is not {} file||
          SaveInventory.Read(file,state).Where(x=>x.BaseId==authorized.Sku).Sum(x=>(long)x.Quantity)!=authorized.Quantity)return false;
       // The engine still owns activation, navigation, inventory creation from the exact save and delivery.
       if(saved.Anchor!=origin)saved.Anchor=origin;
       return true;
    }
}
