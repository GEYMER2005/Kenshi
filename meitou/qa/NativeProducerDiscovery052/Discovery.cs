using System;
using System.Collections.Generic;
using System.Linq;

namespace LebProducerDiscovery052;
public static class Discovery
{
    public readonly record struct Scope(string Town,string Owner,string Source,string Recipient);
    public readonly record struct Output(string Item,int Count,int Capacity);
    public readonly record struct Input(object Identity,int Index,string Item,float Rate,int Capacity,int Count,int Stray,
        float Level,int Room,bool InFillOrder,bool Takes);
    public sealed record Endpoint(object Identity,string Town,string Owner,string Site,string DataId,bool Live,
        Output? Product,IReadOnlyList<Input> Slots);
    public sealed record Pair(Scope Scope,Endpoint Source,Endpoint Recipient,Output Product,Input Slot,long Tick,long RegistryVersion)
    {
        // Diagnostic only. Existing dry writer has additional exact QA/commodity/site/actor/contact guards.
        public bool FractionFree=>Slot.Level==0&&Slot.Stray==0;
    }

    public static Pair? Find(Scope scope,IEnumerable<Endpoint> endpoints,long tick,long version)
    {
        if(string.IsNullOrEmpty(scope.Town)||string.IsNullOrEmpty(scope.Owner)||string.IsNullOrEmpty(scope.Source)||
           string.IsNullOrEmpty(scope.Recipient)||scope.Source==scope.Recipient)return null;
        var seen=endpoints.Where(x=>x.Site==scope.Source||x.Site==scope.Recipient).Take(3).ToArray();
        if(seen.Length!=2||seen.Where(x=>x.Site==scope.Source).ToArray() is not [var a]||
           seen.Where(x=>x.Site==scope.Recipient).ToArray() is not [var b]||
           ReferenceEquals(a.Identity,b.Identity)||!a.Live||!b.Live||a.Owner!=scope.Owner||b.Owner!=scope.Owner||
           a.Town!=scope.Town||b.Town!=scope.Town||
           a.Product is not {Count:>0} output||string.IsNullOrEmpty(output.Item)||output.Count>output.Capacity)return null;
        // Count all structural matches even when one slot happens to be full/inactive in FillOrder.
        // Never select first matching slot or choose based on transient room.
        var matches=b.Slots.Where(x=>x.Item==output.Item).Take(2).ToArray();
        if(matches is not [var slot]||slot.Index<0||!slot.Takes||!slot.InFillOrder||slot.Room<1||slot.Count<0||slot.Stray<0||
           slot.Count+(long)slot.Stray>slot.Capacity||!float.IsFinite(slot.Rate)||slot.Rate<=0||
           !float.IsFinite(slot.Level)||slot.Level<0)return null;
        return new(scope,a,b,output,slot,tick,version);
    }

    public static bool SameCut(Pair before,Pair after)=>before.Scope==after.Scope&&
        before.Tick==after.Tick&&before.RegistryVersion==after.RegistryVersion&&
        ReferenceEquals(before.Source.Identity,after.Source.Identity)&&ReferenceEquals(before.Recipient.Identity,after.Recipient.Identity)&&
        before.Source.DataId==after.Source.DataId&&before.Recipient.DataId==after.Recipient.DataId&&
        ReferenceEquals(before.Slot.Identity,after.Slot.Identity)&&before.Product==after.Product&&before.Slot==after.Slot&&
        before.Recipient.Product==after.Recipient.Product&&before.Recipient.Slots.SequenceEqual(after.Recipient.Slots);

    // Negative contract only: no caller is authorized, even for integral runtime rates.
    public static bool MatchesDryAssumptions(Pair pair,string exactDrySource,string exactDryRecipient,string exactDrySku,float exactDryRate)=>
        pair.FractionFree&&pair.Slot.Rate==exactDryRate&&pair.Product.Item==exactDrySku&&
        pair.Scope.Source==exactDrySource&&pair.Scope.Recipient==exactDryRecipient;
}
