"""Build the standalone Windows application from .NET Framework and KeePassLib source."""
import os
from pathlib import Path
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET
import zlib

HERE = Path(__file__).resolve().parent
BUILD = HERE / "build"
FRAME = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319"
if not FRAME.is_dir():
    FRAME = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework/v4.0.30319"
LIB = HERE / "KeePassLib"
if not LIB.is_dir():
    LIB = HERE.parent / "vendor/KeePass-2.62-Source/KeePassLib"


def icon():
    def rounded(x,y,x0,y0,x1,y1,r):
        if x<x0 or x>=x1 or y<y0 or y>=y1: return False
        cx=min(max(x,x0+r),x1-r); cy=min(max(y,y0+r),y1-r)
        return (x-cx)**2+(y-cy)**2<=r*r
    def key_shape(x,y):
        # Circular bow (ring) centered at (17.7, 11.6)
        d2=(x-17.7)**2+(y-11.6)**2
        if 1.65*1.65 <= d2 <= 3.85*3.85: return True
        # Vertical shaft
        if rounded(x,y,16.65,14.8,18.75,23.8,0.95): return True
        # Two crisp key teeth pointing right
        if rounded(x,y,18.2,18.2,21.7,19.9,0.65): return True
        if rounded(x,y,18.2,21.1,21.1,22.8,0.65): return True
        return False
    def pixel(x,y):
        if not rounded(x,y,0,0,32,32,8.0): return (0,0,0,0)
        t = max(0.0, min(1.0, y / 32.0))
        bg = (round(31*(1-t)+0*t), round(149*(1-t)+95*t), round(255*(1-t)+217*t), 255)
        # Subtle glossy top-edge highlight inside squircle
        if y < 2.2 and rounded(x,y,0.8,0.8,31.2,31.2,7.2) and not rounded(x,y,0.8,1.8,31.2,32.0,7.2):
            bg = (min(255, bg[0]+34), min(255, bg[1]+30), min(255, bg[2]+10), 255)
        # Hardcover notebook body
        if rounded(x,y,6.5,4.6,25.5,27.4,2.6):
            if key_shape(x,y):
                kt = max(0.0, min(1.0, (y - 7.8) / 16.0))
                return (round(255*(1-kt)+230*kt), round(180*(1-kt)+122*kt), round(38*(1-kt)+0*kt), 255)
            if x < 9.9:
                return (214, 234, 255, 255)
            if x < 10.65:
                return (180, 214, 252, 255)
            return (255, 255, 255, 255)
        return bg
    def png(n):
        rows=bytearray()
        ss = 4 if n <= 48 else 2
        inv = 1.0 / (ss * ss)
        for y in range(n):
            rows.append(0)
            for x in range(n):
                r=g=b=a=0
                for dy in range(ss):
                    py=(y+(dy+0.5)/ss)*32.0/n
                    for dx in range(ss):
                        px=(x+(dx+0.5)/ss)*32.0/n
                        c=pixel(px,py)
                        ca=c[3]
                        if ca:
                            r+=c[0]*ca; g+=c[1]*ca; b+=c[2]*ca; a+=ca
                if a:
                    rows.extend([round(r/a), round(g/a), round(b/a), round(a*inv)])
                else:
                    rows.extend([0,0,0,0])
        def chunk(k,b):return struct.pack(">I",len(b))+k+b+struct.pack(">I",zlib.crc32(k+b)&0xffffffff)
        return b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">2I5B",n,n,8,6,0,0,0))+chunk(b"IDAT",zlib.compress(rows,9))+chunk(b"IEND",b"")
    images=[(n,png(n)) for n in (16,32,48,64,128,256)]
    pos=6+16*len(images); entries=[]
    for n,data in images:
        dim = 0 if n >= 256 else n
        entries.append(struct.pack("<4BHHII",dim,dim,0,0,1,32,len(data),pos));pos+=len(data)
    path=BUILD/"accountbook.ico"
    path.write_bytes(struct.pack("<HHH",0,1,len(images))+b"".join(entries)+b"".join(d for n,d in images))
    return path


def compile_app():
    BUILD.mkdir(exist_ok=True)
    tree=ET.parse(LIB/"KeePassLib_N48.csproj")
    sources=[LIB/c.get("Include") for c in tree.findall(".//{*}Compile") if not c.get("Include").endswith("AssemblyInfo.cs")]
    args=["/nologo","/utf8output","/nowarn:1668","/optimize+","/target:winexe","/platform:anycpu","/main:AccountBook.App",
          "/out:"+str(BUILD/"GridCoffer.exe"),"/win32manifest:"+str(HERE/"accountbook.manifest"),"/win32icon:"+str(icon()),
          "/resource:"+str(HERE/"Theme.xaml")+",AccountBook.Theme.xaml",
          "/resource:"+str(HERE/"google.png")+",AccountBook.Google",
          "/resource:"+str(HERE/"github.path")+",AccountBook.GitHub"]
    for dll in ["System.Core","System.Drawing","System.Security","System.Windows.Forms","System.Xml","System.Xaml","Microsoft.VisualBasic"]:
        args.append("/r:"+str(FRAME/(dll+".dll")))
    for dll in ["PresentationCore","PresentationFramework","WindowsBase"]:
        args.append("/r:"+str(FRAME/"WPF"/(dll+".dll")))
    args+=list(map(str,sorted(HERE.glob("*.cs"))))+list(map(str,sources))
    rsp=BUILD/"compile.rsp";rsp.write_text("\n".join('"'+a+'"' for a in args),encoding="utf-8-sig")
    subprocess.run([str(FRAME/"csc.exe"),"@"+str(rsp)],check=True,cwd=HERE)


if __name__=="__main__":
    compile_app()
