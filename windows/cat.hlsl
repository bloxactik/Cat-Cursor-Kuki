// The Mac shader, in HLSL.
struct Prim { float4 a, b, sh, up, info; };
struct U { float4 view, headC, headF, headL, headU, fur, fur2, eye, pupil, outline, lineC, inner, acc, p1, p2, hairBounds, pile, zones, finish, sweep, toyPlane, faceOptions, bounds, bodyOrigin, bodyF, bodyU, bodySide, patches, p3; };
Texture2D<float4> sprite : register(t0);
cbuffer C0 : register(b0) { U u; };
cbuffer C1 : register(b1) { Prim pr[100]; };
float4 vs(uint i : SV_VertexID) : SV_Position { float2 p = float2(i & 2, (i << 1) & 2); return float4(p * 2 - 1, 0, 1); }

float cross2(float2 a, float2 b) { return a.x * b.y - a.y * b.x; }
// Exact distance to a capsule whose ends have different radii.
float cone(float2 p, float2 a, float2 b, float ra, float rb) {
    float2 ba = b - a; float l2 = dot(ba, ba), dr = ra - rb;
    if (l2 <= dr * dr + 1e-4) return min(length(p - a) - ra, length(p - b) - rb);
    float l = sqrt(l2); float2 d = ba / l, q = p - a; float2 w = float2(abs(cross2(d, q)), dot(d, q));
    float s = dr / l, c = sqrt(1 - s * s), k = dot(w, float2(-s, c));
    if (k < 0) return length(w) - ra;
    if (k > c * l) return length(w - float2(0, l)) - rb;
    return dot(w, float2(c, s)) - ra;
}
float smin(float a, float b, float k) { if (k < .01) return min(a, b); float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * .25; }
float cover(float d, float aa) { return clamp(.5 - d / aa, 0.0, 1.0); }
float hash(float2 p) { return frac(sin(dot(p, float2(41.3, 289.1))) * 43758.5); }

// The skin is the envelope of spheres spanning the bone. Maximize the
// front surface along its axis, even for a bone pointing at the camera.
float frontDepth(float2 p, Prim q, out float hit) {
    float4 v = q.b-q.a;
    float2 x = p-q.a.xy;
    float A = dot(v.xy,v.xy)-v.w*v.w;
    float B = dot(x,v.xy)+q.a.w*v.w;
    float C = q.a.w*q.a.w-dot(x,x);
    float endH = C + 2*B-A;
    float za = C >= 0 ? q.a.z+sqrt(max(0,C)) : -10000;
    float zb = endH >= 0 ? q.b.z+sqrt(max(0,endH)) : -10000;
    hit = zb>za ? 1:0;
    float z = max(za,zb);
    float denom = A+v.z*v.z;
    float disc=B*B+A*C;
    if(denom>1e-6 && disc>0) {
        float h=sqrt(disc/denom);
        float k=v.z*h;
        // Rationalize the root if its two terms would cancel.
        float t = B*k<0 ? (B*B-v.z*v.z*C)/(denom*(B-k)) : (B+k)/(abs(A)<1e-7?1e-7:A);
        if (t>0 && t<1) {
            float hh=C+t*(2*B-A*t);
            float candidate=q.a.z+t*v.z+sqrt(max(0,hh));
            if (hh>=0 && candidate>z) {z=candidate;hit=t;}
        }
    }
    return z;
}

