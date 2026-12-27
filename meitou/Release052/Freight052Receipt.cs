using System;
using System.IO;
using System.Text;

namespace LivingEconomyBridge.Meitou;

internal enum FreightPhase : byte { New, EnRoute, Done, Frozen }

// Evidence of already-performed physical transfers, not authority to generate goods.
internal sealed class Freight052Receipt(int total)
{
    internal FreightPhase Phase { get; private set; }
    internal int Delivered { get; private set; }
    internal int Remaining => total - Delivered;
    internal long Baseline { get; private set; } = -1;
    internal void Dispatch()
    { if (Phase == FreightPhase.New) Phase = FreightPhase.EnRoute; }
    internal void Freeze() => Phase = FreightPhase.Frozen;

    internal bool Balances(long carrier, long stock) =>
        Phase == FreightPhase.EnRoute && carrier == Remaining && stock >= 0 &&
        (Delivered == 0 || (Baseline >= 0 && Baseline <= long.MaxValue - Delivered && stock == Baseline + Delivered));

    internal bool Commit(long carrier, long stock, int moved, long afterCarrier, long afterStock)
    {
        if (!Balances(carrier,stock) || moved <= 0 || moved > Remaining ||
            afterCarrier != carrier - moved || stock > long.MaxValue - moved || afterStock != stock + moved)
            return false;
        if (Delivered == 0) Baseline = stock;
        Delivered += moved;
        if (Delivered == total) Phase = FreightPhase.Done;
        return true;
    }

    private const byte Schema = 1;
    internal void Write(Stream stream, byte[] identity)
    {
        using var writer = new BinaryWriter(stream,Encoding.UTF8,leaveOpen:true);
        writer.Write(Schema);
        writer.Write(identity);
        writer.Write((byte)Phase);
        writer.Write(Delivered);
        writer.Write(Baseline);
    }

    internal void Read(Stream stream, byte[] identity)
    {
        try
        {
            using var reader = new BinaryReader(stream,Encoding.UTF8,leaveOpen:true);
            if (reader.ReadByte() != Schema || !reader.ReadBytes(identity.Length).AsSpan().SequenceEqual(identity))
            { Freeze(); return; }
            var phase = (FreightPhase)reader.ReadByte();
            int delivered = reader.ReadInt32();
            long baseline = reader.ReadInt64();
            if (reader.BaseStream.ReadByte() != -1 || delivered < 0 || delivered > total ||
                (delivered == 0 ? baseline != -1 : baseline < 0 || baseline > long.MaxValue - delivered) ||
                phase is not (FreightPhase.New or FreightPhase.EnRoute or FreightPhase.Done or FreightPhase.Frozen) ||
                (phase == FreightPhase.New && delivered != 0) ||
                (phase == FreightPhase.EnRoute && delivered >= total) ||
                (phase == FreightPhase.Done && delivered != total))
            { Freeze(); return; }
            Phase = phase;
            Delivered = delivered;
            Baseline = baseline;
        }
        catch (IOException) { Freeze(); }
    }
}
