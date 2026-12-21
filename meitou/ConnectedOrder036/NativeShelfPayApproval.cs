using System;
using Native=LivingEconomyBridge.ConnectedOrder.NativeShelfBuySelection;

namespace LivingEconomyBridge.ConnectedOrder;

/// Unwired authority-only adapter; never calls UI, Inputs, Enqueue, inventory or wallets.
/// Host must authenticate both physical UI hits and present Live only from the serial owner.
internal sealed class NativeShelfPayApproval
{
    internal sealed record Options(bool EnableNativeShelfPayApproval=false,bool ShowShelfConfirmationBench=false);
    internal sealed record Live(Native.Current Native,object Frontend,object ExplicitControl);
    internal sealed record Prompt(Guid Nonce,Guid SelectionNonce,Live Quote,long Expires)
    {
        internal const int Quantity=3;
        internal string Question =>
            FormattableString.Invariant($"Купить только 3 шт. с прилавка за {Quote.Native.Basis.QuotedShelfCats} катов? 2 шт. со склада не заказываются.");
    }
    internal sealed class Approval
    {
        internal Prompt Prompt {get;}
        internal Live Answered {get;}
        internal Live Verified {get;}
        internal Approval(Prompt prompt,Live answered,Live verified)=>(Prompt,Answered,Verified)=(prompt,answered,verified);
    }
    readonly bool enabled;
    readonly object gate=new();
    readonly PassiveQuantityIntent<Live> picker=new();
    Live? clicked,answered;
    Prompt? prompt;
    Approval? handoff;
    bool issued;
    object? dialog;
    long last=-1;

    internal NativeShelfPayApproval(Options options) =>
        enabled=options.EnableNativeShelfPayApproval&&!options.ShowShelfConfirmationBench;
    static long Tick(Live x)=>x.Native.WorldTick;
    static bool Valid(Live x)=>x.Frontend is not null&&x.ExplicitControl is not null&&Native.Valid(x.Native)&&
        x.Native.Basis.ConfirmedShelfCap==x.Native.Basis.QuotedShelfCats;
    static bool Same(Live x,Live y)=>ReferenceEquals(x.Frontend,y.Frontend)&&
        ReferenceEquals(x.ExplicitControl,y.ExplicitControl)&&Native.Same(x.Native.Basis,y.Native.Basis);
    // Purse, stock, owner, variant, native row token and exact semantic frame never roll forward.
    void ClearCore(){picker.Clear();clicked=answered=null;prompt=null;dialog=null;handoff=null;issued=false;}
    internal void Clear(){lock(gate)ClearCore();}
    bool Check(Live? live)
    {
        if(!enabled||live is null||!Valid(live)||Tick(live)<last||
           (handoff is {} h&&(!Same(h.Verified,live)||Tick(live)>=h.Prompt.Expires||
            Tick(live)-Tick(h.Verified)>(issued?1:0)))||
           (clicked is {} c&&(!Same(c,live)||Tick(live)-Tick(c)>=300))||(prompt is {} p&&Tick(live)>=p.Expires)){
            ClearCore();return false;
        }
        last=Tick(live);return true;
    }
    // Call on every serial sample, including null on close/unload. No sticky Yes.
    internal Approval? Observe(Live? live)
    {
        lock(gate){
            if(!Check(live)||live is null)return null;
            if(handoff is not null)return null;
            if(prompt is {} p){
                if(answered is not {} a)return null;
                long age=Tick(live)-Tick(a);
                ClearCore();
                return age<=1?handoff=new(p,a,live):null;
            }
            // Current includes the engine tick; the picker key is the click snapshot while
            // Check independently verifies all immutable facts and current exact tick.
            var key=clicked??live;
            if(picker.Observe(key,Tick(live))==5&&picker.TakeCompleted(key,Tick(live)) is {} choice){
                var cap=Tick(live)>long.MaxValue-300?long.MaxValue:Tick(live)+300;
                prompt=new(Guid.NewGuid(),choice.Selected.Nonce,live,Math.Min(cap,choice.Deadline));
            }
            return null;
        }
    }
    // The minted object is only evidence; a constructed object or a reference
    // retained after Clear never acquires the private slot. Caller is the native
    // intent gate under its lock; this owner never calls back into that gate.
    internal bool TryIssueHandoff(Approval expected,Live fresh)
    {
        lock(gate){
            if(!ReferenceEquals(handoff,expected)||issued||!Check(fresh))return false;
            if(expected.Prompt.SelectionNonce==Guid.Empty||expected.Prompt.Expires<=Tick(fresh)){
                ClearCore();return false;
            }
            issued=true;return true;
        }
    }
    internal bool UseIssuedHandoff(Approval expected,Live fresh)
    {
        lock(gate){
            if(!ReferenceEquals(handoff,expected)||!issued)return false;
            bool valid=Check(fresh);
            ClearCore();
            return valid;
        }
    }
    internal void RevokeHandoff(Approval expected)
    {lock(gate){if(ReferenceEquals(handoff,expected))ClearCore();}}

    internal Guid? Visible(Live live)
    {
        lock(gate)return Check(live)&&clicked is null?picker.Visible(live)?.Nonce:null;
    }
    // Host uses actual native emitted hit identity, never an action name or QA input callback alone.
    internal bool Click(Live live,object hit,Guid nonce)
    {
        lock(gate){
            if(!Check(live)||clicked is not null||!ReferenceEquals(live.ExplicitControl,hit)||
               picker.Visible(live)?.Nonce!=nonce||!picker.Pick(nonce))return false;
            clicked=live;return true;
        }
    }
    internal PassiveQuantityIntent<Live>.Offer? TakePicker(Live live)
    {lock(gate)return Check(live)&&clicked is {} c?picker.TakeOpen(c):null;}
    internal bool QuantityReply(PassiveQuantityIntent<Live>.Offer offered,int quantity)
    {
        lock(gate){
            if(!enabled||!picker.Reply(offered,quantity))return false;
            if(quantity!=5)ClearCore();
            return true;
        }
    }
    internal Prompt? Pending(Live live)
    {lock(gate)return Check(live)&&dialog is null?prompt:null;}
    internal bool BindDisplayed(Prompt expected,Live live,object nativeDialog)
    {
        lock(gate){
            if(!Check(live)||!ReferenceEquals(prompt,expected)||nativeDialog is null||dialog is not null)return false;
            dialog=nativeDialog;return true;
        }
    }
    // A native callback alone is not evidence that the actual owned Yes control was hit.
    // Supply native pending identity BEFORE the native consumer removes it, plus live ownership
    // and current quote. Dismiss/No/replacements are cancellation. Emits no authority here.
    internal bool RecordNativeReply(Prompt expected,Live live,object mountedDialog,bool exactNativeYesHit)
    {
        lock(gate){
            if(!Check(live)||!ReferenceEquals(prompt,expected)||dialog is null||
               !ReferenceEquals(dialog,mountedDialog)||answered is not null)return false;
            if(!exactNativeYesHit){ClearCore();return true;}
            answered=live;return true;
        }
    }
    internal void Dismiss(object nativeDialog)
    {lock(gate){if(ReferenceEquals(dialog,nativeDialog))ClearCore();}}
}
