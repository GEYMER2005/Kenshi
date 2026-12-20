using System;
using System.Text;
using static LivingEconomyBridge.ConnectedOrder.OrderEnvelope;
static void P(string label,bool condition){if(!condition)throw new InvalidOperationException(label); Console.WriteLine("PASS "+label);}
var q=new Snapshot(LivingEconomyBridge.ConnectedOrder.OrderEnvelope.Version,Guid.NewGuid(),"exact-lineage",1,15,Phase.Porter,"depot","seller","buyer","porter",2,44,"full-quantity-quote",[new("marker","native-record","variant",2)],null);
var packed=Encode(q)!;
P("deterministic round-trip",Encoding.UTF8.GetString(Encode(Decode(packed,"exact-lineage")!)!)==Encoding.UTF8.GetString(packed));
P("wrong lineage",Decode(packed,"other")==null);
P("oversize",Decode(new byte[Limit+1],"exact-lineage")==null);
P("duplicate field",Decode(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(packed).Replace("\"Schema\":1","\"Schema\":1,\"Schema\":1")),"exact-lineage")==null);
P("unknown field",Decode(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(packed).Replace("\"Schema\":1","\"Schema\":1,\"Unknown\":true")),"exact-lineage")==null);
P("lot quantity does not reconcile",Encode(q with {DeferredUnits=3})==null);
P("duplicate physical tags even with matching totals",Encode(q with {Lots=[new("marker","x","q",1),new("marker","x","q",1)]})==null);
P("wrong terminal price",Encode(q with {State=Phase.Paid,Settlement=new(Guid.NewGuid(),43,15)})==null);
P("receipt not valid in transit",Encode(q with {Settlement=new(Guid.NewGuid(),44,15)})==null);
P("paid marker includes native total exactly",Encode(q with {State=Phase.Paid,Settlement=new(Guid.NewGuid(),44,15)})!=null);
P("backdated envelope rejected",Encode(q with {State=Phase.Paid,Settlement=new(Guid.NewGuid(),44,16)})==null);

P("missing phase is not inferred",Decode(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(packed).Replace("\"State\":2,","")),"exact-lineage")==null);
P("missing price is not free",Decode(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(packed).Replace("\"AgreedCats\":44,","")),"exact-lineage")==null);
