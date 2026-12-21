using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;

public sealed class SaveSeamObserver : IMod
{
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const BindingFlags Local=BindingFlags.Static|BindingFlags.NonPublic;
    static Action<string>? log;
    static string? savePath,destination;
    static PropertyInfo? game,map;
    static FieldInfo? writerGame;
    static long sequence;
    static readonly ConditionalWeakTable<SortedDictionary<string,byte[]>,Capture> maps=new();
    [ThreadStatic] static Capture? capture;
    [ThreadStatic] static Worker? worker;
    sealed class Capture(long id,World? world=null)
    {
        internal readonly long Id=id;
        internal readonly int Thread=Environment.CurrentManagedThreadId;
        internal World? World=world;
        internal int Calls,ModCalls,Workers;
        internal bool Invalid;
        internal string? Before,After;
        internal SortedDictionary<string,byte[]>? Map;
    }
    sealed class Worker(Capture source,object exactGame,SortedDictionary<string,byte[]> exactMap)
    {
        internal readonly Capture Source=source;
        internal readonly object Game=exactGame;
        internal readonly SortedDictionary<string,byte[]> Map=exactMap;
        internal readonly int Thread=Environment.CurrentManagedThreadId;
        internal bool Invalid,Finished;
        internal byte[]? OldQa,NewQa;
        internal string? WorkerDigest;
        internal int Writes,Promotions,Stages;
        internal string? Stage;
        internal object? Writer;
    }
    static string? PathOf(string? p)
    {
        try{return p is null||!Path.IsPathFullyQualified(p)?null:Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));}
        catch(ArgumentException){return null;}catch(NotSupportedException){return null;}
    }
    static bool Exact(string? a,string? b)=>a is not null&&b is not null&&string.Equals(a,b,
        OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    static string? Digest(SortedDictionary<string,byte[]> set)
    {
        if(set.Count>256)return null;
        using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> size=stackalloc byte[4];
        void Add(byte[] bytes){
            Span<byte> n=stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(n,bytes.Length);
            sha.AppendData(n);sha.AppendData(bytes);
        }
        BinaryPrimitives.WriteInt32LittleEndian(size,set.Count);sha.AppendData(size);
        long total=0;
        foreach(var (key,value) in set.OrderBy(x=>x.Key,StringComparer.Ordinal)){
            if(key.Length>512||value is null||value.Length>2_097_152||(total+=value.Length)>8_388_608)return null;
            Add(Encoding.UTF8.GetBytes(key));Add(value);
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }
    static Type? FindType(Assembly a,string name)=>a.GetTypes().SingleOrDefault(t=>t.Name==name);
    public void Initialize(ModContext c)
    {
        savePath=PathOf(Environment.GetEnvironmentVariable("LEB_SAVE_SEAM_SOURCE"));
        destination=PathOf(Environment.GetEnvironmentVariable("LEB_SAVE_SEAM_EXPECTED"));
        if(savePath is null||destination is null||Exact(savePath,destination))return;
        var a=typeof(ModContext).Assembly;
        var saves=a.GetType("Meitou.Game.Host.GameSaves");
        var mods=a.GetType("Meitou.Modding.ModHost");
        var quick=saves?.GetMethod("QuickSaveNow",Any,null,[typeof(string),typeof(bool)],null);
        var cap=saves?.GetMethod("CaptureSave",Any,null,[typeof(World),typeof(bool)],null);
        var collect=mods?.GetMethod("CaptureSaveData",Any,null,[typeof(World),typeof(IDictionary<string,byte[]>)],null);
        var pending=cap?.ReturnType;
        var write=pending is null?null:saves?.GetMethod("WriteSave",Any,null,[pending,typeof(string),typeof(double),typeof(bool),typeof(bool),typeof(Task<byte[]>)],null);
        game=pending?.GetProperty("Game",Any);
        map=game?.PropertyType.GetProperty("ModData",Any);
        var owner=FindType(game?.PropertyType.Assembly??a,"SaveWriter")??FindType(a,"SaveWriter");
        writerGame=owner?.GetField("_game",Any);
        var promote=owner?.GetMethod("Write",Any,null,[typeof(string),typeof(Action)],null);
        var stage=owner?.GetMethod("WriteFiles",Any,null,[typeof(string)],null);
        var writeData=owner?.GetMethod("WriteModData",Any,null,[typeof(string)],null);
        if(quick is null||cap is null||collect?.ReturnType!=typeof(void)||write?.ReturnType!=typeof(bool)||
           game is null||map?.PropertyType!=typeof(SortedDictionary<string,byte[]>)||
           writerGame?.FieldType!=game.PropertyType||writeData?.ReturnType!=typeof(void)||
           promote?.ReturnType!=typeof(void)||stage?.ReturnType!=typeof(void)||
           new[]{quick,cap,collect,write,writeData,promote,stage}.Any(m=>Harmony.GetPatchInfo(m!) is not null)){
            c.Log("SAVE_ASYNC_OBSERVER disabled exact-native-signatures-or-exclusivity");
            return;
        }
        log=c.Log;
        void Scope(MethodInfo m,string pre,string fin)=>c.Harmony.Patch(m,
            prefix:new HarmonyMethod(typeof(SaveSeamObserver).GetMethod(pre,Local)!),
            finalizer:new HarmonyMethod(typeof(SaveSeamObserver).GetMethod(fin,Local)!));
        Scope(quick,nameof(Quick),nameof(QuickEnd));
        Scope(cap,nameof(CaptureStart),nameof(CaptureEnd));
        Scope(collect,nameof(ModStart),nameof(ModEnd));
        Scope(write,nameof(WriteStart),nameof(WriteEnd));
        Scope(promote,nameof(PromoteStart),nameof(PromoteEnd));
        Scope(stage,nameof(StageStart),nameof(StageEnd));
        Scope(writeData,nameof(ModWriteStart),nameof(ModWriteEnd));
        c.Log("SAVE_ASYNC_OBSERVER installed=True passive=True noSeparateWriter=True syntheticSpliceOptIn=True");
    }
    static void Quick(string? __0,bool __1,out Capture? __state)
    {
        __state=null;
        if(capture is {} nested){nested.Invalid=true;return;}
        if(__1||!Exact(PathOf(__0),destination))return;
        __state=capture=new(Interlocked.Increment(ref sequence));
    }
    static void QuickEnd(Capture? __state,bool __runOriginal,Exception? __exception)
    {
        if(__state is null)return;
        if(!ReferenceEquals(capture,__state)||!__runOriginal||__exception is not null)__state.Invalid=true;
        capture=null;
        log?.Invoke($"SAVE_ASYNC_CAPTURE id={__state.Id} exact={!__state.Invalid&&__state.Calls==1&&__state.ModCalls==1&&__state.After is not null} writesUnknownUntilWorker=True");
    }
    static void CaptureStart(World __0,out Capture? __state)
    {
        __state=capture;
        if(__state is not {} c)return;
        if(++c.Calls!=1||c.Thread!=Environment.CurrentManagedThreadId||!Exact(PathOf(__0.Start.SaveFolder),savePath)||
           __0.Settings.Server is not null||__0.Players.Seats.Count!=1||__0.PerPlayerVendorCats){c.Invalid=true;return;}
        c.World=__0;
    }
    static void CaptureEnd(Capture? __state,object? __result,bool __runOriginal,Exception? __exception)
    {
        if(__state is not {} c)return;
        if(!__runOriginal||__exception is not null||__result is null||
           game?.GetValue(__result) is not {} g||c.Map is null||!ReferenceEquals(map?.GetValue(g),c.Map))c.Invalid=true;
    }
    static void ModStart(World __0,IDictionary<string,byte[]> __1,out Capture? __state)
    {
        __state=null;
        if(capture is not {} c)return;
        if(++c.ModCalls!=1||c.Invalid||!ReferenceEquals(__0,c.World)||c.Thread!=Environment.CurrentManagedThreadId||
           __1 is not SortedDictionary<string,byte[]> exact||exact.GetType()!=typeof(SortedDictionary<string,byte[]>)){
            c.Invalid=true;return;
        }
        try{c.Map=exact;c.Before=Digest(exact);if(c.Before is not null)__state=c;else c.Invalid=true;}
        catch(Exception){c.Invalid=true;}
    }
    static void ModEnd(Capture? __state,bool __runOriginal,Exception? __exception)
    {
        if(__state is not {} c||c.Map is not {} x)return;
        try{
            if(!__runOriginal||__exception is not null||!ReferenceEquals(c,capture)||c.Invalid||
               (c.After=Digest(x)) is null||!maps.TryAdd(x,c))c.Invalid=true;
        }catch(Exception){c.Invalid=true;}
    }
    static void WriteStart(object __0,string __1,bool __4,out Worker? __state)
    {
        __state=null;
        if(worker is {} nested){nested.Invalid=true;return;}
        if(__4||!Exact(PathOf(__1),destination)||game?.GetValue(__0) is not {} g||
           map?.GetValue(g) is not SortedDictionary<string,byte[]> found||!maps.TryGetValue(found,out var c))return;
        if(Interlocked.Increment(ref c.Workers)!=1)c.Invalid=true;
        __state=worker=new(c,g,found);
    }
    static void PromoteStart(object __instance,string __0,out Worker? __state)
    {
        __state=worker;
        if(__state is not {} w)return;
        if(++w.Promotions!=1||w.Thread!=Environment.CurrentManagedThreadId||
           !Exact(PathOf(__0),destination)||!ReferenceEquals(writerGame?.GetValue(__instance),w.Game))w.Invalid=true;
        else {
            w.Writer=__instance;
            if(Environment.GetEnvironmentVariable(SyntheticShadowPromotionQa.Mode)!="1")return;
            if(w.Invalid||w.Source.Invalid||w.Source.After is null||Digest(w.Map)!=w.Source.After||
               !w.Map.TryGetValue(MtmdOwnedMerge.ModId,out var native)){
                log?.Invoke("SAVE_SHADOW_SPLICE skipped=capture-scope-or-candidate");return;
            }
            var output=SyntheticShadowPromotionQa.Prepare(savePath!,destination!,w.Game,w.Map,native,out var reason);
            if(output is null){log?.Invoke("SAVE_SHADOW_SPLICE skipped="+reason);return;}
            // Explicit QA-only exception: modify one entry in this temporary
            // worker map, never create a new entry, write an original or touch disk.
            w.OldQa=native;w.NewQa=output;w.Map[MtmdOwnedMerge.ModId]=output;
            w.WorkerDigest=Digest(w.Map);
            if(w.WorkerDigest is null){w.Map[MtmdOwnedMerge.ModId]=native;w.OldQa=w.NewQa=null;w.Invalid=true;return;}
            log?.Invoke("SAVE_SHADOW_SPLICE active=True onlySyntheticExistingQaKey=True");
        }
    }
    static void PromoteEnd(Worker? __state,bool __runOriginal,Exception? __exception)
    {
        if(__state is not {} w)return;
        if(!__runOriginal||__exception is not null||!ReferenceEquals(worker,w))w.Invalid=true;
        if(w.OldQa is {} old&&w.NewQa is {} replacement){
            if(w.Map.TryGetValue(MtmdOwnedMerge.ModId,out var current)&&ReferenceEquals(current,replacement)){
                w.Map[MtmdOwnedMerge.ModId]=old;
                log?.Invoke($"SAVE_SHADOW_SPLICE restoredTemporaryNativeMap=True writerFinished={w.Finished}");
            }else w.Invalid=true;
        }
    }
    static void StageStart(object __instance,string __0,out Worker? __state)
    {
        __state=worker;
        if(__state is not {} w)return;
        var path=PathOf(__0);
        var name=path is null?"":Path.GetFileName(path);
        if(++w.Stages!=1||w.Thread!=Environment.CurrentManagedThreadId||!ReferenceEquals(__instance,w.Writer)||
           path is null||!Exact(Path.GetDirectoryName(path),Path.GetDirectoryName(destination))||
           !name.StartsWith("_current",StringComparison.Ordinal)||name.Length==8||!name.AsSpan(8).ToString().All(char.IsAsciiDigit))
            w.Invalid=true;
        else w.Stage=path;
    }
    static void StageEnd(Worker? __state,bool __runOriginal,Exception? __exception)
    {if(__state is {} w&&(!__runOriginal||__exception is not null||!ReferenceEquals(worker,w)))w.Invalid=true;}
    static void ModWriteStart(object __instance,string __0,out Worker? __state)
    {
        __state=worker;
        if(__state is not {} w)return;
        try{
            if(++w.Writes!=1||w.Thread!=Environment.CurrentManagedThreadId||!ReferenceEquals(__instance,w.Writer)||!Exact(PathOf(__0),w.Stage)||
               !ReferenceEquals(writerGame?.GetValue(__instance),w.Game)||!ReferenceEquals(map?.GetValue(w.Game),w.Map)||
               Digest(w.Map)!=(w.WorkerDigest??w.Source.After))w.Invalid=true;
        }catch(Exception){w.Invalid=true;}
    }
    static void ModWriteEnd(Worker? __state,bool __runOriginal,Exception? __exception)
    {
        if(__state is not {} w)return;
        try{
            if(!__runOriginal||__exception is not null||!ReferenceEquals(worker,w)||Digest(w.Map)!=(w.WorkerDigest??w.Source.After))w.Invalid=true;
            else w.Finished=true;
        }catch(Exception){w.Invalid=true;}
    }
    static void WriteEnd(Worker? __state,bool __result,bool __runOriginal,Exception? __exception)
    {
        if(__state is not {} w)return;
        bool exact=ReferenceEquals(w,worker)&&!w.Invalid&&!w.Source.Invalid&&w.Writes==1&&w.Stages==1&&w.Promotions==1&&w.Finished&&
            w.Source.Workers==1&&__result&&__runOriginal&&__exception is null;
        if(!ReferenceEquals(w,worker))w.Invalid=true;
        worker=null;
        log?.Invoke($"SAVE_ASYNC_OBSERVER_END id={w.Source.Id} exactWorker={exact} writerCalls={w.Writes} stages={w.Stages} promotionCalls={w.Promotions} pre={w.Source.Before} post={w.Source.After} filesystemAtomicity=unknown passive=True");
    }
}
