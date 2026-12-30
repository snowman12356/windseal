# makes src\tint_shaders.h: python tests\tint_shaders.py <an empty folder>, started in the loader folder
import subprocess,sys,os,glob
K=os.path.dirname(max(glob.glob(os.path.expandvars(r"%ProgramFiles(x86)%\Windows Kits\10\bin\10.*\x64\dxc.exe")))); T=sys.argv[1]   # the newest Windows SDK
COL={"yellow":(1,.8,0),"pink":(1,.04,.5),"green":(.05,1,.1),"orange":(1,.35,0),"blue":(.05,.35,1),"purple":(.55,.1,1)}
out=["#pragma once","// One plain colour for what's picked, into one target and nothing else. Both kinds of shader, since a pipeline can't mix them.",
"// float4 P() : SV_Target<target> { return float4(colour, 1); }    dxc -T ps_6_0 -E P, and fxc /T ps_5_0 /E P",
"// "+"    ".join(f"{i} {k}: {', '.join(map(str,v))}" for i,(k,v) in enumerate(COL.items())),
"// how: 0 as it is, 1 three times as much, for a target that holds light instead of a colour, 2 soft (the fourth root), for see-through things that lie over each other","struct TintCode { unsigned target; int colour, how; bool dxil; const unsigned char *p; size_t n; };"]
tab=[]
for ci,(c,v) in enumerate(COL.items()):
    for t,strong in [(i,0) for i in range(8)]+[(0,1),(0,2)]:
        f=os.path.join(T,"a.hlsl"); open(f,"w").write(f"float4 P() : SV_Target{t} {{ return float4({', '.join(str(round(x*3 if strong==1 else x**.25 if strong==2 else x,4)) for x in v)}, 1); }}")
        for dx in (1,0):
            o=os.path.join(T,"a.bin")
            if os.path.exists(o): os.remove(o)
            cmd=[K+r"\dxc.exe","-nologo","-T","ps_6_0","-E","P","-Qstrip_debug","-Qstrip_reflect","-Fo",o,f] if dx else [K+r"\fxc.exe","/nologo","/T","ps_5_0","/E","P","/Qstrip_reflect","/Qstrip_debug","/Fo",o,f]
            r=subprocess.run(cmd,capture_output=True,text=True)
            if r.returncode: print(r.stdout,r.stderr); sys.exit(1)
            b=open(o,"rb").read(); assert not dx or b[4:20]!=bytes(16),"not signed"
            n=f"g_t_{c}_{t}{['','s','w'][strong]}_{'l' if dx else 'c'}"
            out.append(f"static const unsigned char {n}[]={{{','.join(map(str,b))}}};"); tab.append(f"{{ {t}, {ci}, {strong}, {'true' if dx else 'false'}, {n}, sizeof {n} }}")
out.append("static const TintCode g_tints[]={"+", ".join(tab)+"};")
open("src/tint_shaders.h","w",newline="\n").write("\n".join(out)+"\n"); print(len(tab),os.path.getsize("src/tint_shaders.h"))
