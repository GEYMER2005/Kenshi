using System;
using System.IO;
using Meitou.Modding;
using Meitou.Simulation;

public sealed class ShadowSiblingQa : IMod
{
    const string Audit="connected-custody-shadow-v1", Sibling="audit-unrelated-v1";
    static readonly byte[] A="LEB QA A: validated audit input"u8.ToArray();
    static readonly byte[] B="LEB QA B: ordinary replacement"u8.ToArray();
    static readonly byte[] U="LEB QA U: unregistered sibling"u8.ToArray();
    public void Initialize(ModContext c)
    {
        string? arm=Environment.GetEnvironmentVariable("LEB_SHADOW_QA_ARM");
        if(arm is not ("seed" or "normal" or "error" or "cold-normal" or "cold-error"))
            throw new InvalidOperationException("Explicit isolated QA arm required");
        c.AddSystem(Audit,_=>new Marker(Audit,arm,A,B,c.Log),SystemAnchor.End);
        if(arm=="seed")c.AddSystem(Sibling,_=>new Marker(Sibling,arm,U,U,c.Log),SystemAnchor.End);
    }

    sealed class Marker(string key,string mode,byte[] before,byte[] after,Action<string> log)
        : ITickSystem,IModSaveData
    {
        bool accepted;
        bool announced;
        public void SlowWorld(World w) {
            if(announced || key!=Audit || w.Tick<120 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
                !string.Equals(w.Start.SaveFolder,Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE"),StringComparison.OrdinalIgnoreCase))return;
            announced=true;
            log($"SHADOW_QA_READY pass={mode=="seed" || accepted} mode={mode}");
        }
        public void Read(Stream input)
        {
            ReadOnlySpan<byte> expected=mode=="cold-normal"?after:before;
            Span<byte> actual=stackalloc byte[expected.Length];
            try {
                input.ReadExactly(actual);
                accepted=actual.SequenceEqual(expected)&&input.ReadByte()==-1;
                log($"SHADOW_QA_READ key={key} mode={mode} exact={accepted}");
            } catch(IOException) {
                accepted=false;
                log($"SHADOW_QA_READ key={key} mode={mode} exact=False");
            }
        }
        public void Write(Stream to)
        {
            if(mode=="seed"){to.Write(before);return;}
            if(mode is "cold-normal" or "cold-error")throw new IOException("Cold QA is read-only");
            if(!accepted)throw new IOException("QA input is absent or not exact");
            if(mode=="error"){
                log("SHADOW_QA_INJECT IOException before first payload byte");
                throw new IOException("Controlled shadow sibling QA outage");
            }
            to.Write(after);
            log("SHADOW_QA_WRITE normal replacement");
        }
    }
}
