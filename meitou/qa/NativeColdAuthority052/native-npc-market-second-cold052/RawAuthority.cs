#if LEB_NPC_WORK_COLD_QA
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

internal sealed record RawCertificate(ulong Actor,string Source,string Target,string Sku,int Slot,int Owner,long BeforeTick,long AfterTick,float PriorProgress,int CountBefore,int CountAfter);
internal sealed class RawAuthority(RawCertificate[] rows)
{
    readonly RawCertificate[] certs=rows.OrderBy(r=>r.Slot).ToArray();
    int next;RawCertificate? reserved;World? world;bool picked;
    internal bool Armed{get;private set;}
    internal int Spent=>next;
    internal bool Done=>next==certs.Length;
    internal bool Validate(World w,ProductionSystem prod)
    {
        if(w.Tick>480||world!=null||certs.Any(c=>c is null)||certs.Length is <1 or >16||certs.Select(x=>x.Source).Distinct().Count()!=certs.Length||certs.Select(x=>x.Sku).Distinct().Count()!=certs.Length||certs.Select(x=>x.Actor).Distinct().Count()!=certs.Length||certs.Select(x=>x.Target).Distinct().Count()!=1||certs.Select(x=>x.Slot).Where((n,i)=>n!=i).Any())return false;
        foreach(var c in certs)
        {
            if(c.Actor==0||c.BeforeTick<0||c.AfterTick!=c.BeforeTick+1||!float.IsFinite(c.PriorProgress)||c.PriorProgress<=0||c.CountBefore!=0||c.CountAfter!=1||w.Machines.Find(c.Source) is not {} src||w.Machines.Find(c.Target) is not {} dst||src==dst||prod.TownGoods(c.Source) is not {} sg||prod.TownGoods(c.Target) is not {} tg||sg.Owner!=c.Owner||tg.Owner!=c.Owner||src.Output is not {Count:1} o||o.Recipe.Item!=c.Sku||src.Inputs.Length!=0||src.Data.IsAutomatic||dst.Data.IsAutomatic||!src.Data.IsProducer||!dst.Data.IsProducer||dst.Output is not {Count:0,Progress:0}||dst.Data.Inputs.Count!=certs.Length||dst.Inputs.Length!=certs.Length||dst.Inputs[c.Slot].Recipe.Item!=c.Sku||dst.Inputs[c.Slot].Recipe.Rate!=1||dst.FillOrder.Count(i=>ReferenceEquals(i,dst.Inputs[c.Slot]))!=1||dst.Inputs.Any(i=>i.Count!=0||i.Level!=0||i.Strays.Count!=0))return false;
            var id=w.LastingIds.Find(new(c.Actor));if(id.IsNone||!w.Characters.IsAlive(id)||w.Characters.Cold(id.Slot) is not {IsPlayer:false,NpcClass:FundamentalType.Civilian} p||p.Faction!=c.Owner||w.Squads.Find(p.SquadId) is not {} s||s.AssignedWork!=sg.Building||s.Leader!=id)return false;
        }
        // No other native eligible supply of either exact recipe SKU in this detached loaded owner scope.
        foreach(var c in certs)if(w.Machines.All.Count(m=>m.Output?.Recipe.Item==c.Sku&&prod.TownGoods(m.Site)?.Owner==c.Owner)!=1)return false;
        world=w;Armed=true;return true;
    }
    internal RawCertificate? Offer(World w,Machine m,ProductionSystem prod)
    {
        if(!Armed||!ReferenceEquals(world,w)||Done||reserved!=null)return null;var c=certs[next];
        if(m.Site!=c.Source||m.Output is not {Count:1} o||o.Recipe.Item!=c.Sku||w.Machines.Find(c.Target) is not {} target||target.Output is not {Count:0,Progress:0}||target.Inputs.Where((i,n)=>i.Level!=0||i.Count!=(n<next?1:0)||i.Strays.Count!=0).Any()||prod.TownGoods(c.Source)?.Owner!=c.Owner||prod.TownGoods(c.Target)?.Owner!=c.Owner)return null;
        return c;
    }
    internal bool Reserve(World w,Discovery.Candidate c,ProductionSystem prod)
    {
        if(w.Machines.Find(c.Source) is not {} source||Offer(w,source,prod) is not {} cert||cert.Target!=c.Destination||cert.Sku!=c.Sku||cert.Owner!=c.Owner||w.LastingIds.Find(new(cert.Actor))!=c.Producer)return false;
        reserved=cert;picked=false;Console.WriteLine($"COLD_NATIVE_RAW_CLAIM t={w.Tick} source={cert.Source} priorWarmTick={cert.AfterTick} slot={cert.Slot} actor={cert.Actor:x16}");return true;
    }
    internal bool Pickup(World w,Discovery.Candidate c)
        =>!picked&&Match(w,c);
    bool Match(World w,Discovery.Candidate c)=>ReferenceEquals(world,w)&&reserved is {} r&&r.Source==c.Source&&r.Target==c.Destination&&r.Sku==c.Sku&&r.Slot==next;
    internal bool MarkPicked(World w,Discovery.Candidate c){if(!Pickup(w,c))return false;picked=true;return true;}
    internal bool Complete(World w,Discovery.Candidate c)
    {
        if(!picked||!Match(w,c))return false;reserved=null;picked=false;next++;return true;
    }
}
#endif
