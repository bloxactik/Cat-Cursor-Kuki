using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;

// Member names match the Mac app's styles.json, so styles can be shared between the two.
enum Animal { cat, fox, bunny, bear, dog, picture }
enum Pattern { solid, tabby, tuxedo, patches, points, spots, cookie = 8, grey = 9, mackerel = 10, honey = 11, marble = 12 }
enum Accessory { none, collar, bow, santa }

/// Everything that makes one character look different from another. Colours are "RRGGBB".
sealed class Style
{
    public string id = Guid.NewGuid().ToString().ToUpperInvariant(), name = "Midnight";
    public Animal animal = Animal.cat;
    public Pattern pattern = Pattern.solid;
    public string fur = "050505", fur2 = "2A2A2A", eye = "E5B437", pupil = "050505";
    public float pupilSize = 0.68f, eyeSize = 1;
    public string outline = "FAFAF7";
    public float outlineWidth = 1;
    public string inner = "161616";
    public bool nose = false, restingMouth = false, naturalEyes = false;
    public float ovalSize = .44f;
    public string iris = "C6E369";
    public string EyeColour => naturalEyes ? iris : eye;
    public float PupilScale => naturalEyes ? ovalSize : pupilSize;
    public string accent = "E5B437";
    public Accessory accessory = Accessory.none;
    public string accessoryColor = "D8392F";
    public string fur3 = "EBA049";
    public float plump = 0, fold = 0, earSpread;
    public string whiskerProfile = "";
    public bool coatOn;
    public float coatLength=.32f,coatDensity=.7f,coatLoft=.4f,coatSoftness=.65f,coatVariation=.3f,coatMotion=.3f;
    public bool whiskers = true;
    public float whiskerLength = 1, whiskerWidth = 1, whiskerSpring = .6f;
    public bool ThirdColour => pattern==Pattern.cookie || (int)pattern>=10;
    static Style() {
        foreach(var pet in Builtins) {
            pet.whiskerProfile=pet.id;
            Whiskers.Reset(pet);Coat.Reset(pet);
        }
    }
    public float chub = 1, head = 1, ears = 1, tail = 1, fluff = 1;
    public string word = "MEOW!", emoji = "\U0001F438", imageFile = null;

    public static string[] AnimalLabels => Enum.GetNames(typeof(Animal)).Select(n => Lang.L("animal." + n)).ToArray();
    public static Pattern[] Patterns => (Pattern[])Enum.GetValues(typeof(Pattern));
    public static string[] PatternLabels => Enum.GetNames(typeof(Pattern)).Select(n => Lang.L("pattern." + n)).ToArray();
    public static string[] AccessoryLabels => Enum.GetNames(typeof(Accessory)).Select(n => Lang.L("wear." + n)).ToArray();
    public static string Word(Animal a) => new[] { "MEOW!", "YIP!", "SQUEAK!", "ROAR!", "WOOF!", "HEY!" }[(int)a];

