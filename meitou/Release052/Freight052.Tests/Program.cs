using System;
using System.IO;
using LivingEconomyBridge.Meitou;

static void Is(bool value, string name)
{ if (!value) throw new Exception(name); Console.WriteLine("PASS " + name); }
byte[] plan = new byte[32];
plan[0] = 9;
Freight052Receipt Cold(Freight052Receipt original, byte[] confirmed, bool truncate = false, bool tail = false)
{
    using var s = new MemoryStream();
    original.Write(s, plan);
    if (truncate) s.SetLength(10);
    if (tail) s.WriteByte(0);
    s.Position = 0;
    var reload = new Freight052Receipt(2);
    reload.Read(s, confirmed);
    return reload;
}

var run = new Freight052Receipt(2);
Is(!run.Balances(2,1), "not dispatched never delivers");
run.Dispatch();
Is(!run.Commit(2,1,1,2,2), "reject mint");
Is(!run.Commit(2,1,1,0,2), "reject two-item loss in one-unit transfer");
Is(!run.Commit(2,1,1,1,1), "reject lost warehouse credit");
Is(!run.Commit(2,1,0,2,1), "full warehouse does not advance");
Is(run.Commit(2,1,1,1,2) && run.Delivered==1, "first physical one-unit unload");
var resumed = Cold(run, plan);
Is(resumed.Remaining==1 && resumed.Baseline==1 && resumed.Phase==FreightPhase.EnRoute, "cold resume partial receipt");
Is(!resumed.Balances(2,2) && !resumed.Balances(1,1) && !resumed.Balances(1,3), "reject changed carrier or exact depot balance");
Is(resumed.Commit(1,2,1,0,3) && resumed.Phase==FreightPhase.Done, "last physical unload conserves total");
var done = Cold(resumed, plan);
done.Dispatch();
Is(done.Phase==FreightPhase.Done && !done.Commit(1,3,1,0,4), "completed save cannot be dispatched or credited again");
Is(Cold(run, new byte[32]).Phase==FreightPhase.Frozen, "changed route identity frozen");
Is(Cold(run, plan, truncate:true).Phase==FreightPhase.Frozen, "truncated checkpoint frozen");
Is(Cold(run, plan, tail:true).Phase==FreightPhase.Frozen, "unexpected trailing data frozen");
run.Freeze();
var quarantine = Cold(run,plan);
quarantine.Dispatch();
Is(quarantine.Phase==FreightPhase.Frozen && !quarantine.Commit(1,2,1,0,3), "quarantine survives restart");
