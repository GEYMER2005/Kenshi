using System;
var cases=0;
void Check(bool ok,string label){
    if(!ok)throw new InvalidOperationException(label);
    cases++;Console.WriteLine("COLD_CLOCK_CASE "+label);
}
Check(SampledSaveClock.CameraMinute(7,23,59)==11519,"last minute of day");
Check(SampledSaveClock.CameraMinute(8,0,0)==11520,"midnight changes ordinal");
Check(SampledSaveClock.WorldMinute(192-0.000001)==11519,"last fractional second stays on yesterday");
Check(SampledSaveClock.WorldMinute(192+0.000001)==11520,"native restore nudge is still exact midnight");
Check(SampledSaveClock.WorldMinute(194.25-0.000001)==11654,"just before quarter hour");
Check(SampledSaveClock.WorldMinute(194.25+0.000001)==11655,"just after quarter hour");
Check(SampledSaveClock.CameraMinute(8,2,null) is null&&!SampledSaveClock.Matches(null,194.25),"missing CAMERA minute is not zero");
Check(SampledSaveClock.CameraMinute(8,2,60) is null&&SampledSaveClock.CameraMinute(8,24,0) is null,"malformed CAMERA rejected");
Check(SampledSaveClock.WorldMinute(double.NaN) is null&&SampledSaveClock.WorldMinute(double.PositiveInfinity) is null,"nonfinite live clock rejected");
Check(SampledSaveClock.WorldMinute(((double)int.MaxValue+1)*24) is null,"unrepresentable game day rejected");
Check(SampledSaveClock.Matches(11655,194.250001)&&!SampledSaveClock.Matches(11656,194.250001),"independent exact native minute required");
Check(SampledSaveClock.Restorable(11652,11655,11655,11656),"remaining whole-minute lease at cold");
Check(!SampledSaveClock.Restorable(11652,11655,11656,11656),"expiry equality refuses");
Check(!SampledSaveClock.Restorable(11652,11655,11654,11656),"cold clock rollback refuses");
Check(!SampledSaveClock.Restorable(11652,11656,11656,11656),"already expired when saving cannot rearm");
Console.WriteLine($"COLD_CLOCK_END cases={cases} nativeGame=False");

internal static class SampledSaveClock
{
    internal static long? CameraMinute(int? d,int? h,int? m) =>
        d is >=0 && h is >=0 and <24 && m is >=0 and <60
            ? (long)d.Value*1440+h.Value*60+m.Value : null;
    internal static long? WorldMinute(double hours)
    {
        if(!double.IsFinite(hours)||hours<0)return null;
        double d=Math.Floor(hours/24);
        if(d>int.MaxValue)return null;
        double tod=hours%24;
        int h=Math.Min((int)tod,23);
        int m=Math.Min((int)((tod-Math.Floor(tod))*60),59);
        return CameraMinute((int)d,h,m);
    }
    internal static bool Matches(long? independentlyReadCameraMinute,double sampledWorldHours)=>
        independentlyReadCameraMinute is {} m&&WorldMinute(sampledWorldHours)==m;
    // The host provides all ticks independently; this does not authorize or renew a lease.
    internal static bool Restorable(long accepted,long savedWitness,long restoredNow,long immutableExpiry)=>
        accepted>=0&&accepted<=savedWitness&&savedWitness<=restoredNow&&restoredNow<immutableExpiry;
}
