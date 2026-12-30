using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

/// Short sounds for what the cat does. The files are made by promo/sound.py and live inside the .exe.
static class Sounds
{
    public static readonly string[] Names = new[] { "tap", "tap2", "roll", "purr", "fall" }.Concat(Enum.GetNames(typeof(Animal)).Select(a => "voice-" + a)).ToArray();
    static string Name(Act a, Animal n)
    {
        switch (a)
        {
            case Act.leftPaw: case Act.bothPaws: return "tap";
            case Act.rightPaw: return "tap2";
            case Act.roll: case Act.purr: case Act.fall: return a.ToString();
            case Act.meow: return "voice-" + n;
            default: return null;
        }
    }
    [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public ushort tag, channels; public uint rate, bytes; public ushort align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr data; public uint length, recorded; public IntPtr user; public uint flags, loops; public IntPtr next, reserved; }
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int device, ref Format f, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

    sealed class Wave { public Format f; public short[] samples; }
    static readonly Dictionary<string, Wave> cache = new Dictionary<string, Wave>();
    static readonly Dictionary<string, DateTime> began = new Dictionary<string, DateTime>();
    static Wave Load(string n)
    {
        lock (cache)
        {
            if (cache.TryGetValue(n, out var hit)) return hit;
            using (var r = new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(n + ".wav") ?? throw new FileNotFoundException(n)))
            {
                var w = new Wave(); r.ReadBytes(12);
                while (w.samples == null)
                {
                    string id = new string(r.ReadChars(4)); int size = r.ReadInt32();
                    if (id == "fmt ") { w.f = new Format { tag = r.ReadUInt16(), channels = r.ReadUInt16(), rate = r.ReadUInt32(), bytes = r.ReadUInt32(), align = r.ReadUInt16(), bits = r.ReadUInt16() }; r.ReadBytes(size - 16); }
                    else if (id == "data") { var b = r.ReadBytes(size); w.samples = new short[b.Length / 2]; Buffer.BlockCopy(b, 0, w.samples, 0, w.samples.Length * 2); }
                    else r.ReadBytes(size);
                }
                return cache[n] = w;
            }
        }
    }
    internal static bool IsPaw(Act a) => a == Act.leftPaw || a == Act.rightPaw || a == Act.bothPaws;
    // All bundled effects are 48 kHz, mono, signed PCM. Keep one output queue
    // warm across clicks instead of resetting the audio device for each paw.
    const int Block = 576, Slots = 4;
    sealed class Voice
    {
        public short[] data;
        public double level;
        public int pos;
    }
    sealed class Mixer
    {
        readonly List<Voice> voices = new List<Voice>();
        readonly int[] sum = new int[Block];
        public int Count => voices.Count;
        public void Add(short[] data, double level) => voices.Add(new Voice { data=data, level=level });
        public void Read(short[] dst)
        {
            Array.Clear(sum,0,Block);
            for(int j=voices.Count-1;j>=0;j--) {
                var v=voices[j]; int count=Math.Min(Block,v.data.Length-v.pos);
                for(int i=0;i<count;i++) sum[i]+=(int)Math.Round(v.data[v.pos+i]*v.level);
                v.pos+=count;
                if(v.pos==v.data.Length) voices.RemoveAt(j);
            }
            for(int i=0;i<Block;i++) dst[i]=(short)Math.Max(-32768, Math.Min(32767,sum[i]));
        }
    }
    static readonly Mixer mix = new Mixer();
    static bool running;
    public static void Play(Act a, Animal animal, double volume)
    {
        var n=Name(a,animal); if(n==null || volume<=0)return;
        var wave=Load(n);
        lock(mix) {
            var now=DateTime.UtcNow;
            if(!IsPaw(a) && began.TryGetValue(n,out var start) && (now-start).TotalSeconds<.45)return;
            if(mix.Count>=8)return;
            began[n]=now;
            mix.Add(wave.samples,Math.Min(1,volume));
            if(!running) Start();
        }
    }
    static void Start()
    {
        running=true;
        new Thread(Pump){ IsBackground=true,Name="Cat Cursor audio",Priority=ThreadPriority.AboveNormal }.Start();
    }
    static void Pump()
    {
        bool healthy=false;
        try { healthy=StreamAudio(); }
        finally {
            lock(mix) {
                running=false;
                if(!healthy) { var discard=new short[Block]; while(mix.Count>0)mix.Read(discard); }
                else if(mix.Count>0)Start(); // new click arrived during device close
            }
        }
    }
#if AUDIOQA
    internal static readonly List<short> trace = new List<short>();
    internal static int sessions,starved;
#endif
    static bool StreamAudio()
    {
        using(var done=new AutoResetEvent(false)) {
            var format=Load("tap").f;
            if(waveOutOpen(out var h,-1,ref format,done.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,0x50000)!=0)return false;
            var pcm=new short[Block];
            int size=Marshal.SizeOf(typeof(Header)), flagOffset=(int)Marshal.OffsetOf(typeof(Header),"flags");
            var headers=new IntPtr[Slots]; int prepared=0;
            try {
                for(int i=0;i<Slots;i++) {
                    var p=headers[i]=Marshal.AllocHGlobal(size+Block*2);
                    Marshal.StructureToPtr(new Header{data=p+size,length=Block*2},p,false);
                    if(waveOutPrepareHeader(h,p,size)!=0)return false;
                    prepared++;
                }
#if AUDIOQA
                sessions++;
#endif
                int idle=0, slot=0, queued=0;
                while(true) {
                    var p=headers[slot];
                    if(queued==Slots && (Marshal.ReadInt32(p,flagOffset)&1)==0) {
                        if(!done.WaitOne(1000)) return false;
                        continue;
                    }
                    lock(mix) {
                        if(mix.Count>0)idle=0;
                        else if(++idle>500)return true;
                        // Let a cold device wake before the first transient.
                        if(queued>0)mix.Read(pcm);
                    }
#if AUDIOQA
                    if(queued==Slots && (Marshal.ReadInt32(headers[(slot+Slots-1)%Slots],flagOffset)&1)!=0)starved++;
                    lock(trace)trace.AddRange(pcm);
                    Array.Clear(pcm,0,pcm.Length);
#endif
                    Marshal.Copy(pcm,0,p+size,Block);
                    if(waveOutWrite(h,p,size)!=0)return false;
                    if(queued<Slots)queued++;
                    slot=(slot+1)%Slots;
                }
            }
            finally {
                waveOutReset(h);
                for(int i=0;i<prepared;i++)waveOutUnprepareHeader(h,headers[i],size);
                waveOutClose(h);
                foreach(var p in headers)if(p!=IntPtr.Zero)Marshal.FreeHGlobal(p);
            }
        }
    }
    internal static bool CheckMix()
    {
        var test=new Mixer(); var s=Load("tap").samples; var block=new short[Block];
        for(int k=0;k<4;k++) {
            test.Add(s,1);
            for(int n=0;n<6;n++) {
                test.Read(block);
                for(int i=0;i<Block;i++){
                    int pos=n*Block+i;
                    if(block[i]!=(pos<s.Length?s[pos]:0))return false;
                }
            }
        }
        return test.Count==0;
    }
    /// For the tests: the sounds that are missing or empty.
    public static string[] Broken() => Names.Where(n => { try { var w = Load(n); return w.samples.Length < 1000 || w.f.bits != 16 || w.f.rate != 48000 || w.f.channels != 1 || w.f.tag != 1; } catch (IOException) { return true; } }).ToArray();
}
