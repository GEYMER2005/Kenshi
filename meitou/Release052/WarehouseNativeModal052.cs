#if LEB_ORDER_RECEIPT_AUDIT
using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

// A real native message box transports only a detached receipt. Neither this mailbox
// nor any UI callback can enroll a journal, reserve stock, or write a purse.
internal sealed class WarehouseModalMailbox052
{
    internal sealed record Request(Guid Nonce,CharacterId Buyer,CharacterId Seller,long Epoch,long Revision,string Text);
    internal sealed record Reply(Request Issued,bool Yes);
    readonly object gate=new();
    Request? pending,active;
    Reply? response;
    readonly HashSet<Guid> issued=[];
    internal bool Publish(Request request)
    {
        lock(gate){if(request.Nonce==Guid.Empty||request.Buyer==CharacterId.None||request.Seller==CharacterId.None||request.Buyer==request.Seller||
            request.Epoch<=0||request.Revision<=0||string.IsNullOrWhiteSpace(request.Text)||request.Text.Length>400||pending is not null||active is not null||response is not null||issued.Count>=256||!issued.Add(request.Nonce))return false;
            pending=request;return true;}
    }
    internal Request? Pending {get{lock(gate)return pending;}}
    internal bool Open(Request request){lock(gate){if(pending!=request||active is not null)return false;pending=null;active=request;return true;}}
    internal bool Active(Request request){lock(gate)return active==request;}
    internal bool Respond(Request request,bool yes){lock(gate){if(active!=request||response is not null)return false;active=null;response=new(request,yes);return true;}}
    internal Reply? Take(){lock(gate){var r=response;response=null;return r;}}
    internal void Invalidate(){lock(gate){pending=null;active=null;response=null;}}
}

internal static class WarehouseNativeModal052
{
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
    static readonly WarehouseModalMailbox052 box=new();
    internal static WarehouseModalMailbox052 Mailbox=>box;
    static readonly Type? Player=typeof(ModContext).Assembly.GetType("Meitou.Game.PlayerInterface",false,false);
    static readonly MethodInfo? Poll=Player?.GetMethod("PollFrame",Any,null,[typeof(int),typeof(int)],null);
    static readonly MethodInfo? Confirm=Player?.GetMethod("Confirm",Any,null,[typeof(string),typeof(string),typeof(Action),typeof(string),typeof((string,Action)?),typeof(string),typeof(bool)],null);
    static readonly PropertyInfo? Front=Player?.GetProperty("Frontend",Any);
    static readonly FieldInfo? Pending=Front?.PropertyType.GetField("PendingConfirmation",Any);
    static readonly MethodInfo? Close=Pending is null?null:Player?.GetMethod("CloseMessageBox",Any,null,[Pending.FieldType],null);
    static readonly PropertyInfo? Session=Player?.GetProperty("Session",Any);
    static readonly PropertyInfo? Snapshot=Session?.PropertyType.GetProperty("CurrentSnapshot",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
    static readonly PropertyInfo? Trade=Snapshot?.PropertyType.GetProperty("Trade",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
    static readonly PropertyInfo? Modal=Player?.GetProperty("ModalOpen",Any);
    static readonly PropertyInfo? Visible=Player?.GetProperty("UiVisible",Any);
    internal static bool Shape=>Player is {IsSealed:true}&&Poll is {IsPublic:true,IsStatic:false,ReturnType:{} p}&&p==typeof(void)&&
        Confirm is {IsAssembly:true,IsStatic:false,ReturnType:{} c}&&c==typeof(void)&&Pending is {IsStatic:false}&&
        Pending.FieldType.FullName=="Meitou.Game.Title.FrontendScreens+Confirmation"&&Close?.ReturnType==typeof(void)&&
        Trade?.PropertyType==typeof(TradeView)&&Modal?.PropertyType==typeof(bool)&&Visible?.PropertyType==typeof(bool);
    static bool installed;
    static object? shownOwner,shownBox;
    static WarehouseModalMailbox052.Request? shown;
    static Action<string>? trace;
    internal static bool Install(ModContext context)
    {
        if(installed)return true;
        if(!Shape){context.LogError("LEB052 order modal disabled: exact native member shape mismatch");return false;}
        var harmony=new Harmony("leb.052.native-order-receipt-modal");
        try{harmony.Patch(Poll!,postfix:new HarmonyMethod(typeof(WarehouseNativeModal052).GetMethod(nameof(Frame),BindingFlags.Static|BindingFlags.NonPublic)!));}
        catch(Exception ex){context.LogError("LEB052 native modal hook refused: "+ex.GetType().Name);return false;}
        trace=context.Log;installed=true;return true;
    }
    static bool Same(object player,WarehouseModalMailbox052.Request request)
    {
        if(request.Epoch!=NativeWarehouseUi052.Epoch||Visible!.GetValue(player) is not true||
           Session!.GetValue(player) is not {} session||Snapshot!.GetValue(session) is not {} snap||
           Trade!.GetValue(snap) is not TradeView trade)return false;
        return trade.Customer==request.Buyer&&trade.Trader==request.Seller;
    }
    static void ClearOwned(){shown=null;shownBox=null;shownOwner=null;}
    // Native UI PollFrame postfix: modal open/close only on the owning UI thread.
    static void Frame(object __instance)
    {
        if(!installed||__instance.GetType()!=Player)return;
        try
        {
            if(Front!.GetValue(__instance) is not {} frontend)return;
            if(shown is {} old&&ReferenceEquals(shownOwner,__instance))
            {
                var current=Pending!.GetValue(frontend);
                if(!ReferenceEquals(current,shownBox)){box.Respond(old,false);ClearOwned();return;}
                if(!box.Active(old)||!Same(__instance,old))
                {box.Respond(old,false);Close!.Invoke(__instance,[shownBox]);ClearOwned();}
                return;
            }
            if(shown is not null||box.Pending is not {} request||!Same(__instance,request)||Modal!.GetValue(__instance) is not false||Pending!.GetValue(frontend) is not null)return;
            if(!box.Open(request))return;
            // Native FrontendScreens.MessageAction invokes this delegate only for ButtonA.
            Action yes=()=>{bool current=false;
                try{current=ReferenceEquals(shownOwner,__instance)&&shown==request&&Same(__instance,request);}
                catch(Exception ex) when(ex is TargetException or TargetInvocationException or MemberAccessException or ArgumentException or InvalidOperationException)
                {trace?.Invoke("LEB052_MODAL_NATIVE_REPLY_REFUSED "+ex.GetType().Name);}
                if(box.Respond(request,current))trace?.Invoke("LEB052_MODAL_NATIVE_REPLY yes="+current+" nonce="+request.Nonce.ToString("N"));};
            Confirm!.Invoke(__instance,["Проверка складского заказа",request.Text,yes,"ДА",null,"НЕТ",false]);
            if(Pending.GetValue(frontend) is not {} native){box.Respond(request,false);return;}
            shown=request;shownOwner=__instance;shownBox=native;
            trace?.Invoke("LEB052_MODAL_NATIVE_SHOWN nonce="+request.Nonce.ToString("N"));
        }
        catch(Exception ex) when(ex is TargetException or TargetInvocationException or MemberAccessException or ArgumentException or InvalidOperationException)
        {box.Invalidate();ClearOwned();trace?.Invoke("LEB052_MODAL_NATIVE_REFUSED "+ex.GetType().Name);}
    }
}
#endif
