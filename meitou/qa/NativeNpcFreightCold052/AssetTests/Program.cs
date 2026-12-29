using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
const string lab=@"D:\Kenshi-LEB-Test";
AssemblyLoadContext.Default.Resolving+=(ctx,n)=>{var file=Path.Combine(lab,@"client\0.52.0",n.Name+".dll");return File.Exists(file)?ctx.LoadFromAssemblyPath(file):null;};
var game=Path.Combine(lab,@"NpcAnnex052-ReadOnly-Package-PacedApi11\game");
var dll=Path.Combine(game,@"mods\LEBNpcFreightCold052QA\NativeNpcFreightCold052.dll");
var m=AssemblyLoadContext.Default.LoadFromAssemblyPath(dll).GetType("LebNpcFreightCold052.AnnexCheck")!.GetMethod("Assets",BindingFlags.Static|BindingFlags.NonPublic)!;
Environment.SetEnvironmentVariable("KENSHI_PATH",game);
if(m.Invoke(null,[game]) is not true)throw new Exception("Staged exact package refused");
if(m.Invoke(null,[Path.GetDirectoryName(game)]) is not false)throw new Exception("Wrong staging root allowed");
Environment.SetEnvironmentVariable("KENSHI_PATH",null);
if(m.Invoke(null,[game]) is not false)throw new Exception("Unbound shell allowed");
Console.WriteLine("PASS exact combined package + wrong root and unbound shell refused");

var old=Path.Combine(lab,@"NpcAnnex052-ReadOnly-Package\game");
Environment.SetEnvironmentVariable("KENSHI_PATH",old);
if(m.Invoke(null,[old]) is not false)throw new Exception("Stale missing-API-11 combined package allowed");
var parse=m.DeclaringType!.GetMethod("Manifest",BindingFlags.Static|BindingFlags.NonPublic)!;
string json=File.ReadAllText(Path.Combine(game,@"mods\LEBNpcFreightCold052QA\meitou.json"));
bool Good(string input){
    using var stream=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(input));
    return parse.Invoke(null,[stream]) is true;
}
if(!Good(json)||Good(json.Replace(":11",":\"11\""))||Good(json.Replace("\"apiVersion\":11,",""))||
   Good(json.Replace("LebNpcFreightCold052.Probe","LebNpcFreightCold052.Wrong"))||Good("{"))
    throw new Exception("Manifest negative or positive control failed");
Console.WriteLine("PASS actual packaged managed API contract with legacy, numeric-string, absent and wrong-entry negatives");

