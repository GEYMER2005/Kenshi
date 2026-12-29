using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Qa.NativeUnitStub;

// An SDK-backed isolated test double for a *single* engine-owned commit point.
// It cannot be mounted as a mod: it accepts no World, actor, or game object.
internal sealed class UnitStub
{
    internal enum Leg { Take, Put }
    internal enum Reason { Committed, Unbound, Stale, WrongLeg, UnsafeVariant, EmptySource, NoCapacity, LotChanged }
    internal sealed record Binding(string Worker,string Town,string Owner,string Source,string Target,string Sku,int InputSlot);
    internal sealed record Request(Binding Key,Leg Leg,long Revision,long NativeContactFence,bool HasAuthority,bool FreeNonPlayer);
    internal sealed record View(long Revision,int Source,int Carrier,int Target,bool InTransit);
    internal sealed record Receipt(Reason Reason,View Before,View After);
    private sealed record Image(long Revision,Inventory Carrier,int Source,int Target,bool InTransit);
    private readonly object gate=new();
    private readonly Binding binding;
    private readonly RecipeInput input;
    private readonly ItemInstance canonical;
    private Image image;

    internal UnitStub(Binding binding,Inventory controlledScratch,ItemInstance canonical,RecipeInput input,int source,int target)
    {
        if(binding.Source==binding.Target||binding.Sku!=input.Item||binding.Sku!=canonical.Record||binding.InputSlot<0||
           source<0||target<0||target>input.Capacity||string.IsNullOrWhiteSpace(binding.Worker)||string.IsNullOrWhiteSpace(binding.Owner))
            throw new ArgumentException("Invalid standalone one-lot test fixture.");
        this.binding=binding;this.input=input;this.canonical=canonical.Copy();
        image=new(0,controlledScratch.Copy(),source,target,false);
    }

    private static bool Plain(ItemInstance i)=>i is {Type:FcsRecordType.Item,Contents:null,Death:false,Unique:false,IsLocked:false,
        Lock:null,ItemFunction:0,IsFood:false,Width:>0,Height:>0,Quantity:1,StackLimit:1}
        &&i.MaterialId==""&&i.CompanyId==""&&i.Mark==StolenMark.None&&i.Charges==1&&i.MaxCharges==1;

    private View Summarize(Image snap)=>new(snap.Revision,snap.Source,
        snap.Carrier.Items.Where(i=>i.Record==binding.Sku).Sum(i=>i.Quantity),snap.Target,snap.InTransit);

    internal Receipt TryTransferUnit(Request r)
    {
        lock(gate)
        {
            var current=image;
            var before=Summarize(current);
            Receipt No(Reason reason)=>new(reason,before,before);
            if(r.Key!=binding||!r.FreeNonPlayer||!r.HasAuthority||r.NativeContactFence<1)return No(Reason.Unbound);
            if(r.Revision!=current.Revision||current.Revision==long.MaxValue)return No(Reason.Stale);
            if(r.Leg is not (Leg.Take or Leg.Put)||(r.Leg==Leg.Take)==current.InTransit)return No(Reason.WrongLeg);
            // Narrow SDK test: exact plain SKU, one strict dedicated main grid, never merge/restore a real unit.
            if(!Plain(canonical)||current.Carrier.Backpack is not null)return No(Reason.UnsafeVariant);
            var target=new InputSlot(input) { Count=current.Target };
            if(target.FillRoom<1)return No(Reason.NoCapacity);
            var next=current.Carrier.Copy(); // no world-side mutation or rollback
            Image staged;
            if(r.Leg==Leg.Take)
            {
                if(current.Source<=0)return No(Reason.EmptySource);
                if(before.Carrier!=0)return No(Reason.LotChanged);
                var token=canonical.Copy();
                if(!next.HasRoomFor(token)||!next.AddTo("main",token))return No(Reason.NoCapacity);
                if(!next.Items.Any(i=>ReferenceEquals(i,token)))return No(Reason.LotChanged);
                staged=new(current.Revision+1,next,current.Source-1,current.Target,true);
            }
            else
            {
                if(next.Items.Where(i=>i.Record==binding.Sku).ToArray() is not [{Section:"main"} token]||
                    !Plain(token)||!next.Remove(token))return No(Reason.LotChanged);
                staged=new(current.Revision+1,next,current.Source,current.Target+1,false);
            }
            var after=Summarize(staged);
            var receipt=new Receipt(Reason.Committed,before,after);
            image=staged; // only detached aggregate publication; engine does not expose this commit
            return receipt;
        }
    }
}
