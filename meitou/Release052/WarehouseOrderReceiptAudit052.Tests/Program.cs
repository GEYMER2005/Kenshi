using LivingEconomyBridge.Meitou;
using Meitou.Simulation;
int count=0;
void Check(bool value,string label){if(!value)throw new Exception(label);count++;}
Check(WarehouseNativeModal052.Shape,"Exact installed SDK native Confirm/PollFrame/Frontend/PendingConfirmation/TradeView/CloseMessageBox member shape");
Check(NativeWarehouseUi052.UniquePlayerInterfaceField(null) is null &&
    NativeWarehouseUi052.UniquePlayerInterfaceField(typeof(NoOwner)) is null,
    "No UI owner fails closed");
Check(NativeWarehouseUi052.UniquePlayerInterfaceField(typeof(OneOwner))?.Name == nameof(OneOwner.Owner),
    "Unique native UI owner resolves");
Check(NativeWarehouseUi052.UniquePlayerInterfaceField(typeof(TwoOwners)) is null,
    "Ambiguous future SDK UI owner fails closed without exception");
var mail=new WarehouseModalMailbox052();
var a=new WarehouseModalMailbox052.Request(Guid.NewGuid(),new CharacterId(3,0),new CharacterId(4,0),1,1,"Read-only quote");
var b=a with{Nonce=Guid.NewGuid()};var stale=a with{Epoch=2};
Check(!mail.Respond(a,true),"No native response before publication");
Check(!mail.Publish(a with{Nonce=Guid.Empty})&&!mail.Publish(a with{Seller=a.Buyer})&&!mail.Publish(a with{Epoch=0}),"Invalid detached request refused");
Check(mail.Publish(a)&&mail.Pending==a&&!mail.Publish(b)&&!mail.Open(stale),"Only one exact published request");
Check(mail.Open(a)&&mail.Pending is null&&mail.Active(a)&&!mail.Open(a)&&!mail.Respond(stale,true),"Exact native-modal open; stale epoch refused");
Check(mail.Respond(a,true)&&!mail.Respond(a,true)&&!mail.Publish(b),"One native yes and no new request before serial consumption");
Check(mail.Take() is {Yes:true,Issued:var issued}&&issued==a&&mail.Take() is null,"YES consumed once");
Check(mail.Publish(b)&&mail.Open(b)&&mail.Respond(b,false)&&mail.Take() is {Yes:false},"Native close/no remains distinct");
Check(!mail.Publish(a)&&!mail.Publish(b),"Consumed and declined nonce cannot be republished");
var c=a with{Nonce=Guid.NewGuid()};var d=a with{Nonce=Guid.NewGuid()};
Check(mail.Publish(c)&&mail.Open(c),"New independently issued request can open");mail.Invalidate();Check(!mail.Active(c)&&!mail.Respond(c,true)&&mail.Take() is null&&!mail.Publish(c),"Close/stale invalidation prevents later native yes and nonce reuse");
Check(mail.Publish(d)&&mail.Open(d)&&mail.Respond(d,true),"Queued exact response");mail.Invalidate();Check(mail.Take() is null,"New world/revision close invalidates queued reply");
Console.WriteLine($"PASS {count} installed-SDK modal signature and read-only mailbox controls; no native UI/transaction mounted.");

sealed class PlayerInterface;
sealed class NoOwner { public readonly int Other = 0; }
sealed class OneOwner { public readonly PlayerInterface Owner = new(); }
sealed class TwoOwners { public readonly PlayerInterface First = new(); public readonly PlayerInterface Second = new(); }
