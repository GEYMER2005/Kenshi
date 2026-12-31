using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
static class Authority
{
    const string Latest="latest.json", Public="public.der", Private="TEST-PRIVATE.pkcs8", Lockname="authority.lock", Initialized="initialized";
    public static string DirectoryPath(string mod)=>Path.GetFullPath(mod)+".external-authority";
    static string Hash(byte[] bytes)=>EconomicJournal.Hash(bytes);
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
        }else throw new PlatformNotSupportedException();var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);WriteNew(P(dir,Private),key.ExportPkcs8PrivateKey());WriteNew(P(dir,Public),key.ExportSubjectPublicKeyInfo());WriteNew(P(dir,Lockname),[]);FlushDirectory(dir);FlushDirectory(Path.GetDirectoryName(dir)!);return key;}
    public static (byte[] Latest,byte[] Public) Read(string dir)
    {
        if(!OperatingSystem.IsLinux()&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        if(!File.Exists(P(dir,Initialized)))throw new InvalidDataException("missing initialized authority marker");var latest=File.ReadAllBytes(P(dir,Latest));if(File.Exists(P(dir,"mutation-held"))){var hold=JsonSerializer.Deserialize<Held>(File.ReadAllBytes(P(dir,"mutation-held")))??throw new InvalidDataException("hold");if(hold.Head==Hash(latest))throw new InvalidDataException("unresolved mutation hold");}return (latest,File.ReadAllBytes(P(dir,Public)));
    }
    sealed record Held(string Head,string Token);
    public static string? Claim(string dir,string head)
    {
        if(!OperatingSystem.IsLinux()&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        try{using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
            if(!File.Exists(P(dir,Initialized))||Hash(File.ReadAllBytes(P(dir,Latest)))!=head||File.Exists(P(dir,"mutation-held")))return null;
            var token=Guid.NewGuid().ToString("N");WriteNew(P(dir,"mutation-held"),JsonSerializer.SerializeToUtf8Bytes(new Held(head,token)));FlushDirectory(dir);return token;
        }catch(IOException){return null;}
    }
    public static ECDsa Signer(string dir){var k=ECDsa.Create();var b=File.ReadAllBytes(P(dir,Private));k.ImportPkcs8PrivateKey(b,out int n);if(n!=b.Length||!k.ExportSubjectPublicKeyInfo().SequenceEqual(File.ReadAllBytes(P(dir,Public))))throw new InvalidDataException("test key");return k;}
    public static bool Commit(string dir,string expected,string token,byte[] candidate,Func<byte[],byte[],(string Lineage,int Epoch,string Prev)> verify)
    {
        if(!OperatingSystem.IsLinux()&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        string latest=P(dir,Latest);byte[] old=File.ReadAllBytes(latest);if(Hash(old)!=expected)return false;
        var held=JsonSerializer.Deserialize<Held>(File.ReadAllBytes(P(dir,"mutation-held")));if(held==null||held.Head!=expected||held.Token!=token)return false;
        byte[] pub=File.ReadAllBytes(P(dir,Public));var previous=verify(old,pub);var next=verify(candidate,pub);if(next.Lineage!=previous.Lineage||next.Epoch!=previous.Epoch+1||next.Prev!=expected)return false;
        var temp=P(dir,"pending-"+Guid.NewGuid().ToString("N"));try{WriteNew(temp,candidate);ReplaceHead(temp,latest);FlushDirectory(dir);return true;}finally{if(File.Exists(temp))File.Delete(temp);}
        // Hold remains permanently as audit and prevents any second mutation grant. A future generalized workflow needs per-epoch durable holds.
    }
    public static bool Publish(string dir,string? expected,byte[] candidate,Func<byte[],byte[],(string Lineage,int Epoch,string Prev)> verify)
    {
        if(!OperatingSystem.IsLinux()&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        using var locked=new FileStream(P(dir,Lockname),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        byte[] pub=File.ReadAllBytes(P(dir,Public));string latest=P(dir,Latest);byte[]? old=File.Exists(latest)?File.ReadAllBytes(latest):null;
        if(File.Exists(P(dir,"mutation-held")))return false;if(expected==null?old!=null||File.Exists(P(dir,Initialized)):old==null||Hash(old)!=expected||!File.Exists(P(dir,Initialized)))return false;
        var next=verify(candidate,pub);if(old==null){if(next.Epoch!=1||next.Prev!="")return false;WriteNew(P(dir,Initialized),[]);FlushDirectory(dir);}
        else{var previous=verify(old,pub);if(next.Lineage!=previous.Lineage||next.Epoch!=previous.Epoch+1||next.Prev!=Hash(old))return false;}
        var temp=P(dir,"pending-"+Guid.NewGuid().ToString("N"));try{WriteNew(temp,candidate);ReplaceHead(temp,latest);FlushDirectory(dir);return true;}finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
