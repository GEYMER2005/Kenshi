#!/usr/bin/env python3
"""Fresh official source builds of independent same-world native managed shop canary, no actual game."""
from pathlib import Path
import argparse,hashlib,os,shutil,subprocess,sys,uuid
root=Path(__file__).resolve().parent
p=argparse.ArgumentParser();p.add_argument('--sdk',type=Path,default=root/'../offline-052/sdk/Meitou-0.52.0-linux-x64');p.add_argument('--source',type=Path,default=root/'../offline-052/source/src/Meitou.Simulation');p.add_argument('--dotnet',type=Path,default=root/'../workshop-fixture-check/runtime/sdk11/dotnet');a=p.parse_args();sdk=a.sdk.resolve();source=a.source.resolve();dot=a.dotnet.resolve()
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(sdk/'Meitou.Simulation.dll')=='46601c3bfb925ef5360c9daa7a6bd3fc96117a34781fb965991953cd28ac4b68'
assert sha(source/'Trading/TradeSystem.cs')=='d7203434f916ef0523bf18a4cc7ae889be1a201c00d882c9b3c3b5f0472aec84'
run=root/('run-'+uuid.uuid4().hex);run.mkdir();env=os.environ.copy();env.update(DOTNET_CLI_HOME=str(run/'cli'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_CLI_USE_MSBUILD_SERVER='0',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',MSBUILDDISABLENODEREUSE='1')
cfg=root/'NuGet.Config'
def call(name,cmd,cwd):
 with (run/(name+'.txt')).open('wb') as log:subprocess.run([str(x) for x in cmd],cwd=cwd,env=env,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=240)
 print(name,'PASS',flush=True)
common=['-c','Release','-m:1','-p:UseSharedCompilation=false','--disable-build-servers','--configfile',str(cfg),'-p:NuGetAudit=false']
dlls=[]
for mode in ('enabled','disabled'):
 d=run/mode;d.mkdir();eng=d/'engine';eng.mkdir()
 for name in ('NativeEngine.csproj','BuildNative.py','ManagedRestockQa.cs','NativePlainTransfer.cs'):shutil.copyfile(root/'engine'/name,eng/name)
 call(mode+'-splice',[sys.executable,eng/'BuildNative.py',source/'Trading/TradeSystem.cs',eng/'TradeSystem.Patched.cs'],eng)
 call(mode+'-engine',[dot,'build',eng/'NativeEngine.csproj',*common,'-p:SdkDir='+str(sdk),'-p:SourceDir='+str(source),'-p:RestockQa='+str(mode=='enabled').lower(),'-o',eng/'out'],eng)
 dlls.append(eng/'out/Meitou.Simulation.dll')
 if mode=='enabled':
  can=d/'canary';can.mkdir()
  for name in ('Canary.csproj','Program.cs','NativePlainTransfer.cs'):shutil.copyfile(root/'canary'/name,can/name)
  call('canary-build',[dot,'build',can/'Canary.csproj',*common,'-p:SdkDir='+str(sdk),'-p:EngineDll='+str(dlls[0]),'-o',can/'out'],can)
  assert sha(dlls[0])==sha(can/'out/Meitou.Simulation.dll'),'stale assembly copy'
  fixture=can/('synthetic-restock-multishop-'+uuid.uuid4().hex)
  call('canary-result',[dot,can/'out/Canary.dll',fixture],can)
  assert (run/'canary-result.txt').read_text().splitlines()[-1]=='PASS 41 actual native independent managed-shop checks; no game.'
pedir=run/'pe';pedir.mkdir()
for name in ('Pe.csproj','Program.cs'):shutil.copyfile(root/'pe'/name,pedir/name)
call('pe-build',[dot,'build',pedir/'Pe.csproj',*common,'-o',pedir/'out'],pedir)
call('pe-result',[dot,pedir/'out/Pe.dll',*dlls],pedir)
assert (run/'pe-result.txt').read_text().count('PASS PE ')==2
print('PASS independent same-world native managed-shop canary and compiled-out default',run)
