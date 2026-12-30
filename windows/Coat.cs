using System;
using System.Collections.Generic;
using static M;

// Individual grooms are shared constants. Only six controls and the switch are
// persisted per pet. The four regional weights stay with its original groom.
static class Coat
{
    readonly struct Groom {
        public readonly Animal species;
        public readonly V4 main, zones;
        public readonly float variety, sway, seed;
        public Groom(Animal species, float length,float density,float lift,float soft,float variety,float sway,
            float cheeks,float chest,float tail,float ears,float seed) {
            this.species=species; main=new V4(length,density,lift,soft);
            this.variety=variety;this.sway=sway;this.seed=seed;
            zones=new V4(cheeks,chest,tail,ears);
        }
    }
    static readonly Dictionary<string,Groom> profiles=new Dictionary<string,Groom> {
        // length, density, loft, softness, irregularity, movement; cheek, ruff, tail, ear, seed
        ["cookie"]=new Groom(Animal.cat,.39f,.68f,.46f,.68f,.34f,.34f,1.08f,1.27f,1.05f,.48f,13),
        ["serost"]=new Groom(Animal.cat,.26f,.94f,.64f,.88f,.19f,.17f,1.15f,1.08f,1.14f,.55f,23),
        ["pixel"]=new Groom(Animal.cat,.32f,.73f,.42f,.56f,.38f,.29f,1.05f,1.09f,1.08f,.42f,31),
        ["toffee"]=new Groom(Animal.cat,.31f,.74f,.41f,.73f,.27f,.32f,1.05f,1.13f,1.04f,.52f,47),
        ["olive"]=new Groom(Animal.cat,.47f,.84f,.58f,.78f,.41f,.43f,1.28f,1.16f,1.13f,.72f,59),
        ["midnight"]=new Groom(Animal.cat,.28f,.76f,.35f,.62f,.25f,.24f,.96f,1.08f,1.09f,.48f,7),
        ["marmalade"]=new Groom(Animal.cat,.42f,.69f,.53f,.61f,.43f,.39f,1.08f,1.17f,1.21f,.54f,63),
        ["calico"]=new Groom(Animal.cat,.48f,.74f,.58f,.66f,.42f,.44f,1.07f,1.14f,1.23f,.61f,41),
        ["siamese"]=new Groom(Animal.cat,.2f,.63f,.22f,.72f,.16f,.15f,.94f,1.06f,1,.42f,71),
        ["tuxedo"]=new Groom(Animal.cat,.44f,.76f,.49f,.67f,.36f,.37f,1.04f,1.26f,1.12f,.5f,17),
        ["smoke"]=new Groom(Animal.cat,.52f,.84f,.68f,.8f,.32f,.44f,1.16f,1.22f,1.18f,.64f,79),
        ["santa"]=new Groom(Animal.cat,.56f,.81f,.65f,.77f,.33f,.46f,1.2f,1.3f,1.18f,.54f,89),
        ["fox"]=new Groom(Animal.fox,.62f,.79f,.68f,.64f,.48f,.57f,1.28f,1.36f,1.43f,.58f,83),
        ["puppy"]=new Groom(Animal.dog,.51f,.7f,.52f,.57f,.53f,.54f,1.02f,1.23f,1.14f,.98f,37),
        ["bunny"]=new Groom(Animal.bunny,.38f,.91f,.69f,.91f,.22f,.24f,1.06f,1.13f,1.48f,.35f,29),
        ["bear"]=new Groom(Animal.bear,.53f,.87f,.6f,.69f,.54f,.35f,1.09f,1.12f,.88f,.7f,53)
    };
    static Groom Match(Style s) {
        if(profiles.TryGetValue(s.whiskerProfile??"",out var p) && p.species==s.animal)return p;
        switch(s.animal) {
            case Animal.fox:return profiles["fox"];
            case Animal.bunny:return profiles["bunny"];
            case Animal.bear:return profiles["bear"];
            case Animal.dog:return profiles["puppy"];
            default:return profiles["midnight"];
        }
    }
    public static void Reset(Style s) {
        var p=Match(s);
        s.coatLength=p.main.x;s.coatDensity=p.main.y;s.coatLoft=p.main.z;
        s.coatSoftness=p.main.w;s.coatVariation=p.variety;s.coatMotion=p.sway;
    }
    public static void Validate(Style s) {
        s.coatLength=clamp01(s.coatLength); s.coatDensity=clamp01(s.coatDensity);
        s.coatLoft=clamp01(s.coatLoft);s.coatSoftness=clamp01(s.coatSoftness);
        s.coatVariation=clamp01(s.coatVariation);s.coatMotion=clamp01(s.coatMotion);
    }
    public static float[] Values(Style s) => new[]{s.coatOn?1f:0f,s.coatLength,s.coatDensity,s.coatLoft,s.coatSoftness,s.coatVariation,s.coatMotion};
    public static void Apply(Style s,float[] values) {
        if(values==null || values.Length!=7)return;
        foreach(float f in values)if(float.IsNaN(f)||float.IsInfinity(f))return;
        s.coatOn=values[0]>0;s.coatLength=values[1];s.coatDensity=values[2];s.coatLoft=values[3];
        s.coatSoftness=values[4];s.coatVariation=values[5];s.coatMotion=values[6];Validate(s);
    }

