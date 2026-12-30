using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

/// A picture in memory that both the GPU copy and GDI+ can write to. Premultiplied, top row first.
sealed class Surface : IDisposable
{
    public readonly int w, h; public readonly IntPtr bits, dc; public readonly Bitmap bmp;
    readonly IntPtr dib, old;
    public Surface(int w, int h)
    {
        this.w = w; this.h = h; dc = Native.CreateCompatibleDC(IntPtr.Zero);
        var bi = new Native.BITMAPINFO { size = 40, w = w, h = -h, planes = 1, bpp = 32 };
        dib = Native.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero) throw new InvalidOperationException("Windows could not make a picture of " + w + " x " + h);
        old = Native.SelectObject(dc, dib); bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
    }
    public unsafe void Clear() { var p = (uint*)bits; for (int i = 0; i < w * h; i++) p[i] = 0; }
    public void Dispose() { bmp.Dispose(); Native.SelectObject(dc, old); Native.DeleteObject(dib); Native.DeleteDC(dc); }
}

/// Draws the cat with Direct3D 11, which every Windows 10 and 11 has. Without a graphics card it falls back to the processor.
sealed unsafe class Renderer
{
    static Renderer shared; static readonly object gate = new object();
    public static Renderer Shared { get { lock (gate) return shared ?? (shared = new Renderer()); } }
    public bool Software { get; private set; }

    IntPtr dev, ctx, vs, ps, plush, cbU, cbP;
    sealed class Target { public int w, h; public IntPtr tex, rtv, staging, sprite, spriteView; public Surface toy; public long used; }
    readonly List<Target> targets = new List<Target>(); long clock;

    [StructLayout(LayoutKind.Sequential)] struct Tex2D { public int w, h, mips, array, format, sampleCount, sampleQuality, usage, bind, cpu, misc; }
    [StructLayout(LayoutKind.Sequential)] struct Buf { public int size, usage, bind, cpu, misc, stride; }
    [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr data; public int row, depth; }
    [StructLayout(LayoutKind.Sequential)] struct Viewport { public float x, y, w, h, min, max; }

    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, uint flags, IntPtr levels, uint nLevels, uint sdk, out IntPtr dev, out int level, out IntPtr ctx);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, IntPtr n, string name, IntPtr defines, IntPtr include, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr errors);

    static void* Fn(IntPtr o, int i) => (*(void***)o)[i];
    static void Ok(int hr, string what) { if (hr < 0) throw new InvalidOperationException(what + " failed (0x" + hr.ToString("X8") + ")"); }
    static void Release(ref IntPtr p) { if (p != IntPtr.Zero) { Marshal.Release(p); p = IntPtr.Zero; } }

    Renderer() { Create(); }
    void Create()
    {
        // 1 = graphics card, 5 = WARP, Windows' own software renderer
        int hr = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out _, out ctx);
        Software = hr < 0;
        if (hr < 0) Ok(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out _, out ctx), "Starting Direct3D 11");
        IntPtr a = Compile("vs", "vs_4_0"), b = Compile("fs", "ps_4_0"), s;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 12))(dev, Ptr(a), Size(a), IntPtr.Zero, &s), "Vertex shader"); vs = s;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 15))(dev, Ptr(b), Size(b), IntPtr.Zero, &s), "Pixel shader"); ps = s;
        Release(ref a); Release(ref b);
#if BAKE
        CreateCoatShader();
#endif
        cbU = Buffer(sizeof(Uniforms)); cbP = Buffer(sizeof(Prim) * 100);
    }
    void CreateCoatShader()
    {
        var code=Compile("plush","ps_4_0");IntPtr result;
        try {
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev,15))(dev,Ptr(code),Size(code),IntPtr.Zero,&result),"Fur shader");
            plush=result;
        } finally {Release(ref code);}
    }
    void Reset()        // the graphics driver was updated or crashed: start over
    {
        foreach (var t in targets) Free(t);
        targets.Clear(); Release(ref cbU); Release(ref cbP); Release(ref vs); Release(ref ps); Release(ref plush); Release(ref ctx); Release(ref dev); Create();
    }
    static IntPtr Ptr(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 3))(blob);
    static IntPtr Size(IntPtr blob) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)Fn(blob, 4))(blob);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCreateBlob(IntPtr size, out IntPtr blob);
    static IntPtr Compile(string entry, string target)
    {
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(entry + ".cso")) {
            if (input != null) {
                byte[] bytes = new byte[input.Length];
                using (var reader = new BinaryReader(input)) bytes = reader.ReadBytes((int)input.Length);
                Ok(D3DCreateBlob((IntPtr)bytes.Length, out var data), "Opening shader");
                Marshal.Copy(bytes, 0, Ptr(data), bytes.Length);
                return data;
            }
        }
        byte[] src; using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("cat.hlsl")) using (var m = new MemoryStream()) { r.CopyTo(m); src = m.ToArray(); }
        int hr = D3DCompile(src, (IntPtr)src.Length, "cat.hlsl", IntPtr.Zero, IntPtr.Zero, entry, target, 1 << 15, 0, out var code, out var err);
        if (hr < 0) throw new InvalidOperationException("Shader: " + (err == IntPtr.Zero ? hr.ToString("X8") : Marshal.PtrToStringAnsi(Ptr(err))));
        Release(ref err);
