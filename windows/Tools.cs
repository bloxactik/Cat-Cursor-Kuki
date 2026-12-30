using System;
using System.Linq;
using System.Windows.Automation;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Skin = global::Style;

sealed partial class Studio
{
    string toolKind, toolLook, toolPet;
    Func<FrameworkElement> toolBody;
    Skin colourPreview;
    Action applyColour;
    readonly List<string> recent = new List<string>();
    // If startup failed there is no editor yet. Render the message as the app's only page.
    public static void StartupNotice(Model m,string message)
    {
        var body=new StackPanel();
        body.Children.Add(Heading("Cat Cursor"));
        body.Children.Add(new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,FontSize=14});
        var window=new Window { Title="Cat Cursor", Width=460, SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,ResizeMode=ResizeMode.NoResize,
            Background=Toy.B(Toy.Page(m)),FontFamily=new FontFamily(Lang.Font),
            Content=new Border{Margin=new Thickness(18),Padding=new Thickness(20),CornerRadius=new CornerRadius(16),
                Background=Toy.B(Toy.Card(m)),Child=body} };
        var close=new Button{Style=(System.Windows.Style)Look["pill"],Content=L("menu.close"),
            Background=Toy.B(Toy.Accent(m)),Foreground=Toy.B(Toy.Ink(m)),HorizontalAlignment=HorizontalAlignment.Right,
            Margin=new Thickness(0,16,0,0),IsDefault=true};
        close.Click+=(o,e)=>window.Close();body.Children.Add(close);
        var frame=new System.Windows.Threading.DispatcherFrame();
        window.Closed+=(o,e)=>frame.Continue=false;
        window.Show();System.Windows.Threading.Dispatcher.PushFrame(frame);
    }
    void InitTools()
    {
        PreviewKeyDown += (o,e) => {
            if(e.Key==Key.Escape && toolKind!=null) { CloseTool(); e.Handled=true; }
        };
        var tip=new System.Windows.Style(typeof(ToolTip));
        tip.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));
        tip.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(10,6,10,6)));
        tip.Setters.Add(new Setter(Control.ForegroundProperty,Dark));
        tip.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("tipFill")));
        Look[typeof(ToolTip)]=tip;
    }
    void CloseTool()
    {
        toolBody=null; toolKind=null; colourPreview=null; applyColour=null;
        if(card.Child!=panel)card.Child=panel;
    }
    void OpenTool(string kind,Func<FrameworkElement> body)
    {
        CloseTool(); toolKind=kind; toolBody=body; toolPet=model.Current.id; toolLook=null; RefreshTool();
    }
    void RefreshTool()
    {
        if(!Look.Contains("tipFill") || Look["tipFill"]!=Card) Look["tipFill"]=Card;
        if(toolBody==null)return;
        if(toolPet!=model.Current.id){CloseTool();return;}
        string key=model.set.look+"/"+model.set.language;
        if(toolLook==key)return;
        toolLook=key;
        card.Child=toolBody();
    }
    Button ToolButton(string key,Action action,bool primary=true)
    {
        var b=Pill(key,action,false); b.Background=primary?Gold:Page; b.Foreground=primary?Ink:Dark;
        b.FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal;
        return b;
    }
    static TextBlock Heading(string text) => new TextBlock{Text=text, FontSize=15,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,0,0,10)};
    TextBlock Help(string text) => new TextBlock{Text=text, FontSize=12.5, Foreground=Soft,TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,0,0,8)};
    FrameworkElement ToolPage(FrameworkElement content,params Button[] buttons)
    {
        var root=new DockPanel{Margin=new Thickness(14,10,12,10)};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,10,0,0)};
        foreach(var b in buttons){ b.Margin=new Thickness(6,0,0,0);actions.Children.Add(b); }
        DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
        root.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        return root;
    }
    Border Field(TextBox box,string label)
    {
        box.VerticalContentAlignment=VerticalAlignment.Center;box.Background=Brushes.Transparent;box.BorderThickness=new Thickness(0);
        box.Padding=new Thickness(4,0,4,0);box.FontSize=13;box.MinWidth=25;
        AutomationProperties.SetName(box,label);
        var row=new DockPanel();
        if(label=="HEX" || label=="R" || label=="G" || label=="B")row.Children.Add(new TextBlock{Text=label,Foreground=Soft, FontWeight=FontWeights.SemiBold,FontSize=11.5,VerticalAlignment=VerticalAlignment.Center});
        row.Children.Add(box);
        var f=new Border{CornerRadius=new CornerRadius(10),Background=Toy.B("FFFFFF",.89),BorderBrush=Toy.B("000000",.13),BorderThickness=new Thickness(1),Padding=new Thickness(7,0,1,0),Height=32,Child=row};
        box.GotKeyboardFocus+=(o,e)=>{ f.BorderBrush=Gold; box.SelectAll(); };
        box.LostKeyboardFocus+=(o,e)=>f.BorderBrush=Toy.B("000000",.13);
        return f;
    }
    public void Tell(string message) => OpenTool("note",()=>{
        var content=new StackPanel();
        content.Children.Add(new Image{Source=Thumb(model.Current),Height=106,Margin=new Thickness(0,16,0,10)});
        content.Children.Add(new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,FontSize=14,Margin=new Thickness(5)});
        return ToolPage(content,ToolButton("menu.close",CloseTool));
    });
    void Ask(string message,Action yes, string key="gallery.delete",Action back=null) => OpenTool("ask",()=>
        ToolPage(Heading(message),ToolButton("pets.cancel",back??CloseTool,false),ToolButton(key,()=>{CloseTool();yes();})));

    // The preview is separate from the model: dragging changes only the live render.
    sealed class Palette
    {
        public double h,s,v;
        public string hex;
        public void Set(string code)
        {
            hex=code.ToUpperInvariant();
            var c=Skin.Rgb(hex); double r=c.R/255d,g=c.G/255d,b=c.B/255d;
            v=Math.Max(r,Math.Max(g,b)); double d=v-Math.Min(r,Math.Min(g,b)); s=v==0?0:d/v;
            if(d>0)h=((v==r?(g-b)/d:v==g?2+(b-r)/d:4+(r-g)/d)+6)%6/6;
        }
        public void Calculate()
        {
            double x=h*6;
            byte Channel(double n) {
                double k=(n+x)%6;
                return (byte)Math.Round(255*v*(1-s*Math.Max(0,Math.Min(1,Math.Min(k,4-k)))));
            }
            hex=Skin.Hex(Channel(5),Channel(3),Channel(1));
        }
    }
    void ChooseColour(string label,Func<Skin,string> get,Action<Skin,string> put)
    {
        var original=get(model.Current);
        var chosen=new Palette();chosen.Set(original);
        OpenTool("colour",()=>{
            var body=new StackPanel();
            var top=new DockPanel{Margin=new Thickness(0,0,0,10)};
            var comparison=new Border{Width=76,Height=32,CornerRadius=new CornerRadius(13),BorderBrush=Toy.B("000000",.2),BorderThickness=new Thickness(1)};
            Action redraw=null; Action<int> onEdit=null;
            var reset=Bare(comparison,()=>{chosen.Set(original);redraw();}); reset.ToolTip=L("tool.before")+" · #"+original;
            AutomationProperties.SetName(reset,L("tool.before"));
            DockPanel.SetDock(reset,Dock.Right);top.Children.Add(reset);
            var title=Heading(label);title.VerticalAlignment=VerticalAlignment.Center;title.Margin=new Thickness(0,0,6,0);top.Children.Add(title);
            body.Children.Add(top);
            var sv=new Grid{Height=154,Cursor=Cursors.Cross,Focusable=true,Margin=new Thickness(1,2,2,10)};
            var tone=new Border{CornerRadius=new CornerRadius(12)};
            sv.Children.Add(tone);
            sv.Children.Add(new Border{CornerRadius=new CornerRadius(12),Background=new LinearGradientBrush(Colors.Transparent,Colors.Black,90)});
            var marker=new Pic(0,0,(g,z)=> {
                var pt=new Point(chosen.s*z.Width,(1-chosen.v)*z.Height);
                g.DrawEllipse(null,new Pen(Toy.B("000000",.45),4),pt,6,6);g.DrawEllipse(null,new Pen(Brushes.White,2),pt,6,6);
            }){IsHitTestVisible=false};
            sv.Children.Add(marker);
            body.Children.Add(sv);
            var rainbow=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            for(int i=0;i<=6;i++)rainbow.GradientStops.Add(new GradientStop(((SolidColorBrush)Hue((60*i)%360)).Color,i/6d));
            var strip=new Grid{Height=28,Focusable=true,Cursor=Cursors.Hand,Background=Brushes.Transparent,Margin=new Thickness(2,0,3,9)};
            strip.Children.Add(new Border{CornerRadius=new CornerRadius(8),Background=rainbow,Height=16});
            var knob=new Pic(0,0,(g,z)=>{
                var pt=new Point(chosen.h*z.Width,z.Height/2);
                g.DrawEllipse(Toy.B("000000",.25),null,pt,11,11);
                g.DrawEllipse(Hue((int)(chosen.h*360)%360),new Pen(Brushes.White,3),pt,8.5,8.5);
            }){IsHitTestVisible=false};
            strip.Children.Add(knob);body.Children.Add(strip);
            var fields=new Grid{Margin=new Thickness(-2,0,-2,6)};
            var boxes=new TextBox[4];
            for(int i=0;i<4;i++){
                int index=i;
                fields.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(i==0?1.62:1,GridUnitType.Star)});
                var box=boxes[i]=new TextBox{MaxLength=i==0?7:3,Tag=i==0?"hex":"rgb"};
                var field=Field(box,new[]{"HEX","R","G","B"}[i]); field.Margin=new Thickness(2,0,2,0);
                Grid.SetColumn(field,i);fields.Children.Add(field);
                box.TextChanged+=(o,e)=>onEdit(index);
                box.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;applyColour?.Invoke();}};
            }
            body.Children.Add(fields);
            var error=Help(L("tool.invalid"));body.Children.Add(error);
            var swatches=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(string value in recent.Concat(Paints).Distinct().Take(9)) {
                var pic=new Pic(29,30,(g,z)=>{
                    if(Toy.Yarn(model))Toy.Ball(g,14.5,15,11,value,0);
                    else g.DrawEllipse(Toy.B(value),new Pen(Toy.B("000000",.2),1),new Point(14.5,15),11,11);
                });
                var b=Bare(pic,()=>{chosen.Set(value);redraw();});b.ToolTip="#"+value;b.Margin=new Thickness(0,0,3,0);swatches.Children.Add(b);
            }
            if(recent.Count>0) body.Children.Add(Help(L("tool.recent")));
            body.Children.Add(swatches);
            bool updating=false;
            var apply=ToolButton("tool.apply",()=>applyColour?.Invoke());apply.Tag="apply";
            applyColour=()=>{
                if(!apply.IsEnabled)return;
                var code=chosen.hex;recent.Remove(code);recent.Insert(0,code);if(recent.Count>9)recent.RemoveAt(9);
                CloseTool();model.Edit(x=>put(x,code));
            };
            void Show(int from=-1)
            {
                updating=true;
                var c=Skin.Rgb(chosen.hex);
                var values=new[]{chosen.hex,c.R.ToString(),c.G.ToString(),c.B.ToString()};
                for(int i=0;i<4;i++)if(from!=i && boxes[i].Text!=values[i])boxes[i].Text=values[i];
                updating=false;
                error.Visibility=Visibility.Collapsed;apply.IsEnabled=true;
                tone.Background=new LinearGradientBrush(Colors.White,((SolidColorBrush)Hue((int)(chosen.h*360)%360)).Color,0);
                var split=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
                split.GradientStops.Add(new GradientStop(((SolidColorBrush)B(original)).Color,.499));
                split.GradientStops.Add(new GradientStop(((SolidColorBrush)B(chosen.hex)).Color,.501));
                comparison.Background=split;marker.InvalidateVisual();knob.InvalidateVisual();
                var preview=model.Current.Copy();put(preview,chosen.hex);colourPreview=preview;
            }
            void Typed(int i)
            {
                if(updating)return;
                string hex=boxes[0].Text.TrimStart('#');
                if(i==0 && hex.Length==6 && hex.All(Uri.IsHexDigit)) {
                    chosen.Set(hex);
                    if(boxes[0].Text.StartsWith("#")){updating=true;boxes[0].Text=hex;boxes[0].CaretIndex=6;updating=false;}
                }
                else if(i>0 && byte.TryParse(boxes[1].Text,out var r) && byte.TryParse(boxes[2].Text,out var g) && byte.TryParse(boxes[3].Text,out var b))chosen.Set(Skin.Hex(r,g,b));
                else {error.Visibility=Visibility.Visible;apply.IsEnabled=false;return;}
                Show(i);
            }
            double Unit(double n)=>Math.Min(1,Math.Max(0,n));
            void Track(Grid pad,bool slider)
            {
                void Set(double x,double y) {
                    if(slider)chosen.h=Unit(x);else {chosen.s=Unit(x);chosen.v=1-Unit(y);}
                    chosen.Calculate();Show();
                }
                void Read(MouseEventArgs e) {var p=e.GetPosition(pad);Set(p.X/pad.ActualWidth,p.Y/pad.ActualHeight);}
                pad.MouseLeftButtonDown+=(o,e)=>{pad.Focus();pad.CaptureMouse();Read(e);e.Handled=true;};
                pad.MouseMove+=(o,e)=>{if(pad.IsMouseCaptured)Read(e);};
                pad.MouseLeftButtonUp+=(o,e)=>{if(pad.IsMouseCaptured){Read(e);pad.ReleaseMouseCapture();}};
                pad.KeyDown+=(o,e)=>{
                    double dx=e.Key==Key.Left?-.01:e.Key==Key.Right?.01:0,dy=e.Key==Key.Up?-.01:e.Key==Key.Down?.01:0;
                    if(dx!=0||dy!=0){Set(slider?chosen.h+dx-dy:chosen.s+dx,1-chosen.v+dy);e.Handled=true;}
                };
            }
            redraw=()=>Show();onEdit=Typed;Track(sv,false);Track(strip,true);Show();
            return ToolPage(body,ToolButton("pets.cancel",CloseTool,false),apply);
        });
    }
}
