using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace BridgeMarket.Wandering;

// Pure ledger QA. The caller must persist together with the right game save and verify durability.
// A pending row after a crash suppresses retries; it is not proof of issuance.
internal sealed class StartGrantLedger
{
    internal enum Stage { Pending, Issued }
    internal sealed record Row(string Key, Stage Stage);
    internal sealed record Saved(int Version,string World,Row[] Rows);
    readonly Dictionary<string,Stage> entries=new(StringComparer.Ordinal);
    readonly string world;
    const int MaxRows=50000;
    StartGrantLedger(string worldId)=>world=worldId;
    static bool KeyValid(string? key)=>key is { Length:>0 and <=240 } && !string.IsNullOrWhiteSpace(key);

    internal static StartGrantLedger? OpenNew(string worldId,bool confirmedNewGame) =>
        confirmedNewGame && KeyValid(worldId)?new(worldId):null;

    internal static StartGrantLedger? Restore(string expectedWorld,string? json)
    {
        if(!KeyValid(expectedWorld) || json is null || json.Length>16000000)return null;
        Saved? snapshot;
        try {snapshot=JsonSerializer.Deserialize<Saved>(json);}
        catch(JsonException){return null;}
        if(snapshot is not {Version:1, Rows:{Length:<=MaxRows}} ||
           !string.Equals(expectedWorld,snapshot.World,StringComparison.Ordinal))return null;
        var ledger=new StartGrantLedger(expectedWorld);
        foreach(var row in snapshot.Rows)
            if(row is null || !KeyValid(row.Key) || row.Stage is not (Stage.Pending or Stage.Issued) ||
               !ledger.entries.TryAdd(row.Key,row.Stage))return null;
        return ledger;
    }

    internal string Snapshot() => JsonSerializer.Serialize(new Saved(1,world,
        entries.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>new Row(x.Key,x.Value)).ToArray()));

    internal bool TryPrepare(string businessKey,StartStockPolicy.Plan plan) =>
        plan.AllowNativeInitialGoods && KeyValid(businessKey) && entries.Count<MaxRows &&
        entries.TryAdd(businessKey,Stage.Pending);

    internal bool Records(string businessKey) => KeyValid(businessKey)&&entries.ContainsKey(businessKey);

    internal bool TryMarkIssued(string businessKey,bool observedExactIssuance)
    {
        if(!observedExactIssuance || !KeyValid(businessKey) || !entries.TryGetValue(businessKey,out var stage) ||
           stage!=Stage.Pending)return false;
        entries[businessKey]=Stage.Issued;
        return true;
    }
}