#if BAKE
        byte[] bytesOut = new byte[Size(code).ToInt32()]; Marshal.Copy(Ptr(code),bytesOut,0,bytesOut.Length); File.WriteAllBytes(entry + ".cso",bytesOut);
#endif
        return code;
    }
    IntPtr Buffer(int size)
    {
        var d = new Buf { size = (size + 15) / 16 * 16, bind = 4 }; IntPtr p;
        Ok(((delegate* unmanaged[Stdcall]<IntPtr, Buf*, IntPtr, IntPtr*, int>)Fn(dev, 3))(dev, &d, IntPtr.Zero, &p), "Buffer"); return p;
    }
    static void Free(Target t) { t.toy?.Dispose(); Release(ref t.spriteView); Release(ref t.sprite); Release(ref t.rtv); Release(ref t.tex); Release(ref t.staging); }
    Target For(int w, int h)
    {
        var t = targets.Find(x => x.w == w && x.h == h);
        if (t == null)
        {
            if (targets.Count >= 6) { targets.Sort((a, b) => a.used.CompareTo(b.used)); Free(targets[0]); targets.RemoveAt(0); }
            t = new Target { w = w, h = h }; IntPtr p;
            var make = (delegate* unmanaged[Stdcall]<IntPtr, Tex2D*, IntPtr, IntPtr*, int>)Fn(dev, 5);
            var d = new Tex2D { w = w, h = h, mips = 1, array = 1, format = 87, sampleCount = 1, bind = 0x20 };       // BGRA, render target
            Ok(make(dev, &d, IntPtr.Zero, &p), "Texture"); t.tex = p;
            d.usage = 3; d.bind = 0; d.cpu = 0x20000;                                                                  // staging, readable
            Ok(make(dev, &d, IntPtr.Zero, &p), "Readback texture"); t.staging = p;
            Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 9))(dev, t.tex, IntPtr.Zero, &p), "Render target"); t.rtv = p;
            targets.Add(t);
        }
        t.used = ++clock; return t;
    }

    /// Fills the surface with one frame. `ox`, `oy` is the canvas point at the bottom left corner.
    public void Draw(RigFrame f, Surface to, float scale, float ox = 0, float oy = 0)
    {
        lock (this)
        {
            if (!Try(f, to, scale, ox, oy)) { Reset(); if (!Try(f, to, scale, ox, oy)) throw new InvalidOperationException("The graphics driver stopped responding"); }
        }
    }
    bool Try(RigFrame f, Surface to, float scale, float ox, float oy)
    {
        var u = f.u;
        if(u.finish.z>0 && plush==IntPtr.Zero)CreateCoatShader();
        int n = Math.Min(100, f.prims.Count);
        u.view.x = scale; u.view.y = to.h; u.view.z = n; u.headC.x -= ox; u.headC.y -= oy; u.bodyOrigin.x -= ox; u.bodyOrigin.y -= oy;
        Prim* pr = stackalloc Prim[100];
        float left=10000, top=10000, right=-10000, bottom=-10000;
        void Extend(float x,float y,float r) {
            left=Math.Min(left,x-r); top=Math.Min(top,y-r);right=Math.Max(right,x+r); bottom=Math.Max(bottom,y+r);
        }
        for (int i = 0; i < n; i++)
        {
            var q = f.prims[i];
            q.a.x -= ox; q.a.y -= oy; q.b.x -= ox; q.b.y -= oy; q.sh.x -= ox; q.sh.y -= oy; q.sh.z -= ox; q.sh.w -= oy; pr[i] = q;
            Extend(q.a.x,q.a.y,q.a.w); Extend(q.b.x,q.b.y,q.b.w);
            Extend(q.sh.x,q.sh.y,q.a.w); Extend(q.sh.z,q.sh.w,q.b.w);
        }
        float margin=u.finish.z>0?Math.Max(14f,11f+u.p1.y):14f;
        u.bounds = new V4(left-margin,top-margin,right+margin,bottom+margin);
        if(f.hairs!=null) {
            // Reserve the tail of the existing constant buffer, outside the bone loop.
            if(n>80)throw new InvalidOperationException("Bone buffer overflow");
            u.hairBounds.x-=ox;u.hairBounds.z-=ox;u.hairBounds.y-=oy;u.hairBounds.w-=oy;
            for(int j=0;j<(int)u.faceOptions.w;j++){
                var q=f.hairs[j];
                q.a.x-=ox;q.a.y-=oy;q.b.x-=ox;q.b.y-=oy;q.sh.x-=ox;q.sh.y-=oy;
                q.up.x-=ox;q.up.y-=oy;q.up.z-=ox;q.up.w-=oy;
                pr[80+j]=q;
            }
        }
        Target t; try { t = For(to.w, to.h); } catch (InvalidOperationException) { return false; }
        var update = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)Fn(ctx, 48);
        // Reuse the GDI+ artwork as a transparent sprite. The shader compares its
        // depth to the animal at every pixel, including the raised paws.
        IntPtr view = IntPtr.Zero;
        var bindSprite = (delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 8);
        if (f.toyActor != null) {
            if (t.toy == null) {
                IntPtr buf;
                var desc = new Tex2D { w=to.w,h=to.h,mips=1,array=1,format=87,sampleCount=1,bind=8 };
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, Tex2D*, IntPtr, IntPtr*, int>)Fn(dev,5))(dev,&desc,IntPtr.Zero,&buf),"Toy sprite");
                t.sprite=buf;
                Ok(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev,7))(dev,t.sprite,IntPtr.Zero,&buf),"Toy view");
                t.spriteView=buf; t.toy=new Surface(to.w,to.h);
            }
            var actor = f.toyActor;
            t.toy.Clear();
            using(var g=Graphics.FromImage(t.toy.bmp)){Effects.Setup(g,to.h,scale,ox,oy);Toys.Draw(g,actor);}
            update(ctx,t.sprite,0,IntPtr.Zero,(void*)t.toy.bits,(uint)to.w*4,0);
            view=t.spriteView;
            var pos=actor.toy.At(actor.toyTime).p;
            float along=pos.x * M.sin(actor.heading) + pos.y * M.cos(actor.heading);
            // Place the artwork at the near face, so a touching paw doesn't
            // punch a hole through the centre of the sprite.
            float thickness=actor.toy==Plaything.yarn?8.5f:actor.toy==Plaything.mouse?5f:actor.toy==Plaything.fish?4.5f:1.3f;
            float depth=-along*.9075f + pos.z*.42f + thickness*actor.toyShow;
            u.toyPlane=new V4(1,depth,0,0);
        }
        bindSprite(ctx,0,1,&view);
        update(ctx, cbU, 0, IntPtr.Zero, &u, 0, 0); update(ctx, cbP, 0, IntPtr.Zero, pr, 0, 0);
        IntPtr rtv = t.rtv; IntPtr* cbs = stackalloc IntPtr[2]; cbs[0] = cbU; cbs[1] = cbP;
        var v = new Viewport { w = to.w, h = to.h, max = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33))(ctx, 1, &rtv, IntPtr.Zero);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1, &v);
        ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Fn(ctx, 24))(ctx, 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 11))(ctx, vs, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, uint, void>)Fn(ctx, 9))(ctx, u.finish.z>0?plush:ps, IntPtr.Zero, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 16))(ctx, 0, 2, cbs);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, void>)Fn(ctx, 13))(ctx, 3, 0);
        if (view != IntPtr.Zero) {view=IntPtr.Zero;bindSprite(ctx,0,1,&view);}
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, t.staging, t.tex);
        Mapped m;
        if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int, uint, Mapped*, int>)Fn(ctx, 14))(ctx, t.staging, 0, 1, 0, &m) < 0) return false;
        for (int y = 0; y < to.h; y++) System.Buffer.MemoryCopy((byte*)m.data + y * m.row, (byte*)to.bits + y * to.w * 4, to.w * 4, to.w * 4);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, t.staging, 0);
        return true;
    }
}
