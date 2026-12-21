using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Unwired scratch boundary. A future host supplies the proven Faithful pointer path,
/// actual MessageAction finalizer and exclusive normal RunInputs guard. Never dispatches.
internal sealed class NativeShelfHeadlessYesTransfer(
    NativeShelfPayApproval authority, NativeShelfBuySelection selection,
    Func<bool> normalInputs, TimeProvider? time=null)
{
    internal enum Route { BenchNoBuy, ExplicitHeadlessOnly }
    internal sealed record Mount(Route Purpose,NativeShelfPayApproval.Prompt Prompt,
        object Frontend,object NativeDialog,object FaithfulButtonA,Action ExpectedCallback);
    internal sealed class Hit
    {
        internal readonly Mount Mount;
        internal readonly int Thread=Environment.CurrentManagedThreadId;
        internal Hit(Mount mount)=>Mount=mount;
    }
    sealed record Witness(Mount Mount,long Created);
    readonly object gate=new();
    readonly TimeProvider clock=time??TimeProvider.System;
    static readonly TimeSpan Limit=TimeSpan.FromMilliseconds(500);
    Mount? armed;
    Hit? active;
    Witness? ready;
    int seen;

    void Reset(){armed=null;active=null;ready=null;seen=0;}
    void CancelCore(){Reset();authority.Clear();}
    internal void Close(){lock(gate)CancelCore();}
    internal bool Arm(Mount exact)
    {
        lock(gate){
            if(exact.Purpose!=Route.ExplicitHeadlessOnly||armed is not null||exact.Prompt.Nonce==Guid.Empty||
               exact.Prompt.SelectionNonce==Guid.Empty||exact.NativeDialog is null||exact.ExpectedCallback is null||
               exact.FaithfulButtonA is null||!ReferenceEquals(exact.Frontend,exact.Prompt.Quote.Frontend))return false;
            armed=exact;return true;
        }
    }

    // Only the native MessageAction prefix inside scoped Faithful PointerUp -> Click
    // may call this, passing exact hit reference and the still-mounted PendingConfirmation.
    internal Hit? EnterButtonA(object frontend,object mountedDialog,object hit,string screen,string widget,
        Action nativeCallback,Guid nonce)
    {
        lock(gate){
            if(armed is not {} m||!ReferenceEquals(m.Frontend,frontend)||
               !ReferenceEquals(m.NativeDialog,mountedDialog))return null;
            if(active is not null||ready is not null||!ReferenceEquals(m.FaithfulButtonA,hit)||
               screen!="message"||widget!="ButtonA"||!ReferenceEquals(m.ExpectedCallback,nativeCallback)||
               nonce!=m.Prompt.Nonce){CancelCore();return null;}
            return active=new(m);
        }
    }
    // Called by the exact owned Action, after the engine has removed the dialog.
    // The presence of an Action callback alone cannot acquire a witness.
    internal void Callback(object frontend,object? pendingNow,Action callback,Guid nonce)
    {
        lock(gate){
            if(armed is not {} m||!ReferenceEquals(m.Frontend,frontend)||
               !ReferenceEquals(m.ExpectedCallback,callback)||nonce!=m.Prompt.Nonce)return;
            if(active is not {} h||h.Thread!=Environment.CurrentManagedThreadId||pendingNow is not null||seen!=0){
                CancelCore();return;
            }
            seen=1;
        }
    }
    // Native finalizer: a swallowed/exceptional/no-callback action is not consent.
    internal void Leave(Hit entered,object? pendingNow,bool ranOriginal,Exception? failure)
    {
        lock(gate){
            if(!ReferenceEquals(active,entered))return;
            if(!ranOriginal||failure is not null||pendingNow is not null||seen!=1||
               entered.Thread!=Environment.CurrentManagedThreadId){CancelCore();return;}
            active=null;seen=0;
            ready=new(entered.Mount,clock.GetTimestamp());
        }
    }
    internal void Cancel(object frontend,object nativeDialog)
    {
        lock(gate){
            if(armed is {} m&&ReferenceEquals(m.Frontend,frontend)&&ReferenceEquals(m.NativeDialog,nativeDialog))
                CancelCore();
        }
    }
    // Invoke at every next proven normal boundary, even if sampling fails. No retry on
    // the next tick. normalInputs must reject paused/held/direct Inputs and nonowner threads.
    // UI transfers no game tick or balance; fresh is re-attested inside this exact boundary.
    // The observer consumer receives the lease only; it cannot send a command from this type.
    internal NativeShelfBuySelection.Intent? TakeAtNormalInputs(Func<NativeShelfPayApproval.Live?> readFresh)
    {
        lock(gate){
            if(!normalInputs())return null;
            if(ready is not {} w){
                if(active is not null)CancelCore(); // race with an unresolved native handler
                return null;
            }
            var m=w.Mount;Reset();
            try{
                var age=clock.GetElapsedTime(w.Created);
                if(age<TimeSpan.Zero||age>=Limit||readFresh() is not {} fresh||!normalInputs()||
                   clock.GetElapsedTime(w.Created) is var elapsed&&(elapsed<TimeSpan.Zero||elapsed>=Limit)||
                   !authority.RecordNativeReply(m.Prompt,fresh,m.NativeDialog,true)||
                   authority.Observe(fresh) is not {} approved||
                   selection.IssueApproved(authority,approved,fresh) is not {} intent){
                    authority.Clear();return null;
                }
                return intent;
            }catch(Exception){authority.Clear();return null;}
        }
    }
}