    public static readonly Style[] Builtins = {
        new Style { id = "midnight" },
        new Style { id = "marmalade", name = "Marmalade", pattern = Pattern.tabby, fur = "F08C2E", fur2 = "B9531A", eye = "FFFFFF", pupil = "1A1210", pupilSize = 0.84f, inner = "F6B07A" },
        new Style { id = "tuxedo", name = "Tuxedo", pattern = Pattern.tuxedo, fur = "17181C", fur2 = "FBFAF6", eye = "8CCB5E", pupil = "0B0B0B", pupilSize = 0.7f, outline = "D9DCE3", inner = "E9A7A7", nose = true, accessory = Accessory.bow },
        new Style { id = "calico", name = "Calico", pattern = Pattern.patches, fur = "FBF5EA", fur2 = "E58A3A", eye = "5B9E6B", pupil = "171310", pupilSize = 0.74f, outline = "C9BBA6", inner = "F2B6AC", nose = true },
        new Style { id = "siamese", name = "Siamese", pattern = Pattern.points, fur = "EFE2CC", fur2 = "4A382F", eye = "6FB6E8", pupil = "14202B", pupilSize = 0.62f, inner = "6B5145" },
        new Style { id = "smoke", name = "Smoke", pattern = Pattern.tabby, fur = "8E97A3", fur2 = "59626F", eye = "F2D24B", pupil = "15181C", pupilSize = 0.66f, inner = "C8A3A6", nose = true, accessory = Accessory.collar, chub = 1.1f },
        new Style { id = "fox", name = "Fox", animal = Animal.fox, pattern = Pattern.tuxedo, fur = "E2642B", fur2 = "FFF6EA", eye = "2A1712", pupil = "1A0E0A", pupilSize = 0.9f, eyeSize = 0.85f, inner = "3A2019", nose = true, ears = 1.05f, tail = 1.05f, fluff = 2.6f, word = "YIP!" },
        new Style { id = "bunny", name = "Bunny", animal = Animal.bunny, fur = "FFF9F3", fur2 = "F3DCD3", eye = "3A2B2B", pupil = "241919", pupilSize = 0.9f, outline = "D9C6BF", inner = "F6B8BE", nose = true, accent = "F08CA0", word = "SQUEAK!" },
        new Style { id = "bear", name = "Bear", animal = Animal.bear, fur = "8A5A3A", fur2 = "D9B48C", eye = "20130C", pupil = "160C07", pupilSize = 0.9f, eyeSize = 0.8f, inner = "D9B48C", nose = true, chub = 1.18f, word = "ROAR!" },
        new Style { id = "puppy", name = "Puppy", animal = Animal.dog, pattern = Pattern.patches, fur = "FFF4E2", fur2 = "A86A3D", eye = "2A1B12", pupil = "1B110B", pupilSize = 0.9f, outline = "CDB79C", inner = "A86A3D", nose = true, accessory = Accessory.collar, accessoryColor = "3E8EDE", word = "WOOF!" },
        new Style { id = "santa", name = "Santa Paws", accessory = Accessory.santa },
        new Style { id = "cookie", name = "Куки", pattern = Pattern.cookie, restingMouth = true, fur = "151417", fur2 = "FFFDF6", fur3 = "E89B43", eye = "F7F4CB", pupil = "0C0D12", pupilSize = .82f, eyeSize = 1.32f, nose = true, inner = "B48373", outline = "FFF7EC", accent = "F29178", head = 1.09f, chub = 1.06f, plump = .19f, ears = .93f, fluff = 1.28f },
        new Style { id = "serost", name = "Серость", pattern = Pattern.grey, restingMouth = true, fur = "626774", fur2 = "A4A8B2", eye = "DC8834", pupil = "100F15", pupilSize = .72f, eyeSize = .97f, inner = "525661", nose = true, outline = "F4F6FB", accent = "F3AC54", head = 1.08f, plump = .56f, fold = .96f, fluff = 1.58f },
        new Style { id = "pixel", name = "серо-коричневость", pattern = Pattern.mackerel, fur="938978", fur2="302C28", fur3="F8F5E8", eye="CCD4AB", pupil="0D1218", pupilSize=.81f, eyeSize=1.24f, inner="897567", outline="FFFDF4", nose=true, restingMouth=true, ears=.82f, earSpread=.78f, head=1.08f, plump=.22f, fluff=1.36f, accessory=Accessory.collar, accessoryColor="3B3130" },
        new Style { id = "toffee", name = "рыжесть", pattern = Pattern.honey, fur="EBA85F", fur2="AC5429", fur3="FFE6BA", eye="BC8D50", pupil="160F0D", pupilSize=.78f, eyeSize=1.23f, inner="F2B38B", outline="FFFAEB", nose=true, restingMouth=true, ears=.9f, earSpread=.96f, head=1.05f, chub=1.03f, plump=.29f, fluff=1.4f },
        new Style { id = "olive", name = "светло-серость", pattern = Pattern.marble, fur="92877E", fur2="463A35", fur3="F7E9CD", eye="879958", pupil="141A0C", pupilSize=.53f, eyeSize=1.16f, inner="C5AB9B", outline="FCF8EF", nose=true, restingMouth=true, ears=.84f, earSpread=.85f, head=1.11f, chub=1.09f, plump=.47f, fluff=1.84f },
        new Style { id = "frog", name = "Emoji", animal = Animal.picture, word = "RIBBIT!" },
    };
    /// What people read. A style is saved with its English words, and words somebody typed are never translated.
    public string Title { get { var b = Builtins.FirstOrDefault(x => x.id == id); return b != null && b.name == name ? Lang.L("style." + id) : name; } }
    public string Says => Words.TryGetValue(word ?? "", out var k) ? Lang.L("word." + k) : word;
    static readonly Dictionary<string, string> Words = new Dictionary<string, string> { ["MEOW!"] = "meow", ["YIP!"] = "yip", ["SQUEAK!"] = "squeak", ["ROAR!"] = "roar", ["WOOF!"] = "woof", ["HEY!"] = "hey", ["RIBBIT!"] = "ribbit", ["ZAP!"] = "zap", ["FWOOSH!"] = "fwoosh", ["BRRR!"] = "brrr", ["BOOM!"] = "boom", ["POOF!"] = "poof", ["TA-DA!"] = "tada" };
    public bool IsBuiltin => Builtins.Any(b => b.id == id);
    public Style Copy() => (Style)MemberwiseClone();

