using LebProducerDiscovery052;
bool Test(bool[] b)=>PatrolCensusGate.Plausible(b[0],b[1],b[2],b[3],b[4],b[5],b[6],b[7],b[8],b[9],b[10]);
var gates=Enumerable.Repeat(true,11).ToArray();if(!Test(gates))throw new Exception("exact hypothetical patrol not recognized");
for(int i=0;i<gates.Length;i++){gates[i]=false;if(Test(gates))throw new Exception("failed independent gate "+i);gates[i]=true;}
Console.WriteLine("PASS 12 detached hypothetical patrol classifier controls; no real native admission");
