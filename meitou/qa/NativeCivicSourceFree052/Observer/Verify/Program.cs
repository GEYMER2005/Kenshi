using LivingEconomyBridge.Qa.CivicSourceFree;
using Meitou.Data.Fcs;
if(!Observer.NativeMethodsVerified()||!Observer.VerifyDispatch())throw new Exception("Exact native observer signature/scheduling canary failed");
if(args.Length!=1||File.Exists(args[0]))throw new Exception("New code-mod path only");
FcsWriter.WriteFile(new FcsFile{FileType=(FcsFileType)16,Author="LEB QA",Description="Read-only empty native mill census; no stock or jobs",Version=1,NextId=1},args[0]);
Console.WriteLine("PASS native signature and actual stock World.RunTick observer-only scheduling, no registry mutation");
