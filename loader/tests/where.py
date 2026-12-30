"""Turns places in a log or a problem report, such as dxgi.dll+0x1a2b, into lines of the loader's source.

  python where.py <log or report>            all of them in that file
  python where.py dxgi.dll+0x1a2b ...        only these
  -pdb <dxgi.pdb>                            another version's; else ..\\built\\dxgi <version>.pdb, by the version in the log, or built\\dxgi.pdb

The dxgi.dll has to be next to the .pdb, under the same name. Only for reading: nothing is started.
"""
import ctypes as C, os, re, struct, sys
from ctypes import wintypes as W

here = os.path.dirname(os.path.abspath(__file__))
built = os.path.join(here, "..", "built")


class Symbol(C.Structure):
    _fields_ = [("size", W.ULONG), ("type", W.ULONG), ("r", C.c_uint64 * 2), ("index", W.ULONG), ("len", W.ULONG), ("base", C.c_uint64), ("flags", W.ULONG),
                ("value", C.c_uint64), ("addr", C.c_uint64), ("reg", W.ULONG), ("scope", W.ULONG), ("tag", W.ULONG), ("nlen", W.ULONG), ("max", W.ULONG),
                ("name", C.c_char * 1024)]


class Line(C.Structure):
    _fields_ = [("size", W.DWORD), ("key", C.c_void_p), ("line", W.DWORD), ("file", C.c_char_p), ("addr", C.c_uint64)]


def stamp(dll):   # the build number the loader writes in its log
    b = open(dll, "rb").read(4096)
    return struct.unpack_from("<I", b, struct.unpack_from("<I", b, 60)[0] + 8)[0]


def main(a):
    pdb = None
    if "-pdb" in a:
        i = a.index("-pdb")
        pdb = a[i + 1]
        del a[i:i + 2]
    if not a:
        sys.exit(__doc__)
    text = open(a[0], encoding="utf-8", errors="replace").read() if os.path.isfile(a[0]) else " ".join(a)
    m = re.search(r"Windseal loader (\d+\.\d+)(?:, build ([0-9a-f]{8}))?", text)
    if not pdb:
        pdb = os.path.join(built, f"dxgi {m[1]}.pdb") if m else ""
        if not os.path.isfile(pdb):
            pdb = os.path.join(built, "dxgi.pdb")
    dll = pdb[:-4] + ".dll"
    if not os.path.isfile(pdb) or not os.path.isfile(dll):
        sys.exit("needs " + pdb + " and the .dll beside it")
    if m and m[2] and int(m[2], 16) != stamp(dll):
        print(f"! the log is from build {m[2]}, this .pdb from {stamp(dll):08x}: the lines below are probably wrong\n")
    h, d = C.c_void_p(1), C.WinDLL("dbghelp")
    d.SymInitialize.argtypes = [C.c_void_p, C.c_char_p, W.BOOL]
    d.SymLoadModuleEx.argtypes = [C.c_void_p, C.c_void_p, C.c_char_p, C.c_char_p, C.c_uint64, W.DWORD, C.c_void_p, W.DWORD]
    d.SymLoadModuleEx.restype = C.c_uint64
    d.SymFromAddr.argtypes = [C.c_void_p, C.c_uint64, C.POINTER(C.c_uint64), C.POINTER(Symbol)]
    d.SymGetLineFromAddr64.argtypes = [C.c_void_p, C.c_uint64, C.POINTER(W.DWORD), C.POINTER(Line)]
    d.SymSetOptions(0x12)   # undecorated names, line numbers
    d.SymInitialize(h, None, False)
    base = 0x180000000
    if not d.SymLoadModuleEx(h, None, os.path.abspath(pdb).encode("mbcs"), None, base, 0x4000000, None, 0):
        sys.exit("can't read " + pdb)

    def where(o):
        s, away, col, l = Symbol(), C.c_uint64(), W.DWORD(), Line()
        s.size, s.max, l.size = 88, 1000, C.sizeof(Line)
        n = s.name.decode() if d.SymFromAddr(h, base + o, C.byref(away), C.byref(s)) else "?"
        f = f"{os.path.basename(l.file.decode())}:{l.line}" if d.SymGetLineFromAddr64(h, base + o, C.byref(col), C.byref(l)) else ""
        return f"{n}  {f}"

    for t in text.splitlines():
        l = re.findall(r"(\S+?)\+0x([0-9a-f]+)", t)
        if not l:
            continue
        print(t.split("] ")[0][-14:] if "] " in t else "")
        for i, (mod, o) in enumerate(l):
            # callers are written down as the place to come back to, which is one step past the call
            back = 1 if i and "called from" in t else 0
            print(f"  {mod}+0x{o:<8} " + (where(int(o, 16) - back) if mod.lower() in ("dxgi.dll", os.path.basename(dll).lower()) else ""))


main(sys.argv[1:])
