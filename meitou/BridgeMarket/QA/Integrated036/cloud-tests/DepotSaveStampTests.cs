using System;
using System.IO;
using LivingEconomyBridge.Market;
var root=args[0];
var slot=Path.Combine(root,"Bridge-QA-Stamps");var other=Path.Combine(root,"Bridge-QA-Other");
Directory.CreateDirectory(slot);Directory.CreateDirectory(other);
var f=Path.Combine(slot,"quick.save"); var irrelevant=Path.Combine(slot,"auxiliary.txt");
void Check(bool v,string n){if(!v)throw new Exception(n);Console.WriteLine("PASS "+n);}
Check(DepotSaveStamp.Read(slot) is null,"missing root save");
File.WriteAllBytes(f,[]);Check(DepotSaveStamp.Read(slot) is null,"empty root save");
File.WriteAllText(f,"AB");var first=DepotSaveStamp.Read(slot);
Check(first is not null && DepotSaveStamp.Read(slot)==first,"unchanged root");
File.WriteAllText(irrelevant,"sidecar noise");Check(DepotSaveStamp.Read(slot)==first,"unrelated sidecar not root save");
File.WriteAllText(Path.Combine(other,"quick.save"),"a different slot");Check(DepotSaveStamp.Read(slot)==first,"different slot not monitored");
File.WriteAllText(f,"ABCD");var second=DepotSaveStamp.Read(slot);Check(second!=first,"length-changing write");
File.WriteAllText(f,"WXYZ");File.SetLastWriteTimeUtc(f,second!.Value.WrittenUtc.AddMinutes(2));var third=DepotSaveStamp.Read(slot);
Check(third!=second && third?.Bytes==second?.Bytes,"same length but newer native write");
File.Delete(f);Check(DepotSaveStamp.Read(slot) is null,"deleted root save fails closed");
