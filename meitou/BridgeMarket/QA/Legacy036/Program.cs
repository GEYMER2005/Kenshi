using System;
using System.IO;
using System.Linq;
using LivingEconomyBridge.Meitou;

const ulong id=12345678;
const string anchor="/tmp/qa/Bridge-QA-Original";
const string sibling="/tmp/qa/Bridge-QA-Restart";
var cfg=new ScopedProcurementOrder(anchor,0,0,"shop","1914-gamedata.base",3,22,35,3,"depot",35,StableCarrier:id);
byte[] Content(bool done,int n,ulong? who,byte? extra=null)
{
    using var s=new MemoryStream();using var w=new BinaryWriter(s);
    w.Write(done);w.Write(n); if(who is ulong persisted)w.Write(persisted);if(extra is byte x)w.Write(x);
    return s.ToArray();
}
(ScopedProcurement Run,byte[] Bytes,string[] Log) Apply(byte[] input)
{
    var traces=new System.Collections.Generic.List<string>();
    var candidate=new ScopedProcurement(cfg,traces.Add);
    using var s=new MemoryStream(input);candidate.Read(s);
    using var o=new MemoryStream();candidate.Write(o);
    return (candidate,o.ToArray(),traces.ToArray());
}
void Eq(bool ok,string m){if(!ok)throw new Exception(m);}
void Reject(byte[] input,string message)
{
    var r=Apply(input);
    Eq(r.Bytes.SequenceEqual(Content(true,0,null)) && !r.Run.CanResumeIn(sibling) && r.Log.Length==1,message);
}
var original=Content(false,2,id);
var resumed=Apply(original);
Eq(resumed.Bytes.SequenceEqual(original) && resumed.Run.CanResumeIn(anchor) && resumed.Run.CanResumeIn(sibling)
   && !resumed.Run.CanResumeIn("/tmp/other/Bridge-QA-Restart"),"partial exact replay");
var complete=Apply(Content(true,0,null));
Eq(complete.Bytes.SequenceEqual(Content(true,0,null)) && complete.Run.CanResumeIn(anchor) && !complete.Run.CanResumeIn(sibling),"completed cannot reopen on sibling");
Eq(Apply([1]).Bytes.SequenceEqual(Content(true,0,null)),"legacy completed flag");
Reject(Content(false,2,id+1),"reject wrong persistent carrier");
Reject(Content(false,2,id,42),"reject trailing unrecognised state");
Reject(Content(false,2,null),"reject missing carrier");
Reject(Content(false,4,id),"reject more cargo than bought");
Reject(Content(true,1,id),"reject completed-but-pending state");
Console.WriteLine("PASS 8 procurement-order persistence/replay checks; no game launched");