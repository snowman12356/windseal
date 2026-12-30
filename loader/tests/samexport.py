# python samexport.py <stand-in folder> <old dxgi.dll> <new dxgi.dll> <work folder>
# exports with both loaders have to be the same, and reading several meshes together has to give the same shapes as one by one
import sys, os, shutil, subprocess, mmap, struct, time, ctypes, threading, hashlib
src, old, new, work = (os.path.abspath(x) for x in sys.argv[1:5]); shutil.rmtree(work, True); H = 632; R = 48; k = ctypes.windll.kernel32; res = {}; IDS = (0xb08e2121, 0xb612206f, 0xa2e8805c, 0xc09be019); bad = []
def play(n, dll):
    d = os.path.join(work, n); shutil.copytree(src, d, ignore=shutil.ignore_patterns('mods', 'wwm_dx12', '*.log', '*.png')); shutil.copy(dll, os.path.join(d, 'dxgi.dll')); os.makedirs(d + r'\mods\Mods'); shutil.copy(src + r'\mods\d3dx.ini', d + r'\mods'); open(d + r'\wwm_dx12.ini', 'w').write('[wwm-dx12]\nmods_dir = %s\\mods\nmods_on = 1\n' % d); mem = 'Local\\WwmSame' + n
    m = mmap.mmap(-1, H + R * 8192, mem); g = lambda o: struct.unpack_from('<I', m, o)[0]; p = lambda o, v: struct.pack_into('<I', m, o, v & 0xffffffff); stop = []
    e = subprocess.Popen([d + r'\wwm.exe', '--commandline-dx12-control=1'], cwd=d, stdout=subprocess.DEVNULL, creationflags=0x08000000, env=dict(os.environ, WWMTOOL_TEST_MEMORY=mem, SIMSTILL='0', SIMFRAMES='1000000', SIMCROWD='1'))
    def beat():
        while not stop: p(12, k.GetTickCount()); time.sleep(.2)
    try:
        t = time.time()
        while time.time() - t < 15 and g(0) != 0x544E5548: time.sleep(.05)
        p(8, 1); threading.Thread(target=beat, daemon=True).start(); time.sleep(2)
        def ask(ib, name):
            o = os.path.join(d, 'out', name); os.makedirs(o); struct.pack_into('<520s', m, 48, o.encode('utf-16le')); p(36, ib); q = g(32) + 1; p(32, q); t = time.time()
            while time.time() - t < 12 and g(40) != q: time.sleep(.03)
            s = time.time() - t
            if g(4) >= 11:   # it saves in a folder of its own
                for f in os.listdir(d + r'\wwm_dx12\export'): shutil.move(os.path.join(d, r'wwm_dx12\export', f), o)
            return o, s
        out = {}
        for i in IDS:
            o, s = ask(i, '%08x' % i); out[i] = {'t' + f[1:19] if f[0] == 't' else f: hashlib.md5(open(os.path.join(o, f), 'rb').read()).hexdigest() for f in sorted(os.listdir(o))}; out[i]['raw'] = open(o + r'\mesh.wwmmesh', 'rb').read()
        if g(4) >= 6:
            for i in range(8192):
                r = struct.unpack_from('<iI', m, H + R * i)
                if r[0] == 2 and r[1] in IDS: p(H + R * i + 44, 4)
            o, s = ask(2, 'many'); print(n, 'together: %s in %.1f s' % (sorted(os.listdir(o)), s))
            for i in IDS:
                a, b = out[i]['raw'], open(os.path.join(o, '%08x.wwmmesh' % i), 'rb').read()
                if a != b: bad.append('%08x together differs from alone (%d and %d bytes)' % (i, len(b), len(a)))
        res[n] = out
    finally: stop.append(1); p(8, 0); time.sleep(.3); e.kill()
T = [threading.Thread(target=play, args=x) for x in (('old', old), ('new', new))]; [t.start() for t in T]; [t.join() for t in T]
for i in IDS: a, b = res['old'][i], res['new'][i]; print('%08x' % i, len(a) - 2, 'pictures', 'same' if a == b else 'DIFFERENT'); a == b or bad.append('%08x differs: %s' % (i, [f for f in set(a) | set(b) if a.get(f) != b.get(f)]))
print('\n'.join(bad) if bad else '== all fine')
