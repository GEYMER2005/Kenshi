using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Meitou.Simulation.Items;

namespace BridgeMarket.QA;

internal static class BuyerGraphAudit
{
    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    const int MaxNodes=1024, MaxReads=65536, MaxKinds=256, MaxDepth=2;
    sealed record Fault(string Example,int Count);
    static bool ValueOnly(Type t,int depth) =>
        t.IsPrimitive||t.IsEnum||t==typeof(decimal)||
        (depth<4&&t.IsValueType&&t.GetFields(Fields).All(f=>ValueOnly(f.FieldType,depth+1)));

    // Default is a description, never an admission decision. No reference contents,
    // instance methods, property getters or custom equality are used here.
    static string DefaultShape(object value, Type type,int depth,ref int reads)
    {
        if(depth>4||!type.IsValueType)return "unknown";
        if(type.IsPrimitive||type.IsEnum||type==typeof(decimal))
        {
            if(value is float f)return BitConverter.SingleToInt32Bits(f)==0?"default":"nondefault";
            if(value is double d)return BitConverter.DoubleToInt64Bits(d)==0?"default":"nondefault";
            if(value is decimal m)return decimal.GetBits(m).All(i=>i==0)?"default":"nondefault";
            return value.Equals(Activator.CreateInstance(type))?"default":"nondefault";
        }
        var status="default";
        foreach(var field in type.GetFields(Fields))
        {
            if(++reads>MaxReads)return "unknown";
            var child=field.GetValue(value);
            if(child is null)continue;
            if(!field.FieldType.IsValueType)return "nondefault";
            var part=DefaultShape(child,field.FieldType,depth+1,ref reads);
            if(part=="nondefault")return part;
            if(part=="unknown")status=part;
        }
        return status;
    }

    internal static void Observe(Inventory bag,long tick,Action<string> log)
    {
        var seen=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var findings=new Dictionary<string,Fault>(StringComparer.Ordinal);
        int nodes=0,reads=0,omitted=0;bool bounded=false;
        void Note(string path,string key)
        {
            if(findings.TryGetValue(key,out var old)){findings[key]=old with{Count=old.Count+1};return;}
            if(findings.Count>=MaxKinds){omitted++;bounded=true;return;}
            findings.Add(key,new(path,1));
        }
        void Inspect(object native,string path,object? known)
        {
            foreach(var field in native.GetType().GetFields(Fields).OrderBy(f=>f.MetadataToken))
            {
                if(++reads>MaxReads){bounded=true;return;}
                var x=field.GetValue(native);
                var wear=EmptyWearMetadata.Check(typeof(ItemInstance),field.DeclaringType,field.Name,field.FieldType,x);
                if(wear==EmptyWearMetadata.Evidence.ExactEmpty)continue;
                if(wear==EmptyWearMetadata.Evidence.OtherField&&
                    (x is null||x is string||ValueOnly(x.GetType(),0)||ReferenceEquals(known,x)))continue;
                var type=x?.GetType();
                string marker=x is null?"null":type!.IsValueType?
                    DefaultShape(x,type,0,ref reads):x is Array a?(a.Length==0?"empty-array":"nonempty-array"):"nonnull-reference";
                Note(path,$"owner={native.GetType().FullName} field={field.Name} declared={field.FieldType.FullName} actual={type?.FullName??"null"} marker={marker} wear={wear}");
            }
        }
        bool Node(object value,string path)
        {
            if(++nodes>MaxNodes){bounded=true;return false;}
            if(seen.Add(value))return true;
            Note(path,$"issue=reference-alias actual={value.GetType().FullName}");return false;
        }
        void Walk(Inventory grid,string path,int depth)
        {
            if(depth>MaxDepth){bounded=true;Note(path,"issue=depth-bound");return;}
            if(!Node(grid,path))return;
            if(grid.GetType()!=typeof(Inventory)){Note(path,"issue=nonexact-inventory-type");return;}
            var list=grid.Items;
            Inspect(grid,path,list);
            if(!Node(list,path+"/items"))return;
            int limit=Math.Min(list.Count,512);
            if(limit!=list.Count){bounded=true;Note(path,"issue=grid-count-bound");}
            for(int i=0;i<limit;i++)
            {
                if(nodes>=MaxNodes||reads>=MaxReads){bounded=true;break;}
                var item=list[i];string slot=$"{path}/slot{i}";
                if(item is null){Note(slot,"issue=null-item");continue;}
                if(!Node(item,slot))continue;
                if(item.GetType()!=typeof(ItemInstance)){Note(slot,"issue=nonexact-item-type");continue;}
                var contents=item.Contents;
                if(item.Lock is not null||item.IsLocked)Note(slot,"issue=lock-unverified");
                Inspect(item,slot,contents);
                if(contents is not null)Walk(contents,slot+"/contents",depth+1);
            }
        }
        string error="none";
        try{Walk(bag,"buyer/main",0);}catch(Exception e){error=e.GetBaseException().GetType().Name;}
        foreach(var (kind,fault) in findings)
            log($"QA_A_BUYER_GRAPH_FIELD tick={tick} path={fault.Example} occurrences={fault.Count} {kind}");
        log($"QA_A_BUYER_GRAPH_END tick={tick} nodeVisits={nodes} fieldReads={reads} findingKinds={findings.Count} omittedObservations={omitted} scanComplete={!bounded&&error=="none"} failure={error} fit=unknown noCopy=True noPlacement=True noBuy=True noLiveWrites=True");
    }
}
