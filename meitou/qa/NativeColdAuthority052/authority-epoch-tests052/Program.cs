using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

internal static class Program
{
    // Detached signed authority metadata only. No native game, payment, stock or actor rows.
    sealed record Head(string Scope,int Epoch,string Prev,string TestLabel);
    sealed record Signed(Head Head,string Signature);
    sealed record Held(string Head,string Token);
    static byte[] Json<T>(T value)=>JsonSerializer.SerializeToUtf8Bytes(value);
    static void Check(bool ok,string label){if(!ok)throw new InvalidOperationException(label);Console.WriteLine("PASS "+label);}
    static byte[] Sign(ECDsa signer,Head h)=>Json(new Signed(h,Convert.ToBase64String(signer.SignData(Json(h),HashAlgorithmName.SHA256))));
    static (string Lineage,int Epoch,string Prev) Verify(byte[] bytes,byte[] publicKey)
    {
        var signed=JsonSerializer.Deserialize<Signed>(bytes)??throw new InvalidDataException("signed");
        if(!bytes.AsSpan().SequenceEqual(Json(signed)))throw new InvalidDataException("canonical signed bytes");
        using var verifier=ECDsa.Create();verifier.ImportSubjectPublicKeyInfo(publicKey,out int count);
        if(count!=publicKey.Length||!verifier.VerifyData(Json(signed.Head),Convert.FromBase64String(signed.Signature),HashAlgorithmName.SHA256))throw new InvalidDataException("head signature");
        return(signed.Head.Scope,signed.Head.Epoch,signed.Head.Prev);
    }
    static string Hash(byte[] value)=>Authority.Hash(value);
    static string P(string d,string name)=>Path.Combine(d,name);
    static void WaitFor(string file) {var sw=Stopwatch.StartNew();while(!File.Exists(file)){if(sw.Elapsed.TotalSeconds>20)throw new TimeoutException("barrier "+Path.GetFileName(file));Thread.Sleep(10);}}
    static void WriteMarker(string file,string text="")
    {using var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);using var writer=new StreamWriter(stream);writer.Write(text);}
    static Process Child(params string[] args)
    {
        var executable=Environment.ProcessPath??throw new InvalidOperationException("process path");
        var psi=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        // Executed using the isolated local dotnet SDK from the PowerShell runner.
        if(Path.GetFileNameWithoutExtension(executable).Equals("dotnet",StringComparison.OrdinalIgnoreCase))psi.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach(var arg in args)psi.ArgumentList.Add(arg);
        return Process.Start(psi)??throw new InvalidOperationException("child launch");
    }
    static string Finish(Process p,int exit)
    {
        if(!p.WaitForExit(30000)){p.Kill();throw new TimeoutException("test child");}
        string stdout=p.StandardOutput.ReadToEnd(),stderr=p.StandardError.ReadToEnd();
        if(p.ExitCode!=exit||stderr.Length!=0)throw new InvalidOperationException($"child {p.Id} exit={p.ExitCode} expected={exit}: {stderr}");
        Console.Write(stdout);return stdout;
    }
    static bool Denied(Action operation)
    {try{operation();return false;}catch(Exception e)when(e is IOException or InvalidDataException){return true;}}
    // Each run creates a fresh marked synthetic directory. Child modes accept only
    // this canary and fixed barrier names, not an arbitrary preexisting save tree.
    const string Marker="detached-authority-test-v2";
    static void CheckLab(string root,bool fresh)
    {
        const string lab=@"D:\Kenshi-LEB-Test";
        if(!root.StartsWith(lab+"\\",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Windows fresh isolated D lab only");
        if(fresh&&Path.Exists(root))throw new IOException("test root must be fresh");
        string cursor=fresh?Path.GetDirectoryName(root)!:root;
        while(true){
            if(!Directory.Exists(cursor)||(File.GetAttributes(cursor)&FileAttributes.ReparsePoint)!=0)throw new IOException("nonplain lab path");
            if(cursor.Equals(lab,StringComparison.OrdinalIgnoreCase))break;
            cursor=Path.GetDirectoryName(cursor)??throw new IOException("lab ancestor");
        }
        if(!fresh&&((File.GetAttributes(P(root,Marker))&FileAttributes.ReparsePoint)!=0||File.ReadAllText(P(root,Marker))!=Marker||(File.GetAttributes(P(root,"authority"))&FileAttributes.ReparsePoint)!=0))throw new InvalidDataException("missing exact synthetic canary marker/authority");
    }
    static void Main(string[] args)
    {
        if(args.Length<2)throw new ArgumentException("mode and test-local path required");
        string mode=args[0],root=Path.GetFullPath(args[1]);
        CheckLab(root,mode=="run");
        switch(mode)
        {
            case "compete":
            {
                if(args.Length!=5||args[2] is not ("round-1" or "round-2" or "round-3")||args[3] is not ("A" or "B"))throw new ArgumentException("exact contender scope");
                string dir=P(root,"authority"),round=args[2],slot=args[3],head=args[4];
                string barriers=P(root,round);
                if((File.GetAttributes(barriers)&FileAttributes.ReparsePoint)!=0)throw new IOException("barrier reparse");
                WriteMarker(P(barriers,"ready-"+slot));
                WaitFor(P(barriers,"start"));
                var token=Authority.Claim(dir,head);
                WriteMarker(P(barriers,"claim-"+slot),token is null?"denied":"winner");
                if(token is null){Console.WriteLine("CHILD_DENIED "+slot+" pid="+Environment.ProcessId);return;}
                Console.WriteLine("CHILD_CLAIMED "+slot+" pid="+Environment.ProcessId);
                WaitFor(P(barriers,"commit"));
                byte[] candidate=File.ReadAllBytes(P(barriers,"candidate.json"));
                Check(Authority.Commit(dir,head,token,candidate,Verify),"child commit exact successor");
                Check(!Authority.Commit(dir,head,token,candidate,Verify),"child duplicate token rejected");
                return;
            }
            case "reader":
            {
                var current=Authority.Read(P(root,"authority"));
                var head=Verify(current.Latest,current.Public);
                Check(Hash(current.Latest)==args[2]&&head.Epoch==int.Parse(args[3]),"fresh reader exact signed epoch="+args[3]+" pid="+Environment.ProcessId);
                return;
            }
            case "crash":
            {
                var token=Authority.Claim(P(root,"authority"),args[2]);
                Check(token is not null,"crash child obtained exact current hold pid="+Environment.ProcessId);
                Console.Out.Flush();
                Environment.Exit(73);return;
            }
            case "run": Run(root);return;
            default: throw new ArgumentException("mode");
        }
    }

    static void Run(string root)
    {
        if(Directory.Exists(root))throw new IOException("test root must be fresh");
        Directory.CreateDirectory(root);WriteMarker(P(root,Marker),Marker);
        string dir=P(root,"authority");
        using var signer=Authority.Initialize(dir);
        var scope="detached-qa-"+Guid.NewGuid().ToString("N");
        byte[] current=Sign(signer,new Head(scope,1,"","administrative epoch only"));
        Check(Authority.Publish(dir,null,current,Verify),"signed epoch1 bootstrap");
        Check(!Authority.Publish(dir,null,current,Verify),"duplicate bootstrap denied");
        var previousHeads=new List<(string Hash,string Token,byte[] Bytes)>();
        var immutable=new Dictionary<string,string>(StringComparer.Ordinal);
        void Keep(string file)=>immutable.Add(file,Hash(File.ReadAllBytes(file)));
        Keep(Authority.HeadPath(dir,Hash(current)));
        for(int epoch=1;epoch<=3;epoch++)
        {
            string hash=Hash(current),round="round-"+epoch;
            string barriers=P(root,round);
                Directory.CreateDirectory(barriers);if((File.GetAttributes(barriers)&FileAttributes.ReparsePoint)!=0)throw new IOException("barrier reparse");
            byte[] candidate=Sign(signer,new Head(scope,epoch+1,hash,"administrative epoch only"));
            using(var unrelated=ECDsa.Create(ECCurve.NamedCurves.nistP256)){
                File.WriteAllBytes(P(barriers,"candidate.json"),candidate);
                Check(!Authority.Publish(dir,hash,candidate,Verify),"cannot bypass hold via direct successor publish");
                Check(!Authority.Commit(dir,hash,Guid.NewGuid().ToString("N"),candidate,Verify),"no hold no commit");
                // Ready barrier: both real processes are waiting on same exact predecessor when start is written.
                using var a=Child("compete",root,round,"A",hash);
                using var b=Child("compete",root,round,"B",hash);
                WaitFor(P(barriers,"ready-A"));WaitFor(P(barriers,"ready-B"));WriteMarker(P(barriers,"start"));
                WaitFor(P(barriers,"claim-A"));WaitFor(P(barriers,"claim-B"));
                string ReadClaim(string slot){for(int i=0;i<100;i++){try{return File.ReadAllText(P(barriers,"claim-"+slot));}catch(IOException){Thread.Sleep(10);}}throw new IOException("claim result");}
                var r1=ReadClaim("A");var r2=ReadClaim("B");
                Check(new[]{r1,r2}.Count(x=>x=="winner")==1&&new[]{r1,r2}.Count(x=>x=="denied")==1,$"epoch{epoch} real contenders {a.Id},{b.Id}: one hold");
                string hold=Authority.HoldPath(dir,hash),resolution=Authority.ResolutionPath(dir,hash);
                var token=(JsonSerializer.Deserialize<Held>(File.ReadAllBytes(hold))??throw new InvalidDataException("hold")).Token;
                Keep(hold);
                Check(Denied(()=>Authority.Read(dir))&&Authority.Claim(dir,hash) is null,"actual current unresolved hold blocks read and re-claim");
                Check(!Authority.Commit(dir,hash,Guid.NewGuid().ToString("N"),candidate,Verify),"wrong token denied");
                Check(!Authority.Commit(dir,hash,token,Sign(signer,new Head("foreign",epoch+1,hash,"bad")),Verify),"signed foreign lineage denied");
                Check(!Authority.Commit(dir,hash,token,Sign(signer,new Head(scope,epoch+2,hash,"bad")),Verify),"signed skipped epoch denied");
                Check(!Authority.Commit(dir,hash,token,Sign(signer,new Head(scope,epoch+1,new string('0',64),"bad")),Verify),"signed wrong predecessor denied");
                Check(!Authority.Commit(dir,hash,token,Sign(unrelated,new Head(scope,epoch+1,hash,"bad")),Verify),"incorrect signing key denied");
                foreach(var old in previousHeads){
                    Check(!Authority.Commit(dir,hash,old.Token,candidate,Verify)&&!Authority.Commit(dir,old.Hash,old.Token,candidate,Verify)&&Authority.Claim(dir,old.Hash) is null,"all stale head/token pairs rejected");
                }
                Check(!Path.Exists(resolution)&&Hash(File.ReadAllBytes(hold))==immutable[hold]&&Hash(File.ReadAllBytes(P(dir,"latest.json")))==hash,"negative attempts do not change hold/head or write intent");
                WriteMarker(P(barriers,"commit"));Finish(a,0);Finish(b,0);
                Keep(resolution);
                previousHeads.Add((hash,token,current));
                current=candidate;Keep(Authority.HeadPath(dir,Hash(current)));
                using var reader=Child("reader",root,Hash(current),(epoch+1).ToString());Finish(reader,0);
                Check(immutable.All(x=>Hash(File.ReadAllBytes(x.Key))==x.Value),"all historical audit objects immutable through successor");
            }
        }
        Check(Directory.GetFiles(dir,"mutation-held-*.json").Length==3&&Directory.GetFiles(dir,"mutation-resolved-*.json").Length==3&&Directory.GetFiles(dir,"head-*.json").Length==4,"three sequential grants/audits, four signed administrative heads");
        // Test a pointer-only rollback in a separate synthetic copy, without copying private signer.
        string rollback=P(root,"rollback-probe");Directory.CreateDirectory(rollback);
        foreach(string file in Directory.GetFiles(dir))
            if(!Path.GetFileName(file).Equals("TEST-PRIVATE.pkcs8",StringComparison.OrdinalIgnoreCase))File.Copy(file,P(rollback,Path.GetFileName(file)));
        var stale=previousHeads[0];
        File.WriteAllBytes(P(rollback,"latest.json"),stale.Bytes);
        Check(Denied(()=>Authority.Read(rollback))&&Authority.Claim(rollback,stale.Hash) is null&&!Authority.Commit(rollback,stale.Hash,stale.Token,current,Verify),"rolled-back pointer denied even with valid old signed head/token and independent resolution audit");
        File.Delete(Authority.HoldPath(rollback,stale.Hash));
        Check(Denied(()=>Authority.Read(rollback))&&Authority.Claim(rollback,stale.Hash) is null&&!Authority.Commit(rollback,stale.Hash,stale.Token,current,Verify),"missing old hold cannot bypass historical resolution intent");
        File.WriteAllBytes(P(rollback,"latest.json"),current);
        File.WriteAllText(Authority.HeadPath(rollback,Hash(current)),"damaged audit");
        Check(Denied(()=>Authority.Read(rollback))&&Authority.Claim(rollback,Hash(current)) is null,"current audit/head mismatch denied");
        File.Delete(P(rollback,"authority-format-v2"));
        Check(Denied(()=>Authority.Read(rollback))&&Authority.Claim(rollback,Hash(current)) is null,"missing v2 format marker denied");
        // Crash after claiming epoch4, with three historical successful grants.
        string currentHash=Hash(current);
        using(var crash=Child("crash",root,currentHash))Finish(crash,73);
        Keep(Authority.HoldPath(dir,currentHash));
        Check(Denied(()=>Authority.Read(dir))&&Authority.Claim(dir,currentHash) is null,"current epoch4 crash remains unresolved despite old completed history");
        var crashCandidate=Sign(signer,new Head(scope,5,currentHash,"administrative epoch only"));
        Check(!Authority.Publish(dir,currentHash,crashCandidate,Verify)&&Hash(File.ReadAllBytes(P(dir,"latest.json")))==currentHash&&!Path.Exists(Authority.ResolutionPath(dir,currentHash))&&!Path.Exists(Authority.HeadPath(dir,Hash(crashCandidate))),"crash cannot bypass with ordinary successor and does not publish epoch5");
        Check(immutable.All(x=>Hash(File.ReadAllBytes(x.Key))==x.Value),"crash leaves all preceding audit bytes and current hold unchanged");
        Console.WriteLine("AUTHORITY_EPOCH_TESTS_OK detached epochs=4 successors=3 real_contenders=6 crash_exit=73");
    }
}