// Evaluate two bands of combed tufts in the moving part's own frame.
// Lattice values are stable under rotation and independent of time and pixel size.
float weave(float2 p) {
    float2 b=floor(p), f=frac(p);
    f=f*f*(3-2*f);
    float4 n=dot(b,float2(17,113))+float4(0,17,113,130);
    n=frac(n*.1031); n*=n+33.33; n=frac(n*(n+n));
    return lerp(lerp(n.x,n.y,f.x),lerp(n.z,n.w,f.x),f.y);
}
void groom(int part, float3 body, float3 face, float3 norm, float T, float radius,
           inout float3 rgb, inout float dist, inout float feather, float outlineD) {
    float len=u.pile.x, density=u.pile.y, lift=u.pile.z, soft=u.pile.w;
    float scatter=u.finish.x, seed=u.finish.y;
    float3 drift=u.sweep.xyz+u.bodySide.xyz*u.sweep.w;
    float3 dir=-u.bodyF.xyz-.36*u.bodyU.xyz;
    float zone=lerp(1,u.zones.y,smoothstep(.08,.6,body.x));
    float2 uv=float2(body.z-.46*body.x+.24*body.y,body.x+.28*body.y)*float2(16,29);
    float scale=u.bodyOrigin.w/18;
    if(part==2 || part==8) {
        // Short nap near the eyes, swept cheek fans, hair up the ears.
        float cheek=(1-smoothstep(.08,.66,face.z))*smoothstep(.18,.8,abs(face.y));
        float muzzle=smoothstep(.47,.82,face.x)*(1-smoothstep(.35,.73,face.z));
        zone=lerp(.89,u.zones.x,cheek)*(1-.98*muzzle);
        scale=u.headC.w/20;
        float a=abs(face.y);
        uv=float2(face.z+.25*a-.10*face.x,a-.78*face.x)*20;
        dir=u.headL.xyz*face.y-u.headF.xyz*.60+u.headU.xyz*(face.z-.19);
        if(part==8) {
            zone=u.zones.w;
            dir=u.headU.xyz+u.headL.xyz*face.y*.48;
            uv=float2(face.y-.25*face.z*face.y+.52*face.x,face.z)*28;
        }
    } else if(part==9 || part==11) {
        zone=u.zones.z;
        float r=dot(norm,u.bodySide.xyz);
        float h=dot(norm,u.bodyU.xyz);
        uv=float2(T*47+3*h,7*r+dot(norm,u.bodyF.xyz)*5+2*h);
        // Across the shaft the first coordinate is the narrow dimension.
        scale=.68+.045*radius;
        dir=-u.bodyF.xyz*.42+u.bodyU.xyz*.47;
    } else if(part>=3) {
        zone=part==7?.26:lerp(.72,.37,T);
        scale=.8;
        dir=-u.bodyU.xyz;
        uv=float2(dot(norm,u.bodySide.xyz)+.75*dot(norm,u.bodyF.xyz),T)*float2(7,30);
    }
    scale=clamp(scale,.6,1.38);
    float height=min(7.4,scale*zone*(.48+1.12*lift+len*(2.05+3.1*lift)));
    float reach=saturate(dist/max(.1,height));
    float wind=dot(norm,drift);
    float flow=dot(norm,dir);
    float tip=reach*min(height,3.6);
    uv.x-=tip*(.13*flow+wind+.21*dot(drift,u.bodySide.xyz));
    uv.y+=tip*.22;
    uv+=seed;
    float clump=weave(uv*float2(.37,.16));
    float detail=saturate(.56*u.view.x);
    float strands=weave(uv*float2(1.19+.35*density,.37-.21*len)+clump*(.65+scatter));
    float tuft=lerp(clump,strands,.29+.32*detail);
    float amount=(.48+.43*density)+(.38+.44*scatter)*(tuft-.5);
    float lie=clamp(.96+.17*flow+.51*wind,.64,1.29);
    float extension=min(7.5,height*lie*clamp(amount,.12,1.33));
    float strength=saturate(zone)*(.34+.66*density)*(.45+.55*len);
    float fibre=(tuft-.5)*(.12+.15*scatter)*(.4+.6*detail)*strength;
    rgb=saturate(rgb+fibre*(.6+.27*rgb)+strength*(.014+.042*reach));
    // Keep the sticker border rounded while the tips are individually visible.
    float baseLayer=height*(.46+.41*density);
    float tuftOffset=extension-baseLayer;
    dist=min(dist,outlineD-clamp(tuftOffset,-1.4,2.2));
    feather+=min(2.15,height*.48)*(.19+.86*soft);
}

