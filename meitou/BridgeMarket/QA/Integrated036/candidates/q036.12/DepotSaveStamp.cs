using System;
using System.IO;

namespace LivingEconomyBridge.Market;
// This fences ordinary writes to the native root save; the original save is never edited here.
internal readonly record struct DepotSaveStamp(long Bytes,DateTime WrittenUtc,DateTime CreatedUtc)
{
    internal static DepotSaveStamp? Read(string folder)
    {
        try
        {
            var f=new FileInfo(Path.Combine(folder,"quick.save"));
            return f.Exists&&f.Length>0?new(f.Length,f.LastWriteTimeUtc,f.CreationTimeUtc):null;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {return null;}
    }
}