    static readonly FieldInfo[] Fields = typeof(Style).GetFields(BindingFlags.Public | BindingFlags.Instance);
    /// Every setting in one string: used to compare styles and to name cached pictures.
    public string Key => string.Join("|", Fields.Select(f => Convert.ToString(f.GetValue(this), System.Globalization.CultureInfo.InvariantCulture)));

    public Dictionary<string, object> ToJson()
    {
        var d = new Dictionary<string, object>();
        foreach (var f in Fields)
        {
            var v = f.GetValue(this);
            if (v == null) continue;
            d[f.Name] = v is Pattern p ? (int)p : v is Enum ? v.ToString() : v;
        }
        return d;
    }
    public static Style FromJson(IDictionary<string, object> d)
    {
        var s = new Style();
        foreach (var f in Fields)
        {
            if (!d.TryGetValue(f.Name, out var v) || v == null) continue;
            if (f.FieldType.IsEnum) { var e = Enum.Parse(f.FieldType, Convert.ToString(v)); if (Enum.IsDefined(f.FieldType, e)) f.SetValue(s, e); }
            else if (f.FieldType == typeof(float)) { var x = Convert.ToSingle(v); if (!float.IsNaN(x) && !float.IsInfinity(x)) f.SetValue(s, x); }
            else f.SetValue(s, Convert.ChangeType(v, f.FieldType));
        }
        if (!d.ContainsKey("restingMouth")) s.restingMouth = s.nose && s.animal == Animal.cat && (s.pattern == Pattern.cookie || s.pattern == Pattern.grey);
        s.ovalSize = M.clamp(s.ovalSize,.3f,.95f);
        if(!d.ContainsKey("whiskerProfile")){
            s.whiskerProfile=(Builtins.FirstOrDefault(x=>x.pattern==s.pattern && x.animal==s.animal)??Builtins[0]).id;
            Whiskers.Reset(s);
        }
        if(!d.ContainsKey("coatLength")) {Coat.Reset(s);s.coatOn=false;}
        Coat.Validate(s);
        Whiskers.Validate(s); s.earSpread=M.clamp01(s.earSpread);
        s.plump = M.clamp01(s.plump); s.fold = M.clamp01(s.fold);
        return s;
    }

    static readonly Random R = new Random();
    static double In(double a, double b) => a + (b - a) * R.NextDouble();
    static T Pick<T>(params T[] l) => l[R.Next(l.Length)];
    public static Style Surprise()
    {
        var s = new Style { name = Pick(Lang.L("surprise.names").Split(',', '，', '、').Select(x => x.Trim()).Where(x => x != "").DefaultIfEmpty("Biscuit").ToArray()), animal = Pick(Animal.cat, Animal.cat, Animal.cat, Animal.fox, Animal.bunny, Animal.bear, Animal.dog) };
        Coat.Reset(s);
        s.word = Word(s.animal); s.pattern = (Pattern)R.Next(6);
        double h = In(0, 1); bool dark = R.Next(2) == 0;
        s.fur = Hsb(h, In(0.15, 0.7), dark ? In(0.1, 0.35) : In(0.75, 1));
        s.fur2 = Hsb(h + In(-0.08, 0.08), In(0.2, 0.7), dark ? In(0.6, 1) : In(0.3, 0.6));
        s.eye = Hsb(h + 0.5, 0.65, 0.95); s.pupil = "101010"; s.pupilSize = (float)In(0.6, 0.85);
        s.inner = Hsb(0.98, 0.3, 0.92); s.nose = R.Next(2) == 0; s.accent = s.eye;
        s.accessory = (Accessory)R.Next(4); s.accessoryColor = Hsb(h + 0.35, 0.75, 0.85);
        s.chub = (float)In(0.88, 1.22); s.head = (float)In(0.9, 1.15); s.ears = (float)In(0.8, 1.25); s.tail = (float)In(0.7, 1.2);
        s.fluff = s.animal == Animal.fox ? 2.4f : (float)In(0.9, 1.9);
        return s;
    }
    static string Hsb(double h, double s, double b)
    {
        h = (h - Math.Floor(h)) * 6;
        double F(double n) { double k = (n + h) % 6; return b - b * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return Hex((int)Math.Round(F(5) * 255), (int)Math.Round(F(3) * 255), (int)Math.Round(F(1) * 255));
    }
    public static string Hex(int r, int g, int b) => $"{r:X2}{g:X2}{b:X2}";
    public static Color Rgb(string hex, double alpha = 1)
    {
        int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var v);
        return Color.FromArgb((int)(Math.Max(0, Math.Min(1, alpha)) * 255), v >> 16 & 255, v >> 8 & 255, v & 255);
    }
    public static V4 Vec(string hex) { var c = Rgb(hex); return new V4(c.R / 255f, c.G / 255f, c.B / 255f, 1); }
}
