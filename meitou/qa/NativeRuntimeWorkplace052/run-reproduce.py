#!/usr/bin/env python3
"""Fresh two stock-source-derived compile-gated detached simulator variants. No game or user files."""
from pathlib import Path
import argparse,hashlib,os,shutil,subprocess,sys,uuid
root=Path(__file__).resolve().parent
parser=argparse.ArgumentParser()
parser.add_argument('--sdk',type=Path,default=root/'../offline-052/sdk/Meitou-0.52.0-linux-x64')
parser.add_argument('--source',type=Path,default=root/'../offline-052/source/src/Meitou.Simulation')
parser.add_argument('--dotnet',type=Path,default=root/'../workshop-fixture-check/runtime/sdk11/dotnet')
args=parser.parse_args()
sdk,source,dot=(x.resolve() for x in (args.sdk,args.source,args.dotnet))
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(sdk/'Meitou.Simulation.dll')=='46601c3bfb925ef5360c9daa7a6bd3fc96117a34781fb965991953cd28ac4b68'
for pin in (root/'BASE-SOURCE-SHA256.txt').read_text().splitlines():
    expected,name=pin.split(None,1)
    assert sha(source/name.strip())==expected, 'stock source mismatch '+name
run=root/('run-'+uuid.uuid4().hex)
run.mkdir();env=os.environ.copy();env.update(DOTNET_CLI_HOME=str(run/'cli'),DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_CLI_USE_MSBUILD_SERVER='0',DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1')
cfg=root/'NuGet.Config'
def call(name,args,cwd):
    with (run/(name+'.txt')).open('wb') as log:
        subprocess.run([str(x) for x in args],cwd=cwd,env=env,stdout=log,stderr=subprocess.STDOUT,check=True,timeout=240)
    print(name,'PASS',flush=True)
common=['-c','Release','-p:UseSharedCompilation=false','--disable-build-servers','--configfile',str(cfg)]
fixtures=[]
for mode in ('enabled','disabled'):
    d=run/mode;d.mkdir()
    eng=d/'engine';eng.mkdir()
    for name in ('NativeEngine.csproj','BuildNative.py','RuntimeWorkplace.cs'):shutil.copyfile(root/'engine'/name,eng/name)
    call(mode+'-splice',[sys.executable,eng/'BuildNative.py',source,eng/'Patched'],eng)
    call(mode+'-engine',[dot,'build',eng/'NativeEngine.csproj',*common,'-p:SdkDir='+str(sdk),'-p:SourceDir='+str(source),'-p:RuntimeQa='+str(mode=='enabled').lower(),'-o',eng/'out'],eng)
    dll=eng/'out/Meitou.Simulation.dll'
    can=d/'canary';can.mkdir()
    for name in ('Canary.csproj','Program.cs','RoleSafety.cs'):shutil.copyfile(root/'canary'/name,can/name)
    call(mode+'-canary-build',[dot,'build',can/'Canary.csproj',*common,'-p:SdkDir='+str(sdk),'-p:EngineDll='+str(dll),'-o',can/'out'],can)
    assert sha(dll)==sha(can/'out/Meitou.Simulation.dll'),'stale assembly copy'
    fcs=d/'synthetic.mod';fixtures.append(fcs)
    call(mode+'-result',[dot,can/'out/Canary.dll',fcs],can)
assert sha(fixtures[0])==sha(fixtures[1]),'fixture not byte identical'
print('PASS paired actual native runtime workplace; byte-identical FCS',sha(fixtures[0]),'output',run)
