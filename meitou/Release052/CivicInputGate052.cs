using System;
using System.Collections.Generic;

namespace LivingEconomyBridge.Meitou;

// For the narrow staffed non-farm, non-craft processor adapter. This is
// the decision to offer one shift, never a recipe engine or inventory write.
internal static class CivicInputGate052
{
    internal readonly record struct Input(double PerBatch,double PhysicalUnits,double NativeLevel);

    internal static bool Ready(IEnumerable<Input> inputs)
    {
        bool consumes=false;
        foreach(var row in inputs)
        {
            if(!double.IsFinite(row.PerBatch)||!double.IsFinite(row.PhysicalUnits)||!double.IsFinite(row.NativeLevel)||
               row.PerBatch<0||row.PhysicalUnits<0||row.NativeLevel<0)return false;
            if(row.PerBatch==0)continue;
            consumes=true;
            var nativeAvailable=row.PhysicalUnits+row.NativeLevel;
            if(!double.IsFinite(nativeAvailable)||nativeAvailable<row.PerBatch)return false;
        }
        return consumes;
    }
}
