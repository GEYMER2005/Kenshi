using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only native MTMD 0.36 envelope decoder, shared by legacy preflight and
/// product namespace census. Unknown section bytes are never interpreted.
internal static class MtmdInventory
{
    internal const int ContainerLimit=262144, SectionLimit=131072;
    internal sealed record Entry(string Name,int Offset,int Length);
    internal static IReadOnlyList<Entry> Read(byte[] data)
    {
        if(data.Length>ContainerLimit)throw new InvalidDataException("container too large");
        using var bytes=new MemoryStream(data,false);
        using var input=new BinaryReader(bytes,new UTF8Encoding(false,true),true);
        if(input.ReadUInt32()!=0x444D544D||input.ReadInt32()!=1)throw new InvalidDataException("unsupported native sidecar");
        int count=input.ReadInt32();
        if(count is <1 or >64)throw new InvalidDataException("section count");
        var names=new HashSet<string>(StringComparer.Ordinal);
        var rows=new List<Entry>(count);
        for(int i=0;i<count;i++){
            int length=input.Read7BitEncodedInt();
            if(length is <1 or >256||length>bytes.Length-bytes.Position)throw new InvalidDataException("section name");
            string key=new UTF8Encoding(false,true).GetString(input.ReadBytes(length));
            if(!names.Add(key))throw new InvalidDataException("duplicate section");
            int size=input.ReadInt32();
            if(size<0||size>SectionLimit||size>bytes.Length-bytes.Position)throw new InvalidDataException("section length");
            rows.Add(new(key,(int)bytes.Position,size));
            bytes.Position+=size;
        }
        if(bytes.Position!=bytes.Length)throw new InvalidDataException("trailing data");
        return rows.AsReadOnly();
    }
    internal static byte[]? Section(byte[] data,string section)
    {
        foreach(var row in Read(data))if(row.Name==section){
            if(row.Length==0)throw new InvalidDataException("empty section");
            return data.AsSpan(row.Offset,row.Length).ToArray();
        }
        return null;
    }
    // No product IModSaveData system is currently registered. Even structurally
    // valid entries are unsupported. Absence must not authorize enrollment.
    internal static string ProductStatus(byte[]? input)
    {
        if(input is null)return "absent-unproven";
        try{_ = Read(input);return "present-unknown-blocked";}
        catch(Exception e)when(e is InvalidDataException or IOException or ArgumentException or FormatException)
        {return "invalid-blocked";}
    }
}
