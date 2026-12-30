using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

/// A see-through window that always stays on top.
class Layer : NativeWindow, IDisposable
{
    Surface s;
    readonly bool clickable;
    bool visible,refresh;
    int retryAfter, check;
    public int Recoveries { get; private set; }
    public Layer(bool clickable) { this.clickable=clickable; Create(); }
    void Create() => CreateHandle(new CreateParams { Caption="Cat Cursor layer",
        Style=unchecked((int)0x80000000) | (clickable?0:0x08000000),
        ExStyle=0x80000|0x8|0x80|0x08000000|(clickable?0:0x20) });
    protected override void WndProc(ref Message m)
    {
        if(!clickable) {
            switch(m.Msg) {
                case 0x7E: case 0x31E: refresh=true; break; // display or composition changed
                case 0x84: m.Result=(IntPtr)(-1); return; // HTTRANSPARENT
                case 0x21: m.Result=(IntPtr)3; return; // MA_NOACTIVATE
                case 0x14: m.Result=(IntPtr)1; return; // never erase with a solid brush
                case 0x10: return; // lifetime belongs to the tray
                case 0x112:
                    long op=m.WParam.ToInt64() & 0xfff0;
                    if(op==0xf020 || op==0xf060 || op==0xf010)return;
                    break;
            }
        }
        base.WndProc(ref m);
    }
    public Surface Canvas(int w, int h) { if (s == null || s.w != w || s.h != h) { s?.Dispose(); s = new Surface(w, h); } return s; }
    public void Present(int x, int y, double alpha)
    {
        var at = new Native.POINT { x = x, y = y }; var zero = new Native.POINT(); var size = new Native.SIZE { w = s.w, h = s.h };
        var b = new Native.BLEND { alpha = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, alpha))), format = 1 };
        bool Post() => Handle!=IntPtr.Zero && Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, s.dc, ref zero, 0, ref b, 2);
        bool ok=!refresh && Post();refresh=false;
        if(ok && visible && ++check>=8) {
            check=0;
            int required=0x80000|0x08000000|(clickable?0:0x20);
            ok=Native.IsWindowVisible(Handle) && !Native.IsIconic(Handle)
                && (Native.GetWindowLong(Handle,-20)&required)==required
                && Native.GetWindowRect(Handle,out var r) && r.l==x && r.t==y && r.r-x==s.w && r.b-y==s.h;
        }
        if(ok){ retryAfter=0;return; }
        // A shell transition can leave a redirected or invalid HWND. Recreate
        // just that window on its owning thread, preserving the simulation.
        if(retryAfter!=0 && unchecked(Environment.TickCount-retryAfter)<0)return;
        retryAfter=unchecked(Environment.TickCount+350);
        if(Handle!=IntPtr.Zero){ Native.ShowWindow(Handle,0); DestroyHandle(); }
        try {
            Create(); Recoveries++;
            if(Post()) {retryAfter=0; if(visible){ Show(true); Raise(); }}
        } catch(System.ComponentModel.Win32Exception) { /* retry on the next desktop */ }
    }
    public void Show(bool on) {visible=on;if(Handle!=IntPtr.Zero)Native.ShowWindow(Handle,on?8:0);}
    public void Raise() { if(Handle!=IntPtr.Zero) Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x413); }       // other always-on-top windows may have covered us
    public void Dispose() { if(Handle!=IntPtr.Zero)DestroyHandle(); s?.Dispose(); s = null; }
}

/// Hears clicks and scrolling anywhere on the screen. It never registers for the keyboard.
sealed class Ears : NativeWindow, IDisposable
{
    public int left, right, other, events; public double scroll;
    readonly byte[] buf = new byte[128];
    int held;
    // Count edges per button. A second report of a held button is not another press.
    internal static int Presses(ref int down, int flags)
    {
        int pressed = (flags & 0x15) & ~down;
        down = (down | pressed) & ~((flags >> 1) & 0x15);
        return pressed;
    }
    public Ears()
    {
        CreateHandle(new CreateParams { Parent = (IntPtr)(-3) });
        Native.RegisterRawInputDevices(new[] { new Native.RAWDEVICE { page = 1, usage = 2, flags = 0x100, target = Handle } }, 1, 8 + IntPtr.Size);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF)
        {
            int n = buf.Length, head = 8 + 2 * IntPtr.Size;
            if (Native.GetRawInputData(m.LParam, 0x10000003, buf, ref n, head) > 0 && BitConverter.ToInt32(buf, 0) == 0)
            {
                events++; int f = BitConverter.ToUInt16(buf, head + 4); short d = BitConverter.ToInt16(buf, head + 6);
                int pressed = Presses(ref held, f);
                if ((pressed & 1) != 0) left++; if ((pressed & 4) != 0) right++; if ((pressed & 0x10) != 0) other++;
                if ((f & 0xC00) != 0) scroll += d / 120.0 * 6;
            }
        }
        base.WndProc(ref m);
    }
    public void Dispose() => DestroyHandle();
}

