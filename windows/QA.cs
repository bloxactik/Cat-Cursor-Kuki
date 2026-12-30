using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Diagnostics;
class QA {
 static Style Pet(string id){return Style.Builtins.First(y=>y.id==id).Copy();}
 static unsafe int Diff(Surface left,Surface right) {
    int count=0;
    uint* a=(uint*)left.bits;uint* b=(uint*)right.bits;
    for(int i=0;i<left.w*left.h;i++)if(a[i]!=b[i])count++;
    return count;
 }
 static int CoatTests(){
    void check(bool ok,string label){if(!ok)throw new Exception(label);}
    var pets=Style.Builtins.Where(p=>p.animal!=Animal.picture).Select(p=>p.Copy()).ToArray();
    check(Style.Builtins.All(p=>!p.coatOn),"defaults");
    check(pets.Select(p=>string.Join(",",Coat.Values(p))).Distinct().Count()==pets.Length,"distinct presets");
    foreach(var p in pets){
       var legacy=p.ToJson().Where(x=>!x.Key.StartsWith("coat")).ToDictionary(x=>x.Key,x=>x.Value);
       check(Style.FromJson(legacy).Key==p.Key,"legacy "+p.id);
    }
    check(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CATCURSOR_DIR"))&&!File.Exists(Path.Combine(Store.Folder,"pets.json")),"need fresh profile");
    var old=Pet("olive");old.id="old";old.name="Test 145";old.fur="123456";old.whiskerWidth=.77f;
    Store.Write("pets.json",new[]{old.ToJson().Where(x=>!x.Key.StartsWith("coat")).ToDictionary(x=>x.Key,x=>x.Value)});
    Store.Write("preferences.json",new{selected="old",language="ru"});
    var m=new Model();check(m.Current.Key==old.Key,"old file");
    m.Edit(s=>s.eye="AABBCC");
    m.EditCoat(s=>{s.coatOn=true;s.coatLength=.1f;});m.Save();
    var restored=new Model().Current;
    check(restored.coatOn && restored.coatLength==.1f && restored.whiskerWidth==.77f && restored.eye==old.eye && m.Dirty,"draft");
    m.Select("olive");check(!m.Current.coatOn,"cross talk");
    for(int i=0;i<20;i++){
       check(m.SavePet("Saved test")==null,"add");
       var key=m.Current.id;
       m.EditCoat(s=>{s.coatOn=true;s.coatDensity=.21f;});
       m.Save();check(new Model().Current.Key==m.Current.Key,"restore");
       check(m.DeletePet(key) && !m.set.coats.ContainsKey(key),"delete");
       m.Select("olive");
    }
    Console.WriteLine("Legacy profile, preferences, draft isolation, 20 save/delete/re-add cycles OK");
    using(var l=new Surface(240,220))using(var r=new Surface(240,220)){
        var x=Pet("olive");x.coatOn=true;
        var a=new Animator{heading=-.8f,gait=2.6f};a.play(Act.run);
        for(int i=0;i<20;i++){a.step(.016f);Still.Live(l,a,x,1);}
        for(int j=1;j<=6;j++){
            var values=Coat.Values(x);values[j]=0;Coat.Apply(x,values);Still.Live(l,a,x,1);
            values[j]=1;Coat.Apply(x,values);
            if(j==6){a.turnRate=6;}
            Still.Live(r,a,x,1);
            int count=Diff(l,r);Console.WriteLine("Param "+j+" delta "+count);check(count>10,"inactive slider");
        }
        x.coatOn=false;a.turnRate=0;Still.Live(l,a,x,1);check(a.coatState.id==null,"motion left on");
        x.coatOn=true;Still.Live(r,a,x,1);x.coatOn=false;Still.Live(r,a,x,1);check(Diff(l,r)==0,"disabled changed pixels");
        int frames=0;
        foreach(var pet in pets){
           a=new Animator();
           foreach(Act act in Enum.GetValues(typeof(Act))){
              a.play(act);
              for(int k=0;k<5;k++){
                  bool big=(k&1)==1;pet.head=big?1.25f:.8f;pet.plump=big?1:0;pet.chub=big?1.35f:.8f;
                  pet.ears=big?1.5f:.5f;pet.tail=big?1.3f:.4f;pet.fluff=big?3:.8f;
                  float v=k<2?0:1;
                  Coat.Apply(pet,new[]{1f,v,v,v,v,v,v});
                  if(k==4){pet.outlineWidth=0;pet.coatMotion=.67f;pet.coatDensity=.25f;}
                  else pet.outlineWidth=1;
                  a.heading+=.12f;a.step(.0167f);Still.Live(l,a,pet,1);frames++;
                  check(a.coatState.bend.Length<=1.1f,"unstable motion");
              }
           }
        }
        Console.WriteLine(frames+" extreme poses OK");
    }
    void Batch(){
       System.Threading.Tasks.Parallel.For(0,4,i=>{
           var pet=pets[i].Copy();var actor=new Animator();actor.play(Act.walk);
           using(var b=new Surface(180,165)){
             for(int n=0;n<140;n++){
               pet.coatOn=n%2==0;actor.step(.016f);actor.heading+=.05f;Still.Live(b,actor,pet,.75f);
             }
           }
       });
    }
    Batch();Batch();
    using(var process=Process.GetCurrentProcess()){
      for(int k=0;k<=5;k++){
        if(k>0)for(int j=0;j<4;j++)Batch();
        GC.Collect();GC.WaitForPendingFinalizers();long managed=GC.GetTotalMemory(true);
        process.Refresh();
        Console.WriteLine($"4 concurrent actors, {2240*k} toggles: managed {managed}, private {process.PrivateMemorySize64}, handles {process.HandleCount}, threads {process.Threads.Count}");
      }
    }
    return 0;
 }
 static void PixelChecks(){
    using(var left=new Surface(240,220))using(var right=new Surface(240,220)){
       var animal=Pet("midnight");animal.plump=.8f;
       foreach(var t in Toys.Real){
         foreach(float h in new[]{-1.5708f,1.5708f}){
           var actor=new Animator{heading=h,toys=t};
           actor.play(Act.play);actor.seek(.48f);Still.Live(left,actor,animal,1);
           actor.toyShow=0;Still.Live(right,actor,animal,1);
           int delta=Diff(left,right);
           Console.WriteLine(t+" "+h+" changed "+delta);
           if(h<0 && delta<40)throw new Exception("missing foreground toy");
           if(h>0 && t==Plaything.yarn && delta>10)throw new Exception("ball behind cat leaked");
         }
       }
       foreach(var pet in Style.Builtins.Where(s=>s.animal!=Animal.picture)){
         var a=pet.Copy();a.plump=1;a.chub=1.35f;a.nose=false;
         var actor=new Animator{heading=-1.5708f};
         foreach(var act in new[]{Act.idle,Act.meow}){
           actor.play(act);actor.seek(.32f);
           a.restingMouth=true;Still.Live(left,actor,a,1);
           a.restingMouth=false;Still.Live(right,actor,a,1);
           int d=Diff(left,right);
           if(act==Act.meow&&d>0)throw new Exception("animated mouth changed "+a.name);
           if(act==Act.idle&&d<2)throw new Exception("rest mouth invisible "+a.name+" diff="+d);
         }
       }
       foreach(var id in new[]{"cookie","serost"}) {
          var a=Pet(id);var actor=new Animator();actor.play(Act.idle);actor.seek(.36f);
          int max=0;
          for(int j=0;j<128;j++){
             actor.heading=j*.049087f;
             a.nose=true;a.restingMouth=true;Still.Live(left,actor,a,1);
             a.nose=false;a.restingMouth=false;Still.Live(right,actor,a,1);
             int diff=Diff(left,right);max=Math.Max(diff,max);
             if(diff>96)throw new Exception("stretched nose "+id+" "+diff);
          }
          Console.WriteLine("128 angle nose/mouth sweep "+id+" peak delta "+max);
       }
    }
 }
 static void Gallery(){
    using(var bmp=new Bitmap(1392,8*211))using(var g=Graphics.FromImage(bmp)){
     g.Clear(Color.FromArgb(235,193,187));
     for(int r=0;r<8;r++)for(int i=0;i<6;i++){
       Style x=Pet(new[]{"cookie","serost","cookie","marmalade","midnight","cookie","fox","serost"}[r]);
       float h=new[]{-1.57f,-.83f,-.06f,.1f,.63f,1.57f}[i];
       Act act=Act.idle;float time=.32f;
       if(r==0){x.naturalEyes=true;}
       if(r==1){x.restingMouth=false;if(i==1)x.nose=false;}
       if(r==2){x.pattern=Pattern.tabby;x.plump=1;x.chub=1.32f;}
       if(r==3){x.accessory=(Accessory)(1+i%3);x.plump=.95f;x.chub=1.27f;}
       if(r==4){x.accessory=Accessory.santa;act=Act.play;time=.21f;}
       if(r==5){x.pattern=(Pattern)i;x.plump=1;h=-2.33f;x.accessory=Accessory.bow;}
       if(r==6){x.plump=.75f; x.restingMouth=true;}
       if(r==7){x.restingMouth=false;x.naturalEyes=true;act=Act.meow;}
       using(var im=Still.Image(x,act,time,h,1.6f,new RectangleF(48,27,145,132)))g.DrawImageUnscaled(im,232*i,211*r);
     }
     bmp.Save("../../../matrix.png",ImageFormat.Png);
    }
    using(var bmp=new Bitmap(1160,211*4))using(var g=Graphics.FromImage(bmp)){
     g.Clear(Color.FromArgb(235,193,187));
     int row=0;
     foreach(var toy in Toys.Real){
       for(int i=0;i<5;i++){
          var a=new Animator{heading=new[]{-1.57f,-.55f,.1f,.68f,1.57f}[i],toys=toy};
          a.play(Act.play);a.seek(.48f);
          var x=Pet("midnight");x.plump=.80f;
          using(var target=new Surface(232,211)){
             Still.Live(target,a,x,1.6f,48,27);g.DrawImageUnscaled(target.bmp,232*i,211*row);
          }
       }
       row++;
     }
     bmp.Save("../../../allToys.png",ImageFormat.Png);
    }
 }
 [STAThread]public static int Main(string[] args){
 try{
#if AUDIOQA
 if(args.Length>0&&args[0]=="sound") {
     int[] times={0,450,921,1444,2427,3081,3655,4197,4647,5185,5893,6414,6998,7574,8759,9330,9780,10269,10759,11209,12030,12400,12730,13030,13758,14048,14208,14358,14508,14658,15414,15864,16254,17195};
     var clock=Stopwatch.StartNew();
     foreach(var ms in times) {
         while(clock.ElapsedMilliseconds<ms)System.Threading.Thread.Sleep(1);
         Sounds.Play(Act.leftPaw,Animal.cat,.5);
     }
     System.Threading.Thread.Sleep(450);
     short[] samples;lock(Sounds.trace)samples=Sounds.trace.ToArray();
     Console.WriteLine("sessions="+Sounds.sessions+" starved="+Sounds.starved+" samples="+samples.Length);
     using(var stream=new BinaryWriter(File.Create("audio144.raw")))foreach(var v in samples)stream.Write(v);
     return Sounds.sessions==1&&Sounds.starved==0&&samples.Length>816000?0:2;
 }
#endif
 var watch=Stopwatch.StartNew();
 var cats=new[]{"pixel","toffee","olive"}.Select(n=>Style.Builtins.First(x=>x.id==n)).ToArray();
 if(args.Length>0&&args[0]=="grooms"){
    using(var sheet=new Bitmap(1000,912))using(var g=Graphics.FromImage(sheet)){
       g.Clear(Color.FromArgb(242,208,201));int i=0;
       foreach(var s in Style.Builtins.Where(x=>x.animal!=Animal.picture)){
          var p=s.Copy();p.coatOn=true;
          using(var im=Still.Image(p,Act.idle,.26f,-2.46f,1.5f,new RectangleF(37,21,166,152)))g.DrawImageUnscaled(im,250*(i%4),228*(i/4));
          i++;
       }sheet.Save("../../../grooms.png",ImageFormat.Png);
    }return 0;
 }
 if(args.Length>0&&args[0]=="stress")return CoatTests();
 if(args.Length>0&&args[0]=="fur"){
    using(var sheet=new Bitmap(1200,1200))using(var g=Graphics.FromImage(sheet)){
        g.Clear(Color.FromArgb(235,193,187));
        for(int j=0;j<4;j++)for(int i=0;i<4;i++){
            var pet=Pet(new[]{"pixel","toffee","olive","cookie"}[j]);pet.coatOn=i>0;
            if(i==3)pet.coatLength=pet.coatLoft=pet.coatVariation=1;
            using(var im=Still.Image(pet,Act.idle,.26f,i<2?-1.57f:-.5f,2,new RectangleF(45,24,150,150)))g.DrawImageUnscaled(im,i*300,j*300);
        }
        sheet.Save("../../../fur146.png",ImageFormat.Png);
    }return 0;
 }
 if(args.Length>0&&args[0]=="bench")return Perf146.Run();
 if(args.Length>0&&args[0]=="studio")return StudioChecks.Run();
 if(args.Length>0&&args[0]=="layer")return LayerTests.Run();
 if(args.Length>0&&args[0]=="motion")return HairTests.Run();
 Still.Ico(cats[0],"cat.ico");
 QA.Gallery(); QA.PixelChecks();
 if(args.Length>0&&args[0]=="gallery")return 0;
 using(var b=new Bitmap(1350,810))using(var g=Graphics.FromImage(b)){
 g.Clear(Color.FromArgb(246,229,213));
 for(int row=0;row<3;row++)for(int col=0;col<5;col++){
 var a=cats[row].Copy();if(col==4)a.plump=1;
 if(col==4)a.accessory=Accessory.bow;
 Act action=new[]{Act.sit,Act.idle,Act.run,Act.sit,Act.idle,Act.sleep}[col];
 float heading=new[]{-1.57f,-2.35f,-.09f,1.57f,-.6f}[col];
 using(var im=Still.Image(a,action,.4f,heading,1.78f,new RectangleF(44,32,152,152)))g.DrawImageUnscaled(im,270*col,270*row);
 }
 b.Save("../../../cats145.png",ImageFormat.Png);}
 Console.WriteLine("Software="+Renderer.Shared.Software+" time="+watch.Elapsed);
 using(var surf=new Surface(173,159)){
 var actor=new Animator();
 foreach(var cat in cats){
 watch.Restart();int frames=0;
 foreach(Act act in Enum.GetValues(typeof(Act))){
 actor.play(act);
 for(int i=0;i<12;i++){
 actor.heading+=.09f;actor.step(1/60f);
 Still.Live(surf,actor,cat,.72f);frames++;
 }}
 Console.WriteLine(cat.name+" frames="+frames+" ms/frame="+watch.Elapsed.TotalMilliseconds/frames);
 }}
 return 0;
 }catch(Exception ex){Console.WriteLine(ex);return 2;}
 }
}
class StudioChecks {
 public static int Run(){
 var watchdog=new System.Threading.Thread(()=>{System.Threading.Thread.Sleep(70000);Environment.Exit(4);}){IsBackground=true};watchdog.Start();
 var app=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
 var model=new Model();model.set.sounds=false;model.Select("cookie");model.Speak("ru");
 var s=new Studio(model,2){Opacity=0,ShowInTaskbar=false,ShowActivated=false,IsHitTestVisible=false,WindowStartupLocation=System.Windows.WindowStartupLocation.Manual,Left=-12000,Top=-12000};
 var wait=new Action<double>(secs=>{
 var f=new System.Windows.Threading.DispatcherFrame();
 var t=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(secs)};
 t.Tick+=(o,e)=>{t.Stop();f.Continue=false;};t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f);
 });
 s.Show();wait(.45);s.Snap("../../../shape.png");s.TestRotation(wait);s.TestLibrary(wait);s.TestTools(wait);s.TestHairs(wait);s.TestFur(wait);
 var t1=typeof(Studio).GetMethod("Tab",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
 var t2=typeof(Studio).GetMethod("Play",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
 t1.Invoke(s,new object[]{1});
 var controls=(System.Windows.Controls.StackPanel)typeof(Studio).GetField("side",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(s);
 var checkboxes=controls.Children.OfType<PlaySwitch>().ToArray();
 if(checkboxes.Length!=3)throw new Exception("No face switches");
 void Change(int index,bool on){
    var c=checkboxes[index];c.IsChecked=on;c.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
 }
 Change(0,true); Change(1,false);
 if(!model.Current.naturalEyes||model.Current.restingMouth||!model.Current.nose)throw new Exception("Switches coupled");
 Change(1,true);Change(2,false);
 if(!model.Current.restingMouth||model.Current.nose)throw new Exception("Mouth depends on nose");
 Change(2,true);wait(.45);s.Snap("../../../eyes.png");
 Change(0,false);
 if(model.Current.naturalEyes||model.Current.EyeColour!="F7F4CB")throw new Exception("Old eye colour changed");
 Console.WriteLine("Face switches independent + eye preset restored");
 
 t1.Invoke(s,new object[]{2});model.Select("serost");s.Dress("parts");
 t2.Invoke(s,new object[]{Act.sit});wait(.75);s.Snap("../../../shape2.png");
 t1.Invoke(s,new object[]{0});wait(.2);s.Snap("../../../coat.png");
 foreach(string id in new[]{"cookie","serost","midnight"}){
   model.Select(id);int n=s.ClickForm(2);Console.WriteLine(id+" sliders "+n);if(n!=7)throw new Exception("wrong slider count");
   model.Edit(c=>{c.plump=.78f;c.fold=.37f;c.fur3="EE6611";c.eye="3388CC";c.accessory=Accessory.collar;});
   if(model.SavePet("QA "+id)!=null)throw new Exception("save failed");var key=model.Current.Key;model.Save();
   if(new Model().Current.Key!=key)throw new Exception("save error");
 }
 int total=0;foreach(var step in s.ClickEverything()){total++;Console.WriteLine(step);wait(.015);}
 Console.WriteLine("UI controls: "+total);
 s.Close();app.Shutdown();return 0;
 }
}
sealed partial class Studio
{
 public void TestLibrary(Action<double> wait) {
    void press(System.Windows.Controls.Button b) => b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    void cardAt(int i) => press((System.Windows.Controls.Button)gallery.Children[i]);
    void check(bool ok, string msg) { if(!ok)throw new Exception(msg); }
    void snap(string key){ wait(.15); Snap("../../../"+key+"143.png"); }
    check(!savedTab && gallery.Children.Count==global::Style.Builtins.Length,"builtins");
    press(saved);snap("blank");
    check(savedTab && model.custom.Count==0 && editor.IsVisible,"empty");
    press(originals);
    model.Edit(p=>p.plump=.83f);cardAt(1);
    check(petAction==PetAction.Switch && model.Dirty,"protect draft");
    press(cancel);press(savePet);
    petName.Text=" ";check(!accept.IsEnabled,"blank name");
    petName.Text="Кекс";snap("save");press(accept);
    check(model.custom.Count==1 && savedTab && !model.Dirty,"first save");
    model.Edit(p=>p.eye="2277FF");model.Save();
    check(new Model().Current.eye!="2277FF","auto-save!");
    press(savePet);check((string)accept.Content==L("pets.update"),"update");
    press(accept);check(model.custom.Count==1,"duplicate");
    var key=model.Current.Key;
    press(originals);cardAt(1);check(model.Current.id=="serost","select serost");
    press(savePet);petName.Text=" КЕКС ";check(!accept.IsEnabled,"name collision");press(cancel);
    press(saved);cardAt(0);check(model.Current.Key==key,"load");
    Dress("parts");snap("saved");
    press(removePet);snap("delete");press(cancel);
    check(model.custom.Count==1,"delete cancel");press(removePet);press(accept);
    check(model.custom.Count==0 && savedTab && new Model().custom.Count==0,"remove");
    press(originals);Dress("yarn");model.Select("cookie");
    foreach(var skin in model.Originals.ToArray()){
        LoadPet(skin.id);check(model.Current.id==skin.id,"load original");
        model.Edit(p=>p.fold=.22f);press(savePet);petName.Text=skin.Title+" 1";press(accept);
        check(model.LoadedPet && model.Current.animal==skin.animal,"species");
        press(originals);
    }
    press(saved);
    check(gallery.Children.Count==global::Style.Builtins.Length,"full library");
    for(int n=gallery.Children.Count;n>0;n--){
        cardAt(n-1);press(removePet);press(accept);
        check(model.custom.Count==n-1,"scrolled delete");
    }
    press(originals);cardAt(0);model.Edit(p=>p.plump=.9f);LoadPet("serost");press(accept);
    check(!model.Dirty && model.Current.id=="serost","discard to switch");
    model.Select("cookie");
    Console.WriteLine("Library UI checks passed for "+model.Originals.Count()+" species/presets");
 }
}
sealed partial class Studio
{
 public void TestTools(Action<double> wait) {
    void press(System.Windows.Controls.Button b) => b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    void check(bool ok,string msg) { if(!ok)throw new Exception(msg); }
    void snap(string key){ wait(.22); Snap("../../../"+key+"144.png"); }
    System.Windows.Controls.TextBox field(string t) => Inside(card).OfType<System.Windows.Controls.TextBox>().First(b=>(string)b.Tag==t);
    System.Windows.Controls.Button button(string t) => Inside(card).OfType<System.Windows.Controls.Button>().FirstOrDefault(b=>(b.Tag as string)==t || (b.Content as string)==L(t)) ?? throw new Exception("lost button "+t+" "+toolKind+" "+tab+" "+model.Current.id);
    var palette=new Palette();
    for(int r=0;r<256;r+=7)for(int g=0;g<256;g+=8)for(int b=0;b<256;b+=9){
        var color=global::Style.Hex(r,g,b);palette.Set(color);palette.Calculate();check(color==palette.hex,"HSV round trip");
    }
    Tab(1);
    var initial=model.Current.Key;
    press(button("palette"));check(toolKind=="colour","palette");
    field("hex").Text="12GD";check(!button("apply").IsEnabled,"bad code");
    field("hex").Text="#5ACF92";snap("palette");
    check(colourPreview.EyeColour=="5ACF92" && model.Current.Key==initial,"preview leak");
    Dress("parts");snap("gold");
    check(field("hex").Text=="5ACF92","theme lost hex");
    press(button("pets.cancel"));check(model.Current.Key==initial && colourPreview==null,"cancel");
    press(button("palette"));field("rgb").Text="999";check(!button("apply").IsEnabled,"bad rgb");field("rgb").Text="127";
    press(button("apply"));check(model.Current.EyeColour=="7FF4CB" && model.Dirty,"apply RGB");
    model.Select("cookie");Dress("yarn");Tab(0);
    press(button("palette"));field("hex").Text="354071";snap("coatcolor");press(button("apply"));
    check(model.Current.fur=="354071","coat");
    model.Select("cookie");OpenLanguages(true);snap("lang");
    check(LanguagesOpen,"no languages");OpenLanguages(false);
    string path=System.IO.Path.Combine(Store.Folder,"sample.json");
    File.WriteAllText(path,Lang.Template());string result=null;
    PickFile(FileTask.Import,p=>result=p,Store.Folder);snap("files");
    field("filename").Text="sample.json";press(button("tool.open"));
    check(System.IO.Path.GetFullPath(result)==System.IO.Path.GetFullPath(path),"file picker");
    PickFile(FileTask.Export,p=>result=p,Store.Folder,"sample.json");wait(.15);press(button("pets.save"));
    check(toolKind=="ask","overwrite check");press(button("pets.cancel"));wait(.1);check(toolKind=="files","cancel overwrite");CloseTool();
    Tell(L("picture.bad"));check(toolKind=="note","message");press(button("menu.close"));
    for(int i=0;i<=4;i++) {
        Tab(i);
        foreach(var b in Inside(side).OfType<System.Windows.Controls.Button>().Where(b=>(string)b.Tag=="palette").ToList()) {
           press(b);check(toolKind=="colour","missing colour");CloseTool();
        }
    }
    Tab(2);
    Console.WriteLine("Inline panels, both themes, RGB, HEX, HSV, language and file checks passed");
 }
}

sealed partial class Studio
{
 public void TestHairs(Action<double> wait){
    void press(System.Windows.Controls.Button b)=>b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    void check(bool b,string label){if(!b)throw new Exception(label);}
    void flip(bool on){var toggle=Inside(side).OfType<PlaySwitch>().First();toggle.IsChecked=on;toggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));}
    model.Select("toffee");Tab(1);press(Inside(side).OfType<System.Windows.Controls.Button>().First(b=>(b.Content as string)==L("edit.whiskers")));anim.heading=-1.57f;wait(.3);Snap("../../../honey145.png");
    var controls=Inside(side).OfType<PlaySlider>().ToArray();check(controls.Length==3,"whisker sliders");
    flip(false);wait(.3);check(!controls[0].IsEnabled && !model.Current.whiskers && anim.hairs==null,"disabled");Snap("../../../off145.png");
    flip(true);controls[0].Value=.92;controls[1].Value=1.54;controls[2].Value=.16;
    model.Save();var saved=new Model();check(saved.Current.id=="toffee" && saved.Current.whiskerLength==.92f && saved.Current.whiskerWidth==1.54f && saved.Current.whiskerSpring==.16f && !model.Dirty,"automatic hair preferences");
    model.Select("pixel");check(model.Current.whiskerLength!=.92f,"bleed");
    Dress("parts");wait(.35);Snap("../../../pixel145.png");
    model.Select("toffee");check(model.Current.whiskerLength==.92f,"switch");press(Inside(side).OfType<System.Windows.Controls.Button>().First(b=>(b.Content as string)==L("whisk.reset")));
    check(model.Current.whiskerLength==1.54f && model.Current.whiskerSpring==.42f,"reset");
    model.Select("fox");check(tabs[6].Visibility==System.Windows.Visibility.Visible && !Inside(side).OfType<System.Windows.Controls.Button>().Any(b=>(b.Content as string)==L("edit.whiskers")),"fox tab");
    model.Select("olive");Tab(1);wait(.25);Snap("../../../olive145.png");
    model.Select("cookie");Dress("yarn");Tab(2);
    Console.WriteLine("Whiskers UI, persistence, animation stop, reset, species tests passed");
 }
}
class LayerTests {
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool SetLayeredWindowAttributes(IntPtr h,int key,byte alpha,int flags);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
 public static int Run(){
    using(var w=new Layer(false)){
        w.Canvas(100,96).Clear();w.Present(-12000,-12000,0);w.Show(true);
        for(int n=0;n<15;n++){
            if(!SetLayeredWindowAttributes(w.Handle,0,0,2))throw new Exception("cannot inject redirection");
            int x=-12000+n*7;
            w.Present(x,-12000,0);
            if(!Native.GetWindowRect(w.Handle,out var rect)||rect.l!=x||rect.r-x!=100||!Native.IsWindowVisible(w.Handle))throw new Exception("stuck after redirect "+n);
            if(SendMessage(w.Handle,0x84,IntPtr.Zero,IntPtr.Zero)!=(IntPtr)(-1))throw new Exception("intercepts click");
            SendMessage(w.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
            Native.ShowWindow(w.Handle,0);
            for(int i=0;i<10;i++)w.Present(x+i,-12000,0);
            if(!Native.IsWindowVisible(w.Handle))throw new Exception("still hidden");
        }
        Console.WriteLine("Forced overlay recoveries: "+w.Recoveries);
    }
    var profile=new Model(); profile.set.hidePointer=false;profile.set.hideTyping=false;
    profile.set.sounds=false; profile.set.opacity=0; profile.Select("pixel");profile.EditCoat(p=>p.coatOn=true);
    var desktop=new Overlay(profile);int frames=0;
    desktop.watch=(t,s,f)=>System.Threading.Interlocked.Increment(ref frames);
    desktop.Start();
    try {
        for(int i=0;i<4;i++){
            System.Threading.Thread.Sleep(750);
            profile.Select(new[]{"olive","toffee","cookie","serost"}[i]);profile.EditCoat(p=>p.coatOn=true);
        }
    } finally {desktop.Stop();}
    if(desktop.failed!=null)throw desktop.failed;
    Console.WriteLine("Invisible desktop frames: "+frames);
    if(frames<20)throw new Exception("overlay stopped");
    return 0;
 }
}
class HairTests {
 public static int Run(){
    int frames=0;
    foreach(var s in Style.Builtins.Where(p=>p.animal==Animal.cat)){
        var a=new Animator();
        foreach(Act mode in Enum.GetValues(typeof(Act))){
            a.play(mode);
            for(int n=0;n<60;n++){
                a.heading+=.08f;a.step(1/60f);
                var f=Rig.Build(a.pose,s,a.heading+a.spin,a.eyes,-1,a.time);
                Whiskers.Prepare(f,a,s);
                for(int j=0;j<(int)f.u.faceOptions.w;j++){
                    var q=f.hairs[j];
                    float r=f.u.headC.w;
                    var len=new V3(q.a.x-q.sh.x,q.a.y-q.sh.y,q.a.z-q.sh.z).Length/r;
                    if(!(len>.34f&&len<2.25f) || !(Math.Abs(q.a.x-f.u.headC.x)<1.07*r))throw new Exception("unstable "+s.id+" "+mode);
                }
                frames++;
            }
        }
    }
    Console.WriteLine("Rig and dynamics "+frames+" frames");
    var pet=Style.Builtins.First(p=>p.id=="toffee").Copy();
    var actor=new Animator{heading=-1.57f};
    float Excursion(float stiffness) {
      pet.whiskerSpring=stiffness;actor.hairs=null;
      var f=Rig.Build(actor.pose,pet,actor.heading,actor.eyes,-1,0);
      Whiskers.Prepare(f,actor,pet);
      var hair=f.hairs[0];actor.touchX=hair.a.x;actor.touchY=hair.a.y;actor.touch=1;
      for(int i=0;i<25;i++){actor.time+=.016f;Whiskers.Prepare(f,actor,pet);}
      float delta=Math.Abs(f.hairs[0].sh.y-hair.sh.y);actor.touch=0;
      for(int i=0;i<100;i++){actor.time+=.016f;Whiskers.Prepare(f,actor,pet);}
      if(Math.Abs(f.hairs[0].sh.y-hair.sh.y)>.002 || delta<1)throw new Exception("no settling or response");
      return delta;
    }
    Console.WriteLine("Touch recovery: "+Excursion(.4f));
    using(var surf=new Surface(200,184)){
        foreach(bool enabled in new[]{false,true,false,true}){
            pet.whiskers=enabled;
            var t=Stopwatch.StartNew();actor.play(Act.run);
            for(int i=0;i<410;i++){
               if(i==10)t.Restart();
               actor.heading+=.021f;actor.step(1f/90f);Still.Live(surf,actor,pet,.83f);
               if(enabled!=(actor.hairs!=null))throw new Exception("simulation toggle");
            }
            Console.WriteLine("whiskers "+enabled+" ms/frame "+t.Elapsed.TotalMilliseconds/400);
        }
    }
    return 0;
 }
}
static class Perf146 {
 public static int Run() {
    var preset=Style.Builtins.Where(s=>new[]{"cookie","serost","toffee","fox","bunny","bear","puppy"}.Contains(s.id)).Select(s=>s.Copy()).ToArray();
    var actors=preset.Select(p=>new Animator()).ToArray();
    foreach(var a in actors)a.play(Act.run);
    var prop=typeof(Style).GetField("coatOn");
    using(var buffer=new Surface(200,184)) {
        var watch=new Stopwatch();
        foreach(bool on in prop==null?new[]{false,false,false}:new[]{false,true,true,false,false,true}) {
            if(prop!=null)foreach(var p in preset)prop.SetValue(p,on);
            for(int n=0;n<455;n++){
                if(n==35)watch.Restart();
                int j=n%actors.Length;var a=actors[j];
                a.heading=-2.7f+.044f*(n/actors.Length);a.step(.0167f);
                Still.Live(buffer,a,preset[j],.83f);
            }
            watch.Stop();
            Console.WriteLine("Coat "+on+" "+(watch.Elapsed.TotalMilliseconds/420).ToString("F3")+" ms/frame");
        }
    }
    return 0;
 }
}
sealed partial class Studio {
 public void TestRotation(Action<double> wait) {
    void check(bool ok,string what){ if(!ok)throw new Exception("Rotation: "+what); }
    void press(Act a) => moves[a].RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    var peer=new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(rotate);
    var toggle=(System.Windows.Automation.Provider.IToggleProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle);
    float angle()=>M.wrapAngle(anim.heading+anim.spin);
    void near(float target,string what) => check(Math.Abs(M.wrapAngle(angle()-target))<.0001f,what);
    void theme(bool on){
        check(rotate.Background.ToString()==(on?Gold:Card).ToString(),"background");
        check(rotate.Foreground.ToString()==(on?Ink:Dark).ToString(),"arrow colour");
    }
    check(rotate.IsChecked==false && rotate.Content==null && rotate.ActualWidth==28,"small off state");
    theme(false);
    float start=angle();wait(.2);near(start,"off");
    press(Act.purr);StepPreview(.05f);StepPreview(.05f);
    check(anim.spin>0,"ordinary purr");
    start=angle();toggle.Toggle();near(start,"start mid purr");theme(true);
    wait(.35);check(M.wrapAngle(angle()-start)>.04f,"live tick");
    Snap("../../../rotateYarn147.png");
    start=angle();Dress("parts");near(start,"change theme");theme(true);
    Width=MinWidth;Height=MinHeight;wait(.25);Snap("../../../rotateParts147.png");
    check(rotate.ActualWidth==28 && rotate.ActualHeight==28,"minimum window");
    foreach(Act a in Enum.GetValues(typeof(Act))){
        start=angle();press(a);near(start,"changing to "+a);
        check(act==a && rotate.IsChecked==true,"mode "+a);
        for(int j=0;j<100;j++){
            float was=angle();StepPreview(1f/30);near(was+PreviewSpeed/30,"step "+a);
        }
        if(a.Duration()!=null)check(act==Act.idle,"back to idle "+a);
    }
    start=angle();press(Act.walk);
    for(int j=0;j<300;j++)StepPreview(1f/30);
    near(start,"one revolution");
    press(Act.fall);for(int j=0;j<11;j++)StepPreview(.03f);
    start=angle();toggle.Toggle();theme(false);near(start,"stop");wait(.25);near(start,"stay stopped");
    Snap("../../../rotateOff147.png");
    press(Act.fall);StepPreview(.05f);check(anim.spin>0,"off restores scripted spin");
    start=angle();toggle.Toggle();near(start,"start mid fall");
    model.Select("frog");check(!rotate.IsVisible,"flat pictures");StepPreview(.04f);near(start,"pause");
    model.Select("cookie");check(rotate.IsVisible && rotate.IsChecked==true,"restore");
    toggle.Toggle();press(Act.idle);anim.heading=-2.3f;Dress("yarn");Width=1010;Height=780;
    Console.WriteLine("Rotation OK: both palettes, minimum size, 19 actions, interruptions, full revolution and live tick");
 }
 public void TestFur(Action<double> wait) {
    void check(bool ok,string label){if(!ok) throw new Exception(label);}
    void flip(bool on){var b=Inside(side).OfType<PlaySwitch>().Single();b.IsChecked=on;b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));}
    model.Select("pixel");Tab(6);anim.heading=-.92f;
    var controls=Inside(side).OfType<PlaySlider>().ToArray();
    var reset=Inside(side).OfType<System.Windows.Controls.Button>().Single(b=>(b.Content as string)==L("coat.reset"));
    check(controls.Length==6 && controls.All(b=>!b.IsEnabled) && !reset.IsEnabled,"off");
    wait(.3);Snap("../../../furOff.png");
    flip(true);wait(.25);
    check(model.Current.coatOn && controls.All(b=>b.IsEnabled) && reset.IsEnabled,"on");
    for(int k=0;k<10;k++)for(int j=0;j<6;j++)controls[j].Value=(j+k+1)%11*.1;
    var values=Coat.Values(model.Current);
    flip(false);flip(true);
    check(Coat.Values(model.Current).SequenceEqual(values),"retention");
    model.Save();check(Coat.Values(new Model().Current).SequenceEqual(values) && !model.Dirty,"saved");
    reset.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    check(model.Current.coatOn && Coat.Values(model.Current).Skip(1).SequenceEqual(Coat.Values(global::Style.Builtins.Single(b=>b.id=="pixel")).Skip(1)),"reset");
    Width=MinWidth;Height=MinHeight;wait(.32);Snap("../../../furUi.png");
    model.Select("olive");check(!model.Current.coatOn,"bleed");
    Dress("parts");flip(true);Width=1140;Height=900;wait(.38);Snap("../../../furParts.png");
    foreach(int dpi in new[]{96,120,144,192}){
        var root=(System.Windows.FrameworkElement)Content;
        var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth*dpi/96),(int)(root.ActualHeight*dpi/96),dpi,dpi,System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(root);
        check(tabs.All(t=>t.ActualWidth>=34) && Inside(side).OfType<PlaySlider>().All(b=>b.ActualWidth>240),"layout");
    }
    model.Select("frog");check(tabs[6].Visibility==System.Windows.Visibility.Collapsed,"picture");
    Width=1010;Height=780;model.Select("cookie");Dress("yarn");Tab(2);
    Console.WriteLine("Coat UI OK both themes, all 6 sliders, off/on, reset, restart, picture, DPI renders");
 }
}
