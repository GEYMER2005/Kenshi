using Meitou.Data.Fcs;
using LivingEconomyBridge.Qa.DryWarehouse;
if(!Observer.NativeMethodsVerified())throw new InvalidOperationException("Native 0.52 marker/contact/serialization signatures differ.");
if(!Observer.VerifyEntranceDispatch())throw new InvalidOperationException("Native World.RunTick did not dispatch entrance on an absent scene.");
if(args.Length!=1)throw new ArgumentException("Expected private output only.");
var path=Path.GetFullPath(args[0]);
if(!path.StartsWith(@"D:\Kenshi-LEB-Test\DryWarehouse052-Observer-",StringComparison.Ordinal)||
   Path.GetFileName(path)!="LEBDryWarehouseObserve052QA.mod"||File.Exists(path))throw new InvalidOperationException("Wrong private output.");
var fcs=new FcsFile{FileType=(FcsFileType)16,Author="LEB QA",Description="Passive empty warehouse admission",Version=1,NextId=18205590};
FcsWriter.WriteFile(fcs,path);
if(FcsReader.ReadFile(path).Records.Count!=0)throw new InvalidOperationException("Observer created FCS content.");
Console.WriteLine("PASS native World.RunTick earliest entrance, exact signatures and empty code-mod FCS roundtrip; no game launch.");