// Input timestamps also advance for volume buttons. Allow one polling interval for
// the audio endpoint to report a change before classifying it as typing.
sealed class TypingFade
{
    double pending = -1;
    public bool Hidden { get; private set; }
    public bool Update(double now, bool enabled, bool typed, bool sound, double idle, bool clear)
    {
        if (!enabled || sound || idle < .05 || clear) { pending = -1; Hidden = false; }
        else {
            if (typed && idle > .3 && pending < 0) pending = now + .27;
            if (pending >= 0 && now >= pending) { Hidden = true; pending = -1; }
        }
        return Hidden;
    }
}

/// The cat on the screen. Runs on its own thread, so a busy settings window never makes it stutter.
sealed class Overlay
{
    readonly Model model; Thread thread; volatile bool stop;
    readonly ConcurrentQueue<Action> todo = new ConcurrentQueue<Action>();
    public Follower follower; public Yarn yarn;
    public volatile bool HasYarn;
    /// Self-test only: replaces the real mouse, and sees every finished frame.
    public Func<double, MouseSample?> script; public Func<Hearing> hearing = Reach.Now; public Action<double, Surface, Follower> watch; public Action done;
    public Exception failed;

    public Overlay(Model m) { model = m; }
    public void Start()
    {
        if (thread != null) return;
        stop = false; thread = new Thread(() => { try { Loop(); } catch (Exception e) { failed = e; SystemPointer.Restore(true); Program.Oops(e); } }) { IsBackground = true, Name = "cat" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
    }
    public void Stop() { if (thread == null) return; stop = true; if (Thread.CurrentThread != thread) thread.Join(3000); thread = null; HasYarn = false; SystemPointer.Restore(); }
    public void ToggleYarn() => todo.Enqueue(() => { if (yarn.Present) yarn.Remove(); else yarn.Toss(); });

    static bool Down(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;

    // Shell and audio services can stall while Start or an endpoint changes.
    // Sample off the window thread. Do not enqueue further requests while busy.
    sealed class DesktopState
    {
        int busy;
        public volatile bool fullScreen;
        public volatile float volume=-1;
        public void Poll() {
            if(Interlocked.Exchange(ref busy,1)!=0)return;
            ThreadPool.QueueUserWorkItem(_=>{
                try {
                    volume=SystemVolume.Read()??-1;
                    fullScreen=Native.SHQueryUserNotificationState(out int state)==0 && state==3;
                }
                catch(System.Runtime.InteropServices.COMException){fullScreen=false;}
                catch(System.Runtime.InteropServices.InvalidComObjectException){volume=-1;}
                catch(InvalidCastException){volume=-1;}
                catch(InvalidOperationException){volume=-1;}
                finally {Interlocked.Exchange(ref busy,0);}
            });
        }
    }
    void Loop()
    {
        bool timer=Native.timeBeginPeriod(1)==0;
        try { RunFrames(); } finally { if(timer)Native.timeEndPeriod(1); }
    }
    void RunFrames()
    {
        using (var win = new Layer(false)) using (var ears = new Ears())
        {
            yarn = new Yarn(); follower = new Follower();
            Native.GetCursorPos(out var at); double S = Native.Scale(at), before = 0, slow = 1, raise = 0, fade = 1, scripted = 0;
            follower.jump(new P2(at.x / S + 60, -at.y / S + 30)); win.Canvas(8, 8).Clear(); win.Present(at.x, at.y, 0); win.Show(true);
            int hz=Native.GetDeviceCaps(win.Canvas(8,8).dc,116);
            double interval=1d/(hz>=48 && hz<=360 ? hz : 60);
            var desktop=new DesktopState();
            float? volume = null, said = null; bool busy = false, menu = false, typing = false, away = false, swapped = false, deaf = false; uint lastInput = 0; string pointer = "";
            var typingFade = new TypingFade();
            var monitor=new Native.MONITORINFO{size=40}; IntPtr display=IntPtr.Zero;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!stop)
            {
                for(int pumped=0;pumped<256 && Native.PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1);pumped++) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
                while (todo.TryDequeue(out var job)) { job(); win.Raise(); }
                double now = clock.Elapsed.TotalSeconds, dt = Math.Max(0.001, Math.Min(0.05, now - before)); before = now; slow += dt; raise += dt;
                if (Native.GetCursorPos(out var spot)) at = spot;       // refused on the permission screen: stay where we were
                var ci = new Native.CURSORINFO { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO)) }; bool known = Native.GetCursorInfo(ref ci);

                if (slow > 0.2)     // things that only need checking a few times a second
                {
                    slow = 0; swapped = Native.GetSystemMetrics(23) != 0;
                    double s2 = Native.Scale(at); if (s2 != S) { follower.jump(new P2(follower.pos.x * S / s2, follower.pos.y * S / s2)); S = s2; }     // moved to a screen with another zoom level
                    if(script==null)desktop.Poll();
                    busy = known && (ci.cursor == SystemPointer.Starting || ci.cursor == SystemPointer.Wait);
                    var gt = new Native.GUITHREAD { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.GUITHREAD)) };
                    menu = Native.GetGUIThreadInfo(0, ref gt) && (gt.flags & 0x14) != 0;
                    away = script == null && desktop.fullScreen;       // a full-screen game
                    var hears = script == null ? hearing() : Hearing.all; deaf = hears != Hearing.all; away |= hears == Hearing.elsewhere;
                    if (!away && fade>.01) win.Raise();     // the taskbar comes forward whenever it is used
                }
                float level=desktop.volume;
                if(level>=0 && volume is float oldVolume && Math.Abs(level-oldVolume)>.0005f)said=level;
                volume=level>=0?(float?)level:null;
                // Something was typed if Windows saw input and the mouse did nothing. No key is ever read.
                // Windows hides clicks in administrator programs from us, so there the guess would be wrong.
                var li = new Native.LASTINPUT { size = 8 }; Native.GetLastInputInfo(ref li); bool typed = li.time != lastInput && ears.events == 0; lastInput = li.time;
                MouseSample m;
                if (script != null) { scripted += dt; if (!(script(scripted) is MouseSample x)) { done?.Invoke(); return; } m = x; }
                else
                {
                    m = new MouseSample { p = new P2(at.x / S, -at.y / S), left = Down(swapped ? 2 : 1), right = Down(swapped ? 1 : 2), other = Down(4), leftClicks = swapped ? ears.right : ears.left, rightClicks = swapped ? ears.left : ears.right, otherClicks = ears.other, scroll = ears.scroll, volume = said, busy = busy, small = menu, typed = typed };
                    said = null;
                }
                if (m.volume.HasValue) m.typed = false;
                ears.left = ears.right = ears.other = ears.events = 0; ears.scroll = 0;

                double k = model.set.size / 100; follower.size = k; follower.allowSleep = model.set.naps; follower.toy = Toys.Read(model.set.toy);
                if(script==null && model.Current.animal==Animal.cat) {
                    var screen=Native.MonitorFromPoint(at,2);
                    if(display!=screen || slow==0){display=screen;Native.GetMonitorInfo(screen,ref monitor);}
                    var bounds=monitor.all;
                    if(bounds.r>bounds.l && at.y>bounds.t+65*S*k && at.y<bounds.b-45*S*k)
                        m.wall=at.x-bounds.l<9*S?-1:bounds.r-at.x<=9*S?1:0;
                }
                var was = follower.pos; follower.step(dt, m);
                if (script == null && follower.cue is Act cue) {
                    // The editor plays the selected move itself, on button activation.
                    var studio = model.studioHandle;
                    if (!Sounds.IsPaw(cue) || studio == IntPtr.Zero || Native.WindowFromPoint(at) != studio)
                        model.Sound(cue);
                }
                bool talking = m.volume.HasValue || follower.anim.act == Act.meow;
                typing = typingFade.Update(now, model.set.hideTyping && !deaf, m.typed, talking, follower.idle, follower.calm > 30 && follower.anim.act == Act.play);
                if (talking && !away) fade = 1;

                // The arrow becomes the dot. Asked again now and then, because Windows reloads its pointers when the theme changes.
                string want = script != null || !model.set.hidePointer || away ? "own" : (model.set.showDot && !typing ? "dot" : "none") + S;
                if (want != pointer || raise > 2) { if (want == "own") SystemPointer.Restore(); else SystemPointer.Replace(want.StartsWith("dot"), S); pointer = want; }
                if (raise > 2) raise = 0;

                fade += ((typing || away ? 0 : 1) - fade) * (1 - Math.Exp(-10 * dt));
                double z = S * k * follower.shrink, x0 = follower.pos.x * S - Rig.OriginX * z, y0 = -follower.pos.y * S + Rig.OriginY * z;
                int left = (int)Math.Floor(x0), bottom = (int)Math.Ceiling(y0), w = (int)Math.Ceiling(Rig.CanvasW * z) + 1, h = (int)Math.Ceiling(Rig.CanvasH * z) + 1;
                if (fade > 0.01 || script != null)
                {
                    var animal=model.Current;
                    if(animal.whiskers && animal.animal==Animal.cat) {
                        var rect=monitor.all;
                        follower.anim.edges=new V4((float)((rect.l-x0)/z),(float)((y0-rect.b)/z),(float)((rect.r-x0)/z),(float)((y0-rect.t)/z));
                        follower.anim.touchX=(float)((at.x-x0)/z);follower.anim.touchY=(float)((y0-at.y)/z);
                        follower.anim.touch=m.left?1:.62f;
                        follower.anim.looseBall=yarn.Obstacle(x0,y0,z);
                    }
                    var c = win.Canvas(w, h); Still.Live(c, follower.anim, animal, (float)z, (float)((left - x0) / z), (float)((y0 - bottom) / z));
                    win.Present(left, bottom - h, fade * model.set.opacity); watch?.Invoke(scripted, c, follower);
                }
                else { win.Canvas(w,h).Clear(); win.Present(left, bottom-h,0); }
                yarn.Step(dt, at, m.left, S); HasYarn = yarn.Present;

                // Napping costs next to nothing: drop the frame rate when little is happening.
                bool quiet = follower.idle > 1.5 && M.hypot(follower.pos.x - was.x, follower.pos.y - was.y) < 0.05 && !yarn.Moving && follower.anim.act != Act.play;
                if (script != null) Thread.Sleep(8);
                else if (follower.anim.act == Act.sleep && follower.idle > 45 || fade < 0.01) Thread.Sleep(55);
                else if (quiet && !talking) Thread.Sleep(26);
                else {
                    // Never wait indefinitely on the compositor when the shell switches surfaces.
                    int remain=(int)Math.Round(1000*(interval-(clock.Elapsed.TotalSeconds-now)));
                    if(remain>0)Thread.Sleep(remain);
                }
            }
            yarn.Remove();
        }
    }
}

