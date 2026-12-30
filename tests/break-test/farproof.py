# python farproof.py <stand-in folder> <"made" folder of the farlive test> <work folder>
# plays the mods in a stand-in of their own and compares the pictures: a shape carried over to a far-away mesh has to look like the same edit made on that mesh itself
import sys, os, shutil, subprocess
from array import array
src, made, work = (os.path.abspath(x) for x in sys.argv[1:4]); names = ['none'] + sorted(os.listdir(made)); shutil.rmtree(work, True); run = []
for i, n in enumerate(names):
    d = os.path.join(work, n); os.makedirs(d); mods = os.path.join(work, 'mods ' + n); shutil.copytree(os.path.join(made, n), mods) if n != 'none' else os.makedirs(mods + r'\Mods'); shutil.copy(os.path.join(src, r'mods\d3dx.ini'), mods)
    for f in os.listdir(src):
        p = os.path.join(src, f)
        if f == 'D3D12': shutil.copytree(p, os.path.join(d, f))
        elif os.path.isfile(p) and f.split('.')[-1] in ('exe', 'dll', 'vs', 'ps', 'ib', 'dds'): shutil.copy(p, d)
    open(os.path.join(d, 'wwm_dx12.ini'), 'w').write('[wwm-dx12]\nmods_dir = %s\nmods_on = 1\ndebug = 1\n' % mods)
    run.append(subprocess.Popen([os.path.join(d, 'wwm.exe'), '--commandline-dx12-control=1'], cwd=d, stdout=open(os.path.join(d, 'out.txt'), 'w'), creationflags=0x08000000, env=dict(os.environ, SIMSTILL='0', SIMFRAMES='300', WWMTOOL_TEST_MEMORY='Local\\WwmFar%d' % i)))
for p in run: p.wait(50)
def seen(n, f, t, empty):
    a = array(t); a.frombytes(open(os.path.join(work, n, f), 'rb').read()); return {y * 512 + x for y in range(512) for x in range(512) if x < 440 and not (x < 80 and y > 370) and not empty(a[y * 512 + x])}
bad = 0
for f, t, e in (('colour.bin', 'I', lambda v: v >> 24 == 0), ('depth.bin', 'f', lambda v: v == 1)):
    s = {n: seen(n, f, t, e) for n in names}; print(f, {n: len(v) for n, v in s.items()})
    def T(what, ok):
        global bad; bad += not ok; print(('ok    ' if ok else 'BREAK ') + f + ': ' + what)
    a, b, o = s['Carried'], s['Direct'], s['none']; off = len(a ^ b)
    T('there is a body', len(o) > 2000)
    T('the edit is seen: %d pixels differ from the original' % len(a ^ o), len(a ^ o) > len(o) * .05)
    T('carried over looks like made on it: %d pixels differ' % off, off <= len(b) * .005)
print('== all fine' if not bad else '== %d BROKEN' % bad)
