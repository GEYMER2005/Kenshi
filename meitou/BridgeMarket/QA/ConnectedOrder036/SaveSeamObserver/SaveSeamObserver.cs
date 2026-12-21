using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;

public sealed class SaveSeamObserver : IMod
{
    const BindingFlags Methods=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags Hook=BindingFlags.Static|BindingFlags.NonPublic;
    static Action<string>? log;
    static string? expected;
    static long sequence;
    [ThreadStatic] static Capture? open;
    sealed class Capture(long id, Capture? prior, bool eligible, string reason) {
        internal readonly long Id=id;
        internal readonly Capture? Prior=prior;
        internal readonly bool Eligible=eligible;
        internal readonly string Reason=reason;
        internal readonly int Thread=Environment.CurrentManagedThreadId;
        internal World? World;
        internal bool Invalid;
        internal int CaptureCalls, ModCalls;
    }
    static string? PathOf(string? p)
    {
        try {
            return p is null||!Path.IsPathFullyQualified(p)?null:Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        } catch(ArgumentException){return null;} catch(NotSupportedException){return null;}
    }
    static bool Exact(string? a,string? b)=>a is not null&&b is not null&&string.Equals(a,b,
        OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    public void Initialize(ModContext c)
    {
        expected=PathOf(Environment.GetEnvironmentVariable("LEB_SAVE_SEAM_EXPECTED"));
        if(expected is null){c.Log("SAVE_OBSERVER disabled expected-scope-unavailable");return;}
        var a=typeof(ModContext).Assembly;
        var saves=a.GetType("Meitou.Game.Host.GameSaves");
        var mods=a.GetType("Meitou.Modding.ModHost");
        var quick=saves?.GetMethod("QuickSaveNow",Methods,null,[typeof(string),typeof(bool)],null);
        var capture=saves?.GetMethod("CaptureSave",Methods,null,[typeof(World),typeof(bool)],null);
        var mod=mods?.GetMethods(Methods).SingleOrDefault(m=>m.Name=="CaptureSaveData"&&
            m.GetParameters() is [var w,var _]&&w.ParameterType==typeof(World));
        if(quick is null||capture is null||mod is null){c.Log("SAVE_OBSERVER disabled exact-native-signature-unavailable");return;}
        static HarmonyMethod H(string n)=>new(typeof(SaveSeamObserver).GetMethod(n,Hook)!);
        log=c.Log;
        c.Harmony.Patch(quick,prefix:H(nameof(Begin)),finalizer:H(nameof(End)));
        c.Harmony.Patch(capture,prefix:H(nameof(CaptureBegin)),finalizer:H(nameof(CaptureEnd)));
        c.Harmony.Patch(mod,prefix:H(nameof(ModCapture)));
        log("SAVE_OBSERVER installed=True worker=unknown writers=False");
    }
    static void Begin(string? __0,bool __1,out Capture __state)
    {
        var path=PathOf(__0);
        string reason=open is not null?"nested":__1?"feedback":__0 is null?"native-default-unknown":
           !Exact(path,expected)?"destination-other-or-invalid":"explicit-destination";
        if(open is not null)open.Invalid=true;
        __state=open=new(Interlocked.Increment(ref sequence),open,reason=="explicit-destination",reason);
    }
    static void End(Capture? __state,Exception? __exception)
    {
        if(__state is null)return;
        bool matched=ReferenceEquals(open,__state)&&Environment.CurrentManagedThreadId==__state.Thread;
        open=matched?__state.Prior:null;
        bool attested=matched&&__state.Eligible&&!__state.Invalid&&__exception is null&&
           __state.CaptureCalls==1&&__state.ModCalls==1;
        log?.Invoke($"SAVE_OBSERVER_END id={__state.Id} reason={__state.Reason} exactSynchronousCapture={attested} capture={__state.CaptureCalls} moddata={__state.ModCalls} cleanup={matched} worker=unknown");
    }
    static void CaptureBegin(World __0,out Capture? __state)
    {
        __state=open;
        if(__state is not {} p||!p.Eligible)return;
        p.CaptureCalls++;
        if(p.World is not null||p.CaptureCalls!=1||Environment.CurrentManagedThreadId!=p.Thread||
           __0.Settings.Server is not null||__0.Players.Seats.Count!=1||__0.PerPlayerVendorCats){p.Invalid=true;return;}
        p.World=__0;
    }
    static void CaptureEnd(Capture? __state,Exception? __exception)
    {
        if(__state is not {} p||!p.Eligible)return;
        if(__exception is not null||!ReferenceEquals(open,p))p.Invalid=true;
        p.World=null;
    }
    static void ModCapture(World __0)
    {
        if(open is not {Eligible:true} p)return;
        p.ModCalls++;
        if(!ReferenceEquals(__0,p.World)||Environment.CurrentManagedThreadId!=p.Thread||p.ModCalls!=1)p.Invalid=true;
    }
}