    // One compact spring per animated pet, independent of fur density.
    internal struct Motion {
        public string id;
        public float last;
        public V3 previous, speed, bend, rate;
    }
    public static void Prepare(RigFrame frame,Animator a,Style s) {
        ref var state=ref a.coatState;
        if(!s.coatOn || s.animal==Animal.picture){if(state.id!=null)state=default;return;}
        ref var u=ref frame.u;
        var def=Match(s);
        u.pile=new V4(s.coatLength,s.coatDensity,s.coatLoft,s.coatSoftness);
        u.zones=def.zones;
        u.finish=new V4(s.coatVariation,def.seed,1,0);
        // Store the combed root layer in the unused blend channel. Evaluating
        // its union across all bones avoids a step at the edge of a shorter coat.
        float baseDepth=(.48f+1.12f*s.coatLoft+s.coatLength*(2.05f+3.1f*s.coatLoft))*(.46f+.41f*s.coatDensity);
        for(int i=0;i<frame.prims.Count;i++) {
            var q=frame.prims[i];float weight;
            switch((Part)q.info.x) {
                case Part.body: weight=u.bodyOrigin.w/18;break;
                case Part.neck: weight=u.bodyOrigin.w/18*def.zones.y;break;
                case Part.head: weight=u.headC.w/20;break;
                case Part.ear: weight=u.headC.w/20*def.zones.w;break;
                case Part.paw: weight=.21f;break;
                case Part.white: weight=q.info.w==2?def.zones.z:0;break;
                case Part.tail: weight=(.68f+.0225f*(q.a.w+q.b.w))*def.zones.z;break;
                case Part.muzzle: weight=.13f;break;
                case Part.acc: weight=0;break;
                default:weight=.57f-.14f*(q.info.y+q.info.z);break;
            }
            q.up.w=min(6.4f,baseDepth*weight);frame.prims[i]=q;
        }
        if(s.coatMotion<=0) {state=default;return;}
        var head=new V3(u.headC.x,u.headC.y,u.headC.z);
        float dt=a.time-state.last;
        if(state.id!=s.id || dt<0 || dt>.14f){
            state=new Motion{id=s.id,previous=head,last=a.time}; dt=0;
        }
        if(dt>.0001f) {
            float inv=1/max(dt,.004f);
            V3 speed=(head-state.previous)*(inv/u.headC.w);
            var force=(state.speed-speed)*(.00077f*inv);
            state.speed=speed;state.previous=head;state.last=a.time;
            float gait=a.act==Act.run?.115f:a.act==Act.walk?.05f:a.act==Act.climb?.09f:a.act==Act.drag?.075f:0;
            float drag=a.push*.39f+gait;
            var f=u.bodyF;
            force+=new V3(-f.x*drag,-f.y*drag+sin(4*PI*a.phase)*gait,-f.z*drag);
            if(a.act==Act.purr)force.y+=sin(17*a.time)*.09f;
            float size=force.Length;if(size>.65f)force=force*(.65f/size);
            float omega=29-15*s.coatSoftness;
            int steps=1+(int)(dt*100);
            for(int i=0;i<steps;i++) {
                float step=dt/steps;
                state.rate+=((force-state.bend)*(omega*omega)-state.rate*(1.64f*omega))*step;
                state.bend+=state.rate*step;
            }
        }
        u.sweep=new V4(state.bend*(1.45f*s.coatMotion),s.coatMotion*clamp(a.turnRate*.037f,-.48f,.48f));
    }
}
