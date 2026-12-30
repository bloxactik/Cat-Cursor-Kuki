using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static class Store
{
    /// Tests set CATCURSOR_DIR and get their own settings, so they never touch the real ones.
    public static readonly string Folder = Environment.GetEnvironmentVariable("CATCURSOR_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cat Cursor Kuki");
    static Store() { Directory.CreateDirectory(Folder); }
    public static void Write(string name, object o)
    {
        string p = Path.Combine(Folder, name), t = p + ".new";
        File.WriteAllText(t, new JavaScriptSerializer().Serialize(o));
        if (!File.Exists(p)) File.Move(t, p);
        else try { File.Replace(t,p,null); }
        catch (UnauthorizedAccessException) when (Environment.GetEnvironmentVariable("CATCURSOR_DIR") != null) { File.Copy(t,p,true); File.Delete(t); }
    }
}

sealed class Settings
{
    public Dictionary<string,float[]> coats = new Dictionary<string,float[]>();
    public Dictionary<string,float[]> vibrissae = new Dictionary<string,float[]>();
    public string selected = "cookie", language = "ru", look = "yarn", toy = "yarn";       // no language follows the computer
    public bool enabled = true, hidePointer = true, showDot = true, hideTyping = true, naps = true, sounds = true;
    public double size = 72, opacity = 1, soundVolume = 0.5;
}

sealed class Model
{
    public Settings set = new Settings();
    public IntPtr studioHandle;
    /// The chosen design, for drawings that don't know the model.
    public static volatile bool Red = true;
    public static string Accent => Red ? "C23A54" : "E5B437";
    public void Dress(string look) { set.look = look; Red = look != "parts"; SaveSoon(); }
    public readonly List<Style> custom = new List<Style>();
    volatile Style now = Style.Builtins[0];
    public Style Current => now;                    // the cat's thread reads this, so a style is replaced, never changed in place
    public event Action Changed;                    // the style, or the list of styles
    public event Action Toggled, Spoke;             // Spoke: another language was chosen
    Timer saving;

