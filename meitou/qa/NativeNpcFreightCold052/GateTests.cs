using System;
using System.Numerics;
using LebNpcFreightCold052;
static void Must(bool result){if(!result)throw new Exception("gate assertion failed");}
Vector3 origin=new(0,0,0), first=new(27,0,0), parked=new(27.5f,0,0);
Must(CustodyGate.Cut(origin,first,parked,true));
Must(!CustodyGate.Cut(origin,origin,origin,true));
Must(!CustodyGate.Cut(origin,new(24,0,0),first,true));
Must(!CustodyGate.Cut(origin,first,new(40,0,0),true));
Must(!CustodyGate.Cut(origin,first,parked,false));
Must(!CustodyGate.Cut(origin,first,new(float.NaN,0,0),true));
Must(CustodyGate.ColdAnchor(parked,first));
Must(!CustodyGate.ColdAnchor(parked,origin));
Must(!CustodyGate.ColdAnchor(parked,new(27.5f,4,0)));
Console.WriteLine("PASS 9 motion/idle/cold-XYZ controls");
