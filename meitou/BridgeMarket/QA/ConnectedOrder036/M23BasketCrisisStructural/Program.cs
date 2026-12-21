using System;
using System.Linq;
static class Program {
 static readonly Protocol P=new("capital",100,200,300,[new("flour","std","food",60),new("cloth","std","materials",40)]);
 static void Check(bool g,string n){if(!g)throw new Exception(n);Console.WriteLine("M23_STRUCTURAL "+n);}
 static string Csv(int disruptedFlour=160,int disruptedCloth=150,int recoveryFlour=101,int recoveryCloth=100)=>string.Join("\n",new[]{
  BasketCrisis.Header,"capital,100,normal,flour,std,food,60,100,available","capital,100,normal,cloth,std,materials,40,100,available",
  $"capital,200,disruption,flour,std,food,60,{disruptedFlour},available",$"capital,200,disruption,cloth,std,materials,40,{disruptedCloth},available",
  $"capital,300,recovery,flour,std,food,60,{recoveryFlour},available",$"capital,300,recovery,cloth,std,materials,40,{recoveryCloth},available"});
 static Result Run(string s)=>BasketCrisis.Read(s,P);
 static void Main(string[] args){
  if(args.Length==1){var csv=System.IO.File.ReadAllText(args[0]);Console.WriteLine(Run(csv));return;}
  var full=Csv();var broad=Run(full);
  Check(broad.Status=="BroadBasketShockThenRecovery"&&broad.DisruptionIndex==1.56m&&broad.RecoveryIndex==1.006m,"broad-fixed-quality-basket-and-recovery");
  Check(Run(Csv(300,100)).Status=="SingleItemPriceShockNotBroad","even-high-weight-and-price-one-item-not-broad");
  Check(Run(Csv(recoveryFlour:110)).Status=="BroadBasketShockNoRecovery","recovery-not-assumed");
  Check(Run(Csv(recoveryFlour:120,recoveryCloth:70)).Status=="BroadBasketShockNoRecovery","basket-cancellation-not-recovery");
  var shorted=Run(full.Replace("60,160,available","60,,unavailable"));
  Check(shorted.Status=="Unknown"&&shorted.DisruptionIndex is null&&shorted.Diagnostic=="single-item-shortage-observed-no-basket-index","single-shortage-index-unknown");
  Check(Run(full.Replace("40,150,available","40,,unknown")).Status=="Unknown","explicit-unknown");
  Check(Run(string.Join("\n",full.Split('\n').SkipLast(1))).Status=="Unknown","missing-row");
  Check(Run(full.Replace("capital,200","other-city,200")).Status=="Invalid","city-strict");
  Check(Run(full.Replace("200,disruption","201,disruption")).Status=="Invalid","exact-period");
  Check(Run(full.Replace("200,disruption","200,recovery")).Status=="Invalid","phase-strict");
  Check(Run(full.Replace(",cloth,std,",",cloth,fine,")).Status=="Invalid","quality-strict");
  Check(Run(full.Replace(",food,60,",",food,55,")).Status=="Invalid","weight-strict");
  Check(Run(full.Replace(",cloth,std,materials,",",unknown,std,materials,")).Status=="Invalid","basket-composition-strict");
  Check(Run(full+"\n"+full.Split('\n')[1]).Status=="Invalid","duplicate");
  Check(Run(full.Replace("60,160,available","60,160,unavailable")).Status=="Invalid","unavailable-with-false-price");
  Console.WriteLine("NO_NATIVE_GAMEPLAY_SALE_ATTACK_FOUNDING_OR_ECONOMY_WIDE_INFLATION_PROOF");
 }
}
