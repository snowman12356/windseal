// for tint.cpp: a square with a hole in its right half, into seven targets like the real game's
struct I { float4 p : SV_Position; float2 u : UV; };
I V(float3 p : POSITION) { I o; o.p = float4(p, 1); o.u = p.xy; return o; }
struct O { float4 a : SV_Target0; float4 dir : SV_Target1; float4 m : SV_Target2; float4 n : SV_Target3; float4 colour : SV_Target4; float z : SV_Target5; float2 speed : SV_Target6; };
O P(I i) {
    if (i.u.x > 0)
        discard;
    O o;
    o.a = float4(.2, .1, .3, 1); o.dir = float4(.5, -.25, .75, 0); o.m = float4(.1, .6, .9, .4); o.n = .7; o.colour = float4(.1, .2, .4, .3); o.z = .5; o.speed = float2(.1, -.2);
    return o;
}
float2 S(I i) : SV_Target { return float2(.1, -.2); }
float4 L(I i) : SV_Target { return float4(50, 40, 60, 1); }   // light, far brighter than 1
