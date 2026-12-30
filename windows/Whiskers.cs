using System;
using static M;

// Geometry is in head radii. Profiles determine the fan, hair spacing,
// pigment, lay against the cheek, arc and individual section stiffness.
sealed class Whiskers
{
    sealed class Profile
    {
        public readonly float length,width,spring,root,arc,forward,seed;
        public readonly float[] angles;
        public readonly V4 pigment;
        public Profile(float l,float w,float k,string colour,float y,float curve,float reach,float variation,params float[] fan) {
            length=l;width=w;spring=k;root=y;arc=curve;forward=reach;seed=variation;
            pigment=Style.Vec(colour);angles=fan;
        }
    }
    static readonly Profile
        cookie=new Profile(1.19f,.98f,.57f,"FFF9E9",-.335f,.19f,.24f,2, 11,3,-4,-13,-21,-33),
        grey=new Profile(.87f,.84f,.78f,"CACDDD",-.326f,.135f,.17f,8, 5,-5,-16,-26,-39),
        pixel=new Profile(1.01f,.91f,.72f,"FBF9EA",-.35f,.16f,.18f,5, 9,2,-6,-12,-21,-33,-41),
        honey=new Profile(1.54f,.83f,.42f,"FFF2D7",-.32f,.32f,.25f,7, 9,1,-8,-15,-23,-33,-43,-55,-68),
        olive=new Profile(1.34f,.96f,.54f,"F8EDDA",-.345f,.26f,.2f,9, 6,-3,-11,-17,-26,-37,-46),
        tux=new Profile(1.23f,1.04f,.67f,"FFFDF8",-.31f,.15f,.21f,4, 14,4,-7,-21,-34),
        marmalade=new Profile(1.12f,.94f,.52f,"FFEDCA",-.33f,.225f,.22f,6, 12,0,-7,-19,-28,-42),
        siamese=new Profile(1.27f,.81f,.69f,"EFDABE",-.344f,.145f,.29f,3, 10,-1,-15,-26,-38),
        smoke=new Profile(1.04f,1.07f,.74f,"E2E5EA",-.34f,.22f,.2f,1, 5,-6,-13,-24,-37),
        calico=new Profile(1.15f,.9f,.61f,"FAEFDF",-.32f,.185f,.19f,10, 13,1,-12,-22,-31,-41),
        santa=new Profile(1.20f,1.08f,.47f,"FFF9E5",-.35f,.27f,.21f,11, 10,-1,-12,-25,-38),
        midnight=new Profile(1.13f,.87f,.65f,"D9D8DE",-.32f,.16f,.23f,12, 9,-2,-16,-32);
    static Profile For(Style s)
    {
        switch(s.whiskerProfile) {
            case "cookie":return cookie; case "serost":return grey;
            case "pixel":return pixel;case "toffee":return honey;case "olive":return olive;
            case "tuxedo":return tux;case "marmalade":return marmalade;
            case "siamese":return siamese;case "smoke":return smoke;
            case "calico":return calico;case "santa":return santa;
            default:return midnight;
        }
    }
    public static void Reset(Style s)
    {
        var p=For(s); s.whiskers=true;s.whiskerLength=p.length;s.whiskerWidth=p.width;s.whiskerSpring=p.spring;
    }
    public static void Validate(Style s) {
        s.whiskerLength=clamp(s.whiskerLength,.45f,1.94f);
        s.whiskerWidth=clamp(s.whiskerWidth,.35f,2.1f);
        s.whiskerSpring=clamp01(s.whiskerSpring);
    }
    // One damped bending mode per hair. Its base follows the head exactly.
    struct Rod {
        public V3 bend,velocity;
        public void Integrate(V3 goal,float hz,float dt) {
            int steps=1+(int)(dt*180);
            float h=dt/steps;
            for(int i=0;i<steps;i++){
                velocity=velocity+((goal-bend)*(hz*hz)-velocity*(1.38f*hz))*h;
                bend=bend+velocity*h;
            }
        }
    }
    readonly Rod[] rods=new Rod[20];
    readonly Prim[] hairs=new Prim[20];
    Profile lastProfile; string lastId;
    V3 oldHead,oldSpeed,oldL;
    float stamp;
    static V3 XYZ(V4 v)=>new V3(v.x,v.y,v.z);
    static float Dot(V3 a,V3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    static V3 Limit(V3 p,float len) {float sq=Dot(p,p);return sq>len*len?p*(len/(float)Math.Sqrt(sq)):p;}
    public static void Prepare(RigFrame frame,Animator actor,Style pet)
    {
        if(!pet.whiskers || pet.animal!=Animal.cat){actor.hairs=null;return;}
        if(actor.hairs==null) actor.hairs=new Whiskers();
        actor.hairs.Build(frame,actor,pet,For(pet));
    }
    void Build(RigFrame f,Animator a,Style s,Profile p)
    {
        var o=XYZ(f.u.headC);float r=f.u.headC.w;
        var F=XYZ(f.u.headF);var L=XYZ(f.u.headL);var U=XYZ(f.u.headU);
        float dt=a.time-stamp;
        bool fresh=lastProfile!=p || lastId!=s.id || dt>.15f || dt<0;
        if(fresh) {Array.Clear(rods,0,rods.Length);dt=0;oldSpeed=default;oldHead=o;oldL=L;}
        lastProfile=p; lastId=s.id;stamp=a.time;
        V3 inertia=default,turn=default;
        if(dt>.00001f) {
            float inv=1/max(dt,.003f);
            V3 speed=Limit((o-oldHead)*(inv/r),28);
            inertia=Limit((oldSpeed-speed)*(.00065f*inv),.24f);
            turn=Limit((oldL-L)*(.015f*inv),.24f);
            oldSpeed=speed; oldHead=o; oldL=L;
        }
        var ball=a.looseBall;
        if(a.toyShow>.02f && a.toy==Plaything.yarn) {
            var toy=a.toy.At(a.toyTime).p;float along=toy.x*sin(a.heading)+toy.y*cos(a.heading);
            ball=new V4(Rig.OriginX+toy.x*cos(a.heading)-toy.y*sin(a.heading),Rig.OriginY+along*.42f+toy.z*.9075f,
                -along*.9075f+toy.z*.42f,9*a.toyShow);
        }
        int count=0;
        float gait=a.act==Act.run?.088f:a.act==Act.walk?.046f:a.act==Act.drag?.064f:a.act==Act.climb?.075f:0;
        float pulse=gait*sin(4*PI*a.phase)+ (a.act==Act.purr?.036f*sin(23*a.t):0);
        float spring=s.whiskerSpring;
        float loX=999,loY=999,hiX=-999,hiY=-999;
        for(int side=-1;side<=1;side+=2)
        for(int j=0;j<p.angles.Length;j++){
            float t=(float)j/(p.angles.Length-1),noise=sin(p.seed*3.17f+j*7.91f+side*.61f);
            float x=.22f+.125f*(1-t)+.024f*noise, y=p.root-.135f*t+.018f*sin(4*j+side);
            float z=.095f+(float)Math.Sqrt(.71f-x*x-(y+.158f)*(y+.158f));
            var root=o+(F*z+L*(side*x)+U*y)*r;
            float angle=(p.angles[j]+noise*1.7f)*PI/180;
            float len=s.whiskerLength*(1-.285f*t*t+.064f*noise);
            var dir=(L*(side*cos(angle))+U*sin(angle)+F*(p.forward+.055f*noise)).Unit;
            var flow=inertia+turn*side+U*pulse-F*(.19f*a.push+gait*.8f);
            V3 tip=root+dir*(len*r);
            var goal=flow*((1.2f-.91f*spring)*len*(1+.07f*noise));
            if(a.touch>0 && F.z>-.08f) {
                var d=new V3(a.touchX-root.x,a.touchY-root.y,0);
                float pressure=clamp01(1-d.Length/(r*.95f))*a.touch;
                goal=goal+(U*(-.21f)+L*(.1f*side)-F*.13f)*(pressure*(1.43f-.88f*spring));
            }
            if(ball.w>0){
                var delta=XYZ(ball)-root;
                if(a.toyShow<=.02f || a.toy!=Plaything.yarn)delta.z=0;
                float contact=clamp(Dot(delta,dir),0,len*r);
                var offset=dir*contact-delta;
                float distance=offset.Length;
                if(distance<ball.w && distance>.001f)
                    goal=goal+offset*((1-distance/ball.w)*.36f/distance);
            }
            if(a.edges.x<a.edges.z && a.edges.y<a.edges.w) {
                var wall=new V3(clamp(tip.x,a.edges.x,a.edges.z)-tip.x,clamp(tip.y,a.edges.y,a.edges.w)-tip.y,0);
                if(Dot(wall,wall)>0)goal=goal+Limit(wall*(1/r)-U*(wall.Length*.014f),.42f);
            }
            goal=Limit(goal-dir*(Dot(dir,goal)*.85f),.42f);
            rods[count].Integrate(goal,(18+32*spring)*(1.13f-.17f*len+.053f*noise),dt);
            var bend=rods[count].bend;
            tip=root+(dir+bend).Unit*(len*r);
            var ctrl=root+(dir*.53f+(U*cos(angle)-L*(side*sin(angle)))*(p.arc*(1+.24f*noise)) + F*.085f + bend*.10f)*(len*r);
            float width=.78f*s.whiskerWidth*(r/21f)*(1+.1f*noise);
            float l=min(root.x,min(tip.x,ctrl.x)),b=min(root.y,min(tip.y,ctrl.y));
            float h=max(root.x,max(tip.x,ctrl.x)),v=max(root.y,max(tip.y,ctrl.y));
            loX=min(loX,l);loY=min(loY,b);hiX=max(hiX,h);hiY=max(hiY,v);
            hairs[count++]=new Prim{a=new V4(root,width), b=new V4(ctrl,0), sh=new V4(tip,0), up=new V4(l,b,h,v),info=p.pigment};
        }
        f.hairs=hairs;f.u.faceOptions.w=count;f.u.hairBounds=new V4(loX,loY,hiX,hiY);
    }
}
