import hashlib
from pathlib import Path
import struct
import sys

A=b"LEB QA A: validated audit input"
B=b"LEB QA B: ordinary replacement"
U=b"LEB QA U: unregistered sibling"
audit="connected-custody-shadow-v1"
sibling="audit-unrelated-v1"

def read(file):
    with file.open("rb") as f:
        def pull(size):
            value=f.read(size)
            if len(value)!=size:
                raise ValueError(f"{file}: truncated")
            return value
        def i32():
            return struct.unpack("<i",pull(4))[0]
        if pull(4)!=b"MTMD" or i32()!=1:
            raise ValueError(f"{file}: bad magic/version")
        count=i32()
        if not 1<=count<=64:
            raise ValueError("invalid number of sections")
        out={}
        for _ in range(count):
            length=0
            for shift in range(0,35,7):
                b=pull(1)[0]
                length|=(b&127)<<shift
                if b<128:
                    break
            else:
                raise ValueError("invalid section length")
            if not 1<=length<=256:
                raise ValueError("invalid section name")
            name=pull(length).decode("utf-8","strict")
            size=i32()
            if name in out or not 0<=size<=131072:
                raise ValueError("duplicate or oversized section")
            out[name]=pull(size)
        if f.read(1):
            raise ValueError("trailing bytes")
        return out

if len(sys.argv)!=4:
    sys.exit("usage: verify.py seed.dat normal.dat error.dat")
files=list(map(Path,sys.argv[1:]))
rows=list(map(read,files))
seed,normal,error=rows
assert seed=={audit:A,sibling:U}, "seed invalid"
assert normal=={audit:B,sibling:U}, "successful save dropped/changed sibling or skipped audit replacement"
assert error==seed, "failing writer dropped/changed previously persisted sections"
for file,row in zip(files,rows):
    print(file.name,hashlib.sha256(file.read_bytes()).hexdigest())
    for name,payload in sorted(row.items()):
        print(name,len(payload),hashlib.sha256(payload).hexdigest())
print("SHADOW_QA_CONTAINER_END pass=True siblingPreservedNormalAndError=True")
