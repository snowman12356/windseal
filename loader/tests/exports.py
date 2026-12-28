# compares two export folders
import os,sys,struct,hashlib
for d in sys.argv[1:]:
    print(d.replace('\\','/').split('/')[-2])
    for r,_,f in sorted(os.walk(d)):
        for n in sorted(f):
            b=open(os.path.join(r,n),'rb').read(); h=hashlib.md5(b[48 if n.startswith('t') else 0:]).hexdigest()[:8]
            if n.endswith('mesh'): v=struct.unpack_from('<8I',b,8); o=40+52*v[0]+16*v[1]; print('  ',os.path.basename(r),'mesh elems %d slots %d ib %d/%d parts %d b0 %d moving %d'%v[:7],sorted(struct.unpack_from('<3I',b,o+12*i) for i in range(v[4])),'data',hashlib.md5(b[o+12*v[4]+592*v[5]:]).hexdigest()[:8] if v[5] else hashlib.md5(b[o+12*v[4]+592:]).hexdigest()[:8])
            else: print('  ',os.path.basename(r),n[:3],struct.unpack_from('<4I',b,8),h)
