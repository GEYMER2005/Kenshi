using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

internal sealed record BasketLine(string Item,string Quality,string Category,int Weight);
internal sealed record Protocol(string City,long Baseline,long Disruption,long Recovery,BasketLine[] Basket,
    decimal Change=0.10m, decimal RecoveryBand=0.03m, int MinBroadWeight=50);
internal sealed record Result(string Status,decimal? DisruptionIndex=null,decimal? RecoveryIndex=null,string? Diagnostic=null);
internal static class BasketCrisis
{
 internal const string Header="city,period,phase,item,quality,category,weight,quoteMinor,availability";
 static bool Token(string s)=>s.Length is > 0 and <=128&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.' or ':');
 static bool Int(string s,out int v)=>int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out v)&&v.ToString(CultureInfo.InvariantCulture)==s;
 static bool Long(string s,out long v)=>long.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out v)&&v.ToString(CultureInfo.InvariantCulture)==s;
 internal static Result Read(string csv,Protocol plan)
 {
  if(plan.Basket.Length is < 2 or > 100||!Token(plan.City)||plan.Baseline<0||plan.Disruption<=plan.Baseline||plan.Recovery<=plan.Disruption||
     plan.Change is <=0 or >1||plan.RecoveryBand<0||plan.RecoveryBand>=plan.Change||plan.MinBroadWeight is <50 or >100||
     plan.Basket.Any(x=>!Token(x.Item)||!Token(x.Quality)||!Token(x.Category)||x.Weight<=0)||plan.Basket.Sum(x=>(long)x.Weight)!=100||
     plan.Basket.Select(x=>x.Item).Distinct(StringComparer.Ordinal).Count()!=plan.Basket.Length||
     plan.Basket.Select(x=>x.Category).Distinct(StringComparer.Ordinal).Count()<2)
    return new("Invalid",Diagnostic:"plan");
  var lines=csv.Replace("\r\n","\n").Split('\n');
  if(lines.Length>303||lines.FirstOrDefault()!=Header)return new("Invalid",Diagnostic:"header-or-limit");
  var defs=plan.Basket.ToDictionary(x=>x.Item,StringComparer.Ordinal);
  var seen=new Dictionary<(int Phase,string Item),(string Availability,long? Quote)>();
  for(int at=1;at<lines.Length;at++){
    if(at==lines.Length-1&&lines[at]=="")break;
    var x=lines[at].Split(',');
    if(x.Length!=9||x[0]!=plan.City||!Long(x[1],out var tick)||!defs.TryGetValue(x[3],out var def)||
      x[4]!=def.Quality||x[5]!=def.Category||!Int(x[6],out var weight)||weight!=def.Weight)
       return new("Invalid",Diagnostic:"row-scope-or-composition");
    int phase=x[2] switch{
      "normal" when tick==plan.Baseline=>0,"disruption" when tick==plan.Disruption=>1,"recovery" when tick==plan.Recovery=>2,_=>-1
    };
    if(phase<0)return new("Invalid",Diagnostic:"phase-or-period");
    long? quote=null;
    if(x[8]=="available"){
      if(!Long(x[7],out var amount)||amount is <=0 or >1_000_000_000)return new("Invalid",Diagnostic:"quote");
      quote=amount;
    }else if(x[8] is not ("unknown" or "unavailable")||x[7]!="")return new("Invalid",Diagnostic:"availability-with-fabricated-quote");
    if(!seen.TryAdd((phase,def.Item),(x[8],quote)))return new("Invalid",Diagnostic:"duplicate");
  }
  if(seen.Count!=plan.Basket.Length*3)return new("Unknown",Diagnostic:"missing-cell-no-imputation");
  bool onlySingleDisruptionUnavailable=seen.All(kv=>kv.Value.Quote.HasValue||kv.Key.Phase==1&&kv.Value.Availability=="unavailable")
    &&seen.Count(kv=>!kv.Value.Quote.HasValue)==1;
  if(seen.Values.Any(x=>!x.Quote.HasValue))return onlySingleDisruptionUnavailable
      ?new("Unknown",Diagnostic:"single-item-shortage-observed-no-basket-index")
      :new("Unknown",Diagnostic:"unavailable-or-unknown-no-imputation");
  decimal d=0,r=0;int risingWeight=0,risingItems=0;var categories=new HashSet<string>(StringComparer.Ordinal);
  foreach(var item in plan.Basket){
    decimal b=seen[(0,item.Item)].Quote!.Value, dr=seen[(1,item.Item)].Quote!.Value/b, rr=seen[(2,item.Item)].Quote!.Value/b;
    d+=dr*item.Weight/100m;r+=rr*item.Weight/100m;
    if(dr>=1+plan.Change){risingWeight+=item.Weight;risingItems++;categories.Add(item.Category);}
  }
  bool broad=d>=1+plan.Change&&risingWeight>=plan.MinBroadWeight&&risingItems>=2&&categories.Count>=2;
  bool recovery=Math.Abs(r-1)<=plan.RecoveryBand&&plan.Basket.All(x=>
    Math.Abs((decimal)seen[(2,x.Item)].Quote!.Value/seen[(0,x.Item)].Quote!.Value-1)<=plan.RecoveryBand);
  return new(broad?(recovery?"BroadBasketShockThenRecovery":"BroadBasketShockNoRecovery"):
    risingItems==1?"SingleItemPriceShockNotBroad":"NoBroadBasketShock",d,r,"quoted-basket-only-not-economy-wide-inflation");
 }
}
