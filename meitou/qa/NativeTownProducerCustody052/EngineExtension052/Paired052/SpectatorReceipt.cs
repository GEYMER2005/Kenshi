using System.Numerics;
using System.Text.Json;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;

namespace LivingEconomyBridge.Qa.DryWorkshop;

// Independent read-only system. Emits measured native properties, no order,
// position, terrain, selection, inventory or time writes.
internal sealed class SpectatorReceipt(Action<string> log):ITickSystem,IWorldReady
{
    bool enabled;
    long next;
    CharacterId original=CharacterId.None;
    public void Ready(World w,bool fromSave)
    {enabled=!fromSave&&w.Start.SaveFolder is null;next=w.Tick;}
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    public void SlowWorld(World w)
    {
        if(!enabled||w.Tick<next||w.Characters.Phase!=TablePhase.SlowWorld)return;
        next=w.Tick+30;
        var chars=w.Characters;
        var players=Enumerable.Range(0,chars.HighWater).Where(i=>chars.Cold(i)?.IsPlayer==true).Take(2).ToArray();
        if(w.Settings.Server is not null||w.Start.SaveFolder is not null||w.Players.Seats.Count!=1||
           w.Players.Seats[0].Held is not null||players is not [int i]||
           chars.Cold(i) is not {} p||p.RecordId!="1533661-rebirth.mod"||chars.IdOf(i).IsNone||
           !Finite(chars.Next[i].Position))
        {log("DRY2_SPECTATOR052 INVALID "+JsonSerializer.Serialize(new{tick=w.Tick,reason="exact native scout or world lost"}));enabled=false;return;}
        var id=chars.IdOf(i);
        if(original.IsNone)original=id;
        if(original!=id)
        {log("DRY2_SPECTATOR052 INVALID "+JsonSerializer.Serialize(new{tick=w.Tick,reason="native player identity changed"}));enabled=false;return;}
        var pos=chars.Next[i].Position;
        var zone=WorldLayout.ZoneOf(pos.X,pos.Z);
        var walk=w.Walkability;
        bool outdoor=walk.InteriorNear(pos,1) is null;
        bool? zoneActive=w.ActiveZones?.Contains(zone),zoneLoaded=w.LoadedZones?.Contains(zone),
            zoneRequested=w.RequestedZones?.Contains(zone);
        bool meshPending=walk.AwaitsMesh(pos.X,pos.Z);
        bool navReady=zoneActive==true&&zoneLoaded==true&&zoneRequested==true&&!meshPending;
        bool floor=outdoor&&navReady&&walk.IsOnSurface(pos.X,pos.Z,pos.Y)&&
            walk.FloorNear(pos.X,pos.Z,pos.Y,4) is {} f&&Finite(f)&&Vector3.Distance(f,pos)<=4;
        bool idle=p.AmIdle&&(p.Running is null||(int)p.Running.Row==14)&&!p.Ordered&&!p.OrderWins;
        log("DRY2_SPECTATOR052 FRAME "+JsonSerializer.Serialize(new{
            tick=w.Tick,actor=id.ToString(),record=p.RecordId,zone=zone.ToString(),player=p.IsPlayer,
            soleSelected=w.Players.Seats[0].Selection.Distinct().ToArray() is [{ } selected]&&selected==id,
            alive=chars.IsAlive(id)&&p.Medical is {Dead:false,Incapacitated:false},
            inCombat=p.InCombat,awake=!CarrySystem.Asleep(chars,i)&&!p.Fleeing&&!p.IsImprisoned&&
                p.Carrying.IsNone&&p.CarriedBy.IsNone,
            outdoors=outdoor,nativeIdle=idle,nativeOrderCount=p.OrderQueue.Count,nativeMoveOrder=p.OrderMove,
            nativeFollowOrder=!p.FollowOrder.IsNone,nativePendingWorldCommands=w.Commands.Count,
            zoneActive,zoneLoaded,zoneRequested,meshPending,navReady,floorAttested=floor,position=new[]{pos.X,pos.Y,pos.Z},writes=false}));
    }
}
