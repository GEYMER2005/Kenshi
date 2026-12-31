#!/usr/bin/env python3
"""Build exact official 0.52 native code with QA seam enabled and excluded; detached synthetic worlds only."""
from pathlib import Path
import argparse,hashlib,os,shutil,subprocess,sys,uuid
root=Path(__file__).resolve().parent
p=argparse.ArgumentParser();p.add_argument('--sdk',type=Path,default=root/'../offline-052/sdk/Meitou-0.52.0-linux-x64');p.add_argument('--source',type=Path,default=root/'../offline-052/source/src/Meitou.Simulation');p.add_argument('--dotnet',type=Path,default=root/'../workshop-fixture-check/runtime/sdk11/dotnet');a=p.parse_args();sdk=a.sdk.resolve();source=a.source.resolve();dot=a.dotnet.resolve()
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(sdk/'Meitou.Simulation.dll')=='46601c3bfb925ef5360c9daa7a6bd3fc96117a34781fb965991953cd28ac4b68'
assert sha(source/'Trading/NpcTrade.cs')=='d3669c325cf1afec2d6e8f0c6282b68d66e3001872f7da9e73fbb5f6089a9021'
run=root/('run-'+uuid.uuid4().hex);run.mkdir();env=os.environ.copy();env.update(DOTNET_CLI_HOME=str(run/'cli'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_CLI_USE_MSBUILD_SERVER='0',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',MSBUILDDISABLENODEREUSE='1')
cfg=root/'NuGet.Config'
def call(name,cmd,cwd):
 with (run/(name+'.txt')).open('wb') as log:subprocess.run([str(x) for x in cmd],cwd=cwd,env=env,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=900)
 print(name,'PASS',flush=True)
common=['-c','Release','-m:1','-p:UseSharedCompilation=false','--disable-build-servers','--configfile',str(cfg),'-p:NuGetAudit=false']
for mode in ('enabled','disabled'):
 d=run/mode;d.mkdir();eng=d/'engine';eng.mkdir()
 for name in ('NativeEngine.csproj','BuildNative.py','CityBudgetQa.cs'):shutil.copyfile(root/'engine'/name,eng/name)
 call(mode+'-splice',[sys.executable,eng/'BuildNative.py',source/'Trading/NpcTrade.cs',eng/'NpcTrade.Patched.cs'],eng)
 call(mode+'-engine',[dot,'build',eng/'NativeEngine.csproj',*common,'-p:SdkDir='+str(sdk),'-p:SourceDir='+str(source),'-p:BudgetQa='+str(mode=='enabled').lower(),'-o',eng/'out'],eng)
 dll=eng/'out/Meitou.Simulation.dll'
 can=d/'canary';can.mkdir()
 for name in ('Canary.csproj','Program.cs'):shutil.copyfile(root/'canary'/name,can/name)
 call(mode+'-canary-build',[dot,'build',can/'Canary.csproj',*common,'-p:SdkDir='+str(sdk),'-p:EngineDll='+str(dll),'-o',can/'out'],can)
 assert sha(dll)==sha(can/'out/Meitou.Simulation.dll'),'stale assembly copy'
 for dep in sdk.glob('*.dll'):
  if not (can/'out'/dep.name).exists():shutil.copyfile(dep,can/'out'/dep.name)
 call(mode+'-result',[dot,can/'out/Canary.dll',can/'fixture.mod',mode],can)
 print((run/(mode+'-result.txt')).read_text().splitlines()[-1],flush=True)
print('PASS independent native city budget canary with default exclusion',run)