    const string PetFile="pets.json", Prefs="preferences.json";
    bool libraryReadable = true;
    public bool LibraryReadable => libraryReadable;
    public int LibraryRevision { get; private set; }
    public bool Dirty { get; private set; }
    public bool LoadedPet => custom.Any(x=>x.id==now.id);
    readonly List<Style> presets = Style.Builtins.OrderBy(x => x.id=="cookie" ? 0 : x.id=="serost" ? 1 : (int)x.pattern>=10 ? 2 : 3).Select(p=>p.Copy()).ToList();
    public IEnumerable<Style> Originals => presets;
    public Model()
    {
        var js = new JavaScriptSerializer();
        string s=Path.Combine(Store.Folder,Prefs), l=Path.Combine(Store.Folder,PetFile);
        if(!File.Exists(s)) s=Path.Combine(Store.Folder,"settings.json");
        try { if(File.Exists(s)) set=js.Deserialize<Settings>(File.ReadAllText(s))??set; }
        catch(Exception e) when(e is ArgumentException || e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException) {}
        set.size=Math.Max(36,Math.Min(150,set.size)); set.opacity=Math.Max(.3,Math.Min(1,set.opacity)); set.soundVolume=Math.Max(.05,Math.Min(1,set.soundVolume));
        Lang.Use(set.language); Red=set.look!="parts";
        // Old styles.json contains implicit snapshots. Keep it intact and out of the library.
        try {
            if(File.Exists(l)) {
                var rows=js.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText(l));
                var items=rows.Select(Style.FromJson).ToList();
                if(items.Any(x=>x.IsBuiltin || string.IsNullOrWhiteSpace(x.id) || string.IsNullOrWhiteSpace(x.name)) ||
                   items.Select(x=>x.id).Distinct().Count()!=items.Count) throw new InvalidDataException();
                custom.AddRange(items);
            }
        } catch(Exception e) when(!(e is OutOfMemoryException)) { libraryReadable=false; }
        if(set.coats==null)set.coats=new Dictionary<string,float[]>();
        if(set.vibrissae==null)set.vibrissae=new Dictionary<string,float[]>();
        foreach(var pet in presets.Concat(custom)) {
            if(set.coats.TryGetValue(pet.id,out var coat))Coat.Apply(pet,coat);
            if(set.vibrissae.TryGetValue(pet.id,out var w) && w!=null && w.Length==4) {
                pet.whiskers=w[0]>0;pet.whiskerLength=w[1];pet.whiskerWidth=w[2];pet.whiskerSpring=w[3];
                Whiskers.Validate(pet);
            }
        }
        now=Find(set.selected)??Find("cookie"); set.selected=now.id;
    }
    Style Find(string id)=>custom.Concat(presets).FirstOrDefault(x=>x.id==id);
    void Activate(Style pet)
    {
        now=pet; set.selected=pet.id; Dirty=false; SaveSoon(); Changed?.Invoke();
    }
    public void Select(string id) { var pet=Find(id); if(pet!=null)Activate(pet); }
    public void Edit(Action<Style> change)
    {
        var draft=now.Copy(); change(draft);
        if(draft.Key==now.Key)return;
        now=draft; Dirty=draft.Key!=Find(draft.id)?.Key; Changed?.Invoke();
    }
    // Store only the edited controls. Draft colours and accessories stay manual.
    public void EditWhiskers(Action<Style> change)=>EditDetail(change,false);
    public void EditCoat(Action<Style> change)=>EditDetail(change,true);
    void EditDetail(Action<Style> change,bool coat)
    {
        if(coat ? now.animal==Animal.picture : now.animal!=Animal.cat)return;
        var d=now.Copy();change(d);if(coat)Coat.Validate(d);else Whiskers.Validate(d);
        if(d.Key==now.Key)return;
        var original=Find(d.id);
        if(original!=null) {
            var updated=original.Copy();
            if(coat) {
                var values=Coat.Values(d);Coat.Apply(updated,values);
                lock(set)set.coats[d.id]=values;
            } else {
                updated.whiskers=d.whiskers; updated.whiskerLength=d.whiskerLength;
                updated.whiskerWidth=d.whiskerWidth; updated.whiskerSpring=d.whiskerSpring;
                lock(set)set.vibrissae[d.id]=new[]{d.whiskers?1f:0f,d.whiskerLength,d.whiskerWidth,d.whiskerSpring};
            }
            var list=original.IsBuiltin?presets:custom;
            list[list.IndexOf(original)]=updated;
            SaveSoon();LibraryRevision++;
        }
        now=d;Dirty=d.Key!=Find(d.id)?.Key;Changed?.Invoke();
    }
    public void Surprise() { now=Style.Surprise(); Dirty=true; Changed?.Invoke(); }
    static string NewId()=>Guid.NewGuid().ToString().ToUpperInvariant();
    public string ValidateName(string raw)
    {
        var name=(raw??"").Trim();
        if(!libraryReadable)return "pets.failed";
        if(name.Length<1 || name.Length>40 || name.Any(char.IsControl))return "pets.required";
        return custom.Any(x=>x.id!=now.id && string.Equals(x.name,name,StringComparison.OrdinalIgnoreCase))?"pets.duplicate":null;
    }
    public bool IsUpdate(string name)=>LoadedPet && string.Equals(Find(now.id).name,(name??"").Trim(),StringComparison.OrdinalIgnoreCase);
    bool WritePets(List<Style> items)
    {
        if(!libraryReadable)return false;
        try { Store.Write(PetFile,items.Select(x=>x.ToJson()).ToArray()); }
        catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException || e is ArgumentException){return false;}
        custom.Clear(); custom.AddRange(items); LibraryRevision++; return true;
    }
    public string SavePet(string raw)
    {
        string error=ValidateName(raw); if(error!=null)return error;
        var pet=now.Copy(); pet.name=raw.Trim();
        if(!IsUpdate(pet.name))pet.id=NewId();
        var next=custom.Where(x=>x.id!=pet.id).ToList(); next.Add(pet);
        if(!WritePets(next))return "pets.failed";
        Activate(pet); return null;
    }
    public bool DeletePet(string id)
    {
        if(!custom.Any(x=>x.id==id))return false;
        var next=custom.Where(x=>x.id!=id).ToList();
        if(!WritePets(next))return false;
        lock(set){set.vibrissae.Remove(id);set.coats.Remove(id);}
        if(now.id==id)Activate(custom.LastOrDefault()??Find("cookie"));
        else { if(set.selected==id)set.selected="cookie"; SaveSoon(); Changed?.Invoke(); }
        return true;
    }
    public void Speak(string id) { set.language = id; Lang.Use(id); SaveSoon(); Spoke?.Invoke(); }
    public void UsePicture(string file) { string n = NewId() + Path.GetExtension(file); File.Copy(file, Path.Combine(Store.Folder, n)); Edit(s => { s.animal = Animal.picture; s.imageFile = n; }); }

    public void Toggle(bool on) { if (set.enabled == on) return; set.enabled = on; SaveSoon(); Toggled?.Invoke(); }
    public void Sound(Act a) { if (set.sounds) Sounds.Play(a, now.animal, set.soundVolume); }

    public void SaveSoon() { if (saving == null) saving = new Timer(_ => Save()); saving.Change(400, Timeout.Infinite); }
    public void Save()
    {
        lock (set) try { Store.Write(Prefs, set); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }        // disk full or locked: try again at the next change
    }

    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public bool AtLogin
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(Run)) return k?.GetValue("Cat Cursor Kuki") is string s && s.IndexOf(Program.Exe, StringComparison.OrdinalIgnoreCase) >= 0; }
        set { using (var k = Registry.CurrentUser.CreateSubKey(Run)) if (value) k.SetValue("Cat Cursor Kuki", "\"" + Program.Exe + "\" --background"); else k.DeleteValue("Cat Cursor Kuki", false); }
    }
}
