using System.Numerics;
using System.Text.Json;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using static LebQa.Warehouse.Identity;

namespace LebQa.Warehouse;
// Prospective native Commit seam: call only from the actual successful PUT
// branch after exact existing ledger checks, before releasing the held goal.
// This file has no engine subscription and cannot manufacture a warm cut.
internal static class WarmCommitWitness
{
    internal static string? AtCommittedPut(World w,Key k,string generation,string nonce,ItemInstance exactToken,
        bool committedNativeLedger,int sourceCount,int porterBagCount)
    {
        if(Environment.GetEnvironmentVariable("LEB052_WAREHOUSE_PRODUCT_SAVE")!="AUTHENTIC-CUSTODY-ONLY"||
           !committedNativeLedger||sourceCount!=0||porterBagCount!=0||
           w.Characters.Phase!=TablePhase.Commit||w.Start.SaveFolder is not null||
           !Guid.TryParseExact(generation,"N",out _)||!Guid.TryParseExact(nonce,"N",out _)||
           k.SavedPosition is not {X:56500,Y:0,Z:-93965}||
           k.SavedState!="18205514-LEBWarehousePorter052QA-INGAME-State")return null;
        var binding=Resolve(w,new Permit(k,generation,true),k.WorldLineage,generation).Bound;
        if(binding is null||binding.Grid.Items is not [var stored]||!ReferenceEquals(stored,exactToken))return null;
        var cut=NonemptyCold.Observe(binding,exactToken.Record,nonce,w.Tick);
        return cut is null?null:"WAREHOUSE_COLD052 WARM "+JsonSerializer.Serialize(cut,new JsonSerializerOptions{IncludeFields=true});
    }
}
