using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;
/// Read-only proposal. Does not fund, deliver, create a plot, or enqueue native work.
internal static class NativeCivicBuildPlanner
{
    internal sealed record Need(string Record,long Quantity);
    internal sealed record Candidate(BuildSite ExactSite,IReadOnlyList<Need> Materials,float Distance);
    internal static Candidate? Pick(World w,IReadOnlyCollection<string> siteKeys,int town,string owner,
         Inventory nativeBuilderBag,Vector3 position,int faction)
    {
       if(w.Settings.Server is not null||w.Players.Seats.Count!=1||town<0||
          siteKeys.Count is <=0 or >128||siteKeys.Distinct(StringComparer.Ordinal).Count()!=siteKeys.Count||
          string.IsNullOrWhiteSpace(owner)||w.SystemOf<PopulationSystem>()?.Data is not {} p||
          p.FactionId(faction)!=owner||w.ActiveZones is not {} active)return null;
       var stock=nativeBuilderBag.Items.Concat(nativeBuilderBag.Backpack?.Contents?.Items??[])
          .Where(x=>x.Quantity>0&&x.Mark==StolenMark.None&&!x.IsLocked&&x.Lock is null&&x.Contents is null&&string.IsNullOrEmpty(x.Tags))
          .GroupBy(i=>i.Record,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Sum(i=>(long)i.Quantity),StringComparer.Ordinal);
       var matches=new List<Candidate>();
       foreach(var s in w.Buildings.All){
          if(!siteKeys.Contains(s.Id,StringComparer.Ordinal)||!s.TownBuilt||s.Complete||s.Destroyed||s.Owner!=faction||
             s.TownSiteIndex!=town||!active.Contains(s.Zone)||s.Materials.Length is <=0 or >256)continue;
          var bill=new Dictionary<string,long>(StringComparer.Ordinal);
          bool valid=true;
          foreach(var m in s.Materials){
             if(string.IsNullOrWhiteSpace(m.Item)||!float.IsFinite(m.Required)||!float.IsFinite(m.Delivered)||
                m.Required<=0||m.Delivered<0||m.Required>1_000_000){valid=false;break;}
             long remaining=(long)MathF.Ceiling(MathF.Max(0,m.Required-m.Delivered));
             if(remaining>0)bill[m.Item]=bill.GetValueOrDefault(m.Item)+remaining;
          }
          if(!valid||bill.Count==0||bill.Any(r=>stock.GetValueOrDefault(r.Key)<r.Value))continue;
          float d=Vector3.Distance(position,s.Position);
          if(!float.IsFinite(d)||d>1500)continue;
          matches.Add(new(s,bill.OrderBy(r=>r.Key,StringComparer.Ordinal).Select(r=>new Need(r.Key,r.Value)).ToArray(),d));
       }
       return matches.OrderBy(x=>x.Distance).ThenBy(x=>x.ExactSite.Id,StringComparer.Ordinal).FirstOrDefault();
    }
}
