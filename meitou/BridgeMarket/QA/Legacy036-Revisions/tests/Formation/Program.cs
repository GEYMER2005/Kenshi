using System;
using System.IO;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;

const ulong id=14569564241049681921;
var p=new Vector2(-62713.63f,16128.313f);
var f=new FreightFormation(id,p,p);
byte[] Encode(FreightFormation? x){using var s=new MemoryStream();FreightFormation.Write(s,x);return s.ToArray();}
FreightFormation? Decode(byte[] b){using var s=new MemoryStream(b);return FreightFormation.Read(s);}
void C(bool good,string reason){if(!good)throw new Exception(reason);}
var bytes=Encode(f);
C(Decode(bytes)==f,"valid checkpoint");
C(f.Describes(id,p),"same provenance");
C(!f.Describes(id+1,p),"wrong identity");
C(!f.Describes(id,p+new Vector2(30,0)),"different source coordinates");
C(Decode(bytes[..^1]) is null,"truncated checkpoint");
C(Decode(bytes.Append((byte)7).ToArray()) is null,"unknown trailing fields");
C(Decode(Encode(f with{Anchor=new(float.NaN,22)})) is null,"nonfinite anchor");
C(Decode(Encode(f with{SavedLeader=p+new Vector2(200,0)})) is null,"formation discrepant");
Console.WriteLine("PASS 8 native formation checkpoint guards; no game launched");

