# python hideproof.py <stand-in folder> <"made" folder of the hide test> <work folder>
# plays every mod in "made" in a stand-in of its own and compares the pictures: what one mod hides, its counterpart has to show
import sys, os, shutil, subprocess
from array import array
src, made, work = (os.path.abspath(x) for x in sys.argv[1:4]); names = ['none'] + sorted(os.listdir(made)); shutil.rmtree(work, True); run = []
for n in names:
    d = os.path.join(work, n); os.makedirs(d); mods = os.path.join(work, 'mods ' + n); shutil.copytree(os.path.join(made, n), mods) if n != 'none' else os.makedirs(mods + r'\Mods'); shutil.copy(os.path.join(src, r'mods\d3dx.ini'), mods)
    for f in os.listdir(src):
        p = os.path.join(src, f)
        if f == 'D3D12': shutil.copytree(p, os.path.join(d, f))
        elif os.path.isfile(p) and f.split('.')[-1] in ('exe', 'dll', 'vs', 'ps', 'ib', 'dds'): shutil.copy(p, d)
    open(os.path.join(d, 'wwm_dx12.ini'), 'w').write('[wwm-dx12]\nmods_dir = %s\nmods_on = 1\ndebug = 1\n' % mods)
for i, n in enumerate(names):
    d = os.path.join(work, n); run.append(subprocess.Popen([os.path.join(d, 'wwm.exe'), '--commandline-dx12-control=1'], cwd=d, stdout=open(os.path.join(d, 'out.txt'), 'w'), creationflags=0x08000000, env=dict(os.environ, SIMSTILL='0', SIMFRAMES='300', WWMTOOL_TEST_MEMORY='Local\\WwmProof%d' % i)))
    if i % 4 == 3: [p.wait(50) for p in run]
for p in run: p.wait(50)
def seen(n, f, t, empty):   # the pixels the body covers: left of the small meshes and above the game's own triangle
    a = array(t); a.frombytes(open(os.path.join(work, n, f), 'rb').read()); return {y * 512 + x for y in range(512) for x in range(512) if x < 440 and not (x < 80 and y > 370) and not empty(a[y * 512 + x])}
bad = 0
for f, t, e in (('colour.bin', 'I', lambda v: v >> 24 == 0), ('depth.bin', 'f', lambda v: v == 1)):
    s = {n: seen(n, f, t, e) for n in names}; print(f, {n: len(v) for n, v in s.items()})
    def T(what, ok):
        global bad; bad += not ok; print(('ok    ' if ok else 'BREAK ') + f + ': ' + what)
    T('there is a body', len(s['none']) > 2000)
    for n in ('whole', 'all'): T(n + ' hides all of it', not s[n])
    for a, b in (('one', 'two'), ('few', 'rest')): T(a + ' and ' + b + ' each show some', 0 < len(s[a]) and 0 < len(s[b]) and s[a] != s['none'] != s[b]); T(a + ' and ' + b + ' together are the whole', s[a] | s[b] == s['none'])
    if 'one with a picture' in s: T('the same shape with a picture', s['one with a picture'] == s['one'])
print('== all fine' if not bad else '== %d BROKEN' % bad)
