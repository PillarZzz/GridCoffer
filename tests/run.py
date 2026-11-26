"""Run the WPF interaction tests on a private Windows desktop with its own clipboard."""
import ctypes as c
from ctypes import wintypes as wt
from pathlib import Path
import shutil
import subprocess
import sys
import time
import uuid
import os
import hashlib

HERE=Path(__file__).resolve().parent
APP=HERE.parent
U=c.WinDLL('user32',use_last_error=True)
K=c.WinDLL('kernel32',use_last_error=True)
H=wt.HANDLE
def api(lib,name,ret,*args):
    f=getattr(lib,name);f.restype=ret;f.argtypes=args;return f
def checked(x):
    if not x:raise c.WinError(c.get_last_error())
    return x
class Startup(c.Structure):
    _fields_=[("cb",wt.DWORD),("reserved",wt.LPWSTR),("desktop",wt.LPWSTR),("title",wt.LPWSTR),
              *[(x,wt.DWORD)for x in ("x","y","w","h","cx","cy","fill","flags")],("show",wt.WORD),
              ("reserved2",wt.WORD),("padding",c.c_void_p),("stdin",H),("stdout",H),("stderr",H)]
class Process(c.Structure):
    _fields_=[("process",H),("thread",H),("pid",wt.DWORD),("tid",wt.DWORD)]

def main():
    fixture=HERE/("run-"+uuid.uuid4().hex[:10]);fixture.mkdir()
    new=APP/"build/GridCoffer.exe"
    if not new.is_file():
        raise SystemExit("Build GridCoffer with build.py before running tests.")
    old=Path(sys.argv[1]).resolve(strict=True) if len(sys.argv)>1 else None
    exe=HERE/"Checks.exe"
    frame=Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319"
    if not frame.is_dir():frame=Path(os.environ["WINDIR"])/"Microsoft.NET/Framework/v4.0.30319"
    subprocess.run([str(frame/"csc.exe"),"/nologo","/utf8output","/nowarn:1668","/target:exe","/out:"+str(exe),"/r:System.Xaml.dll",
                    *["/r:"+str(frame/"WPF"/(lib+".dll")) for lib in ("PresentationCore","PresentationFramework","WindowsBase")],str(HERE/"Checks.cs")],check=True)
    print("Fixture",fixture.name,flush=True)
    orig=checked(api(U,"GetProcessWindowStation",H)())
    create=api(U,"CreateWindowStationW",H,wt.LPCWSTR,wt.DWORD,wt.DWORD,c.c_void_p)
    station=create("AccountBookQA"+uuid.uuid4().hex[:10],0,0x02000000,None) or checked(create(None,0,0x02000000,None))
    label=c.create_unicode_buffer(256)
    checked(api(U,"GetUserObjectInformationW",wt.BOOL,H,c.c_int,c.c_void_p,wt.DWORD,c.c_void_p)(station,2,label,c.sizeof(label),None))
    if label.value.lower()=="winsta0":raise RuntimeError("Need a separate clipboard")
    switch=api(U,"SetProcessWindowStation",wt.BOOL,H);checked(switch(station))
    dn="Test"+uuid.uuid4().hex[:10]
    desk=checked(api(U,"CreateDesktopW",H,wt.LPCWSTR,c.c_void_p,c.c_void_p,wt.DWORD,wt.DWORD,c.c_void_p)(dn,None,None,0,0x02000000,None))
    close=api(K,"CloseHandle",wt.BOOL,H);wait=api(K,"WaitForSingleObject",wt.DWORD,H,wt.DWORD)
    launch=api(K,"CreateProcessW",wt.BOOL,wt.LPCWSTR,wt.LPWSTR,c.c_void_p,c.c_void_p,wt.BOOL,wt.DWORD,c.c_void_p,wt.LPCWSTR,c.POINTER(Startup),c.POINTER(Process))
    try:
        seed=('seed-legacy',old) if old else ('seed',new)
        for mode,assembly in [seed,('verify',new)]:
            proc=Process();si=Startup();si.cb=c.sizeof(si);si.flags=1;si.show=0;si.desktop=label.value+"\\"+dn
            line=c.create_unicode_buffer(subprocess.list2cmdline(list(map(str,(exe,mode,fixture,assembly)))))
            checked(launch(str(exe),line,None,None,False,0x08000000,None,str(fixture),c.byref(si),c.byref(proc)))
            close(proc.thread)
            try:
                if wait(proc.process,110000)!=0:
                    api(K,"TerminateProcess",wt.BOOL,H,wt.UINT)(proc.process,122);raise TimeoutError(mode)
                code=wt.DWORD();checked(api(K,"GetExitCodeProcess",wt.BOOL,H,c.POINTER(wt.DWORD))(proc.process,c.byref(code)))
                log=fixture/"checks.txt"
                if log.exists():print(log.read_text(encoding='utf-8-sig'),flush=True)
                if code.value:raise SystemExit(f"{mode} failed, child exit {code.value:#x}")
            finally:close(proc.process)
        if not (fixture/"user-instance-running").exists():
            smoke=Process();cmd=c.create_unicode_buffer(subprocess.list2cmdline([str(new)]))
            checked(launch(str(new),cmd,None,None,False,0,None,str(fixture),c.byref(si),c.byref(smoke)))
            close(smoke.thread)
            cbtype=c.WINFUNCTYPE(wt.BOOL,wt.HWND,wt.LPARAM)
            enum=api(U,"EnumDesktopWindows",wt.BOOL,H,cbtype,wt.LPARAM)
            owner=api(U,"GetWindowThreadProcessId",wt.DWORD,wt.HWND,c.POINTER(wt.DWORD))
            title=api(U,"GetWindowTextW",c.c_int,wt.HWND,wt.LPWSTR,c.c_int)
            post=api(U,"PostMessageW",wt.BOOL,wt.HWND,wt.UINT,wt.WPARAM,wt.LPARAM)
            seen=[]
            @cbtype
            def match(hwnd,_):
                pid=wt.DWORD();owner(hwnd,c.byref(pid))
                if pid.value==smoke.pid:
                    text=c.create_unicode_buffer(120);title(hwnd,text,len(text))
                    if text.value=="方格匣":seen.append(hwnd)
                return True
            try:
                end=time.monotonic()+12
                while not seen and time.monotonic()<end and wait(smoke.process,75)==258:enum(desk,match,0)
                if not seen:raise RuntimeError("Shipping window did not open")
                post(seen[0],0x0010,0,0)
                if wait(smoke.process,5000)!=0:raise RuntimeError("Shipping window did not close")
                print("PASS production EXE launch and close",flush=True)
            finally:
                if wait(smoke.process,0)==258:api(K,"TerminateProcess",wt.BOOL,H,wt.UINT)(smoke.process,122)
                close(smoke.process)
    finally:
        switch(orig);api(U,"CloseDesktop",wt.BOOL,H)(desk);api(U,"CloseWindowStation",wt.BOOL,H)(station)
    (fixture/"tested.sha256").write_text(hashlib.sha256(new.read_bytes()).hexdigest(),encoding="ascii")

if __name__=="__main__":main()
