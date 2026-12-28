using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LivingEconomyBridge.ConnectedOrder;
using LivingEconomyBridge.Meitou;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LebQa.NativeActorRelay052;

// Narrow read-only qualification. InventoryTransfer is exercised on detached,
// independently checked grids, never either actual actor's Inventory.
public sealed class RelayPreview : IMod
{
    const string Mode="LEB052-ACTOR-RELAY-PREVIEW";
    const string Folder="LEBActorRelay052";
    const string Slot="Bridge-QA-ActorRelay052";
    static readonly StringComparison PathCmp=StringComparison.OrdinalIgnoreCase;
    public sealed record Fixture(string PreparedSaveSha256,string TownInstance,string OwnerFaction,string Record,
        ulong Carrier,ulong ExistingReceiver,int NativeCarrierGroup,string ReceiverTemplate,int Units,bool ExplicitTemporaryQaCustody);

    static bool Key(string? x)=>x is {Length:>0 and <=200} && x.Trim()==x && !x.Any(char.IsControl);
    static string Canonical(string path)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    static bool Dir(string path)=>Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
    static bool FileHere(string path)=>File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_ACTOR_RELAY_MODE")!=Mode||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||
           !Path.IsPathFullyQualified(rawProfile)||!Path.IsPathFullyQualified(rawGame))return;
        try
        {
            string profile=Canonical(rawProfile),game=Canonical(rawGame);
            string? root=Path.GetDirectoryName(profile);
            if(root is null||!Regex.IsMatch(Path.GetFileName(root),@"^Kenshi-ActorRelay052-Run-[0-9]{8}-[0-9]{9}$")||
               !string.Equals(Path.GetDirectoryName(root),Canonical(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),PathCmp)||
               !string.Equals(profile,Path.Combine(root,"profile"),PathCmp)||
               !string.Equals(game,Path.Combine(root,"game"),PathCmp)||
               !string.Equals(Canonical(ctx.Folder),Path.Combine(game,"mods",Folder),PathCmp))return;
            string saveRoot=Path.Combine(profile,"save"),slot=Path.Combine(saveRoot,Slot);
            string quick=Path.Combine(slot,"quick.save"),input=Path.Combine(profile,"actor-relay-052.json");
            if(!new[]{root,profile,game,Path.Combine(game,"mods"),ctx.Folder,saveRoot,slot}.All(Dir)||
               !FileHere(quick)||!FileHere(input)||new FileInfo(input).Length is <=0 or >4096)return;
            using var json=JsonDocument.Parse(File.ReadAllBytes(input),new JsonDocumentOptions {MaxDepth=3});
            if(json.RootElement.ValueKind!=JsonValueKind.Object||
               json.RootElement.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(g=>g.Count()!=1))return;
            var options=new JsonSerializerOptions{RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
            if(json.RootElement.Deserialize<Fixture>(options) is not {ExplicitTemporaryQaCustody:true} f||
               f.PreparedSaveSha256 is not {Length:64}||!f.PreparedSaveSha256.All(Uri.IsHexDigit)||
               f.Carrier==0||f.ExistingReceiver==0||f.Carrier==f.ExistingReceiver||f.NativeCarrierGroup<0||
               !Key(f.TownInstance)||!Key(f.OwnerFaction)||!Key(f.Record)||!Key(f.ReceiverTemplate)||f.Units is <1 or >2)return;
            using(var fs=File.OpenRead(quick))
                if(!string.Equals(Convert.ToHexString(SHA256.HashData(fs)),f.PreparedSaveSha256,PathCmp))return;
            ctx.AddSystem("leb-native-actor-relay-preview-052",_=>new Check(ctx.Log,slot,f),SystemAnchor.End);
        }
        catch(Exception e)when(e is IOException or ArgumentException or JsonException or UnauthorizedAccessException)
        {ctx.LogError("RELAY052_PREVIEW exact scope refused: "+e.GetType().Name);}
    }

    sealed class Check(Action<string> log,string exactSlot,Fixture f): ITickSystem,IWorldReady
    {
        bool enabled,done;
        long next;
        int samples;
        string? last;
        public void Ready(World w,bool fromSave)
        {
            enabled=fromSave&&string.Equals(w.Start.SaveFolder,exactSlot,PathCmp);
            if(enabled)Say("ARMED exact cold slot; no movement or actor inventory writes");
        }

        public void SlowWorld(World w)
        {
            if(!enabled||done||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                w.PerPlayerVendorCats||w.Characters.Phase!=TablePhase.SlowWorld||w.ActiveZones is not {} zones||
                w.SystemOf<PopulationSystem>()?.Data is not {} p)return;
            next=w.Tick+60;
            if(++samples>200){done=true;Say("END no qualified physical contact in bounded observation");return;}
            var town=p.Sites.Where(x=>x.InstanceId==f.TownInstance).Take(2).ToArray();
            if(town is not [var site]||p.FactionId(p.FactionOfSite(site.Index))!=f.OwnerFaction)
            {done=true;Say("REFUSE exact town/faction not witnessed");return;}
            int faction=p.FactionOfSite(site.Index);
            if(!Actor(w,f.Carrier,faction,out var from,out int i,out var src)||
               !Actor(w,f.ExistingReceiver,faction,out var to,out int j,out var dst))
            {Say("WAIT both configured native living actors not qualified and simultaneously resolved");return;}
            if(w.Platoons.Find(f.NativeCarrierGroup) is not {State:PlatoonState.Loaded,ModSpawned:true} group||
               group.Faction!=faction||w.Squads.Find(group.SquadId) is not {Shop:null} freight||
               freight.Leader!=from||freight.PlatoonId!=group.Id||!freight.Members.Contains(from))
            {Say("WAIT same native test-prepared carrier platoon not yet loaded");return;}
            var matches=w.Squads.All.Where(x=>x.Members.Contains(to)).Take(2).ToArray();
            if(matches is not [var civic]||civic.Id==freight.Id||civic.Shop is not null||civic.Faction!=faction||
               civic.Town!=site.Index||civic.TemplateId!=f.ReceiverTemplate||civic.Ai?.Contract is not null||
               (civic.PlatoonId>=0&&w.Platoons.Find(civic.PlatoonId) is {ModSpawned:true}))
            {Say("REFUSE recipient is not the exact existing civic nonshop QA custodian");return;}
            var a=w.Characters.Next[i].Position;var b=w.Characters.Next[j].Position;
            if(!Finite(a)||!Finite(b))return;
            float distance=Vector3.Distance(a,b),dy=MathF.Abs(a.Y-b.Y);
            if(distance>18||dy>5||!zones.Contains(WorldLayout.ZoneOf(a.X,a.Z))||!zones.Contains(WorldLayout.ZoneOf(b.X,b.Z))||
               !string.Equals(w.Walkability.InteriorNear(a,8),w.Walkability.InteriorNear(b,8),StringComparison.Ordinal))
            {Say(FormattableString.Invariant($"WAIT contact range <=18, elevation <=5, same interior: any current distance={distance:F0},dy={dy:F0}"));return;}
            if(Grids(src).Any(x=>Grids(dst).Any(y=>ReferenceEquals(x,y))))
            {done=true;Say("REFUSE live grids alias");return;}

            long player=w.Player.Money,carrier=freight.Money,clerk=civic.Money;
            long actualSource=Count(src),actualReceiver=Count(dst);
            var held=Grids(src).SelectMany(x=>x.Items).Where(x=>x.Record==f.Record).ToArray();
            if(held.Length==0||actualSource!=f.Units||actualReceiver!=0||
               PlainGoodsIdentity.CopyExact(held[0]) is not {} variant||
               held.Any(x=>x.Section!="main"||x.Mark!=StolenMark.None||!PlainGoodsIdentity.CanCompare(x,variant)))
            {done=true;Say("REFUSE exact source variant/quantity, main-grid custody or empty recipient check");return;}

            var s=src.Copy();var t=dst.Copy();
            var nativeGrids=Grids(src).Concat(Grids(dst)).ToArray();
            var nativeItems=nativeGrids.SelectMany(x=>x.Items).ToHashSet(ReferenceEqualityComparer.Instance);
            if(Grids(s).Any(x=>Grids(t).Any(y=>ReferenceEquals(x,y)))||
                Grids(s).Concat(Grids(t)).Any(copy=>nativeGrids.Any(x=>ReferenceEquals(x,copy))||
                copy.Items.Any(nativeItems.Contains))||Count(s)!=actualSource||Count(t)!=actualReceiver)
            {done=true;Say("REFUSE engine inventory copy aliases live state or changes counts");return;}
            var tally=new Freight052Receipt(f.Units);tally.Dispatch();
            while(tally.Remaining>0)
            {
                var proposed=Grids(s).SelectMany(g=>g.Items.Select(item=>(Grid:g,Item:item)))
                    .FirstOrDefault(x=>x.Item.Record==f.Record&&PlainGoodsIdentity.CanCompare(x.Item,variant));
                long before=Count(s),destination=Count(t);
                if(proposed.Item is null||!tally.Balances(before,destination)||
                    !InventoryTransfer.TryMove(proposed.Grid,proposed.Item,t,1)||
                    !tally.Commit(before,destination,1,Count(s),Count(t))||
                    Grids(t).SelectMany(x=>x.Items).Any(x=>x.Record==f.Record&&!PlainGoodsIdentity.CanCompare(x,variant)))
                {done=true;Say("REFUSE detached native transfer or receipt capacity/variant check");return;}
            }
            if(tally.Phase!=FreightPhase.Done||w.Player.Money!=player||freight.Money!=carrier||civic.Money!=clerk||
                Count(src)!=actualSource||Count(dst)!=actualReceiver||
                Grids(src).SelectMany(g=>g.Items).Any(x=>x.Record==f.Record&&!PlainGoodsIdentity.CanCompare(x,variant)))
            {done=true;Say("REFUSE actual holdings or purses changed during observation");return;}
            done=true;
            log("RELAY052_PREVIEW_RESULT "+JsonSerializer.Serialize(new{tick=w.Tick,from=f.Carrier.ToString(),to=f.ExistingReceiver.ToString(),
                town=f.TownInstance,group=group.Id,sku=f.Record,distance,dy,sourceBefore=actualSource,sourceAfter=Count(src),
                receiverBefore=actualReceiver,receiverAfter=Count(dst),detachedSource=Count(s),detachedReceiver=Count(t),
                playerCats=player,carrierCats=carrier,receiverCats=clerk,actualTransfer=false,
                acceptance="temporary actor custody preview only; not building warehouse"}));
        }

        private bool Actor(World w,ulong stable,int faction,out CharacterId actor,out int index,out Inventory inventory)
        {
            index=-1;inventory=null!;actor=w.LastingIds.Find(new(stable));
            if(actor.IsNone||!w.Characters.TryResolveNext(actor,out index)||!w.Characters.IsAlive(actor)||
               w.Characters.Cold(index) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                   InSomething:HeldState.None,Medical:{Dead:false,Incapacitated:false},Inventory:{} bag} c||
               c.LastingId.Value!=stable||c.Faction!=faction||!c.Carrying.IsNone||!c.CarriedBy.IsNone||
               CarrySystem.Asleep(w.Characters,index))return false;
            inventory=bag;return true;
        }

        private long Count(Inventory inventory)=>Grids(inventory).SelectMany(x=>x.Items)
            .Where(x=>x.Record==f.Record).Sum(x=>(long)x.Quantity);
        private static IEnumerable<Inventory> Grids(Inventory root)
        {
            yield return root;
            if(root.Backpack?.Contents is {} worn&&!ReferenceEquals(worn,root))yield return worn;
        }
        private static bool Finite(Vector3 q)=>float.IsFinite(q.X)&&float.IsFinite(q.Y)&&float.IsFinite(q.Z);
        private void Say(string s){if(last!=s){last=s;log("RELAY052_PREVIEW "+s);}}
    }
}
