using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Shapes;

namespace WinDis {
partial class DockWindow: Window {
    class Pin {
        public string Name, Label, Glyph, Color, Target, NativePath, Proc;
        public Pin(string name,string label,string glyph,string color,string target,string nativePath,string proc){Name=name;Label=label;Glyph=glyph;Color=color;Target=target;NativePath=nativePath;Proc=proc;}
    }
    readonly List<Pin> pins=new List<Pin>(); Button plusButton; Grid plusCross; Border dockFrame; Canvas dragOverlay; Border dropMarker; bool externalDragging,internalDragging,dragOutReleased; string dragKey; List<Pin> dragCandidates; Pin draggedPin; Popup dragHint; const string PinDragFormat="WinDis.Dock.Pin.v1";
    readonly string pinFile=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pins.v1.txt");
    const int MaxPins=24;
    static string Encode(string s){return Convert.ToBase64String(Encoding.UTF8.GetBytes(s??""));}
    static string Decode(string s){return Encoding.UTF8.GetString(Convert.FromBase64String(s));}
    static bool IsLocalPath(string s){return !String.IsNullOrWhiteSpace(s)&&System.IO.Path.IsPathRooted(s)&&!s.StartsWith(@"\\");} static bool IsFolderTarget(string s){return IsLocalPath(s)&&Directory.Exists(s);} static bool IsLocalApp(string s){if(String.IsNullOrEmpty(s)||!System.IO.Path.IsPathRooted(s)||s.StartsWith(@"\\"))return false;string x=System.IO.Path.GetExtension(s).ToLowerInvariant();return x==".exe"||x==".lnk"||x==".url";}
    static bool IsAppsId(string s){const string prefix="shell:AppsFolder\\";return s!=null&&s.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&s.Length>prefix.Length&&s.Length<400&&s.Substring(prefix.Length).All(c=>Char.IsLetterOrDigit(c)||c=='.'||c=='_'||c=='-'||c=='!');}
    static bool Valid(Pin p){if(p==null||String.IsNullOrWhiteSpace(p.Label)||p.Label.Length>260||String.IsNullOrWhiteSpace(p.Target)||p.Target.Length>2048)return false;
      if(p.Color==null||p.Color.Length!=7||p.Color[0]!='#'||!p.Color.Skip(1).All(Uri.IsHexDigit))return false;
      if(String.IsNullOrWhiteSpace(p.Name)||p.Name.Length>64||p.Name.Any(c=>!Char.IsLetterOrDigit(c)&&c!='-'))return false;
      return (p.Name=="folderpin"&&IsLocalPath(p.Target))||IsLocalApp(p.Target)||IsAppsId(p.Target)||new[]{"explorer.exe","wt.exe","ms-settings:","windis:start","windis:settings"}.Contains(p.Target,StringComparer.OrdinalIgnoreCase);
    }
    static List<Pin> ReadPins(string path){
        if(!File.Exists(path))return null;
        try{if(new FileInfo(path).Length>262144)return null;var lines=File.ReadAllLines(path,Encoding.UTF8);if(lines.Length<1||lines[0]!="WINDIS-PINS-1"||lines.Length>MaxPins+1)return null;var list=new List<Pin>();
            foreach(string l in lines.Skip(1)){var f=l.Split('|').Select(Decode).ToArray();if(f.Length!=7)return null;var p=new Pin(f[0],f[1],f[2],f[3],f[4],f[5],f[6]);if(!Valid(p)||list.Any(x=>String.Equals(x.Target,p.Target,StringComparison.OrdinalIgnoreCase)))return null;list.Add(p);} return list;
        }catch{return null;}
    }
    static void WritePins(string path,List<Pin> list){
        if(list.Count>MaxPins||list.Any(p=>!Valid(p))||list.Select(x=>x.Target).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=list.Count)throw new InvalidDataException("Invalid pin list");
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{var lines=new List<string>{"WINDIS-PINS-1"};foreach(var p in list)lines.Add(String.Join("|",new[]{p.Name,p.Label,p.Glyph,p.Color,p.Target,p.NativePath,p.Proc}.Select(Encode)));
            File.WriteAllLines(tmp,lines,Encoding.UTF8);using(var fs=new FileStream(tmp,FileMode.Open,FileAccess.Write,FileShare.None)){fs.Flush(true);}
            if(File.Exists(path))File.Replace(tmp,path,path+".bak",true);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    void DefaultPin(string name,string label,string glyph,string color,string target,string nativePath,string proc){pins.Add(new Pin(name,label,glyph,color,target,nativePath,proc));}
    void OpenFolder(string path){
        if(!IsFolderTarget(path))return;
        string finder=Arg("explorer",Companion("Finder","WinDisFinder.exe","explorer.exe"));
        try{string arg=path.TrimEnd('\\');if(arg.EndsWith(":"))arg+="\\\\";Process.Start(new ProcessStartInfo(finder,"\""+arg+"\""){UseShellExecute=true});}catch{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
    }
    ContextMenu DarkMenu(){
        var menu=new ContextMenu{Background=ColorBrush("#FF292B31"),Foreground=ColorBrush("#FFF0F1F4"),BorderBrush=ColorBrush("#FF484B54"),BorderThickness=new Thickness(1),Padding=new Thickness(5),MinWidth=206,FontSize=13};
        var root=new FrameworkElementFactory(typeof(Border));root.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));root.SetValue(Border.BackgroundProperty,ColorBrush("#FF292B31"));root.SetValue(Border.BorderBrushProperty,ColorBrush("#FF484B54"));root.SetValue(Border.BorderThicknessProperty,new Thickness(1));root.SetValue(Border.PaddingProperty,new Thickness(5));
        root.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));menu.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=root};
        var style=new Style(typeof(MenuItem));style.Setters.Add(new Setter(Control.ForegroundProperty,ColorBrush("#FFF0F1F4")));style.Setters.Add(new Setter(Control.FontSizeProperty,13.0));
        var item=new FrameworkElementFactory(typeof(Border));item.Name="itemBack";item.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));item.SetValue(Border.PaddingProperty,new Thickness(9,5,9,5));item.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        var row=new FrameworkElementFactory(typeof(DockPanel));var check=new FrameworkElementFactory(typeof(TextBlock));check.Name="checkMark";check.SetValue(TextBlock.TextProperty,"✓");check.SetValue(TextBlock.WidthProperty,19.0);check.SetValue(TextBlock.ForegroundProperty,ColorBrush("#FF92D0FF"));check.SetValue(UIElement.VisibilityProperty,Visibility.Hidden);check.SetValue(DockPanel.DockProperty,Dock.Left);row.AppendChild(check);
        var header=new FrameworkElementFactory(typeof(ContentPresenter));header.SetValue(ContentPresenter.ContentSourceProperty,"Header");header.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);row.AppendChild(header);item.AppendChild(row);
        var templ=new ControlTemplate(typeof(MenuItem)){VisualTree=item};
        var hover=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,ColorBrush("#FF3D4B65"),"itemBack"));templ.Triggers.Add(hover);
        var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.42,"itemBack"));templ.Triggers.Add(disabled);
        var marked=new Trigger{Property=MenuItem.IsCheckedProperty,Value=true};marked.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"checkMark"));templ.Triggers.Add(marked);
        style.Setters.Add(new Setter(Control.TemplateProperty,templ));menu.ItemContainerStyle=style;return menu;
    }
    static bool IsExecutable(string path){
        try{if(!IsLocalApp(path)||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return false;
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){if(f.Length<64)return false;var b=new byte[64];if(f.Read(b,0,64)!=64||b[0]!=77||b[1]!=90)return false;int pe=BitConverter.ToInt32(b,60);if(pe<64||pe>f.Length-4)return false;f.Position=pe;return f.ReadByte()==80&&f.ReadByte()==69&&f.ReadByte()==0&&f.ReadByte()==0;}}
        catch{return false;}
    }
    Pin MakeDropPin(string path){
        if(!IsLocalPath(path))return null;
        try{path=System.IO.Path.GetFullPath(path);}catch{return null;}
        if(IsFolderTarget(path)){string label=System.IO.Path.GetFileName(path.TrimEnd('\\'));if(String.IsNullOrEmpty(label))label=path;return new Pin("folderpin",label,"\uE8B7","#8596AA",path,null,"");}
        if(!IsLocalApp(path)||!File.Exists(path)||path.EndsWith(".url",StringComparison.OrdinalIgnoreCase))return null;
        string target=ShortcutExe(path);
        if(String.IsNullOrEmpty(target))return null;
        if(IsFolderTarget(target))return new Pin("folderpin",System.IO.Path.GetFileNameWithoutExtension(path),"\uE8B7","#8596AA",target,null,"");
        if(!IsExecutable(target))return null;
        return new Pin("custom",System.IO.Path.GetFileNameWithoutExtension(path),"\uECAA","#8596AA",path,path,System.IO.Path.GetFileNameWithoutExtension(target));
    }
    List<Pin> DecodeDrop(IDataObject data,bool cached){
        try{if(!data.GetDataPresent(DataFormats.FileDrop,false))return null;var paths=data.GetData(DataFormats.FileDrop,false) as string[];if(paths==null||paths.Length==0||paths.Length>MaxPins||pins.Count+paths.Length>MaxPins)return null;
            string key=String.Join("\n",paths);
            if(cached&&key==dragKey)return dragCandidates;
            var fresh=new List<Pin>();
            foreach(string path in paths){var p=MakeDropPin(path);if(p==null||!Valid(p)||pins.Concat(fresh).Any(x=>String.Equals(x.Target,p.Target,StringComparison.OrdinalIgnoreCase))){fresh=null;break;}fresh.Add(p);}
            if(cached){dragKey=key;dragCandidates=fresh;}return fresh;
        }catch{return null;}
    }
    int Insertion(Point pt){
        var pinned=items.Where(d=>d.Pin!=null).ToList();
        for(int i=0;i<pinned.Count;i++){var b=pinned[i].Btn;double midpoint=b.TranslatePoint(new Point(b.ActualWidth/2,0),dragOverlay).X;if(pt.X<midpoint)return i;}return pinned.Count;
    }
    void PreviewInsertion(int index){
        var pinned=items.Where(d=>d.Pin!=null).ToList();double x=8;
        if(pinned.Count>0){var b=pinned[Math.Min(index,pinned.Count-1)].Btn;double offset=index>=pinned.Count?b.ActualWidth+2:-2;x=b.TranslatePoint(new Point(offset,0),dragOverlay).X;}
        Canvas.SetLeft(dropMarker,Math.Max(0,x-1.5));Canvas.SetTop(dropMarker,6);dropMarker.Visibility=Visibility.Visible;lastPointer=DateTime.UtcNow;
    }
    void ClearPreview(){if(dropMarker!=null)dropMarker.Visibility=Visibility.Collapsed;externalDragging=false;dragKey=null;dragCandidates=null;lastPointer=DateTime.UtcNow;}
    bool MovePin(Pin p,int index){int old=pins.IndexOf(p);if(old<0)return false;index=Math.Max(0,Math.Min(index,pins.Count));if(index>old)index--;if(index==old)return false;int dest=index;EditPins(()=>{pins.Remove(p);pins.Insert(dest,p);});return true;}
    void DockDragOver(object sender,DragEventArgs e){
        bool own=internalDragging&&draggedPin!=null&&e.Data.GetDataPresent(PinDragFormat,false);
        var candidates=own?null:DecodeDrop(e.Data,true);
        if(own&&(e.AllowedEffects&DragDropEffects.Move)!=0){PreviewInsertion(Insertion(e.GetPosition(dragOverlay)));e.Effects=DragDropEffects.Move;}
        else if(candidates!=null&&(e.AllowedEffects&DragDropEffects.Copy)!=0){externalDragging=true;PreviewInsertion(Insertion(e.GetPosition(dragOverlay)));e.Effects=DragDropEffects.Copy;}
        else{ClearPreview();e.Effects=DragDropEffects.None;}e.Handled=true;
    }
    void DockDragLeave(object sender,DragEventArgs e){ClearPreview();}
    void DockDrop(object sender,DragEventArgs e){
        int index=Insertion(e.GetPosition(dragOverlay));
        if(internalDragging&&draggedPin!=null&&e.Data.GetDataPresent(PinDragFormat,false)&&(e.AllowedEffects&DragDropEffects.Move)!=0){MovePin(draggedPin,index);e.Effects=DragDropEffects.Move;}
        else{var candidates=DecodeDrop(e.Data,false);if(candidates!=null&&(e.AllowedEffects&DragDropEffects.Copy)!=0){int at=index;EditPins(()=>pins.InsertRange(Math.Min(at,pins.Count),candidates));e.Effects=DragDropEffects.Copy;}else e.Effects=DragDropEffects.None;}
        ClearPreview();e.Handled=true;
    }
    bool FarOutside(){POINT p;RECT r;if(!GetCursorPos(out p)||!GetWindowRect(hwnd,out r))return false;return p.Y<r.Top-115||p.Y>r.Bottom+115||p.X<r.Left-115||p.X>r.Right+115;}
    void WirePinDrag(Button b,Pin pin){
        Point origin=new Point();bool down=false;bool dragged=false;
        b.PreviewMouseLeftButtonDown+=(o,e)=>{origin=e.GetPosition(b);down=true;dragged=false;};
        b.PreviewMouseLeftButtonUp+=(o,e)=>{down=false;if(dragged)e.Handled=true;};
        b.PreviewMouseMove+=(o,e)=>{if(!down||dragged||e.LeftButton!=MouseButtonState.Pressed)return;var now=e.GetPosition(b);if(Math.Abs(now.X-origin.X)<SystemParameters.MinimumHorizontalDragDistance+3&&Math.Abs(now.Y-origin.Y)<SystemParameters.MinimumVerticalDragDistance+3)return;
            dragged=true;down=false;e.Handled=true;ResetLens();internalDragging=true;draggedPin=pin;dragOutReleased=false;b.ReleaseMouseCapture();
            dragHint=new Popup{PlacementTarget=dockFrame,Placement=PlacementMode.Top,VerticalOffset=-9,AllowsTransparency=true,StaysOpen=true,IsHitTestVisible=false,Child=new Border{CornerRadius=new CornerRadius(8),Background=ColorBrush("#EE29313B"),Padding=new Thickness(10,6,10,6),Child=new TextBlock{Text="Отпустите, чтобы убрать из Dock • файл останется",Foreground=Brushes.White}}};
            QueryContinueDragEventHandler query=(src,q)=>{if(q.EscapePressed){dragOutReleased=false;q.Action=DragAction.Cancel;}else if((q.KeyStates&DragDropKeyStates.LeftMouseButton)==0&&FarOutside()){dragOutReleased=true;q.Action=DragAction.Cancel;}else if(dragHint!=null)dragHint.IsOpen=FarOutside();};
            b.QueryContinueDrag+=query;
            try{var data=new DataObject();data.SetData(PinDragFormat,"pin");var effect=DragDrop.DoDragDrop(b,data,DragDropEffects.Move);if(effect==DragDropEffects.None&&dragOutReleased&&pins.Contains(pin))EditPins(()=>pins.Remove(pin));}
            finally{b.QueryContinueDrag-=query;if(dragHint!=null)dragHint.IsOpen=false;dragHint=null;internalDragging=false;draggedPin=null;ClearPreview();}
        };
        b.LostMouseCapture+=(o,e)=>{down=false;};
    }
    string TestDropRoute(){
        string basePath=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"DragQA-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(basePath);
        string prog=System.IO.Path.Combine(basePath,"Fixture.exe"),bad=System.IO.Path.Combine(basePath,"Fixture.txt"),lnk=System.IO.Path.Combine(basePath,"Fixture.lnk"),sub=System.IO.Path.Combine(basePath,"Fixture folder"),config=System.IO.Path.Combine(basePath,"pins.txt");
        var old=pins.ToList();object shell=null,shortcut=null;
        try{File.Copy(Process.GetCurrentProcess().MainModule.FileName,prog);File.WriteAllText(bad,"fixture");Directory.CreateDirectory(sub);
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));shortcut=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{lnk});shortcut.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.SetProperty,null,shortcut,new object[]{prog});shortcut.GetType().InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,shortcut,null);
            var valid=new DataObject();valid.SetData(DataFormats.FileDrop,new[]{lnk,sub});var decoded=DecodeDrop(valid,false);
            var invalid=new DataObject();invalid.SetData(DataFormats.FileDrop,new[]{bad});bool reject=DecodeDrop(invalid,false)==null;
            var exeData=new DataObject();exeData.SetData(DataFormats.FileDrop,new[]{prog});bool exeOk=DecodeDrop(exeData,false)!=null;
            bool apply=false,persist=false,reorder=false,remove=false,overCopy=false,preview=false,actualDrop=false,actualReorder=false;
            if(decoded!=null&&decoded.Count==2){
                int start=pins.Count;
                var ctor=typeof(DragEventArgs).GetConstructor(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,new[]{typeof(IDataObject),typeof(DragDropKeyStates),typeof(DragDropEffects),typeof(DependencyObject),typeof(Point)},null);
                Func<IDataObject,DragDropEffects,RoutedEvent,Point,DragEventArgs> args=(d,fx,re,pt)=>{var a=(DragEventArgs)ctor.Invoke(new object[]{d,DragDropKeyStates.LeftMouseButton,fx,dragOverlay,pt});a.RoutedEvent=re;return a;};
                var over=args(valid,DragDropEffects.Copy|DragDropEffects.Move,DragDrop.PreviewDragOverEvent,new Point(2,20));RaiseEvent(over);overCopy=over.Effects==DragDropEffects.Copy;preview=dropMarker.Visibility==Visibility.Visible;
                var drop=args(valid,DragDropEffects.Copy|DragDropEffects.Move,DragDrop.PreviewDropEvent,new Point(2,20));RaiseEvent(drop);
                actualDrop=drop.Effects==DragDropEffects.Copy&&pins.Count==start+2&&pins.Any(x=>x.Target==sub)&&pins.Any(x=>x.Target==lnk);
                WritePins(config,pins);var loaded=ReadPins(config);persist=loaded!=null&&loaded.Count==start+2;apply=File.Exists(lnk)&&File.Exists(prog)&&Directory.Exists(sub);
                var item=pins.First(x=>x.Target==sub);internalDragging=true;draggedPin=item;var own=new DataObject();own.SetData(PinDragFormat,"pin");
                var move=args(own,DragDropEffects.Move,DragDrop.PreviewDropEvent,new Point(99999,20));RaiseEvent(move);internalDragging=false;draggedPin=null;
                actualReorder=move.Effects==DragDropEffects.Move&&pins.Last().Target==sub;WritePins(config,pins);reorder=ReadPins(config).Last().Target==sub;
                EditPins(()=>pins.Remove(item));WritePins(config,pins);remove=ReadPins(config).All(x=>x.Target!=sub)&&Directory.Exists(sub);
            }
            return "dragRoute="+(AllowDrop&&decoded!=null&&decoded.Count==2)+" executable="+exeOk+" invalidRejected="+reject+" dragOverCopy="+overCopy+" preview="+preview+" routedDrop="+actualDrop+" originalsPreserved="+apply+" persisted="+persist+" routedReorder="+actualReorder+" reorder="+reorder+" unpinNoDelete="+remove;
        }catch(Exception ex){return "dragRoute=False "+ex.Message;}
        finally{pins.Clear();pins.AddRange(old);internalDragging=false;draggedPin=null;RebuildPins();ClearPreview();if(shortcut!=null&&Marshal.IsComObject(shortcut))Marshal.ReleaseComObject(shortcut);if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);foreach(var f in new[]{prog,bad,lnk,config,config+".bak"})if(File.Exists(f))File.Delete(f);if(Directory.Exists(sub))Directory.Delete(sub);Directory.Delete(basePath);}
    }
    void RebuildPins(){
        ResetLens();tray.Children.Clear();runtimeTray.Children.Clear();items.Clear();
        foreach(var p in pins)Add(p.Name,p.Label,p.Glyph,p.Color,p.Target,p.NativePath,p.Proc,false,IntPtr.Zero,p);
        tray.Children.Add(MakeSplitter());
        tray.Children.Add(runtimeTray);
        Add("trash","Корзина","\uE74D","#8998A8","windis:trash",null,"WinDis.Trash");
        var plate=new Border{Width=29,Height=29,CornerRadius=new CornerRadius(10),Background=ColorBrush("#65FFFFFF"),BorderBrush=ColorBrush("#9EFFFFFF"),BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        plusCross=new Grid{Width=14,Height=14,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var horizontal=new Border{Width=14,Height=2,CornerRadius=new CornerRadius(1),Background=Marker,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var vertical=new Border{Width=2,Height=14,CornerRadius=new CornerRadius(1),Background=Marker,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        plusCross.Children.Add(horizontal);plusCross.Children.Add(vertical);plate.Child=plusCross;
        var zone=new Grid{Width=42,Height=59};zone.Children.Add(plate);
        var plusPanel=new StackPanel{Orientation=Orientation.Vertical};plusPanel.Children.Add(zone);plusPanel.Children.Add(new Border{Height=8});
        plusButton=new Button{Content=plusPanel,Width=42,Height=72,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Margin=new Thickness(2,0,2,0),Padding=new Thickness(0),VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
        var plusTemplate=new ControlTemplate(typeof(Button));var plusPresenter=new FrameworkElementFactory(typeof(ContentPresenter));plusPresenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);plusPresenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);plusTemplate.VisualTree=plusPresenter;plusButton.Template=plusTemplate;
        plusButton.SetValue(System.Windows.Automation.AutomationProperties.NameProperty,"Добавить приложение");
        plusButton.RenderTransform=plusOffset;AttachTooltip(plusButton,"Добавить приложение");plusButton.MouseEnter+=(o,e)=>plate.Background=ColorBrush("#A6FFFFFF");plusButton.MouseLeave+=(o,e)=>plate.Background=ColorBrush("#65FFFFFF");
        plusButton.Click+=(o,e)=>ChoosePin();tray.Children.Add(plusButton);
        if(hwnd!=IntPtr.Zero){RefreshRunning();Place();}
    }
    void EditPins(Action change){
        var old=pins.ToList();
        try{change();if(!smoke)WritePins(pinFile,pins);RebuildPins();}
        catch(Exception ex){pins.Clear();pins.AddRange(old);MessageBox.Show("Не удалось сохранить Dock: "+ex.Message,"WinDis",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    string ShortcutExe(string path){
        if(path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return path;
        if(!path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))return null;
        object shell=null,lnk=null;
        try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));lnk=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{path});return lnk.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,lnk,null) as string;}
        catch{return null;}finally{if(lnk!=null&&Marshal.IsComObject(lnk))Marshal.ReleaseComObject(lnk);if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
    }
    void AddFilePin(string path,string label){
        if(!IsAppsId(path)&&(!IsLocalApp(path)||!File.Exists(path)))return;
        if(pins.Count>=MaxPins){MessageBox.Show("В Dock можно закрепить до "+MaxPins+" приложений.");return;}
        string exe=ShortcutExe(path);string proc=!String.IsNullOrEmpty(exe)&&exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?System.IO.Path.GetFileNameWithoutExtension(exe):IsAppsId(path)?(label??""):"";
        if(pins.Any(p=>String.Equals(p.Target,path,StringComparison.OrdinalIgnoreCase)||(!String.IsNullOrEmpty(exe)&&String.Equals(p.NativePath,exe,StringComparison.OrdinalIgnoreCase)))){MessageBox.Show("Это приложение уже закреплено.");return;}
        var pnew=new Pin("custom",String.IsNullOrWhiteSpace(label)?System.IO.Path.GetFileNameWithoutExtension(path):label,"\uECAA","#8596AA",path,path,proc);
        EditPins(()=>pins.Add(pnew));
    }
    class Choice{public string Path,Label;public override string ToString(){return Label;}}
    static object ComCall(object obj,string member,System.Reflection.BindingFlags f,params object[] args){return obj.GetType().InvokeMember(member,f,null,obj,args);}
    List<Choice> AppsFolderChoices(){
        var result=new List<Choice>();object shell=null,folder=null,collection=null;
        try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));folder=ComCall(shell,"NameSpace",System.Reflection.BindingFlags.InvokeMethod,"shell:AppsFolder");collection=ComCall(folder,"Items",System.Reflection.BindingFlags.InvokeMethod);
            int count=Convert.ToInt32(ComCall(collection,"Count",System.Reflection.BindingFlags.GetProperty));
            for(int i=0;i<Math.Min(count,4000);i++){object item=null;try{item=ComCall(collection,"Item",System.Reflection.BindingFlags.InvokeMethod,i);string label=ComCall(item,"Name",System.Reflection.BindingFlags.GetProperty) as string;string path=ComCall(item,"Path",System.Reflection.BindingFlags.GetProperty) as string;
            if(String.IsNullOrEmpty(path)||String.IsNullOrEmpty(label))continue;
            if(!IsLocalApp(path))path="shell:AppsFolder\\"+path;
            if(IsAppsId(path)||(IsLocalApp(path)&&File.Exists(path)))result.Add(new Choice{Path=path,Label=label});
            }catch{}finally{if(item!=null&&Marshal.IsComObject(item))Marshal.ReleaseComObject(item);}}
        }catch{}finally{foreach(var o in new[]{collection,folder,shell})if(o!=null&&Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
        return result;
    }
    void ChoosePin(){ dialogOpen=true;
        try{
            var choices=AppsFolderChoices();
            foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)})try{
                foreach(var f in Directory.GetFiles(root,"*.lnk",SearchOption.AllDirectories))if(IsLocalApp(f))choices.Add(new Choice{Path=f,Label=System.IO.Path.GetFileNameWithoutExtension(f)});
            }catch{}
            choices=choices.GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).OrderBy(x=>x.Label).ToList();
            var dialog=new Window{Title="Добавить приложение в Dock",Owner=this,Width=480,Height=540,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.CanResizeWithGrip,Background=ColorBrush("#FFF5F6F9"),Topmost=true,ShowInTaskbar=false};
            var panel=new DockPanel{Margin=new Thickness(18)};dialog.Content=panel;
            var header=new TextBlock{Text="Приложения",FontSize=24,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
            var search=new TextBox{Height=34,FontSize=15,Margin=new Thickness(0,0,0,10),VerticalContentAlignment=VerticalAlignment.Center,ToolTip="Поиск приложений"};DockPanel.SetDock(search,Dock.Top);panel.Children.Add(search);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
            var chooseFile=new Button{Content="Выбрать файл…",Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,8,0)};buttons.Children.Add(chooseFile);
            var add=new Button{Content="Закрепить",Padding=new Thickness(12,7,12,7),IsDefault=true};buttons.Children.Add(add);
            var box=new ListBox{FontSize=15,ItemsSource=choices};panel.Children.Add(box);
            search.TextChanged+=(o,e)=>box.ItemsSource=choices.Where(x=>x.Label.IndexOf(search.Text,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            Choice selected=null;string chosenPath=null;add.Click+=(o,e)=>{selected=box.SelectedItem as Choice;if(selected!=null)dialog.DialogResult=true;};
            box.MouseDoubleClick+=(o,e)=>{selected=box.SelectedItem as Choice;if(selected!=null)dialog.DialogResult=true;};
            chooseFile.Click+=(o,e)=>{var fd=new Microsoft.Win32.OpenFileDialog{Title="Закрепить приложение",Filter="Программы и ярлыки (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url",CheckFileExists=true,Multiselect=false};if(fd.ShowDialog(dialog)==true){chosenPath=fd.FileName;dialog.DialogResult=true;}};
            dialog.Loaded+=(o,e)=>search.Focus(); if(dialog.ShowDialog()==true){if(selected!=null)AddFilePin(selected.Path,selected.Label);else if(chosenPath!=null)AddFilePin(chosenPath,null);}
        }finally{dialogOpen=false;menuOpen=false;lastPointer=DateTime.UtcNow;}
    }
    void WirePinMenu(Button b,Pin pin,bool dynamic,string target,string label){
        var menu=DarkMenu();menu.Opened+=(o,e)=>menuOpen=true;menu.Closed+=(o,e)=>{menuOpen=false;lastPointer=DateTime.UtcNow;};
        if(pin!=null){
            var left=new MenuItem{Header="Сдвинуть влево",IsEnabled=pins.IndexOf(pin)>0};left.Click+=(o,e)=>EditPins(()=>{int i=pins.IndexOf(pin);if(i>0){pins.RemoveAt(i);pins.Insert(i-1,pin);}});menu.Items.Add(left);
            var right=new MenuItem{Header="Сдвинуть вправо",IsEnabled=pins.IndexOf(pin)<pins.Count-1};right.Click+=(o,e)=>EditPins(()=>{int i=pins.IndexOf(pin);if(i>=0&&i<pins.Count-1){pins.RemoveAt(i);pins.Insert(i+1,pin);}});menu.Items.Add(right);
            var remove=new MenuItem{Header="Убрать из Dock"};remove.Click+=(o,e)=>EditPins(()=>pins.Remove(pin));menu.Items.Add(remove);
        }else if(dynamic&&(IsAppsId(target)||IsLocalApp(target))){var keep=new MenuItem{Header="Закрепить в Dock"};keep.Click+=(o,e)=>AddFilePin(target,IsAppsId(target)?label:System.IO.Path.GetFileNameWithoutExtension(target));menu.Items.Add(keep);}
        string identity=((label??"")+" "+(target??"")).ToLowerInvariant();
        string widget=identity.Contains("spotify")?"spotify":identity.Contains("telegram")?"telegram":identity.Contains("youtube")?"youtube":
            identity.Contains("chatgpt")||identity.Contains("openai.codex")?"chatgpt":"favorites";
        var widgetItem=new MenuItem{Header=widget=="favorites"?"Виджеты приложений…":"Виджет "+(widget=="spotify"?"Spotify":widget=="telegram"?"Telegram":widget=="youtube"?"YouTube":"ChatGPT")+"…"};
        widgetItem.Click+=delegate{
            if(smoke)return;
            string file=Companion(@"Desktop\Icons","WinDisDesktopIcons.exe",null);
            if(file!=null)try{Process.Start(new ProcessStartInfo(file,"--app-widgets "+widget){UseShellExecute=false});}catch{}
        };
        menu.Items.Add(new Separator());menu.Items.Add(widgetItem);
        if(RemovalMenu.Candidate(target)){
            var full=new MenuItem{Header=RemovalMenu.Full,Foreground=ColorBrush("#FFFF8C8A")};
            full.Click+=delegate{
                menu.IsOpen=false;
                bool present=pin!=null&&IsLocalApp(target)&&File.Exists(target);
                RemovalMenu.Open(target,true,delegate{
                    if(present&&IsLoaded&&pins.Contains(pin)&&!File.Exists(target)&&Directory.Exists(System.IO.Path.GetPathRoot(target)))
                        EditPins(()=>pins.Remove(pin));
                });
            };menu.Items.Add(full);
        }
        if(target=="windis:settings"){var ownSettings=new MenuItem{Header="Настройки WinDis"};ownSettings.Click+=(o,e)=>OpenSettings();menu.Items.Add(ownSettings);var nativeSettings=new MenuItem{Header="Системные параметры Windows"};nativeSettings.Click+=(o,e)=>OpenNativeSettings();menu.Items.Add(nativeSettings);}if(target=="windis:trash"){var nativeBin=new MenuItem{Header="Открыть корзину Windows"};nativeBin.Click+=(o,e)=>Launch("shell:RecycleBinFolder");menu.Items.Add(nativeBin);}var plus=new MenuItem{Header="Добавить приложение…"};plus.Click+=(o,e)=>ChoosePin();menu.Items.Add(plus);b.ContextMenu=menu;
    }
    public static bool TestPins(){
        string path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pin-test-"+Guid.NewGuid().ToString("N")+".txt");
        try{var a=new Pin("custom","Test A","\uECAA","#8596AA",@"C:\Windows\notepad.exe",@"C:\Windows\notepad.exe","notepad");
            var b=new Pin("custom","Test B","\uECAA","#8596AA",@"C:\Windows\explorer.exe",@"C:\Windows\explorer.exe","explorer");
            var c=new Pin("custom","Test C","\uECAA","#8596AA",@"C:\Windows\regedit.exe",@"C:\Windows\regedit.exe","regedit");
            var list=new List<Pin>{a,b};WritePins(path,list);list=ReadPins(path);if(list.Count!=2)return false;list.Add(c);var first=list[0];list.RemoveAt(0);list.Insert(1,first);list.RemoveAt(2);WritePins(path,list);var r=ReadPins(path);if(r.Count!=2||r[0].Label!="Test B"||r[1].Label!="Test A")return false;
            File.WriteAllText(path,"bad");if(ReadPins(path)!=null)return false;return ReadPins(path+".bak")!=null;
        }finally{if(File.Exists(path))File.Delete(path);if(File.Exists(path+".bak"))File.Delete(path+".bak");}
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h,uint flags); [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p,uint flags); delegate bool MonitorEnum(IntPtr m,IntPtr dc,IntPtr rect,IntPtr data); [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,MonitorEnum cb,IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr h,ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h); [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h,int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [StructLayout(LayoutKind.Sequential)] struct RECT {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO {public int Size;public RECT Monitor,Work;public uint Flags;}
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly Dictionary<string,string> arguments=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly StackPanel tray=new StackPanel{Orientation=Orientation.Horizontal};
    readonly string assets=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets"));
    readonly bool smoke; readonly bool idleTest; int loadedAssets=0; int nativeAssets=0; int macAssets=0;
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb,IntPtr lParam); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent,EnumWindowsProc cb,IntPtr lParam);
    delegate bool EnumWindowsProc(IntPtr h,IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint c);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder t,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder c,int n);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int n);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte k,byte scan,uint flags,UIntPtr extra);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)] static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
    [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size,int flags,out IntPtr bitmap); }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx,cy; public SIZE(int x,int y){cx=x;cy=y;} }
    class DockItem{ public TranslateTransform Offset; public ScaleTransform Magnifier; public double Center; public Pin Pin; public Button Btn; public Ellipse Dot; public string ProcessName; public string Target; public string AppId; public bool Dynamic; public IntPtr Handle; }
    readonly List<DockItem> items=new List<DockItem>();
    readonly Dictionary<string,BitmapSource> images=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
    readonly StackPanel runtimeTray=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
    int pollCount; RECT cachedMonitor; IntPtr primaryMonitor; bool monitorKnown; DateTime lastForegroundCheck=DateTime.MinValue,lastRunningCheck=DateTime.MinValue; readonly Dictionary<string,BitmapSource> decodedTiles=new Dictionary<string,BitmapSource>(StringComparer.OrdinalIgnoreCase);
    class AppWindow { public IntPtr Handle; public string AppId; public string Proc; public string Path; public string Title; public string Kind; }
    readonly List<string> launchErrors=new List<string>();
    IntPtr hwnd;
    bool lightDock,compactDock,reduceMotion;
    readonly string dockOptions=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"appearance.txt");
    void LoadOptions(){
        if(smoke)return;
        try{
            if(!File.Exists(dockOptions))return;
            string[] values=File.ReadAllLines(dockOptions);
            LoadCorners(values);
            alwaysVisible=values.Contains("always");lightDock=values.Contains("light");
            compactDock=values.Contains("small");reduceMotion=values.Contains("still");
            magnify=!values.Contains("flat");
            int percent;var slider=values.FirstOrDefault(v=>v.StartsWith("size="));if(slider!=null&&Int32.TryParse(slider.Substring(5),out percent)&&percent>=65&&percent<=118)sizePercent=percent;
        }catch{}
    }
    bool SaveOptions(){
        if(smoke)return true;
        try{
            string next=dockOptions+".tmp";
            File.WriteAllLines(next,new[]{alwaysVisible?"always":"auto",lightDock?"light":"dark",compactDock?"small":"regular",reduceMotion?"still":"motion",magnify?"magnify":"flat","size="+sizePercent,"corners="+String.Join(",",corners)});
            if(File.Exists(dockOptions))File.Replace(next,dockOptions,null);else File.Move(next,dockOptions);
            return true;
        }catch{System.Media.SystemSounds.Exclamation.Play();return false;}
    }
    void DockChoice(ContextMenu menu,string label,Func<bool> current,Action<bool> apply){
        var choice=new MenuItem{Header=label,IsCheckable=true,IsChecked=current()};
        menu.Opened+=delegate{choice.IsChecked=current();};
        choice.Click+=delegate{apply(choice.IsChecked);SaveOptions();};
        menu.Items.Add(choice);
    }
    Brush Marker{get{return lightDock?ColorBrush("#FF344258"):Brushes.White;}}
    bool suppressed; bool alwaysVisible; bool dockShown; bool menuOpen; bool dialogOpen; bool animating; DateTime lastPointer=DateTime.UtcNow; double homeTop; [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT pt); [StructLayout(LayoutKind.Sequential)] struct POINT{public int X,Y;}
    public DockWindow(string[] args) {
        foreach(string arg in args) {int i=arg.IndexOf('=');if(i>2)arguments[arg.Substring(2,i-2)]=arg.Substring(i+1); }
        idleTest=args.Contains("--idle-test");smoke=args.Contains("--smoke")||idleTest;LoadOptions();
        Title="WinDis Dock"; Width=660; Height=135; WindowStyle=WindowStyle.None;
        AllowsTransparency=true; Background=Brushes.Transparent; ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=false; ShowActivated=false; Topmost=true;
        Focusable=true; UseLayoutRounding=true;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        var outer=new Border{Margin=new Thickness(4,3,4,5),CornerRadius=new CornerRadius(26),BorderThickness=new Thickness(1),BorderBrush=Liquid.Edge, Background=lightDock?Liquid.LightRail:Liquid.Rail,Padding=new Thickness(9,4,9,3), HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Bottom};
        dockFrame=outer;outer.RenderTransform=slide;
        glassPlate=new Border{Margin=new Thickness(-10,-5,-10,-4),CornerRadius=outer.CornerRadius,
            BorderThickness=outer.BorderThickness,BorderBrush=outer.BorderBrush,Background=outer.Background,
            RenderTransform=glassSize,RenderTransformOrigin=new Point(.5,1)};
        outer.BorderBrush=Brushes.Transparent;outer.Background=Brushes.Transparent;
        tray.VerticalAlignment=VerticalAlignment.Center;
        var shell=new Grid();shell.Children.Add(glassPlate);shell.Children.Add(tray);dragOverlay=new Canvas{IsHitTestVisible=false};dropMarker=new Border{Width=3,Height=54,CornerRadius=new CornerRadius(1.5),Background=ColorBrush("#FF72B8FF"),Visibility=Visibility.Collapsed};dragOverlay.Children.Add(dropMarker);shell.Children.Add(dragOverlay);outer.Child=shell;Content=outer;AllowDrop=true;PreviewDragOver+=DockDragOver;PreviewDragLeave+=DockDragLeave;PreviewDrop+=DockDrop;
        DefaultPin("finder","Проводник","\uE8B7","#448CFF",Arg("explorer",Companion("Finder","WinDisFinder.exe","explorer.exe")),null,"WinDisFinder|WinDis.Finder|explorer");
        DefaultPin("calculator","Калькулятор","\uE8EF","#657085",AppArtwork.Prefix+AppArtwork.Calculator,null,"CalculatorApp|Calculator");
        DefaultPin("music","Медиаплеер","\uE8D6","#E4305B",AppArtwork.Prefix+AppArtwork.Player,null,"Microsoft.Media.Player");
        DefaultPin("terminal","Терминал","\uE756","#253045","wt.exe",null,"WindowsTerminal|cmd|powershell|pwsh");
        DefaultPin("settings","Настройки","\uE713","#8596AA","windis:settings",NativeSettingsPath,"WinDis.ControlCenter|SystemSettings");
        DefaultPin("control","Центр управления","\uE9E9","#6F82A4",Arg("control",Companion("ControlCenter","WinDis.ControlCenter.exe","ms-settings:")),null,"WinDis.ControlCenter");
        DefaultPin("launchpad","Launchpad • Все приложения","\uECA5","#6873DD","windis:start",null,"");
        var loaded=ReadPins(pinFile);if(loaded!=null){pins.Clear();pins.AddRange(loaded);}RebuildPins();
        var menu=DarkMenu();var addPin=new MenuItem{Header="Добавить приложение…"};addPin.Click+=(s,e)=>ChoosePin();menu.Items.Add(addPin);menu.Opened+=(s,e)=>menuOpen=true;menu.Closed+=(s,e)=>{menuOpen=false;lastPointer=DateTime.UtcNow;};var always=new MenuItem{Header="Всегда показывать",IsCheckable=true,IsChecked=alwaysVisible};always.Click+=(s,e)=>{alwaysVisible=always.IsChecked;SaveOptions();lastPointer=DateTime.UtcNow;if(alwaysVisible&&!suppressed)Motion(true);};menu.Items.Add(always);menu.Opened+=delegate{always.IsChecked=alwaysVisible;};
        DockChoice(menu,"Компактные значки",()=>compactDock,value=>{compactDock=value;sizePercent=100;Place();});
        DockChoice(menu,"Светлая панель",()=>lightDock,Palette);
        DockChoice(menu,"Увеличение под курсором",()=>magnify,value=>{magnify=value;Place();});
        DockChoice(menu,"Уменьшить движение",()=>reduceMotion,value=>{reduceMotion=value;Place();});
        var normal=new MenuItem{Header="Стандартный размер значков"};normal.Click+=delegate{sizePercent=100;compactDock=false;SaveOptions();Place();};menu.Items.Add(normal);
        menu.Items.Add(new Separator());
        var restore=new MenuItem{Header="Вернуть оформление Windows"};restore.Click+=(s,e)=>{Launch(System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Restore.vbs")));Close();};menu.Items.Add(restore); var exit=new MenuItem{Header="Закрыть WinDis Dock"};exit.Click+=(s,e)=>Close();menu.Items.Add(exit);
        var cornersOption=new MenuItem{Header="Активные углы…"};cornersOption.Click+=delegate{ChangeCorners();};menu.Items.Add(cornersOption);
        var overviewOption=new MenuItem{Header="Обзор окон"};overviewOption.Click+=delegate{InvokeCorner(1);};menu.Items.Add(overviewOption);
        var widgets=new MenuItem{Header="Изменить виджеты…"};
        widgets.Click+=delegate{try{Process.Start(new ProcessStartInfo(System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Desktop","Icons","WinDisDesktopIcons.exe")),"--widgets"){UseShellExecute=false});}catch{}};
        menu.Items.Add(widgets);
        var all=new MenuItem{Header="Все установленные приложения"};all.Click+=(s,e)=>OpenLaunchpad();menu.Items.Add(all); var home=new MenuItem{Header="Настройки WinDis"};home.Click+=(s,e)=>OpenSettings();menu.Items.Add(home);var nativeSettings=new MenuItem{Header="Системные параметры Windows"};nativeSettings.Click+=(s,e)=>OpenNativeSettings();menu.Items.Add(nativeSettings);
        outer.ContextMenu=menu;
        KeyDown+=(s,e)=>{if(e.Key==Key.Escape&&!alwaysVisible&&!menuOpen&&!internalDragging&&!externalDragging)Motion(false);};
        SourceInitialized+=(s,e)=>{ hwnd=new WindowInteropHelper(this).Handle;if(!smoke)HwndSource.FromHwnd(hwnd).AddHook(PreferenceMessage);Place();};
        Loaded+=(s,e)=>{RefreshRunning();Place();dockShown=true;timer.Interval=TimeSpan.FromMilliseconds(50);timer.Tick+=Tick;timer.Start(); if(!smoke||idleTest){dockShown=false;dockFrame.Opacity=0;slide.Y=29;Hide();}
            if(idleTest){RunIdleTest();}else if(smoke){RunSmoke();}
        };
        WireLens();
        Closed+=(s,e)=>{timer.Stop();ResetLens();};
        SystemEventsHook();
    }
    void SystemEventsHook(){Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=DisplayChanged;Closed+=(s,e)=>Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=DisplayChanged;}
    void EnsurePrimaryMonitor(){
        if(monitorKnown)return;var m=new MONITORINFO();m.Size=Marshal.SizeOf(m);
        primaryMonitor=MonitorFromPoint(new POINT{X=0,Y=0},1);
        if(primaryMonitor!=IntPtr.Zero&&GetMonitorInfo(primaryMonitor,ref m)&&(m.Flags&1)!=0){cachedMonitor=m.Monitor;monitorKnown=true;}
    }
    static bool AtBottom(RECT monitor,POINT p,int depth){return p.X>=monitor.Left&&p.X<monitor.Right&&p.Y>=monitor.Bottom-depth&&p.Y<monitor.Bottom;}
    string TestPrimaryPlacement(){
        EnsurePrimaryMonitor();int secondary=0;bool secondaryNoReveal=true;
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,(h,dc,r,l)=>{var m=new MONITORINFO();m.Size=Marshal.SizeOf(m);if(GetMonitorInfo(h,ref m)&&(m.Flags&1)==0){secondary++;var pt=new POINT{X=(m.Monitor.Left+m.Monitor.Right)/2,Y=m.Monitor.Bottom-1};secondaryNoReveal&=!AtBottom(cachedMonitor,pt,3);}return true;},IntPtr.Zero);
        bool edge=monitorKnown&&AtBottom(cachedMonitor,new POINT{X=(cachedMonitor.Left+cachedMonitor.Right)/2,Y=cachedMonitor.Bottom-1},3);
        var synthetic=new RECT{Left=0,Top=0,Right=1920,Bottom=1080};bool math=AtBottom(synthetic,new POINT{X=960,Y=1079},3)&&!AtBottom(synthetic,new POINT{X=-960,Y=1079},3)&&!AtBottom(synthetic,new POINT{X=2880,Y=1079},3)&&!AtBottom(synthetic,new POINT{X=960,Y=2159},3);
        RECT win;bool onPrimary=GetWindowRect(hwnd,out win)&&MonitorFromWindow(hwnd,2)==primaryMonitor&&win.Left>=cachedMonitor.Left&&win.Right<=cachedMonitor.Right&&win.Top>=cachedMonitor.Top&&win.Bottom<=cachedMonitor.Bottom;
        return " primaryKnown="+monitorKnown+" actualSecondaries="+secondary+" secondaryEdgeNoReveal="+secondaryNoReveal+" primaryEdge="+edge+" syntheticEdges="+math+" dockOnPrimary="+onPrimary;
    }
    void DisplayChanged(object s,EventArgs e){Dispatcher.BeginInvoke(new Action(()=>{monitorKnown=false;Place();}));}
    string Companion(string folder,string exe,string fallback){var p=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..",folder,exe));return File.Exists(p)?p:fallback;} string Arg(string key,string def){string val;return arguments.TryGetValue(key,out val)?val:def;}
    static SolidColorBrush ColorBrush(string c){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));}
    static LinearGradientBrush Gradient(string a,string b){return new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a),(Color)ColorConverter.ConvertFromString(b),90);}
    void Place(){
        EnsurePrimaryMonitor();ResetLens();
        Rect work=SystemParameters.WorkArea;double baseWidth=Math.Max(212,items.Count*65+55);
        double preferred=compactDock?.81:sizePercent*.01;
        double room=LensEnabled?Math.Min(110,Math.Max(0,work.Width-470)):0;
        double z=Math.Min(preferred,(work.Width-42-room)/baseWidth);z=Math.Max(.15,z);
        Width=Math.Min(baseWidth*z+28+room,work.Width-14);
        Left=work.Left+(work.Width-Width)/2;
        homeTop=SystemParameters.PrimaryScreenHeight-Height-8;
        if(Top!=homeTop)Top=homeTop;
        tray.LayoutTransform=new ScaleTransform(z,z);
    }
    static bool Desired(bool shown,bool full,bool edge,bool inside,bool always,int outsideMs){return !full&&(always||edge||inside||(shown&&outsideMs<650));}
    readonly TranslateTransform slide=new TranslateTransform();
    int slideRevision;
    void Motion(bool show){
        if(show==dockShown)return;
        if(!show)ResetLens();
        // Keep the native window stationary. Animate one visual and start any
        // reversal at the current presentation value instead of the end point.
        double from=slide.Y,alpha=dockFrame.Opacity;
        int ticket=++slideRevision;
        dockShown=show;animating=true;
        slide.BeginAnimation(TranslateTransform.YProperty,null);
        dockFrame.BeginAnimation(OpacityProperty,null);
        slide.Y=show?0:29;dockFrame.Opacity=show?1:0;
        if(show&&!IsVisible)Place();
        if(reduceMotion||!SystemParameters.ClientAreaAnimation||Math.Abs(slide.Y-from)<.05){
            animating=false;if(show)Show();else Hide();return;
        }
        var ease=new CubicEase{EasingMode=show?EasingMode.EaseOut:EasingMode.EaseIn};
        var duration=TimeSpan.FromMilliseconds((show?207:143)*Math.Max(.4,Math.Sqrt(Math.Abs(slide.Y-from)/29)));
        var a=new DoubleAnimation(from,slide.Y,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
        var fade=new DoubleAnimation(alpha,dockFrame.Opacity,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
        a.Completed+=(s,e)=>{
            if(ticket!=slideRevision)return;
            animating=false;
            slide.BeginAnimation(TranslateTransform.YProperty,null);
            dockFrame.BeginAnimation(OpacityProperty,null);
            if(!show)Hide();
        };
        slide.BeginAnimation(TranslateTransform.YProperty,a);
        dockFrame.BeginAnimation(OpacityProperty,fade);
        if(show&&!IsVisible)Show();
    }
    bool ForegroundFullscreen(){
        var fg=GetForegroundWindow();bool hide=false;
        if(fg!=IntPtr.Zero&&fg!=hwnd&&!IsIconic(fg)){
            RECT r;var m=new MONITORINFO();m.Size=Marshal.SizeOf(m);uint pid;GetWindowThreadProcessId(fg,out pid);
            if(GetWindowRect(fg,out r)&&GetMonitorInfo(MonitorFromWindow(fg,2),ref m)){
                long style=GetWindowLongPtr(fg,-16).ToInt64();bool normalMaximized=(style&0x01000000L)!=0&&(style&0x00C00000L)!=0;
                hide=!normalMaximized&&MonitorFromWindow(fg,2)==primaryMonitor&&Math.Abs(r.Left-m.Monitor.Left)<=8&&Math.Abs(r.Top-m.Monitor.Top)<=8&&Math.Abs(r.Right-m.Monitor.Right)<=8&&Math.Abs(r.Bottom-m.Monitor.Bottom)<=8;
                if(hide&&String.Equals(System.IO.Path.GetFileName(ExecutableFor(pid,new StringBuilder(512))),"explorer.exe",StringComparison.OrdinalIgnoreCase))hide=false;
            }
        }return hide;
    }
    void Tick(object s,EventArgs e){
        if(smoke&&!idleTest)return;
        ++pollCount;DateTime now=DateTime.UtcNow;
        POINT pt; bool edge=false,near=false,inside=false;
        if(GetCursorPos(out pt)){
            EnsurePrimaryMonitor();
            if(monitorKnown){edge=AtBottom(cachedMonitor,pt,3);near=AtBottom(cachedMonitor,pt,120);
                if(cornersActive&&CheckCorner(pt,now))edge=false;
            }
            RECT r;if(dockShown&&GetWindowRect(hwnd,out r))inside=pt.X>=r.Left-8&&pt.X<=r.Right+8&&pt.Y>=r.Top-8&&pt.Y<=r.Bottom+12;
        }
        // Far-away hidden state needs only a cheap cursor check; edge reveal remains responsive.
        int wantedInterval=internalDragging||externalDragging||edge||near?45:dockShown&&!alwaysVisible?90:155;
        if(timer.Interval.TotalMilliseconds!=wantedInterval)timer.Interval=TimeSpan.FromMilliseconds(wantedInterval);
        if((edge||dockShown||alwaysVisible)&&(now-lastForegroundCheck).TotalMilliseconds>=250){suppressed=ForegroundFullscreen();lastForegroundCheck=now;}
        if(dockShown&&!animating&&!internalDragging&&!externalDragging&&(now-lastRunningCheck).TotalMilliseconds>=1500){RefreshRunning();lastRunningCheck=now;}
        inside=inside||menuOpen||dialogOpen||externalDragging||internalDragging||adjusting;
        if(edge||inside)lastPointer=now;
        bool want=Desired(dockShown,suppressed,edge,inside,alwaysVisible,(int)Math.Min(int.MaxValue,(now-lastPointer).TotalMilliseconds));
        if(want!=dockShown){if(want&&(now-lastRunningCheck).TotalMilliseconds>800){RefreshRunning();lastRunningCheck=now;}Motion(want);}
        if(!animating&&dockShown&&Math.Abs(homeTop-(SystemParameters.PrimaryScreenHeight-Height-8))>1)Place();
    }
    void AttachTooltip(Button b,string label){
        var text=new TextBlock{Text=label,FontSize=13,FontWeight=FontWeights.Medium,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=230};
        text.Measure(new Size(230,40));
        var back=new FrameworkElementFactory(typeof(Border));
        back.SetValue(Border.CornerRadiusProperty,new CornerRadius(14));
        back.SetValue(Border.BackgroundProperty,Liquid.Panel);back.SetValue(Border.BorderBrushProperty,Liquid.Edge);
        back.SetValue(Border.BorderThicknessProperty,new Thickness(1));back.SetValue(Border.PaddingProperty,new Thickness(12,6,12,6));
        var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(ContentPresenter.ContentSourceProperty,"Content");back.AppendChild(content);
        double offset=Math.Round((b.Width-text.DesiredSize.Width-26)*.5);
        var tip=new ToolTip{Content=text,Placement=PlacementMode.Top,VerticalOffset=-9,HorizontalOffset=offset,HasDropShadow=false,Background=Brushes.Transparent,Template=new ControlTemplate(typeof(ToolTip)){VisualTree=back}};
        tip.Opened+=delegate{if(!smoke){tip.VerticalOffset=LensEnabled?-34:-9;if(!reduceMotion)Liquid.Pop(tip);}};
        b.ToolTip=tip;ToolTipService.SetPlacement(b,PlacementMode.Top);ToolTipService.SetVerticalOffset(b,-9);ToolTipService.SetHorizontalOffset(b,offset);ToolTipService.SetInitialShowDelay(b,320);ToolTipService.SetShowDuration(b,2300);
    }
    void OpenTrash(){string path=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Trash","WinDis.Trash.exe"));if(File.Exists(path)){Launch(path);return;}Launch("shell:RecycleBinFolder");}
    string CheckLayout(){
        UpdateLayout();var center=plusCross.TranslatePoint(new Point(plusCross.ActualWidth/2,plusCross.ActualHeight/2),plusButton);
        var trayPoint=tray.TranslatePoint(new Point(0,0),dockFrame);double leftGap=trayPoint.X,rightGap=dockFrame.ActualWidth-trayPoint.X-tray.ActualWidth*tray.LayoutTransform.Value.M11;
        bool centered=Math.Abs(center.X-plusButton.ActualWidth/2)<.5&&Math.Abs(leftGap-rightGap)<1.5;
        bool toolTop=ToolTipService.GetPlacement(plusButton)==PlacementMode.Top&&ToolTipService.GetVerticalOffset(plusButton)<0;
        var bm=new RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(ActualWidth)),Math.Max(1,(int)Math.Ceiling(ActualHeight)),96,96,PixelFormats.Pbgra32);bm.Render(this);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bm));using(var fs=File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Dock-layout-QA.png")))enc.Save(fs);
        var menu=DarkMenu();menu.Items.Add(new MenuItem{Header="Убрать из Dock"});menu.Items.Add(new MenuItem{Header="Всегда показывать",IsCheckable=true,IsChecked=true});menu.Items.Add(new MenuItem{Header="Добавить приложение…"});menu.ApplyTemplate();menu.Measure(new Size(260,240));menu.Arrange(new Rect(0,0,Math.Max(220,menu.DesiredSize.Width),Math.Max(90,menu.DesiredSize.Height)));menu.UpdateLayout();var mb=new RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(menu.ActualWidth)),Math.Max(1,(int)Math.Ceiling(menu.ActualHeight)),96,96,PixelFormats.Pbgra32);mb.Render(menu);var me=new PngBitmapEncoder();me.Frames.Add(BitmapFrame.Create(mb));using(var fs=File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Dock-menu-QA.png")))me.Save(fs);return CornerTest()+LensQA()+TestPrimaryPlacement()+" menuTheme="+(menu.Background.ToString()=="#FF292B31")+" plusCentered="+centered+" plusCenterX="+center.X+" leftGap="+leftGap+" rightGap="+rightGap+" tooltipAbove="+toolTop+" trashTile="+items.Any(x=>x.Target=="windis:trash");
    }
    void RunIdleTest(){
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};int stage=0;long cpu=0,mem=0;var sw=new Stopwatch();
        t.Tick+=(o,e)=>{stage++;if(stage==1){using(var p=Process.GetCurrentProcess()){p.Refresh();cpu=p.TotalProcessorTime.Ticks;mem=p.PrivateMemorySize64;}sw.Start();t.Interval=TimeSpan.FromSeconds(5);}
          else{t.Stop();sw.Stop();using(var p=Process.GetCurrentProcess()){p.Refresh();File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Idle-QA.txt"),"hidden="+(!IsVisible)+" CPUms="+TimeSpan.FromTicks(p.TotalProcessorTime.Ticks-cpu).TotalMilliseconds+" intervalMs="+sw.ElapsedMilliseconds+" privateBefore="+mem+" privateAfter="+p.PrivateMemorySize64+" workingSet="+p.WorkingSet64+" polls="+pollCount);}Close();}};
        t.Start();
    }
    string TestPlayerArtwork(){
        const string id=AppArtwork.Player;
        string target=AppArtwork.Prefix+id;
        var finderPin=new DockItem{Pin=new Pin("finder","Проводник","","","WinDisFinder.exe",null,"WinDis.Finder|explorer"),Target="WinDisFinder.exe",ProcessName="WinDis.Finder|explorer"};
        var player=new AppWindow{Title="Медиаплеер",Proc="ApplicationFrameHost",AppId=id};
        var direct=new AppWindow{Title="Media Player",Proc="Microsoft.Media.Player",AppId=id};
        var calc=new AppWindow{Title="Калькулятор",Proc="ApplicationFrameHost",AppId=AppArtwork.Calculator};
        int before=loadedAssets;
        AddWindow(player);
        var tile=items.Last();tile.Dot.Opacity=1;
        var tip=(ToolTip)tile.Btn.ToolTip;
        var pinned=new DockItem{Target=target,AppId=AppArtwork.Raw(target),ProcessName="Медиаплеер"};
        bool ok=Match(finderPin,new AppWindow{Proc="WinDisFinder"})&&tile.Target==target&&Match(tile,direct)&&Match(pinned,player)&&Match(pinned,direct)&&!Match(tile,calc)
          &&GroupFor(player)==GroupFor(direct)&&GroupFor(calc)!=GroupFor(player)&&loadedAssets==before+1
          &&AppArtwork.Asset(id)=="music"&&AppArtwork.Asset(target)=="music"&&AppArtwork.Asset(@"C:\Temp\Microsoft.Media.Player.exe")==null
          &&FindAsset("music").EndsWith(@"icons-v3\music.png",StringComparison.OrdinalIgnoreCase);
        // Render the real button and its tooltip without importing any desktop pixels.
        runtimeTray.Children.Remove(tile.Btn);items.Remove(tile);
        var preview=new Canvas{Width=214,Height=153,Background=Liquid.Paint("#533163","#51479C","#264C90")};
        var plate=new Border{Width=162,Height=79,Background=Liquid.Rail,CornerRadius=new CornerRadius(26),BorderThickness=new Thickness(1),BorderBrush=Liquid.Edge,Child=tile.Btn};
        Canvas.SetLeft(plate,26);Canvas.SetTop(plate,60);preview.Children.Add(plate);
        tile.Btn.Margin=new Thickness(0);tile.Btn.HorizontalAlignment=HorizontalAlignment.Center;
        tip.ApplyTemplate();tip.Measure(new Size(250,80));tip.Arrange(new Rect(new Point(),tip.DesiredSize));tip.UpdateLayout();
        var label=new Border{Width=tip.ActualWidth,Height=tip.ActualHeight,Background=new VisualBrush(tip)};
        Canvas.SetLeft(label,Math.Round((214-tip.DesiredSize.Width)/2));Canvas.SetTop(label,17);preview.Children.Add(label);
        preview.Measure(new Size(214,153));preview.Arrange(new Rect(0,0,214,153));preview.UpdateLayout();
        var bmp=new RenderTargetBitmap(428,306,192,192,PixelFormats.Pbgra32);bmp.Render(preview);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Media-QA.png")))png.Save(f);
        int live=Windows().Count(w=>AppArtwork.IsPlayer(w.AppId));
        if(!ok)Environment.ExitCode=15;
        return "playerIcon="+ok+" playerWindows="+live;
    }
    void RunSmoke(){
        bool logic=!Desired(false,false,false,false,false,2000)&&Desired(false,false,true,false,false,2000)&&Desired(true,false,false,true,false,2000)&&Desired(true,false,false,false,false,600)&&!Desired(true,false,false,false,false,651)&&!Desired(true,true,true,true,true,0)&&Desired(false,false,false,false,true,2000);
        int stage=0; string states="";
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(265)};
        t.Tick+=(o,a)=>{stage++;if(stage==1){Motion(false);}if(stage==2){states+=" hidden="+(!IsVisible);Motion(true);}if(stage==3){states+=" revealed="+(IsVisible&&dockFrame.Opacity>.98&&Math.Abs(slide.Y)<.01&&Math.Abs(Top-homeTop)<.01)+CheckLayout();Motion(false);}if(stage==4){states+=" hiddenAgain="+(!IsVisible);t.Stop();File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"smoke-result.txt"),"window="+ActualWidth+"x"+ActualHeight+" icons="+tray.Children.Count+" vectorAssets="+loadedAssets+" nativeAssets="+nativeAssets+" macAssets="+macAssets+" defaultsValid="+pins.All(Valid)+" installedChoices="+AppsFolderChoices().Count+" pinLogic="+TestPins()+" "+TestDropRoute()+" "+TestSettingsGrouping()+" "+TestPlayerArtwork()+" prefs="+PreferenceTest()+" stateLogic="+logic+states+" handle="+hwnd);Close();}};t.Start();
    }
    void Add(string name,string label,string glyph,string baseColor,string target,string nativePath,string proc,bool dynamic=false,IntPtr handle=default(IntPtr),Pin pin=null){
        var b=new Button{Width=61,Height=72,Margin=new Thickness(2,0,2,0),Padding=new Thickness(0),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Cursor=Cursors.Hand,Focusable=true};
        b.SetValue(System.Windows.Automation.AutomationProperties.NameProperty,label);AttachTooltip(b,label);
        var template=new ControlTemplate(typeof(Button));var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);template.VisualTree=cp;b.Template=template;
        var grid=new Grid{Width=59,Height=59,RenderTransformOrigin=new Point(.5,.7)};
        var lens=new ScaleTransform(1,1);var offset=new TranslateTransform();b.RenderTransform=offset;
        var transform=new TransformGroup();transform.Children.Add(lens);var scale=new ScaleTransform(1,1);var move=new TranslateTransform(0,0);transform.Children.Add(scale);transform.Children.Add(move);grid.RenderTransform=transform;
        string appId=IsAppsId(target)?AppArtwork.Raw(target):AppArtwork.PlayerFromImage(nativePath);
        if(appId==null&&name=="custom"&&target!=null&&target.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))appId=AppArtwork.PlayerFromImage(ShortcutExe(target));
        string artwork=AppArtwork.Asset(appId);
        bool url=target!=null&&target.EndsWith(".url",StringComparison.OrdinalIgnoreCase);
        string asset=FindAsset(artwork??(name=="custom"&&url?"browser":name));
        bool mapped=artwork!=null&&asset!=null;
        BitmapSource native=!mapped&&!url&&(dynamic||name=="custom"||asset==null)?GetShellImage(nativePath):null;
        if(native!=null){asset=null;grid.Children.Add(Liquid.AppIcon(new Image{Source=native,Width=59,Height=59,Stretch=Stretch.Uniform},label,59,false));nativeAssets++;}
        if(asset!=null){try{bool mac=asset.IndexOf("icons-macos27",StringComparison.OrdinalIgnoreCase)>=0;BitmapSource source;if(!decodedTiles.TryGetValue(asset,out source)){
                var img=new BitmapImage();img.BeginInit();img.UriSource=new Uri(asset);img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=mac?128:120;img.EndInit();img.Freeze();source=img;
                if(mac&&img.PixelWidth==128&&img.PixelHeight==128){var crop=new CroppedBitmap(img,new Int32Rect(6,7,116,116));crop.Freeze();source=crop;}
                if(decodedTiles.Count>=48)decodedTiles.Remove(decodedTiles.Keys.First());decodedTiles[asset]=source;
            }if(mac)macAssets++;grid.Children.Add(Liquid.AppIcon(new Image{Source=source,Width=59,Height=59,Stretch=Stretch.Uniform},label,59,mac||name=="chat"||name=="trash"||name=="folderpin"));loadedAssets++;}catch{asset=null;}}
        if(asset==null && native==null){
            grid.Children.Add(new Border{CornerRadius=new CornerRadius(13),BorderBrush=ColorBrush("#99FFFFFF"),BorderThickness=new Thickness(1),Background=Gradient("#ECFFFFFF",baseColor),Opacity=.98});
            grid.Children.Add(new Border{CornerRadius=new CornerRadius(13),Background=ColorBrush(baseColor),Opacity=.6});
            grid.Children.Add(new TextBlock{Text=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=26,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center});
        }
        var itemPanel=new StackPanel{Orientation=Orientation.Vertical};itemPanel.Children.Add(grid);var dot=new Ellipse{Width=5,Height=5,Fill=Marker,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,3,0,0),Opacity=0};itemPanel.Children.Add(dot);b.Content=itemPanel;
        var ease=new QuadraticEase{EasingMode=EasingMode.EaseOut};
        Action<double,double> anim=(z,y)=>{if(reduceMotion||!SystemParameters.ClientAreaAnimation)return;var d=TimeSpan.FromMilliseconds(162);scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(z,d){EasingFunction=ease});scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(z,d){EasingFunction=ease});move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(y,d){EasingFunction=ease});};
        b.MouseEnter+=(s,e)=>{if(!LensEnabled)anim(1.09,-3);};b.MouseLeave+=(s,e)=>{if(!LensEnabled)anim(1,0);};b.GotKeyboardFocus+=(s,e)=>anim(1.09,-3);b.LostKeyboardFocus+=(s,e)=>anim(1,0);
        var di=new DockItem{Offset=offset,Magnifier=lens,Pin=pin,AppId=appId,Btn=b,Dot=dot,ProcessName=proc,Target=target,Dynamic=dynamic,Handle=handle};items.Add(di);b.Click+=(s,e)=>{anim(.95,1);if(!Activate(di)){
            Launch(target);
            if(!reduceMotion&&SystemParameters.ClientAreaAnimation){
                var bounce=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
                bounce.KeyFrames.Add(new EasingDoubleKeyFrame(-6,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(105)),new QuadraticEase{EasingMode=EasingMode.EaseOut}));
                bounce.KeyFrames.Add(new EasingDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(246)),new QuadraticEase{EasingMode=EasingMode.EaseInOut}));
                anim(1,0);move.BeginAnimation(TranslateTransform.YProperty,bounce);return;
            }
        }anim(1,0);}; if(dynamic)runtimeTray.Children.Add(b);else tray.Children.Add(b);WirePinMenu(b,pin,dynamic,target,label);if(pin!=null)WirePinDrag(b,pin);
    }
    BitmapSource GetShellImage(string path){
        if(String.IsNullOrEmpty(path)||(!IsAppsId(path)&&!File.Exists(path)))return null;BitmapSource src;
        if(images.TryGetValue(path,out src))return src;
        IShellItemImageFactory factory=null;IntPtr hb=IntPtr.Zero;
        try{Guid id=typeof(IShellItemImageFactory).GUID;if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref id,out factory)!=0)return null;if(factory.GetImage(new SIZE(256,256),5,out hb)!=0||hb==IntPtr.Zero)return null;
            src=Imaging.CreateBitmapSourceFromHBitmap(hb,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());src.Freeze();if(images.Count>=48)images.Remove(images.Keys.First());images[path]=src;return src;
        }catch{return null;}finally{if(hb!=IntPtr.Zero)DeleteObject(hb);if(factory!=null)Marshal.ReleaseComObject(factory);}
    }
    static string NativeSettingsPath {get{return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"ImmersiveControlPanel","SystemSettings.exe");}}
    static bool IsNativeSettings(string proc,string path,string cls){
        if(!String.Equals(proc,"SystemSettings",StringComparison.OrdinalIgnoreCase))return false;
        if(!String.IsNullOrEmpty(path))return String.Equals(path,NativeSettingsPath,StringComparison.OrdinalIgnoreCase);
        return new[]{"Windows.UI.Core.CoreWindow","ApplicationFrameWindow","WinUIDesktopWin32WindowClass"}.Contains(cls,StringComparer.Ordinal);
    }
    const string SettingsAumid="windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";
    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY{public Guid fmtid;public uint pid;}
    [StructLayout(LayoutKind.Explicit,Size=24)] struct PROPVARIANT{[FieldOffset(0)]public ushort vt;[FieldOffset(8)]public IntPtr pointer;}
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")] interface IPropertyStore{[PreserveSig]int GetCount(out uint count);[PreserveSig]int GetAt(uint i,out PROPERTYKEY key);[PreserveSig]int GetValue(ref PROPERTYKEY key,out PROPVARIANT value);}
    [DllImport("shell32.dll",PreserveSig=true)]static extern int SHGetPropertyStoreForWindow(IntPtr hwnd,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IPropertyStore store);
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref PROPVARIANT value);
    static string WindowAumid(IntPtr h){IPropertyStore p=null;PROPVARIANT v=new PROPVARIANT();try{var id=typeof(IPropertyStore).GUID;if(SHGetPropertyStoreForWindow(h,ref id,out p)!=0||p==null)return null;var k=new PROPERTYKEY{fmtid=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),pid=5};if(p.GetValue(ref k,out v)==0&&v.vt==31&&v.pointer!=IntPtr.Zero)return Marshal.PtrToStringUni(v.pointer);return null;}catch{return null;}finally{try{PropVariantClear(ref v);}catch{}if(p!=null)Marshal.ReleaseComObject(p);}}
    static bool ExactSettingsTitle(string title){return new[]{"Параметры","Настройки","Settings"}.Contains(title,StringComparer.OrdinalIgnoreCase);}
    static bool IsSettingsAumid(string value){return String.Equals(value,SettingsAumid,StringComparison.OrdinalIgnoreCase);}
    static bool ShadowCandidate(string title,string aumid,IEnumerable<string> childKinds){return ExactSettingsTitle(title)&&String.IsNullOrEmpty(aumid)&&!childKinds.Any();}
    static bool RectsOverlap(RECT a,RECT b){return Math.Min(a.Right,b.Right)>Math.Max(a.Left,b.Left)&&Math.Min(a.Bottom,b.Bottom)>Math.Max(a.Top,b.Top);}
    static bool CorrelateSettingsShadow(AppWindow wrapper,AppWindow native){if(wrapper.Title!=native.Title||native.Kind!="NativeSettings")return false;RECT a,b;if(!GetWindowRect(wrapper.Handle,out a)||!GetWindowRect(native.Handle,out b))return false;return IsIconic(wrapper.Handle)||(a.Left<=-30000&&a.Top<=-30000)||RectsOverlap(a,b);}
    static bool IsSettingsFrame(string proc,string cls,IEnumerable<string> childKinds){
        if(!String.Equals(proc,"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)||cls!="ApplicationFrameWindow")return false;
        var kinds=childKinds.ToArray();return kinds.Length>0&&kinds.Contains("NativeSettings")&&kinds.All(k=>k=="NativeSettings");
    }
    static string OwnSettingsKind(string proc,string title){
        if(!String.Equals(proc,"WinDis.ControlCenter",StringComparison.OrdinalIgnoreCase))return null;
        return title=="WinDis — Системные настройки"||title=="WinDis - Системные параметры"||title=="WinDis - System Settings"?"WinDisSettings":"WinDisControl";
    }
    string RecognizeSettingsWindow(IntPtr h,uint pid,string proc,string path,string cls,string title){
        if(IsNativeSettings(proc,path,cls))return "NativeSettings";
        if(String.Equals(proc,"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)&&cls=="ApplicationFrameWindow"){
            var childKinds=new List<string>();var seen=new HashSet<uint>();
            EnumChildWindows(h,(child,l)=>{uint cp;GetWindowThreadProcessId(child,out cp);if(cp==pid||cp==0||!seen.Add(cp))return true;
                var c=new StringBuilder(256);GetClassName(child,c,c.Capacity);
                string qpath=ExecutableFor(cp,new StringBuilder(512));
                childKinds.Add(qpath!=null&&IsNativeSettings(System.IO.Path.GetFileNameWithoutExtension(qpath),qpath,c.ToString())?"NativeSettings":"Other");
                return true;},IntPtr.Zero);
            if(IsSettingsFrame(proc,cls,childKinds))return "NativeSettingsFrame";string aumid=WindowAumid(h);if(IsSettingsAumid(aumid)&&childKinds.All(k=>k=="NativeSettings"))return "NativeSettingsFrame";if(ShadowCandidate(title,aumid,childKinds))return "SettingsShadowCandidate";
        }
        return OwnSettingsKind(proc,title);
    }
    static bool IsNativeKind(string kind){return kind=="NativeSettings"||kind=="NativeSettingsFrame"||kind=="NativeSettingsShadow";}
    static bool IsGear(DockItem d){return d.Target=="windis:settings"||(d.Pin!=null&&d.Pin.Name=="settings");}
    static bool IsControl(DockItem d){return d.Pin!=null&&d.Pin.Name=="control";}
    static bool BringWindow(AppWindow w){if(w==null||w.Handle==IntPtr.Zero||!IsWindow(w.Handle))return false;if(IsIconic(w.Handle))ShowWindowAsync(w.Handle,9);else ShowWindowAsync(w.Handle,5);SetForegroundWindow(w.Handle);return true;}
    bool ActivateNativeSettings(){return BringWindow(Windows().Where(w=>IsNativeKind(w.Kind)).OrderBy(w=>w.Kind=="NativeSettings"?0:w.Kind=="NativeSettingsFrame"?1:2).FirstOrDefault());}
    bool ActivateOwnSettings(){return BringWindow(Windows().FirstOrDefault(w=>w.Kind=="WinDisSettings"));}
    void OpenNativeSettings(){if(!ActivateNativeSettings())Launch("ms-settings:");}
    string TestSettingsGrouping(){
        bool direct=IsNativeSettings("SystemSettings",NativeSettingsPath,"ApplicationFrameWindow");
        bool rejectPath=!IsNativeSettings("SystemSettings",@"C:\Fake\SystemSettings.exe","ApplicationFrameWindow");
        bool frame=IsSettingsFrame("ApplicationFrameHost","ApplicationFrameWindow",new[]{"NativeSettings"});
        bool unrelated=!IsSettingsFrame("ApplicationFrameHost","ApplicationFrameWindow",new[]{"Other"})&&!IsSettingsFrame("ApplicationFrameHost","ApplicationFrameWindow",new[]{"NativeSettings","Other"})&&!IsSettingsFrame("ApplicationFrameHost","OtherWindow",new[]{"NativeSettings"});
        var gear=new DockItem{Target="windis:settings",ProcessName="WinDis.ControlCenter|SystemSettings"};
        var control=new DockItem{Pin=new Pin("control","Control","\uE9E9","#8596AA","control.exe",null,"WinDis.ControlCenter"),Target="control.exe",ProcessName="WinDis.ControlCenter"};
        bool separate=Match(gear,new AppWindow{Kind="NativeSettingsFrame",Proc="ApplicationFrameHost"})&&Match(gear,new AppWindow{Kind="WinDisSettings",Proc="WinDis.ControlCenter"})&&!Match(gear,new AppWindow{Kind="WinDisControl",Proc="WinDis.ControlCenter"})&&!Match(gear,new AppWindow{Proc="ApplicationFrameHost"})&&Match(control,new AppWindow{Kind="WinDisControl",Proc="WinDis.ControlCenter"})&&!Match(control,new AppWindow{Kind="WinDisSettings",Proc="WinDis.ControlCenter"});
        bool aumid=IsSettingsAumid(SettingsAumid)&&!IsSettingsAumid("Other.App!Main")&&ShadowCandidate("Параметры",null,new string[0])&&!ShadowCandidate("Settings","Other.App!Main",new string[0])&&!ShadowCandidate("Settings",null,new[]{"Other"}); bool own=OwnSettingsKind("WinDis.ControlCenter","WinDis - Системные параметры")=="WinDisSettings"&&OwnSettingsKind("WinDis.ControlCenter","WinDis - Пункт управления")=="WinDisControl";
        var actual=Windows();return "settingsDirect="+direct+" settingsRejectSpoofPath="+rejectPath+" settingsFrame="+frame+" unrelatedFrameRejected="+unrelated+" settingsGroups="+separate+" ownModes="+own+" settingsAumid="+aumid+" actualNative="+actual.Count(w=>w.Kind=="NativeSettings")+" actualFrame="+actual.Count(w=>w.Kind=="NativeSettingsFrame")+" actualShadow="+actual.Count(w=>w.Kind=="NativeSettingsShadow")+" actualOtherFrame="+actual.Count(w=>w.Proc=="ApplicationFrameHost"&&!IsNativeKind(w.Kind));
    }
    [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetApplicationUserModelId(IntPtr h,ref uint length,StringBuilder id);
    static string PackageId(string id){
        return !String.IsNullOrEmpty(id)&&id.IndexOf('!')>0&&IsAppsId(AppArtwork.Prefix+id)?id:null;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder name,ref int length);
    // Window grouping only needs an executable name, not a process module list.
    // Reuse it for sibling windows in a single pass so a recycled PID is never cached.
    static string ExecutableFor(uint pid,StringBuilder buffer){
        if(pid==0)return null;
        IntPtr process=OpenProcess(0x1000,false,pid);
        if(process==IntPtr.Zero)return null;
        try{
            buffer.Clear();
            int length=buffer.Capacity;
            if(QueryFullProcessImageName(process,0,buffer,ref length))return buffer.ToString();
            if(Marshal.GetLastWin32Error()==122){
                var longName=new StringBuilder(32768);length=longName.Capacity;
                if(QueryFullProcessImageName(process,0,longName,ref length))return longName.ToString();
            }
            return null;
        }finally{CloseHandle(process);}
    }
    static string ProcessAppId(uint pid){
        var h=OpenProcess(0x1000,false,pid);if(h==IntPtr.Zero)return null;
        try{
            uint len=384;var value=new StringBuilder((int)len);
            return GetApplicationUserModelId(h,ref len,value)==0?PackageId(value.ToString()):null;
        }catch(EntryPointNotFoundException){return null;}finally{CloseHandle(h);}
    }
    static string AppForWindow(IntPtr h,uint pid,string proc,string path,string cls,string title){
        if(proc.Equals("ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)&&cls=="ApplicationFrameWindow"){
            var id=PackageId(WindowAumid(h));
            if(id!=null)return id;
            var seen=new HashSet<uint>();
            EnumChildWindows(h,(child,l)=>{
                uint cp;GetWindowThreadProcessId(child,out cp);
                if(cp==0||cp==pid||!seen.Add(cp))return true;
                id=ProcessAppId(cp)??PackageId(WindowAumid(child));return id==null;
            },IntPtr.Zero);
            if(id==null&&(title=="Медиаплеер"||title=="Media Player")&&
               String.Equals(path,System.IO.Path.Combine(Environment.SystemDirectory,"ApplicationFrameHost.exe"),StringComparison.OrdinalIgnoreCase))return AppArtwork.Player;
            return id;
        }
        if(proc.Equals("Microsoft.Media.Player",StringComparison.OrdinalIgnoreCase)||proc.Equals("Music.UI",StringComparison.OrdinalIgnoreCase)||
           (path!=null&&path.IndexOf(@"\WindowsApps\",StringComparison.OrdinalIgnoreCase)>=0))
             return ProcessAppId(pid)??AppArtwork.PlayerFromImage(path);
        return null;
    }
    static string GroupFor(AppWindow w){
        if(IsNativeKind(w.Kind))return "NativeSettings";
        if(w.AppId!=null)return AppArtwork.Prefix+w.AppId;
        if(w.Proc=="ApplicationFrameHost")return "frame:"+w.Handle;
        return w.Kind??w.Proc;
    }
    List<AppWindow> Windows(){
        var paths=new Dictionary<uint,string>();
        var title=new StringBuilder(512);var cls=new StringBuilder(256);var buffer=new StringBuilder(512);
        var list=new List<AppWindow>();
        EnumWindows((h,l)=>{
            if(h==hwnd||!IsWindowVisible(h)||GetWindow(h,4)!=IntPtr.Zero)return true;
            title.Clear();if(GetWindowText(h,title,title.Capacity)==0)return true;
            cls.Clear();GetClassName(h,cls,cls.Capacity);string kindName=cls.ToString();
            if(kindName=="Shell_TrayWnd"||kindName=="Progman"||kindName=="WorkerW")return true;
            uint pid;GetWindowThreadProcessId(h,out pid);
            try{
                string path;
                if(!paths.TryGetValue(pid,out path)){path=ExecutableFor(pid,buffer);paths[pid]=path;}
                string n=System.IO.Path.GetFileNameWithoutExtension(path);
                if(String.IsNullOrEmpty(n)){
                    // Some protected processes may only expose a display name.
                    using(var p=Process.GetProcessById((int)pid))n=p.ProcessName;
                }
                if(String.Equals(n,"explorer",StringComparison.OrdinalIgnoreCase)&&kindName!="CabinetWClass"&&kindName!="ExploreWClass")return true;
                if(n.StartsWith("WinDis.Dock",StringComparison.OrdinalIgnoreCase)||n=="TextInputHost"||n=="SearchHost"||n=="StartMenuExperienceHost"||n=="NVIDIA Overlay")return true;
                string caption=title.ToString();
                string kind=RecognizeSettingsWindow(h,pid,n,path,kindName,caption);
                if(IsNativeKind(kind))path=NativeSettingsPath;
                string appId=kind==null?AppForWindow(h,pid,n,path,kindName,caption):null;
                list.Add(new AppWindow{Handle=h,Proc=n,Path=path,Title=caption,Kind=kind,AppId=appId});
            }catch{}
            return true;
        },IntPtr.Zero);
        foreach(var candidate in list.Where(x=>x.Kind=="SettingsShadowCandidate")){
            if(list.Any(n=>CorrelateSettingsShadow(candidate,n))){candidate.Kind="NativeSettingsShadow";candidate.Path=NativeSettingsPath;}
            else candidate.Kind=null;
        }
        return list;
    }
    bool Match(DockItem d,AppWindow w){if(IsGear(d))return IsNativeKind(w.Kind)||w.Kind=="WinDisSettings";if(IsControl(d))return w.Kind=="WinDisControl";if(d.Target=="windis:settings-native")return IsNativeKind(w.Kind);if(IsNativeKind(w.Kind))return false;if(d.Pin!=null&&d.Pin.Name=="finder"&&String.Equals(w.Proc,"WinDisFinder",StringComparison.OrdinalIgnoreCase))return true;
        if(d.AppId!=null&&w.AppId!=null)return String.Equals(d.AppId,w.AppId,StringComparison.OrdinalIgnoreCase);
        if(w.Proc=="ApplicationFrameHost")return d.Dynamic&&d.AppId==null&&w.AppId==null&&d.Handle==w.Handle;
        if(d.AppId!=null&&w.AppId==null&&AppArtwork.IsPlayer(d.AppId))return false;
        return !String.IsNullOrEmpty(d.ProcessName)&&d.ProcessName.Split('|').Any(n=>n.Equals(w.Proc,StringComparison.OrdinalIgnoreCase));}
    bool Activate(DockItem d){if(d.Target=="windis:start")return false;if(IsGear(d)){var current=Windows();return BringWindow(current.FirstOrDefault(w=>w.Kind=="WinDisSettings")??current.Where(w=>IsNativeKind(w.Kind)).OrderBy(w=>w.Kind=="NativeSettings"?0:w.Kind=="NativeSettingsFrame"?1:2).FirstOrDefault());}if(d.Target=="windis:settings-native")return ActivateNativeSettings();return BringWindow(Windows().FirstOrDefault(x=>Match(d,x)));}
    void RefreshRunning(){
        var ws=Windows();foreach(var d in items.Where(x=>!x.Dynamic))d.Dot.Opacity=ws.Any(w=>Match(d,w))?1:0;
        var extra=ws.Where(w=>(w.AppId!=null||!String.IsNullOrEmpty(w.Path))&&!items.Where(x=>!x.Dynamic).Any(d=>Match(d,w))).GroupBy(GroupFor,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).Take(3).ToList();
        bool changed=false;foreach(var d in items.Where(x=>x.Dynamic).ToArray()){if(!extra.Any(w=>Match(d,w))){runtimeTray.Children.Remove(d.Btn);items.Remove(d);changed=true;}else d.Dot.Opacity=1;}
        foreach(var w in extra){
            if(items.Any(d=>Match(d,w)))continue;
            if(IsNativeKind(w.Kind))Add("settings","Системные параметры Windows","\uE713","#8596AA","windis:settings-native",null,"SystemSettings",true,w.Handle);
            else AddWindow(w);
            items.Last().Dot.Opacity=1;changed=true;
        }
        if(changed)Place();
    }
    void AddWindow(AppWindow w){
        var target=w.AppId==null?w.Path:AppArtwork.Prefix+w.AppId;
        string name=AppArtwork.IsPlayer(w.AppId)?"Медиаплеер":w.Title;
        Add("applications",name,"\uECAA","#8596AA",target,target,w.Proc,true,w.Handle);
    }
    string FindAsset(string name) {
        string mac=name=="launchpad"?"applications":new[]{"finder","settings","control","terminal","music","calculator","photos"}.Contains(name)?name:null;
        if(mac!=null){var local=System.IO.Path.Combine(assets,"icons-macos27",mac+".png");if(File.Exists(local))return local;}
        string[] aliases=name=="finder"?new[]{"finder","explorer","folder"}:name=="trash"?new[]{"trash","recycle","recycle-bin"}:name=="launchpad"?new[]{"applications","launchpad"}:name=="chat"?new[]{"chatgpt","gpt","chat"}:name=="folderpin"?new[]{"folder"}:new[]{name};
        foreach(var folder in new[]{System.IO.Path.Combine(assets,"icons-v3"),System.IO.Path.Combine(assets,"icons-v2"),assets,System.IO.Path.Combine(assets,"png"),System.IO.Path.Combine(assets,"icons"),System.IO.Path.Combine(assets,"icons","png"),System.IO.Path.Combine(assets,"ico"),System.IO.Path.Combine(assets,"icons","ico")})foreach(var alias in aliases)foreach(var ext in new[]{".png",".ico"}){var p=System.IO.Path.Combine(folder,alias+ext);if(File.Exists(p))return p;}return null;
    }
    void OpenSettings(){if(ActivateOwnSettings())return;
        string path=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","ControlCenter","WinDis.ControlCenter.exe"));
        if(File.Exists(path)){try{Process.Start(new ProcessStartInfo(path,"--settings"){UseShellExecute=true});return;}catch(Exception ex){launchErrors.Add(ex.Message);}}
        Launch("ms-settings:");
    }
    void OpenLaunchpad(){try{string signal="Local\\WinDis.Launchpad."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value+".Open";using(var e=System.Threading.EventWaitHandle.OpenExisting(signal,System.Security.AccessControl.EventWaitHandleRights.Modify)){if(e.Set())return;}}catch{}
        string path=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Launchpad","WinDis.Launchpad.exe"));
        if(File.Exists(path)){Launch(path);return;}
        keybd_event(0x5B,0,0,UIntPtr.Zero);keybd_event(0x5B,0,2,UIntPtr.Zero);
    }
    void Launch(string target) {if(IsFolderTarget(target)){OpenFolder(target);return;}
        try{if(target=="windis:trash"){OpenTrash();return;}if(target=="windis:start"){OpenLaunchpad();return;}if(target=="windis:settings"){OpenSettings();return;}if(target=="windis:settings-native"){OpenNativeSettings();return;}var info=new ProcessStartInfo(target){UseShellExecute=true};if(target.StartsWith("shell:")){info.FileName="explorer.exe";info.Arguments=target;}Process.Start(info);}
        catch(Exception ex){if(target=="wt.exe"){try{Process.Start(new ProcessStartInfo("cmd.exe"){UseShellExecute=true});return;}catch{}}if(target=="ms-settings:quickactions"){Launch("ms-settings:");return;}launchErrors.Add(ex.Message);MessageBox.Show("Не удалось открыть: "+target+"\n"+ex.Message,"WinDis",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    [STAThread] public static void Main(string[] args){bool owns;using(var mutex=new System.Threading.Mutex(true,(args.Contains("--smoke")||args.Contains("--idle-test"))?"Local\\WinDisDockSmoke":"Local\\WinDisDock",out owns)){if(!owns)return;var app=new Application();app.ShutdownMode=ShutdownMode.OnMainWindowClose;app.Run(new DockWindow(args));}}
}
}
