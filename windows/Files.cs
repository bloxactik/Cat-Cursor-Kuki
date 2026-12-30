using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Automation;
using Path = System.IO.Path;

sealed partial class Studio
{
    enum FileTask { Picture, Import, Export }
    sealed class Entry
    {
        public string Path;
        public bool Folder;
        public string Title => System.IO.Path.GetFileName(Path)==""?Path:System.IO.Path.GetFileName(Path);
        public string Icon => Folder?"\uE8B7":"\uE8A5";
    }
    static readonly DataTemplate EntryRow=(DataTemplate)XamlReader.Parse(@"
<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
 <DockPanel Height='29' ToolTip='{Binding Title}'>
  <TextBlock Text='{Binding Icon}' FontFamily='Segoe MDL2 Assets' FontSize='15' VerticalAlignment='Center' Margin='7,0,8,0'/>
  <TextBlock Text='{Binding Title}' TextTrimming='CharacterEllipsis' VerticalAlignment='Center'/>
 </DockPanel>
</DataTemplate>");
    static readonly System.Windows.Style EntryStyle=(System.Windows.Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ListBoxItem'>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
  <Border x:Name='box' CornerRadius='8' Background='Transparent'><ContentPresenter/></Border>
  <ControlTemplate.Triggers>
   <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='box' Property='Background' Value='#11000000'/></Trigger>
   <Trigger Property='IsSelected' Value='True'><Setter TargetName='box' Property='Background' Value='{DynamicResource selected}'/><Setter Property='Foreground' Value='{DynamicResource onSelected}'/></Trigger>
  </ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>");
    void PickFile(FileTask mode, Action<string> finish, string start=null, string preset=null)
    {
        bool export=mode==FileTask.Export,picture=mode==FileTask.Picture;
        string folder=start??Environment.GetFolderPath(picture?Environment.SpecialFolder.MyPictures:Environment.SpecialFolder.MyDocuments);
        string filename=preset??(export?"my-language.json":"");
        string[] extensions=picture?new[]{".jpg",".jpeg",".png",".bmp",".gif",".tif",".tiff"}:new[]{".json"};
        bool Accept(string path)=>extensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
        OpenTool("files",()=>{
            var body=new StackPanel{AllowDrop=true};
            body.Children.Add(Heading(L(picture?"edit.ownPicture":export?"language.create":"language.add").TrimEnd('…')));
            if(!export)body.Children.Add(Help(L("tool.drop")));
            var nav=new DockPanel{Margin=new Thickness(0,0,0,7)};
            var location=new TextBox{Tag="path"};
            var name=new TextBox{Text=filename,Tag="filename"};
            var list=new ListBox{Height=177,ItemTemplate=EntryRow,ItemContainerStyle=EntryStyle,Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
            list.Resources["selected"]=Gold;list.Resources["onSelected"]=Ink;
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
            var note=Help("");note.Visibility=Visibility.Collapsed;note.Margin=new Thickness(0,6,0,0);
            int version=0;
            var up=ToolButton("",()=>Go(string.IsNullOrEmpty(folder)?"":Directory.GetParent(folder)?.FullName??""),false);
            up.Content="↑";up.ToolTip=L("tool.up");up.Margin=new Thickness(0,0,5,0);nav.Children.Add(up);
            nav.Children.Add(Field(location,L("tool.path")));body.Children.Add(nav);
            var quick=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,6)};
            void Shortcut(string glyph,string path) {
                if(path==null)return;
                var b=ToolButton("",()=>Go(path),false);b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.Content=glyph;b.FontSize=14;b.Margin=new Thickness(0,0,5,0);
                b.ToolTip=path.Length==0?L("tool.pc"):path;AutomationProperties.SetName(b,(string)b.ToolTip);quick.Children.Add(b);
            }
            Shortcut("\uE7F8","");Shortcut("\uE80F",Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            Shortcut("\uE8A5",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            Shortcut("\uE91B",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            Shortcut("\uE896",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"));
            Shortcut("\uE7F4",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            body.Children.Add(quick);
            body.Children.Add(new Border{Background=Toy.B("FFFFFF",.67),CornerRadius=new CornerRadius(12),Child=list,Padding=new Thickness(3)});
            body.Children.Add(note);
            var label=Help(L("tool.filename"));label.Margin=new Thickness(0,6,0,3);body.Children.Add(label);
            body.Children.Add(Field(name,L("tool.filename")));
            void Note(string msg){note.Text=msg;note.Visibility=msg==""?Visibility.Collapsed:Visibility.Visible;}
            async void Go(string requested)
            {
                int seq=++version;
                try {
                    var path=requested==""?"":Path.GetFullPath(requested);
                    Note("");list.ItemsSource=null;
                    var rows=await Task.Run(()=> path=="" ?
                        Directory.GetLogicalDrives().Select(x=>new Entry{Path=x,Folder=true}).ToArray():
                        new DirectoryInfo(path).EnumerateFileSystemInfos()
                        .Where(f=>(f.Attributes&(FileAttributes.Hidden|FileAttributes.System))==0 && (f is DirectoryInfo || Accept(f.Name)))
                        .Select(f=>new Entry{Path=f.FullName,Folder=f is DirectoryInfo})
                        .OrderByDescending(x=>x.Folder).ThenBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ToArray());
                    if(seq!=version)return;
                    folder=path;location.Text=folder.Length==0?L("tool.pc"):folder;location.CaretIndex=location.Text.Length;location.ScrollToHorizontalOffset(double.MaxValue);
                    list.ItemsSource=rows;
                    if(rows.Length==0)Note(L("tool.empty"));
                }
                catch(Exception e) when(FileIssue(e)){if(seq==version)Note(L("tool.error"));}
            }
            void Use(string input)
            {
                try {
                    var path=input.Trim().Trim('"');
                    if(path.Length==0){Note(L("tool.error"));return;}
                    if(!Path.IsPathRooted(path) && folder.Length==0){Note(L("tool.error"));return;}
                    path=Path.GetFullPath(Path.Combine(folder,path));
                    if(Directory.Exists(path)){Go(path);if(!export)name.Clear();return;}
                    if(export && !Path.HasExtension(path))path+=".json";
                    if(!Accept(path)|| (export?!Directory.Exists(Path.GetDirectoryName(path)):!File.Exists(path))) {Note(L("tool.error"));return;}
                    if(export && File.Exists(path)) {
                        Ask(L("tool.replace")+"\n\n"+path,()=>finish(path),"tool.overwrite",()=>PickFile(mode,finish,folder,filename));return;
                    }
                    CloseTool();finish(path);
                } catch(Exception e) when(FileIssue(e)){Note(L("tool.error"));}
            }
            void UseSelected(){
                if(list.SelectedItem is Entry item)Use(item.Path);
                else if(location.Text!=(folder.Length==0?L("tool.pc"):folder))Use(location.Text);
                else Use(name.Text);
            }
            list.SelectionChanged+=(o,e)=>{if(list.SelectedItem is Entry f && !f.Folder)name.Text=f.Title;};
            list.MouseDoubleClick+=(o,e)=>{if(list.SelectedItem is Entry f && ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) is ListBoxItem)Use(f.Path);};
            list.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){UseSelected();e.Handled=true;}};
            location.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){Use(location.Text);e.Handled=true;}};
            location.TextChanged+=(o,e)=>list.SelectedIndex=-1;
            name.TextChanged+=(o,e)=>{filename=name.Text;if(name.IsKeyboardFocused)list.SelectedIndex=-1;};
            name.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){Use(name.Text);e.Handled=true;}};
            body.PreviewDragOver+=(o,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            body.PreviewDrop+=(o,e)=>{e.Handled=true;if(e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length==1)Use(files[0]);};
            body.Loaded+=(o,e)=>Go(folder);
            return ToolPage(body,ToolButton("pets.cancel",CloseTool,false),ToolButton(export?"pets.save":"tool.open",UseSelected));
        });
    }
    static bool FileIssue(Exception e)=>e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is System.Security.SecurityException || e is NotSupportedException;
}
