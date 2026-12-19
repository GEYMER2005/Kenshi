using System;
using System.IO;
namespace LivingEconomyBridge.Meitou;

internal sealed class OfflinePurchaseAuthorization
{
    readonly int target, threshold, maxBatch;
    readonly long ttl;
    long observation = -1;
    int ceiling;
    public OfflinePurchaseAuthorization(int target, int reorderAt, int maxBatch, long maxAgeTicks)
    {
        if (target <= 0 || reorderAt < 0 || reorderAt >= target || maxBatch <= 0 || maxAgeTicks <= 0)
            throw new ArgumentOutOfRangeException();
        this.target = target; threshold = reorderAt; this.maxBatch = maxBatch; ttl = maxAgeTicks;
    }

    // Only call for fresh evidence from the exact complete, owner-verified warehouse.
    public void Observe(long tick, int coveredUnits, int inboundUnits)
    {
        if(tick <= observation || tick < 0) return;
        observation = tick;
        long coverage = (long)coveredUnits + inboundUnits;
        ceiling = coveredUnits < 0 || inboundUnits < 0 || coverage > threshold
            ? 0 : (int)Math.Min(target - coverage, maxBatch);
    }

    public int Quote(long tick, long carrierUnits)
    {
        if(observation < 0 || tick < observation || carrierUnits < 0 || tick - observation > ttl) return 0;
        return carrierUnits >= ceiling ? 0 : ceiling - (int)carrierUnits;
    }

    // Commit once, in the same native tick as a verified successful physical purchase.
    public bool TryConsume(long tick, long carrierUnitsBeforeCheckout, int paidUnits)
    {
        if(paidUnits <= 0 || paidUnits > Quote(tick,carrierUnitsBeforeCheckout)) return false;
        ceiling = 0;
        return true;
    }

    public void Invalidate(long tick)
    {
        ceiling = 0;
        observation = Math.Max(tick,observation);
    }

    // Checkpoint watermark only. Never persist an active purchase token across a cold epoch.
    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream,System.Text.Encoding.UTF8,leaveOpen:true);
        w.Write(0x4F504131); w.Write(observation);
    }

    public bool Read(Stream stream)
    {
        ceiling = 0;
        observation = -1;
        try
        {
            using var r = new BinaryReader(stream,System.Text.Encoding.UTF8,leaveOpen:true);
            if(r.ReadInt32()!=0x4F504131) return false;
            long observed = r.ReadInt64();
            if(observed < -1 || stream.ReadByte()!=-1) return false;
            observation=observed;
            return true;
        }
        catch(IOException){ return false; }
    }
}
