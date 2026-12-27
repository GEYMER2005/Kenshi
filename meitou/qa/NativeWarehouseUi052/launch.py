import ctypes,sys
from pathlib import Path
w=Path(__file__).parent
exe=w/'harness.exe'
host=ctypes.WinDLL(str(w/'hostfxr.dll'))
fn=host.hostfxr_main_startupinfo
fn.argtypes=[ctypes.c_int,ctypes.POINTER(ctypes.c_wchar_p),ctypes.c_wchar_p,ctypes.c_wchar_p,ctypes.c_wchar_p]
fn.restype=ctypes.c_int
args=(ctypes.c_wchar_p*1)(str(exe))
sys.exit(fn(1,args,str(exe),str(w),str(w/'Harness.dll')))
