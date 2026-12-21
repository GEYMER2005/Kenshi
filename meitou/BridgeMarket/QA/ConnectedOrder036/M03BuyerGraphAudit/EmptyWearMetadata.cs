using System;

namespace BridgeMarket.QA;

/// Strict data-only exception for exactly two empty native string[] fields.
/// A shared zero-length array has no element to mutate; owning ItemInstance
/// and every writable inventory/item/list node still must be graph-disjoint.
internal static class EmptyWearMetadata
{
    internal enum Evidence { OtherField, ExactEmpty, WrongShape, Nonempty }
    internal static Evidence Check(Type authorizedItemType,Type? declaringType,string field,Type fieldType,object? actual)
    {
        if(declaringType!=authorizedItemType||field is not ("<WornOnlyBy>k__BackingField" or "<WornNeverBy>k__BackingField"))
            return Evidence.OtherField;
        if(fieldType!=typeof(string[])||actual is not string[] values||actual.GetType()!=typeof(string[]))return Evidence.WrongShape;
        return values.Length==0?Evidence.ExactEmpty:Evidence.Nonempty;
    }
}