float4 shade(float2 at, float4 toy, out float depth, bool plushOn) {
    float s = u.view.x, aa = 1.3 / s;
    float2 p = float2(at.x, u.view.y - at.y) / s;
    int n = int(u.view.z);
    float D = 1e3, best = -1e4, S = 1e3, score=-2e4;
    float dEar = 1e3, dEar2 = 1e3, contact = 1e3;
    float shell=1e3, outerDistance=1e3; int outerBone=0;
    int win = 0, near = 0; float wt = 0;
    [loop] for (int i = 0; i < n; i++) {
        Prim q = pr[i];
        int part = int(q.info.x);
        float d = cone(p, q.a.xy, q.b.xy, q.a.w, q.b.w);
        // Surface and outline share a true silhouette. Never fill a gap with
        // the closest accessory or stripe from a different piece of geometry.
        if (d < D) { D = d; near = i; }
        if(plushOn && d-q.up.w<shell) { shell=d-q.up.w;outerDistance=d;outerBone=i; }
        [branch] if (d<=0 && max(q.a.z+q.a.w,q.b.z+q.b.w) >= score-.20) {
            float t;
            float zz=frontDepth(p,q,t);
            // Consistent ordering where the neck, chest and belly meet.
            float order = part==2 ? .09 : (part==0 ? .045 : (part==1 ? -.06 : 0));
            if (zz+order > score && zz > -9000) {score=zz+order; best=zz; win=i; wt=t;}
        }
        if (part == 8) { if (q.info.w > 0) dEar = min(dEar, d); else dEar2 = min(dEar2, d); }
        // The shadow lies on the ground, so it is as squashed as the ground is.
        float2 gy = float2(1, 2.1); float ds = cone(p * gy, q.sh.xy * gy, q.sh.zw * gy, q.a.w * .85, q.b.w * .85);
        S = smin(S, ds, 6); if (part == 7) contact = min(contact, ds);
    }
    depth=best;
    if (best < -9e3) {
        win=near;
        if(plushOn) {win=outerBone;D=outerDistance;}
        float2 axis = pr[win].b.xy-pr[win].a.xy;
        wt=saturate(dot(p-pr[win].a.xy,axis)/max(dot(axis,axis),1e-5));
        // Continue a tapered bone from its true tangent, even in its fringe.
        if(plushOn && D<15) {
            float slope=pr[win].b.w-pr[win].a.w;
            float span=dot(axis,axis);
            float along=dot(p-pr[win].a.xy,axis);
            float arc=abs(cross2(p-pr[win].a.xy,axis))*slope*rsqrt(max(.0001,span-slope*slope));
            wt=span>slope*slope?saturate((along+arc)/max(.0001,span)):step(0,slope);
        }
        best=lerp(pr[win].a.z,pr[win].b.z,wt);
    }
    Prim w = pr[win];
    float4 center=lerp(w.a,w.b,wt);
    float3 nrm=(float3(p,best)-center.xyz)/max(.001,center.w);
    if(plushOn && D>0)nrm*=rsqrt(max(1e-5,dot(nrm,nrm)));
    int part = int(w.info.x), pat = int(u.p1.x);
    float T = lerp(w.info.y, w.info.z, wt), dorsal = dot(nrm, w.up.xyz);
    float3 vF = u.headF.xyz, vL = u.headL.xyz, vU = u.headU.xyz;
    float2 hq = (p - u.headC.xy) / u.headC.w; float hh = 1 - dot(hq, hq);
    float3 hv = float3(hq, sqrt(max(hh, 0.0)));
    float f = dot(hv, vF), l = dot(hv, vL), uu = dot(hv, vU);
    bool isHead = part == 2 || part == 12;

    // Evaluate fur in the actual visible surface frame, not in screen coordinates.
    float3 surf=(plushOn && D>0)?center.xyz+nrm*center.w:float3(p,best);
    float3 local=surf-u.bodyOrigin.xyz;
    float ax=dot(local,u.bodyF.xyz)/max(19,u.bodyF.w);
    float up=dot(local,u.bodyU.xyz)/u.bodyOrigin.w;
    float side=dot(local,u.bodySide.xyz)/u.bodyOrigin.w;
    if(part==0 || part==1) {T=ax+.5; dorsal=clamp(up,-1,1);}
    float3 headPoint=surf-u.headC.xyz;
    float3 nh=headPoint*rsqrt(max(.0001,dot(headPoint,headPoint)));
    float faceSide=dot(nh,vF), lateral=dot(nh,vL), high=dot(nh,vU);
    float3 col = u.fur.rgb; float m = 0;
    if (part <= 9 || part == 12) {
        // Patch coordinates follow the moving head frame, limb lengths and torso.
        if (pat >= 10) {
            // Three coherent coats. Facial markings live on the skull; saddle,
            // flanks, stockings and rings have their own anatomical coordinates.
            bool gold=pat==11, silver=pat==10;
            float bib=0, dark=0;
            float edge=gold?.14:(silver?.068:.095);
            float strength=gold?.71:(silver?.94:.85);
            if (part==2) {
                float x=abs(lateral), y=high, front=smoothstep(.04,.32,faceSide);
                float eyeDist=length(float2((x-.43)*.91,(y-.035)*1.12));
                float brow=(1-smoothstep(.31,.50,eyeDist))*front;
                float cheek=length(float2((x-.216)*.89,(y+.433)*1.27));
                bib=max((1-smoothstep(.215,.39,cheek))*front,smoothstep(.5,.81,-y)*(.58+.42*front));
                bib=max(bib,brow*(silver?.96:gold?.72:.44));
                bib=max(bib,front*(1-smoothstep(.06,.24,x))*smoothstep(-.35,.18,y)*.45);
                float arch=abs(x-.24+.124*cos(y*6.8+.2)-.023*sin(14*y));
                float m1=min(arch,abs(x-.51+.25*(y-.5)));
                if(gold)m1=min(abs(x-.20-.16*(y-.6)),abs(x-.50+.25*(y-.6)));
                if(pat==12)m1=abs(x-.30+.18*sin(5.4*y));
                dark=(1-smoothstep(.031,edge+.05,m1))*smoothstep(.23,.53,y);
                dark=max(dark,(1-smoothstep(.008,.085,x))*smoothstep(.44,.65,y));
                float slash=abs(y+.35-.43*(x-.5)+.05*sin(x*8));
                float scratch=min(slash,min(abs(y+.49-.3*(x-.53)),abs(y+.095-.5*(x-.66))));
                float mask=(1-smoothstep(.025,edge+.04,scratch))*smoothstep(.42,.88,x);
                dark=max(dark,mask*(silver?1:.76));
                dark=lerp(dark, .2+.67*smoothstep(.3,.91,cos(19*lateral+2*y)),smoothstep(.05,.62,-faceSide));
                dark*=1-bib*.83;
                if(pat==12)bib=max(bib,.70*front*(1-smoothstep(.02,.135,abs(x-.31+.09*y)))*smoothstep(.27,.55,y));
                if(silver)col=lerp(col,float3(.58,.41,.25),.65*front*(1-smoothstep(.09,.25,x))*smoothstep(.04,.27,-y));
                if(!gold&&!silver) dark=max(dark,.58*front*(1-smoothstep(.08,.22,x))*smoothstep(-.34,.21,y));
            } else if(part==0) {
                float phase=ax*(silver?24:gold?18:15)+.59*side;
                phase+=.8*sin(ax*9+2.3*side+1.3*up)+.42*sin(ax*15+5*up);
                float ridge=smoothstep(.58,.98,up)*(1-smoothstep(.06,.34,abs(side)+.06*sin(15*ax)));
                float bow=(silver?1.7:2.5)*sin(2.5*up-ax*2.1)+.35*sin(7*up+side*2);
                float bands=smoothstep(gold?.02:.10,.86,cos(phase+bow));
                bands*=.68+.32*smoothstep(-.3,.5,sin(ax*8+2*side+up*5));
                if(pat==12) {
                    float swirl=length(float2((ax+.14+.10*side)*1.9,(up-.06)*.93));
                    bands=lerp(bands,smoothstep(.07,.84,cos(13*swirl+.65*sin(6*ax+4*up))),1-smoothstep(.50,.86,swirl));
                }
                float reach=smoothstep(-.55+.36*sin(16*ax+1.8*side),.44,up);
                dark=max(ridge*(gold?.6:.88),bands*reach);
                dark=max(dark,.32*smoothstep(.15,.98,up));
                if(silver)dark=max(dark,.53*smoothstep(.56,.92,cos(phase+2*bow))*(1-smoothstep(.08,.22,abs(up+.21))));
                float bibEdge=-.63+.60*smoothstep(.24,.97,ax)+.065*sin(9*ax+side);
                bib=1-smoothstep(bibEdge-.12,bibEdge+.19,up);
            } else if(part==1) {
                bib=1-smoothstep(-.43,.23,dorsal);
                dark=smoothstep(.1,.83,cos(ax*18+side*1.4))*(1-bib);
            } else if(part==9) {
                dark=max(smoothstep(.17,.8,cos(T*(silver?38:gold?30:33)+.43*dorsal)),smoothstep(.89,.97,T));
                bib=gold?smoothstep(.91,.97,T):0;
            } else if(part==8) {
                dark=smoothstep(.48,.94,T)*(gold?.43:.96);bib=.14;
            } else if(part==7) {
                bib=gold?.72:.91;
            } else if(part>=3 && part<=6) {
                float stripes=cos((part<5?23:19)*T+.55*dorsal+.5*side);
                dark=smoothstep(.24,.82,stripes)*(1-smoothstep(.56,.88,T))*.91;
                bib=smoothstep(.72,.98,T);
            }
            col=lerp(col,u.fur2.rgb,saturate(dark*strength));
            col=lerp(col,u.patches.rgb,saturate(bib));
        } else if (pat == 8) {
            float ginger = 0;
            if (part == 2) {
                // Original dark facial mask, narrow white blaze and small amber crown.
                // Use the visible surface frame so the colour stays attached through turns.
                float x=lateral, y=high;
                float front=smoothstep(.04,.36,faceSide);
                float blaze=.067+.032*smoothstep(.0,.65,-y)+.16*smoothstep(.04,.30,-y);
                float stripe=1-smoothstep(blaze,blaze+.039,abs(x+.035*sin(y*4.0)-.01));
                float cheeks=1-smoothstep(.39,.46,length(float2((abs(x)-.195)*1.06,(y+.52)*1.12)));
                float chin=smoothstep(.46,.63,-y+.075*x);
                m=max(chin,max(cheeks,stripe)*front);
                float crown=length(float2((x-.16+.03*y)*1.05,(y-.83)*.66));
                float temple=length(float2(x+.70,(y-.83)*.87));
                ginger=max(1-smoothstep(.095,.135,crown),1-smoothstep(.13,.19,temple));
                ginger=max(ginger,(1-smoothstep(.11,.17,length(float2(x+.21,(y+.79)*1.45))))*.92);
                ginger=max(ginger,smoothstep(.28,.62,-faceSide)*smoothstep(-.54,-.32,y));
            } else if (part == 1 || part == 0) {
                float bib=smoothstep(.17,.79,ax);
                float edge=-.51+.105*sin(ax*7+side)+.60*bib;
                m=1-smoothstep(edge-.05,edge+.05,up);
                // The two flanks differ, with a ginger saddle and smaller tortoiseshell islands.
                float wiggle=.062*sin(12*up+7*ax)+.035*sin(17*ax-6*side);
                float saddle=length(float2((ax-.31+.14*side)*1.45,(up-.43)*.77)) + wiggle;
                float mottling=sin(13*ax+4*up+side*2)*.40 + sin(8*up-9*ax+side*3)*.29 +
                    sin(23*ax+up*12+side*6)*.17 + sin(23*up-17*ax)*.14;
                ginger=max(1-smoothstep(.47,.56,saddle),smoothstep(.28,.47,mottling));
                ginger*=1-smoothstep(.63,.78,ax);
                if(part==1) { m=smoothstep(-.37,.03,-dorsal); ginger*=.36; }
            } else if (part == 7) m=1;
            else if (part>=3 && part<=6) {
                float phase=part<5?.2:2.6;
                float wave=T+.038*sin(4*dorsal+phase)+.047*dot(nrm,u.bodySide.xyz);
                ginger=1-smoothstep(.106,.164,abs(wave-(part<5?.36:.58)));
                ginger=max(ginger,1-smoothstep(.03,.10,abs(wave-.78)));
                m=smoothstep(.82,.91,T);
            } else if (part==9) {
                ginger=max(1-smoothstep(.07,.14,abs(T-.32)),1-smoothstep(.09,.14,abs(T-.8)));
                m=smoothstep(.90,.96,T);
            }
            col=lerp(col,u.patches.rgb,ginger);
        } else if (pat == 9) {
            // Broad shading across the coat, with no painted moustache or jaw line.
            float light=saturate(.50+.36*(p.y-u.headC.y)/u.headC.w);
            m=.045+.12*light;
            if(part==2) m+=.083*smoothstep(.18,.87,high);
            else if(part==9) col*=1-.22*smoothstep(.38,.96,T);
            else if(part==8) col*=.94;
            else if(part==7) m+=.045;
        } else if (pat == 1) {
            if (part == 0 || part == 1) {
                float b=abs(frac((T+.045*sin(dorsal*5))*3.15)-.5)*2;
                m=smoothstep(0,.12,b-lerp(1.02,.59,saturate(dorsal*.72+.52)));
                m*=smoothstep(-.92,-.65,ax)*(1-smoothstep(.52,.8,ax));
            } else if (part == 9) {
                m=smoothstep(.47,.6,abs(frac(T*5.5)-.5)*2);
            } else if (part >= 3 && part <= 6) {
                m=(1-smoothstep(.043,.085,min(abs(T-.32),abs(T-.69))))*.86;
            } else if (part == 2) {
                float onFace=smoothstep(.15,.48,faceSide);
                [unroll] for (int k=-1;k<=1;k++) {
                    float y0=k==0?.31:.44;
                    m=max(m,(1-smoothstep(.034,.068,abs(lateral-k*.195)))*smoothstep(y0,y0+.084,high));
                }
                float cheek=1-smoothstep(.022,.055,min(abs(high-.02),abs(high+.20)));
                m=max(m,cheek*smoothstep(.68,.78,abs(lateral)))*onFace;
            }
            // Avoid a skeletal white cage when a high-contrast bib becomes stripes.
            float contrast=dot(u.fur2.rgb-u.fur.rgb,float3(.3,.59,.11));
            m*=1-.44*smoothstep(.52,.89,contrast);
        } else if (pat == 2) {
            if (part == 0) m = smoothstep(.12, .2, -dorsal - .1);
            if (part == 1) m = smoothstep(.0, .1, -dorsal - .15);
            if (part == 7) m = 1;
            if (part == 4 || part == 6) m = smoothstep(.72, .76, T);
            if (part == 9) m = smoothstep(.74, .76, T);
            if (part == 2) m = max(smoothstep(.0, .06, .50 - length(float2(lateral * .95, high + .52))), smoothstep(0.0, .03, .10 - abs(lateral) - max(0.0, high) * .12) * step(high, .7) * step(-.5, high) * (u.p3.z == 1 ? 0.0 : 1.0))*smoothstep(.06,.34,faceSide);
            if (part == 12) m = step(dorsal, .25);
        } else if (pat == 3) {
            if (part == 0) m = step(.42, sin(T * 6.5 + 1.2) * .7 + dorsal * .75);
            if (part == 2) m = smoothstep(-.035,.035, lateral * 1.1 + high * .55 - .28 + .06 * sin(high * 9));
            if (part == 8) m = w.info.w > 0 ? 1 : 0;
            if (part == 9) m = step(.35, T);
            if (part == 5) m = step(T, .3);
            if (u.p3.z == 4 && part == 8) m = 1;
        } else if (pat == 4) {
            if (part >= 7 && part <= 9) m = 1;
            if (part == 4 || part == 6) m = smoothstep(.45, 1.0, T);
            if (part == 2) m = (1 - smoothstep(.45, .95, length(float2(lateral, high + .22))))*smoothstep(0,.25,faceSide);
            if (part == 12) m = 1;
        } else if (pat == 5) {
            float2 g = part == 2 ? float2(lateral, high) * 2.6 + 7 + (faceSide<0 ? 11:0) : float2(T * 4 + part * 3.1, dorsal * 2.1 + 9);
            float2 c = floor(g), o = frac(g) - .5; float r = hash(c);
            m = r > .3 ? 1 - smoothstep(.2, .28, length(o - (r - .5) * .3)) : 0;
            if (part == 2 && faceSide > .3 && high < .25) m = 0;
            if (part == 7) m = 0;
        }
        col = lerp(col, u.fur2.rgb, clamp(m, 0.0, 1.0));
        if (u.p3.z == 1 && part == 7) col = u.inner.rgb;                       // fox socks
        if (u.p3.z == 3 && part == 12) col = u.fur2.rgb;                       // bear muzzle
        if (part == 8 && u.p3.z != 4) {                                        // inside of the ear
            float d = w.info.w > 0 ? dEar : dEar2, low = u.p3.z == 3 ? 1.0 : smoothstep(.12, .5, T);
            col = lerp(col, u.inner.rgb, cover(d + 2.9 - u.patches.w*.85, aa * 2) * smoothstep(.15, .4, vF.z) * low);
        }
    } else if (part == 10) col = u.acc.rgb * lerp(.86, 1.0, clamp(nrm.y + .7, 0.0, 1.0));
    else if (part == 11) col = float3(.985, .98, .96) * lerp(.9, 1.0, clamp(nrm.y + .8, 0.0, 1.0));
    if (part == 11 && u.p2.z < 5 && u.p3.w == 1) col = float3(.95, .75, .25) * lerp(.8, 1.05, clamp(nrm.y + .7, 0.0, 1.0));

    // Gently darker towards the ground, which gives light coats some volume
    col *= lerp(float3(.945, .925, .90), ((float3)(1)), smoothstep(-3.0, -.6, (p.y - u.headC.y) / u.headC.w));

    float feather=aa,outlineD=plushOn?shell:D;
    if(plushOn && D<15 && (part<=9 || (part==11 && w.info.w==2))) {
        groom(part,float3(ax,side,up),float3(faceSide,lateral,high),nrm,T,center.w,col,D,feather,outlineD);
    }

    // Face
    if (isHead && hh > 0 && f > .08 && faceSide > -.08) {
        float es = .245 * u.p2.w, ex = .43;
        float2 e = float2(abs(l) - ex, uu - .03) / es; float fw = max(aa / u.headC.w / es * 1.1 / max(.3, abs(f)), .02);
        if (abs(l) < 1) {
            int mode = int(u.p1.z); float open = u.p1.w;
            if (mode == 0 && open < .25) mode = 2;
            if (mode == 0) {
                float2 g = float2(e.x, e.y / lerp(.4, 1.0, open)); float r = length(g);
                if (pat >= 8) {
                    col = lerp(col, u.pupil.rgb, cover(r-1.115,fw)*.77);
                }
                if (u.faceOptions.y>.5) {
                    // Separate iris tint and oval pupil width; blinks use the same lids.
                    float3 iris=lerp(u.eye.rgb*float3(1,.75,.60),u.eye.rgb,1-smoothstep(.56,1,r));
                    iris*=1-.32*smoothstep(.56,.98,g.y);
                    iris=lerp(iris,float3(1,.97,.74),.19*smoothstep(.4,.86,-g.y));
                    col=lerp(col,u.pupil.rgb,cover(r-1.08,fw));
                    col=lerp(col,iris,cover(r-1,fw));
                    float2 radii=float2(u.p3.y,.46+.5*u.p3.y);
                    float pupilDist=(length(g/radii)-1)*radii.x;
                    col=lerp(col,u.pupil.rgb,cover(pupilDist,fw*.86));
                    float glint=max(cover(length(g-float2(-.14,.32))-.115,fw*.78),
                                    cover(length(g-float2(.092,.234))-.064,fw*.72));
                    col=lerp(col,float3(1,1,1),glint);
                } else {
                    col=lerp(col,u.eye.rgb,cover(r-1,fw));
                    col=lerp(col,u.pupil.rgb,cover(r-u.p3.y,fw));
                    float gl=pat==8?.13:(u.p3.y>.8?.24:.15);
                    col=lerp(col,float3(1,1,1),cover(length(g-float2(-.24,.30))-gl,fw));
                }
            } else if (mode == 3) {
                float r = length(e), a = atan2(e.y, e.x) / 6.28318 * (l > 0 ? 1 : -1);
                float sp = abs(frac(r * 2.1 - a - u.view.w * 1.5) - .5) * 2;
                col = lerp(col, u.eye.rgb, cover(r - 1.05, fw) * smoothstep(.35, .6, sp));
            } else {
                float sg = mode == 1 ? 1 : -1; float2 g = float2(e.x, (e.y * sg + .45));
                float arc = max(abs(length(g) - 1) - .17, -(g.y - .25));
                float3 ec = dot(abs(u.eye.rgb - u.fur.rgb), ((float3)(1))) > .5 && u.p3.y < .8 ? u.eye.rgb : u.pupil.rgb;
                if (dot(abs(ec - u.fur.rgb), ((float3)(1))) < .3) ec = u.eye.rgb;
                col = lerp(col, ec, cover(arc, fw));
            }
        }
        float fa = aa / u.headC.w * 1.2;
        if (u.p2.x > .03) {                                                     // open mouth
            float k = u.p2.x; float2 g = float2(l, uu + .42);
            float mth = max(length(g / float2(.20, .30 * k)) - 1, (g.y - .12 * k) / .2) * .2;
            col = lerp(col, float3(.66, .13, .18), cover(mth, fa));
            col = lerp(col, float3(.95, .50, .52), cover(max(mth, (length((g + float2(0, .22 * k)) / float2(.13, .12)) - 1) * .12), fa));
            float tooth = max(abs(abs(l) - .09) - .035 * clamp((g.y + .02) / (.12 * k) , 0.0, 1.0), -g.y - .02);
            col = lerp(col, ((float3)(1)), cover(max(tooth, mth), fa) * step(.4, k));
        }
        if (u.p2.y >= 0) {                                                      // loading spinner on the forehead
            float2 g = float2(l, uu - .52); float r = length(g), a = atan2(g.x, g.y) / 6.28318;
            float cell = floor(a * 8 + .5), ca = cell / 8 * 6.28318; float2 c = float2(sin(ca), cos(ca)) * .155;
            float on = frac(cell / 8 - u.p2.y);
            float3 sc = dot(u.fur.rgb, ((float3)(.33))) > .5 ? ((float3)(.1)) : ((float3)(1));
            col = lerp(col, sc, cover(length(g - c) - .036, fa) * lerp(.15, 1.0, on * on) * step(r, .3));
        }
    }
    // A bounded orthogonal frame cannot collapse into a stripe at profile.
    bool longFace=u.p3.z==1 || u.p3.z==4;
    bool hasNose=u.p2.z>0 || longFace;
    if ((hasNose || u.faceOptions.x>.5) && isHead && vF.z>-.23) {
        float reach=u.p3.z==1?1.34:(u.p3.z==4?1.36:(u.p3.z==3?1.12:.97));
        float2 c=u.headC.xy+(vF.xy*reach-vU.xy*(reach>1.05?.24:.26))*u.headC.w;
        float2 g=(p-c)/u.headC.w;
        float2 uy=vU.xy*rsqrt(max(dot(vU.xy,vU.xy),.001));
        if(dot(uy,uy)<.96) uy=float2(0,1);
        float2 ux=float2(uy.y,-uy.x);
        float2 ng=float2(dot(g,ux)/max(.48,abs(vF.z)),dot(g,uy));
        float fa=aa/u.headC.w;
        float visible=smoothstep(-.21,.10,vF.z);
        bool special=(pat>=8) && u.p3.z==0;
        if (hasNose && dot(g,g)<.085) {
            float3 nc=reach>1.05?float3(.1,.07,.07):float3(.93,.50,.55);
            float2 noseRadius=reach>1.05?float2(.15,.11):float2(.085,.060);
            float nd=(length(ng/noseRadius)-1)*noseRadius.y;
            if (special) {
                nd=max(length(float2(ng.x,ng.y*1.36))-.119,abs(ng.x)-.074-ng.y*.78);
                nc=pat==9?float3(.08,.09,.124):lerp(float3(.19,.085,.07),float3(.985,.57,.53),smoothstep(-.04,.04,ng.x+.88*ng.y));
            }
            if(pat>=10) nc=pat==12?float3(.24,.16,.13):pat==11?float3(.89,.44,.36):float3(.64,.36,.26);
            col=lerp(col,nc,cover(nd,fa)*visible);
        }
        if (u.faceOptions.x>.5 && u.p2.x<=.03 && vF.z>.08 && dot(g,g)<.15) {
            float stem=hasNose?max(abs(ng.x)-.016,abs(ng.y+.112)-.060):1;
            float lip=max(abs(ng.y+.16+.44*abs(ng.x))-.018,abs(ng.x)-.104);
            float3 ink=dot(col,float3(.3,.59,.11))<.17?float3(.74,.63,.59):float3(.115,.077,.09);
            col=lerp(col,ink,cover(min(stem,lip),fa)*smoothstep(.08,.35,vF.z));
        }
    }

    float inside = cover(D, feather), ow = u.p1.y, rim = cover((ow>0?outlineD:D) - ow, aa);
    if(plushOn && ow<=0)rim=0;
    float shadow = u.p3.x * (.85 * smoothstep(9.0, -12.0, S) + .75 * smoothstep(8.0, -5.0, contact));
    float halo = .10 * smoothstep(ow + 3.5, ow, outlineD);                             // keeps the white edge readable on white pages
    float4 c = float4(0, 0, 0, max(shadow, halo));
    c = c * (1 - rim) + float4(u.outline.rgb, 1) * rim;
    c = c * (1 - inside) + float4(col, 1) * inside;
    if (toy.a>0) {
        float front=smoothstep(-.50,.50,u.toyPlane.y-best);
        c=lerp(c+toy*(1-c.a),toy+c*(1-toy.a),front);
    }
    return c;
}
// Coat markings have hard edges, so pixels where the colour changes are drawn from four samples.
float4 renderPet(float4 pos,bool plushOn) {
    float2 q = float2(pos.x,u.view.y-pos.y)/u.view.x;
    float4 toy=0;
    [branch] if(u.toyPlane.x>.5) toy=sprite.Load(int3(int2(pos.xy),0));
    float depth=-10000,discardDepth;
    float4 c=toy;
    [branch] if (all(q >= u.bounds.xy) && all(q <= u.bounds.zw)) {
        c=shade(pos.xy,toy,depth,plushOn);
        float3 e=fwidth(c.rgb);
        if (max(e.x,max(e.y,e.z))>=.06) {
            float4 sum=0;
            float2 offset=float2(-.125,-.375);
            [loop] for(int tap=0;tap<4;tap++){
                sum+=shade(pos.xy+offset,toy,discardDepth,plushOn);
                offset=float2(-offset.y,offset.x);
            }
            c=sum*.25;
        }
    }
    // A tapered 3D quadratic fibre. Only test its small screen rectangle,
    // once per pixel, after the coat's multisample pass.
    float px=1/u.view.x;
    float pad=px*1.6+1.2;
    [branch] if(u.faceOptions.w>0 && all(q>=u.hairBounds.xy-pad) && all(q<=u.hairBounds.zw+pad)) {
        if(toy.a>.5)depth=max(depth,u.toyPlane.y);
        float ink=0,shadow=0;
        [loop] for(int j=0;j<(int)u.faceOptions.w;j++) {
            Prim hair=pr[80+j];
            if(any(q<hair.up.xy-pad)||any(q>hair.up.zw+pad))continue;
            float3 start=hair.a.xyz, axis=hair.sh.xyz-start;
            float3 bow=2*(hair.b.xyz-start)-axis;
            float2 r=q-start.xy;
            float t=saturate(dot(r,axis.xy)/max(.001,dot(axis.xy,axis.xy)));
            [unroll] for(int k=0;k<3;k++) {
                float2 error=axis.xy*t+bow.xy*t*(1-t)-r;
                float2 tangent=axis.xy+bow.xy*(1-2*t);
                t=saturate(t-dot(error,tangent)/max(.01,dot(tangent,tangent)));
            }
            float3 hit=start+axis*t+bow*t*(1-t);
            float visibility=smoothstep(-.55,.32,hit.z-depth)*smoothstep(0,.10,t+.035);
            float d=length(q-hit.xy);
            float width=hair.a.w*(1-.75*t);
            float aa=max(px*.93,.08);
            float fade=visibility*(1-smoothstep(.86,1,t)*.7);
            float coverage=saturate((.5*width-d)/aa+.5)-saturate((-.5*width-d)/aa+.5);
            ink=max(ink,fade*sqrt(saturate(coverage)));
            shadow=max(shadow,fade*saturate((.5*width+.44*px-d)/aa+.5)*saturate(width/aa+.16));
        }
        float dark=shadow*.26;
        c=c*(1-dark)+float4(.14,.105,.09,1)*dark;
        c=lerp(c,float4(pr[80].info.rgb,1),ink*.97);
    }
    return c;
}

float4 fs(float4 pos : SV_Position) : SV_Target {return renderPet(pos,false);}
float4 plush(float4 pos : SV_Position) : SV_Target {return renderPet(pos,true);}
