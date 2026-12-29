using Meitou.Data.Fcs;
using LivingEconomyBridge.Qa.DryWarehouse;
if(!Observer.NativeMethodsVerified())throw new InvalidOperationException("Native 0.52 marker/contact/serialization signatures differ.");
if(!Observer.VerifyEntranceDispatch())throw new InvalidOperationException("Native World.RunTick did not dispatch entrance on an absent scene.");
var absence=new Observer.NativeAbsenceWindow();
if(absence.Sample(10)||absence.Sample(12)||absence.First!=12)throw new InvalidOperationException("Absence gap reused a prior window.");
for(int t=13;t<42;t++)if(absence.Sample(t))throw new InvalidOperationException("Early registration window passed.");
if(!absence.Sample(42))throw new InvalidOperationException("Exact continuous absence window not recognized.");
if(!Observer.EmptyDiskCut(new(true,true,"state",null,0,0))||
   !Observer.EmptyDiskCut(new(true,true,"state","inventory",1,0))||
   Observer.EmptyDiskCut(new(true,true,"state","inventory",1,1))||
   Observer.EmptyDiskCut(new(true,true,"state",null,2,0)))throw new InvalidOperationException("Cold empty disk cut must distinguish absent state/ambiguous/nonempty grid.");
if(!Observer.BootstrapEmptyAllowed(new(true,true,"18205540-LEBDryWarehouse052QA-INGAME-State",null,0,0))||
   Observer.BootstrapEmptyAllowed(new(true,true,"18205540-LEBDryWarehouse052QA-INGAME-State","inventory",1,1))||
   Observer.BootstrapEmptyAllowed(new(true,true,"18205540-LEBDryWarehouse052QA-INGAME-State","inventory",1,0))||
   Observer.BootstrapEmptyAllowed(new(true,true,"foreign-state",null,0,0)))throw new InvalidOperationException("Explicit known-empty bootstrap scope refused.");
if(args.Length!=1)throw new ArgumentException("Expected private output only.");
var path=Path.GetFullPath(args[0]);
if(!path.StartsWith(@"D:\Kenshi-LEB-Test\DryWarehouse052-Observer-",StringComparison.Ordinal)||
   Path.GetFileName(path)!="LEBDryWarehouseObserve052QA.mod"||File.Exists(path))throw new InvalidOperationException("Wrong private output.");
var fcs=new FcsFile{FileType=(FcsFileType)16,Author="LEB QA",Description="Passive empty warehouse admission",Version=1,NextId=18205590};
FcsWriter.WriteFile(fcs,path);
if(FcsReader.ReadFile(path).Records.Count!=0)throw new InvalidOperationException("Observer created FCS content.");
Console.WriteLine("PASS native World.RunTick earliest entrance, exact signatures and empty code-mod FCS roundtrip; no game launch.");
