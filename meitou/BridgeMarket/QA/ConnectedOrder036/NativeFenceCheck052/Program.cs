using System;
using Stage = LivingEconomyBridge.ConnectedOrder.NativeFenceTransaction;

const string Prior = "previous commit";
const string Hold = "in-flight native record";
const string Commit = "confirmed native record";
int checks=0;
void Require(bool condition,string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
    Console.WriteLine("CUSTODY_FENCE_052_ASSERT "+name);
}

string? value=Prior;
int calls=0;
var result=Stage.Attest(x=>value=x,()=>value,Hold,Commit,()=>
{
    Require(value==Hold,"HOLD readback precedes native mutation");
    calls++;
    return true;
});
Require(result==Stage.Outcome.Committed && calls==1 && value==Commit,"one witnessed commit");

value=Prior;calls=0;
result=Stage.Attest(_=>{},()=>value,Hold,Commit,()=>{calls++;return true;});
Require(result==Stage.Outcome.HoldNotWitnessed && calls==0 && value==Prior,"silent HOLD refusal never mutates");

value=Prior;calls=0;
result=Stage.Attest(x=>value=x+" altered",()=>value,Hold,Commit,()=>{calls++;return true;});
Require(result==Stage.Outcome.HoldNotWitnessed && calls==0,"altered HOLD never mutates");

value=Prior;
result=Stage.Attest(x=>value=x,()=>value,Hold,Commit,()=>false);
Require(result==Stage.Outcome.MutationNotAttested && value==Hold,"uncertain mutation remains quarantined");

value=Prior;
result=Stage.Attest(x=>{if(x!=Commit)value=x;},()=>value,Hold,Commit,()=>true);
Require(result==Stage.Outcome.CommitNotWitnessed&&value==Hold,"silent commit refusal retains HOLD");

value=Prior;int attempts=0;
result=Stage.Attest(x=>{attempts++;value=x;},()=>value,Hold,Commit,()=>{value="replaced";return true;});
Require(result==Stage.Outcome.CommitNotWitnessed&&attempts==1&&value=="replaced","replaced HOLD is not overwritten or certified");

value=null;
Require(!Stage.PutExact(_=>{},()=>value,Prior)&&value is null,"genesis remains unbound after refused marker");

Console.WriteLine($"CUSTODY_FENCE_052_END checks={checks}; structuralOnly=True");
