// Pure proposed pre-clear contract, never an SDK hook or inventory writer.
namespace LebQa.Restock;
internal static class Preclear
{
    internal enum Action { Vanilla, Quarantine, Wait, ScopedPeriodic }
    internal sealed record Business(string World,string Town,string Faction,string Home,string Template,string DurableSeller,string RuntimeGeneration);
    internal sealed record Grid(string Fixture,string Owner,string RuntimeRef,bool Shopper);
    internal sealed record Row(string Grid,string Ref,string Sku,string Variant,int Units,bool Unique,bool Money,bool Plain);
    internal sealed record Permit(Business Scope,int ExpectedFill,long Revision,string Sku,string SupplierReceipt,
        bool WholePurseAuthorized,Grid[] Holders);
    internal sealed record Frame(Business Scope,int Fills,long Tick,long Due,long Purse,Grid[] Holders,Row[] Rows,
        bool BuildingShop,bool Solo,bool LiveSeller,bool OwnerAuthority,bool AllGrids,bool WindowSettled,bool InteriorClear,
        bool GenerationRebound,bool NativeGenesis,bool TemplateCurrent,bool CompleteCashCustody);
    internal sealed record Candidate(string Ref,string Sku,int Units,bool Money,bool Special);
    internal sealed record Plan(Action Decision,Row[] Preserve,Row[] ClearAll,Row[] ClearUsable,string Reason);
    static Plan Result(Action action,string reason) => new(action, [], [], [], reason);
    static bool Text(string x) => !string.IsNullOrWhiteSpace(x);
    static bool Unique<T>(IEnumerable<T> rows) => rows.Distinct().Count()==rows.Count();

    internal static Plan BeforeClear(bool enabled,Permit? permit,Frame f,IReadOnlySet<string> usable,bool nativeClearAll)
    {
        if(!enabled || permit is null) return Result(Action.Vanilla,"disabled-or-not-enrolled");
        // Distinct business identity is not this permit. Same authored premises with
        // a replaced seller/owner or generation is an explicit quarantine, not rebind.
        var p=permit.Scope;
        if(p.World!=f.Scope.World || p.Town!=f.Scope.Town || p.Home!=f.Scope.Home)
            return Result(Action.Vanilla,"unrelated-business");
        if(p!=f.Scope || permit.ExpectedFill!=f.Fills || f.Fills<=0 || f.Fills==int.MaxValue ||
           permit.Revision<=0 || !Text(permit.Sku) || !Text(permit.SupplierReceipt) || !permit.WholePurseAuthorized ||
           f.NativeGenesis || !f.GenerationRebound || !f.TemplateCurrent || !f.BuildingShop || !f.Solo ||
           !f.LiveSeller || !f.OwnerAuthority || !f.AllGrids || !f.CompleteCashCustody || f.Purse<0)
            return Result(Action.Quarantine,"identity-genesis-cash-or-authority");
        if(!f.WindowSettled || !f.InteriorClear || f.Tick<f.Due) return Result(Action.Wait,"native-window-or-clock");
        if(!permit.Holders.SequenceEqual(f.Holders) || f.Holders.Length==0 || !Unique(f.Holders.Select(g=>g.Fixture)) ||
           !Unique(f.Holders.Select(g=>g.RuntimeRef)) || f.Holders.Any(g=>!Text(g.Fixture)||!Text(g.RuntimeRef)||g.Owner!=p.Faction) ||
           !f.Holders.Any(g=>g.Shopper) || usable.Count==0 || usable.Any(id=>!f.Holders.Any(g=>g.Fixture==id)) ||
           !Unique(f.Rows.Select(r=>r.Ref)) || f.Rows.Any(r=>!Text(r.Ref)||!Text(r.Sku)||r.Units<=0||!f.Holders.Any(g=>g.Fixture==r.Grid)))
            return Result(Action.Quarantine,"incomplete-or-alias-grid");
        var tracked=f.Rows.Where(r=>r.Sku==permit.Sku).ToArray();
        // Initial stock / standing supplier enrollment is separate: after real sales a
        // zero tracked row is allowed and still must not be magically regenerated.
        if(tracked.Any(r=>!r.Plain||r.Unique||r.Money||!Text(r.Variant)) ||
           tracked.Select(r=>r.Variant).Distinct().Count()>1)
            return Result(Action.Quarantine,"unsupported-tracked-variant");
        var conserved=f.Rows.Where(r=>r.Money||r.Sku==permit.Sku).ToArray();
        var deletable=f.Rows.Where(r=>!r.Unique&&!r.Money&&r.Sku!=permit.Sku).ToArray();
        var all=nativeClearAll?deletable:[];
        // Critical: first clear may remove all candidates. Do not double-notify.
        var second=nativeClearAll?[]:deletable.Where(r=>usable.Contains(r.Grid)).ToArray();
        return new(Action.ScopedPeriodic,conserved,all,second,"exact-physical-periodic-plan");
    }

    // Called after native roll and external filters, before item-created observer
    // and placement; native special roll at periodic phase is disqualifying.
    internal static Candidate[]? Generated(Permit p,Plan plan,Candidate[] generated)
    {
        if(plan.Decision!=Action.ScopedPeriodic || generated.Any(r=>r.Special||r.Units<=0||!Text(r.Ref)||!Text(r.Sku)) ||
           !Unique(generated.Select(r=>r.Ref))) return null;
        return generated.Where(r=>r.Sku!=p.Sku&&!r.Money).ToArray();
    }

    // Adjacent independent receipt: reference identity, same physical grid, variant,
    // units, exact fill increment and unchanged native purse. No inferred sale or repair.
    internal static bool Verify(Permit p,Frame before,Frame after,Plan plan,Candidate[] admitted)
    {
        if(plan.Decision!=Action.ScopedPeriodic || before.Scope!=p.Scope || after.Scope!=before.Scope ||
           after.Tick!=before.Tick || after.Fills!=before.Fills+1 || after.Purse!=before.Purse ||
           !after.Holders.SequenceEqual(before.Holders) || after.Due<=before.Tick ||
           after.Rows.Any(r=>r.Units<=0) || !Unique(after.Rows.Select(r=>r.Ref)) ||
           admitted.Any(r=>r.Sku==p.Sku||r.Money||r.Special)) return false;
        var tracked=after.Rows.Where(r=>r.Sku==p.Sku||r.Money).ToArray();
        if(!tracked.OrderBy(r=>r.Ref).SequenceEqual(plan.Preserve.OrderBy(r=>r.Ref))) return false;
        // Initial unique physical rows remain native, no resurrection/copy or removal receipt.
        if(before.Rows.Where(r=>r.Unique).Any(r=>!after.Rows.Contains(r))) return false;
        return !plan.ClearAll.Concat(plan.ClearUsable).Any(r=>after.Rows.Any(a=>a.Ref==r.Ref));
    }
}
