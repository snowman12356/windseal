import sys
R=sys.argv[1]; from array import array
def rd(n,f,t): a=array(t); a.frombytes(open(f'{R}/{n}/{f}','rb').read()); return a
def cmp(a,b):
    x,y=rd(a,'depth.bin','f'),rd(b,'depth.bin','f'); c,d=rd(a,'colour.bin','I'),rd(b,'colour.bin','I'); print(f'{a} / {b}: outline differs on {sum((p!=1)!=(q!=1) for p,q in zip(x,y))} of {sum(p!=1 for p in x)} pixels, colour on {sum(p!=q for p,q in zip(c,d))}')
for i in range(2,len(sys.argv),2): cmp(sys.argv[i],sys.argv[i+1])
def depth(a,b):
    x,y=rd(a,'depth.bin','f'),rd(b,'depth.bin','f'); d=[abs(p-q) for p,q in zip(x,y)]; print(f'{a} / {b}: depth differs on {sum(v>1e-6 for v in d)} pixels, most {max(d):.6f}')
for i in range(2,len(sys.argv),2): depth(sys.argv[i],sys.argv[i+1])
