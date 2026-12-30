# acts as Windseal: python client.py <shared memory name> <export folder>
import mmap,struct,time,ctypes,os,sys,threading
H=632; R=48; k=ctypes.windll.kernel32; m=mmap.mmap(-1,H+R*8192,sys.argv[1]); g=lambda o:struct.unpack_from('<I',m,o)[0]; p=lambda o,v:struct.pack_into('<I',m,o,v&0xffffffff); stop=False
def beat():
    while not stop: p(12,k.GetTickCount()); time.sleep(.2)
def rows(): return [(i,)+r[1:] for i in range(8192) for r in [struct.unpack_from('<iIIIQQiiII',m,H+R*i)] if r[0]==2]
t0=time.time()
while time.time()-t0<15 and g(0)!=0x544E5548: time.sleep(.05)
p(8,1); threading.Thread(target=beat,daemon=True).start(); time.sleep(2.5); L=rows(); print('version',g(4),'rows',len(L))
for r in sorted(L,key=lambda r:(r[1],r[3],r[4])): print('  mesh %08x count %d vs %016x ps %016x draws %d'%(r[1],r[3],r[4],r[5],max(r[6],r[7])))
flag=lambda f:[p(H+R*r[0]+44,f(r)) for r in L]
print('BLINK body',k.GetTickCount()); flag(lambda r:int(r[1]==0xb08e2121)); time.sleep(1.3); flag(lambda r:2 if r[5] else 0); time.sleep(.8)
d=os.path.abspath(sys.argv[2]); os.makedirs(d,exist_ok=True)
for ib in (0xb08e2121,0xb612206f):
    e=os.path.join(d,'%08x'%ib); os.makedirs(e,exist_ok=True); struct.pack_into('<520s',m,48,e.encode('utf-16le')); p(36,ib); s=g(32)+1; p(32,s); t=time.time()
    while time.time()-t<8 and g(40)!=s: time.sleep(.05)
    own=struct.unpack_from('<520s',m,48)[0].decode('utf-16le').split('\0')[0]   # since version 11 the loader has a folder of its own
    if g(4)>=11:
        for f in os.listdir(own): os.replace(os.path.join(own,f),os.path.join(e,f))
    print('export %08x done %s pictures %d'%(ib,g(40)==s,g(44)))
q=g(568)+1; p(568,q); time.sleep(.6); print('reload answered',g(572)==q); stop=True; p(8,0)