/// A ball of yarn that lives on the screen. Drag it, throw it, or let the cat bump into it. Screen pixels, y down.
sealed class Yarn
{
    sealed class Ball : Layer
    {
        public Action grab, away; public Ball() : base(true) { }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x201) grab(); else if (m.Msg == 0x204) { away(); return; } base.WndProc(ref m); }
    }
    Ball win; double x, y, vx, vy, spin, lx, ly, S = 1; bool grabbed, gone, red;
    const double R = 17;
    public bool Present => win != null;
    public V4 Obstacle(double x0,double y0,double z) => win==null ? default :
        new V4((float)((x-x0)/z),(float)((y0-y)/z),0,(float)(R*S/z));
    public bool Moving => win != null && (grabbed || M.hypot(vx, vy) > 3);

    public void Toss()
    {
        Native.GetCursorPos(out var p); S = Native.Scale(p); gone = false;
        if (win == null) win = new Ball { grab = () => { grabbed = true; vx = vy = 0; }, away = () => gone = true };
        x = lx = p.x; y = ly = p.y; vx = M.random(380, 620) * (M.random(0, 1) < 0.5 ? 1 : -1) * S; vy = M.random(-300, 300) * S;
        Paint(); win.Show(true); win.Raise();
    }
    public void Remove() { win?.Dispose(); win = null; grabbed = false; }

    public void Step(double dt, Native.POINT p, bool held, double scale)
    {
        if (win == null) return;
        if (gone) { Remove(); return; }
        double px = (p.x - lx) / dt, py = (p.y - ly) / dt, r = R * S; lx = p.x; ly = p.y; bool was = Moving;
        if (grabbed)
        {
            if (held) { vx += (px - vx) * 0.35; vy += (py - vy) * 0.35; spin += (p.x - x) / r; x = p.x; y = p.y; }
            else { grabbed = false; double s = M.hypot(vx, vy), top = 1600 * S; if (s > top) { vx *= top / s; vy *= top / s; } }
        }
        else
        {
            double ox = x - p.x, oy = y - p.y, d = M.hypot(ox, oy), sp = M.hypot(px, py);
            if (!held && d < r + 4 && sp > 420 * S) { double n = Math.Max(d, 1), push = Math.Min(700 * S, sp * 0.45); vx = ox / n * push * 0.4 + px / sp * push; vy = oy / n * push * 0.4 + py / sp * push; }
            x += vx * dt; y += vy * dt; spin += vx * dt / r; double f = Math.Exp(-1.5 * dt); vx *= f; vy *= f;
            if (M.hypot(vx, vy) < 3) vx = vy = 0;
            var i = new Native.MONITORINFO { size = 40 }; Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { x = (int)x, y = (int)y }, 2), ref i); var b = i.work;
            if (x < b.l + r) { x = b.l + r; vx = Math.Abs(vx) * 0.7; } if (x > b.r - r) { x = b.r - r; vx = -Math.Abs(vx) * 0.7; }
            if (y < b.t + r) { y = b.t + r; vy = Math.Abs(vy) * 0.7; } if (y > b.b - r) { y = b.b - r; vy = -Math.Abs(vy) * 0.7; }
        }
        if (Moving || was || red != Model.Red) Paint();
    }
    void Paint()
    {
        red = Model.Red; int n = (int)(64 * S); var c = win.Canvas(n, n); c.Clear();
        using (var g = Graphics.FromImage(c.bmp)) using (var gold = new SolidBrush(Style.Rgb(red ? "C23A54" : "E5B437"))) using (var ground = new SolidBrush(Color.FromArgb(36, 0, 0, 0)))
        using (var white = new Pen(Color.White, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var thread = new Pen(gold, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var dark = new Pen(Style.Rgb(red ? "8E2239" : "B98A1E"), 1.1f)) using (var clip = new GraphicsPath())
        {
            Effects.Setup(g, n, (float)S); const float r = 16;
            g.FillEllipse(ground, 20, 11, 34, 11);
            g.DrawBezier(white, 38, 18, 48, 8, 52, 22, 61, 15); g.FillEllipse(Brushes.White, 32 - r - 1.8f, 32 - r - 1.8f, 2 * r + 3.6f, 2 * r + 3.6f); g.DrawBezier(thread, 38, 18, 48, 8, 52, 22, 61, 15);
            g.FillEllipse(gold, 32 - r, 32 - r, 2 * r, 2 * r);
            clip.AddEllipse(32 - r + 0.4f, 32 - r + 0.4f, 2 * r - 0.8f, 2 * r - 0.8f); g.SetClip(clip);
            foreach (var (turn, lines) in new[] { (0.5, 5), (-1.0, 4), (2.2, 4) })
            {
                var st = g.Save(); g.TranslateTransform(32, 32); g.RotateTransform((float)((turn - spin) * 57.29578));
                for (int i = 0; i < lines; i++) { float q = 3 + i * 3.2f; g.DrawBezier(dark, -r, q - 5, -r / 3, q + 3, r * 0.23f, q + 3.7f, r * 0.7f, q - 3); }
                g.Restore(st);
            }
        }
        win.Present((int)(x - n / 2.0), (int)(y - n / 2.0), 1);
    }
}
