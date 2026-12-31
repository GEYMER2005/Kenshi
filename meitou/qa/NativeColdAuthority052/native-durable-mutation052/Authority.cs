using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
static class Authority
{
    const string Latest="latest.json", Public="public.der", Private="TEST-PRIVATE.pkcs8", Lockname="authority.lock", Initialized="initialized", Format="authority-format-v2";
    public static string DirectoryPath(string mod)=>Path.GetFullPath(mod)+".external-authority";
    internal static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static string P(string dir,string name)=>Path.Combine(dir,name);
    static FileStream OpenWrite(string path)
    {
        if(OperatingSystem.IsLinux())return new(path,new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None,Options=FileOptions.WriteThrough,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite});
        if(OperatingSystem.IsWindows())return new(path,new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None,Options=FileOptions.WriteThrough});
        throw new PlatformNotSupportedException();
    }
    static void WriteNew(string path,byte[] bytes){using var s=OpenWrite(path);s.Write(bytes);s.Flush(true);}
    [DllImport("libc",SetLastError=true)]static extern int open(string pathname,int flags);
    [DllImport("libc",SetLastError=true)]static extern int fsync(int fd);
    [DllImport("libc",SetLastError=true)]static extern int close(int fd);
    static void FlushDirectory(string dir)
    {
        if(OperatingSystem.IsLinux()){int fd=open(dir,0x10000);if(fd<0)throw new IOException("directory open");try{if(fsync(fd)!=0)throw new IOException("directory fsync");}finally{close(fd);}return;}
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        // Windows process-exit canary only. File write-through and same-volume write-through rename below.
        // No portable directory fsync here; do not claim controller/power-loss durability.
        if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("authority directory");
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="MoveFileExW")]
    [return:MarshalAs(UnmanagedType.Bool)]static extern bool MoveFileEx(string from,string to,uint flags);
    static void ReplaceHead(string from,string to)
    {
        if(OperatingSystem.IsLinux()){File.Move(from,to,true);return;}
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        if(!StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(from),Path.GetDirectoryName(to)))throw new IOException("not same directory");
        // REPLACE_EXISTING | WRITE_THROUGH; do not silently allow copy/delete across volumes.
        if(!MoveFileEx(from,to,0x1|0x8))throw new IOException("head rename",new Win32Exception(Marshal.GetLastWin32Error()));
    }
    public static ECDsa Initialize(string dir){if(Directory.Exists(dir))throw new IOException("authority must be fresh");
        if(OperatingSystem.IsLinux())Directory.CreateDirectory(dir,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        else if(OperatingSystem.IsWindows()){
            var drive=new DriveInfo(Path.GetPathRoot(dir)!);
            if(!drive.IsReady||drive.DriveType!=DriveType.Fixed||drive.DriveFormat!="NTFS")throw new IOException("local NTFS required");
            var user=WindowsIdentity.GetCurrent().User??throw new IOException("missing owner");
            var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);
            acl.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            new DirectoryInfo(dir).Create(acl);
        }else throw new PlatformNotSupportedException();var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);WriteNew(P(dir,Private),key.ExportPkcs8PrivateKey());WriteNew(P(dir,Public),key.ExportSubjectPublicKeyInfo());WriteNew(P(dir,Lockname),[]);WriteNew(P(dir,Format),"LEB-QA-HEAD-V2"u8.ToArray());FlushDirectory(dir);FlushDirectory(Path.GetDirectoryName(dir)!);return key;}
    // New format only. Never silently reinterpret a v1 hold from an existing authority.
    static void CheckFormat(string dir)
    {
        if(!OperatingSystem.IsLinux()&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        if(!File.ReadAllBytes(P(dir,Format)).AsSpan().SequenceEqual("LEB-QA-HEAD-V2"u8)||Path.Exists(P(dir,"mutation-held")))
            throw new InvalidDataException("legacy or unsupported authority");
    }
    static bool IsHash(string? value)=>value is {Length:64} && value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    static bool IsToken(string? value)=>Guid.TryParseExact(value,"N",out var token)&&token.ToString("N")==value;
    static string Named(string dir,string prefix,string hash)
    {
        if(!IsHash(hash))throw new InvalidDataException("invalid exact head hash");
        return P(dir,prefix+hash+".json");
    }
    internal static string HoldPath(string dir,string hash)=>Named(dir,"mutation-held-",hash);
    internal static string ResolutionPath(string dir,string hash)=>Named(dir,"mutation-resolved-",hash);
    internal static string HeadPath(string dir,string hash)=>Named(dir,"head-",hash);
    sealed record Held(string Head,string Token);
    // This immutable record is a commit *intent*, prepared before replacing the
    // latest pointer. Its presence does not claim that a crash interrupted commit
    // completed. A current held/intended head is still blocked until independent recovery.
    sealed record ResolutionIntent(string Head,string Token,string Successor);
    static byte[] LatestBytes(string dir)
    {
        if(!File.Exists(P(dir,Initialized)))throw new InvalidDataException("missing initialized authority marker");
        byte[] latest=File.ReadAllBytes(P(dir,Latest));
        if(!latest.AsSpan().SequenceEqual(File.ReadAllBytes(HeadPath(dir,Hash(latest)))))
            throw new InvalidDataException("latest head differs from immutable archive");
        return latest;
    }
    static bool Blocked(string dir,string head)=>Path.Exists(HoldPath(dir,head))||Path.Exists(ResolutionPath(dir,head));
    public static (byte[] Latest,byte[] Public) Read(string dir)
    {
        CheckFormat(dir);
        using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        byte[] latest=LatestBytes(dir);
        // Historical holds are audit only. An unresolved hold/resolution for the
        // actual current signed head denies every normal read/mutation.
        if(Blocked(dir,Hash(latest)))throw new InvalidDataException("unresolved mutation hold");
        return (latest,File.ReadAllBytes(P(dir,Public)));
    }
    public static string? Claim(string dir,string head)
    {
        if(!IsHash(head))return null;
        try{
            CheckFormat(dir);
            using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
            if(Hash(LatestBytes(dir))!=head||Blocked(dir,head))return null;
            var token=Guid.NewGuid().ToString("N");
            WriteNew(HoldPath(dir,head),JsonSerializer.SerializeToUtf8Bytes(new Held(head,token)));
            FlushDirectory(dir);
            return token;
        }catch(Exception e)when(e is IOException or InvalidDataException){return null;}
    }
    public static ECDsa Signer(string dir)
    {
        CheckFormat(dir);
        var k=ECDsa.Create();var b=File.ReadAllBytes(P(dir,Private));k.ImportPkcs8PrivateKey(b,out int n);
        if(n!=b.Length||!k.ExportSubjectPublicKeyInfo().SequenceEqual(File.ReadAllBytes(P(dir,Public)))){k.Dispose();throw new InvalidDataException("test key");}
        return k;
    }
    public static bool Commit(string dir,string expected,string token,byte[] candidate,Func<byte[],byte[],(string Lineage,int Epoch,string Prev)> verify)
    {
        if(!IsHash(expected)||!IsToken(token))return false;
        CheckFormat(dir);
        using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        byte[] old=LatestBytes(dir);
        if(Hash(old)!=expected||Path.Exists(ResolutionPath(dir,expected))||!File.Exists(HoldPath(dir,expected)))return false;
        var heldBytes=File.ReadAllBytes(HoldPath(dir,expected));
        var held=JsonSerializer.Deserialize<Held>(heldBytes);
        if(held==null||held.Head!=expected||held.Token!=token||!heldBytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(held)))return false;
        byte[] pub=File.ReadAllBytes(P(dir,Public));
        (string Lineage,int Epoch,string Prev) previous,next;
        try{previous=verify(old,pub);next=verify(candidate,pub);}
        catch(Exception e)when(e is InvalidDataException or CryptographicException or JsonException or FormatException or ArgumentException){return false;}
        if(string.IsNullOrWhiteSpace(previous.Lineage)||previous.Epoch<1||previous.Epoch==int.MaxValue||next.Lineage!=previous.Lineage||next.Epoch!=previous.Epoch+1||next.Prev!=expected)return false;
        string successor=Hash(candidate);
        if(successor==expected||Path.Exists(HeadPath(dir,successor)))return false;
        // Irreversible intent first. If interrupted after any write, a current
        // predecessor remains blocked. Never automatically delete/replace this audit.
        WriteNew(ResolutionPath(dir,expected),JsonSerializer.SerializeToUtf8Bytes(new ResolutionIntent(expected,token,successor)));
        FlushDirectory(dir);
        WriteNew(HeadPath(dir,successor),candidate);
        FlushDirectory(dir);
        var temp=P(dir,"pending-"+Guid.NewGuid().ToString("N"));
        try{WriteNew(temp,candidate);ReplaceHead(temp,P(dir,Latest));FlushDirectory(dir);return true;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static bool Publish(string dir,string? expected,byte[] candidate,Func<byte[],byte[],(string Lineage,int Epoch,string Prev)> verify)
    {
        // Bootstrap only. Every successor MUST consume a per-predecessor hold;
        // a generic direct CAS is no longer an alternate mutation doorway.
        if(expected!=null)return false;
        CheckFormat(dir);
        using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        if(Path.Exists(P(dir,Latest))||Path.Exists(P(dir,Initialized)))return false;
        byte[] pub=File.ReadAllBytes(P(dir,Public));
        var next=verify(candidate,pub);
        if(string.IsNullOrWhiteSpace(next.Lineage)||next.Epoch!=1||next.Prev!="")return false;
        // Initialization marker makes partial bootstrap fail closed.
        WriteNew(P(dir,Initialized),[]);
        FlushDirectory(dir);
        WriteNew(HeadPath(dir,Hash(candidate)),candidate);
        FlushDirectory(dir);
        var temp=P(dir,"pending-"+Guid.NewGuid().ToString("N"));
        try{WriteNew(temp,candidate);ReplaceHead(temp,P(dir,Latest));FlushDirectory(dir);return true;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}