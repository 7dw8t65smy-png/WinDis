using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WinDis.Launchpad {
 public sealed class Entry {public string Name; public string Path; public string CacheKey; public ImageSource Icon; }
 [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx,cy; public SIZE(int x,int y){cx=x;cy=y;} }
 [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")] interface IShellItemImageFactory {
   [PreserveSig] int GetImage(SIZE size,uint flags,out IntPtr bitmap);
 }
 public static class Catalogue {
   [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)] static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
   [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
   static readonly Dictionary<string,ImageSource> assetCache=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase); public static ImageSource Asset(string name) {ImageSource cached;lock(assetCache){if(assetCache.TryGetValue(name,out cached))return cached;}
     try {string p=null;string root=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..");
       if(name=="chatgpt")p=System.IO.Path.Combine(root,"Dock","chatgpt-local-white.png");
       if(name=="windis")p=System.IO.Path.Combine(root,"assets","brand","WinDis-256.png");
       if(!File.Exists(p)){p=null;foreach(string folder in new[]{"icons-macos27","icons-v3","icons-v2"}){foreach(string suffix in new[]{"@2x.png",".png"}){var candidate=System.IO.Path.Combine(root,"assets",folder,(folder=="icons-macos27"&&name=="launchpad"?"applications":name)+suffix);if(File.Exists(candidate)){p=candidate;break;}}if(p!=null)break;}}if(p==null)return null;
     BitmapImage b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.UriSource=new Uri(System.IO.Path.GetFullPath(p));b.DecodePixelWidth=192;b.EndInit();b.Freeze();lock(assetCache){assetCache[name]=b;}return b;} catch{return null;}
   }
   static readonly HashSet<string> originals=new HashSet<string>{"calculator","finder","settings","calendar","terminal","music","mail","photos","windis","chatgpt"};
   static string Artwork(Entry e){return AppArtwork.Asset(e.Path)??Known(e.Name);}
   public static bool IsOriginal(Entry e){return originals.Contains(Artwork(e));}
   public static string Known(string name) {
     string n=name.ToLowerInvariant();
     switch(n){case "windis":return "windis";case "terminal":case "терминал":case "windows terminal":return "terminal";
       case "настройки":case "параметры":case "settings":return "settings";case "calendar":case "календарь":return "calendar";
       case "photos":case "фотографии":return "photos";case "mail":case "почта":return "mail";}
     if(n=="калькулятор"||n=="calculator")return "calculator";if(n=="проводник"||n=="file explorer")return "finder";return null;
   }
   public static bool IsExecutablePath(string p){try{return System.IO.Path.IsPathRooted(p)&&File.Exists(p)&&new[]{".exe",".lnk",".appref-ms"}.Contains(System.IO.Path.GetExtension(p).ToLowerInvariant());}catch{return false;}}
   public static string ShellName(string p){if(IsExecutablePath(p))return p;return "shell:AppsFolder\\"+p;}
   static ImageSource ShellIcon(string p) {
     IShellItemImageFactory item=null;IntPtr bmp=IntPtr.Zero;
     try {Guid iid=typeof(IShellItemImageFactory).GUID;if(SHCreateItemFromParsingName(ShellName(p),IntPtr.Zero,ref iid,out item)<0||item==null)return null;
       // Icon-only, permit larger sources instead of scaling a 16px thumbnail.
       if(item.GetImage(new SIZE(128,128),0x4|0x1,out bmp)!=0||bmp==IntPtr.Zero)return null;
       var img=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());img.Freeze();return img;
     } catch{return null;} finally {if(bmp!=IntPtr.Zero)DeleteObject(bmp);if(item!=null)Marshal.ReleaseComObject(item);}
   }
   public static void UpgradeKnown(Entry e){string known=Artwork(e);if(known!=null){var v=Asset(known);if(v!=null)e.Icon=v;}} public static ImageSource IconFor(Entry e){string known=Artwork(e);ImageSource icon=known==null?null:Asset(known);return icon??ShellIcon(e.Path);}
   public static List<Entry> Get() {
     var result=new List<Entry>();object o=null;
     try {o=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));dynamic app=o;dynamic folder=app.NameSpace("shell:AppsFolder"); dynamic items=folder.Items();
       int count=items.Count;for(int i=0;i<count;i++){try{dynamic x=items.Item(i);string n=x.Name,p=x.Path;
       if(!String.IsNullOrWhiteSpace(n)&&!String.IsNullOrWhiteSpace(p)&&p.IndexOfAny(new[]{'\r','\n','"'})<0) result.Add(new Entry{Name=n,Path=p});Marshal.ReleaseComObject((object)x);}catch{}}
       Marshal.ReleaseComObject((object)items);Marshal.ReleaseComObject((object)folder);
     } finally{if(o!=null)Marshal.ReleaseComObject(o);}
     // Deduplicate only identical launch targets; distinct apps with similar names stay distinct.
     return result.GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
   }
   public static bool Launch(Entry e) {
     try{
       if(String.IsNullOrWhiteSpace(e.Path)||e.Path.IndexOfAny(new[]{'\r','\n','"'})>=0)return false; if(!Get().Any(a=>StringComparer.OrdinalIgnoreCase.Equals(a.Path,e.Path)))return false;
       if(IsExecutablePath(e.Path)){Process.Start(new ProcessStartInfo(e.Path){UseShellExecute=true});return true;}
       if(System.IO.Path.IsPathRooted(e.Path))return false;
       // Resolve non-file AppUserModelID through the installed-app shell namespace.
       Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\""+ShellName(e.Path)+"\""){UseShellExecute=false});return true;
     }catch{return false;}
   }
 }
 public static class DiskCatalog {
   static readonly string Root=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CatalogCache-v3");
   static readonly string Manifest=System.IO.Path.Combine(Root,"catalog.tsv");
   static string Stamp(){var file=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-v2","manifest.json");return "WinDis-Launchpad-Cache-v3|"+(File.Exists(file)?File.GetLastWriteTimeUtc(file).Ticks.ToString():"none");}
   static string B64(string s){return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s??""));}
   static string Decode(string s){return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(s));}
   static string Key(Entry e){using(var sha=System.Security.Cryptography.SHA256.Create()){string version="";try{if(File.Exists(e.Path))version=File.GetLastWriteTimeUtc(e.Path).Ticks.ToString();}catch{}return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(e.Name+"\0"+e.Path+"\0"+version+"\0"+Stamp()))).Replace("-","").ToLowerInvariant();}}
   static ImageSource LoadPng(string file){try{if(!File.Exists(file))return null;var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.UriSource=new Uri(System.IO.Path.GetFullPath(file));image.EndInit();image.Freeze();return image;}catch{return null;}}
   public static List<Entry> Read(){
     try {
       string[] lines=File.ReadAllLines(Manifest);if(lines.Length==0||lines[0]!=Stamp())return new List<Entry>();
       var list=new List<Entry>();foreach(string row in lines.Skip(1)){string[] parts=row.Split('\t');if(parts.Length!=3)continue;
         var e=new Entry{Name=Decode(parts[0]),Path=Decode(parts[1]),CacheKey=parts[2]};if(parts[2].Length==64 && parts[2].All(Uri.IsHexDigit))e.Icon=LoadPng(System.IO.Path.Combine(Root,parts[2]+".png"));
         Catalogue.UpgradeKnown(e);if(!System.IO.Path.IsPathRooted(e.Path)||File.Exists(e.Path))list.Add(e);
       }return list;
     }catch{return new List<Entry>();}
   }
   static void AtomicWrite(string file,Action<string> action){string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";try{action(temp);if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}finally{if(File.Exists(temp))File.Delete(temp);}}
   public static List<Entry> Refresh(List<Entry> current,Action<List<Entry>> preview){
     var actual=Catalogue.Get(); if(actual.Count==0)return current;
     if(current.Count==0 && preview!=null){var pins=actual.Where(e=>Catalogue.IsOriginal(e)||Catalogue.Known(e.Name)!=null).ToList();foreach(var e in pins)e.Icon=Catalogue.IconFor(e);preview(pins.Where(e=>e.Icon!=null).ToList());}
     bool acquired=false;using(var mx=new Mutex(false,"Local\\WinDis.Launchpad.Cache.v3")){
       try{try{acquired=mx.WaitOne(12000);}catch(AbandonedMutexException){acquired=true;}if(!acquired)return current;
         Directory.CreateDirectory(Root);List<string> lines=new List<string>{Stamp()};
         var previous=current.Where(x=>x!=null).GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);foreach(var e in actual){string key=Key(e);e.CacheKey=key;Entry prior;if(previous.TryGetValue(e.Path,out prior)&&prior.CacheKey==key&&prior.Icon!=null)e.Icon=prior.Icon;string dest=System.IO.Path.Combine(Root,key+".png");e.Icon=e.Icon??LoadPng(dest);
           if(e.Icon==null)e.Icon=Catalogue.IconFor(e);
           if(e.Icon is BitmapSource){if(!File.Exists(dest)){BitmapSource b=(BitmapSource)e.Icon;AtomicWrite(dest,tmp=>{var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using(var fs=File.Open(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))enc.Save(fs);});}}
           Catalogue.UpgradeKnown(e);if(e.Icon==null)e.CacheKey="-";lines.Add(B64(e.Name)+"\t"+B64(e.Path)+"\t"+e.CacheKey);
         }
         if(!Same(current,actual))AtomicWrite(Manifest,tmp=>File.WriteAllLines(tmp,lines));
         return actual;
       }finally{if(acquired)mx.ReleaseMutex();}
     }
   }
   public static bool Same(List<Entry> a,List<Entry> b){return a.Count==b.Count&&a.Zip(b,(x,y)=>x.Name==y.Name&&StringComparer.OrdinalIgnoreCase.Equals(x.Path,y.Path)&&(x.Icon==null)==(y.Icon==null)&&x.CacheKey==y.CacheKey).All(v=>v);}
 }
 public sealed class MainWindow:Window {
   TextBox search; TextBlock count, hint; WrapPanel grid; ScrollViewer sc; List<Entry> entries=new List<Entry>(); Dictionary<Entry,Image> visible=new Dictionary<Entry,Image>();bool closed=false,closing=false; Entry selected; bool resident,residentShown,leftWasDown,suppressOutside; DateTime lastOutside=DateTime.MinValue,shownAt; DispatcherTimer outsideTimer; public Action Ready; public Action<long,long> Timing; bool pendingSearchFocus; public bool FocusAtFirstRender,ForegroundAtFirstRender; [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd); public static IntPtr CurrentForeground(){return GetForegroundWindow();} public long CacheReadMs,GridBuildMs; [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key); [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT r); [StructLayout(LayoutKind.Sequential)] struct POINT{public int X,Y;} [StructLayout(LayoutKind.Sequential)] struct RECT{public int L,T,R,B;} Border frame; ScaleTransform scale; string category="Все"; bool animated; readonly Dictionary<string,Button> categories=new Dictionary<string,Button>();
   static SolidColorBrush B(string s){return (SolidColorBrush)new BrushConverter().ConvertFromString(s);}
   readonly Brush primary=B("#FBFCFF"),mute=B("#ABB1BF"), accent=B("#80CEFF");
   public MainWindow(bool test,bool keepResident=false,bool isolatedMotion=false) { resident=keepResident;suppressOutside=isolatedMotion;
     Title="WinDis Launchpad"; WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize; AllowsTransparency=true; Background=Brushes.Transparent; WindowStartupLocation=WindowStartupLocation.Manual; ShowInTaskbar=false;Topmost=!test;
     Width=Math.Min(1180,SystemParameters.WorkArea.Width*.57);Height=Math.Min(720,SystemParameters.WorkArea.Height*.80);MinWidth=Math.Min(480,Width);MinHeight=Math.Min(380,Height);FontFamily=new FontFamily("Segoe UI");UseLayoutRounding=true;SnapsToDevicePixels=true;
     Icon=Catalogue.Asset("launchpad");
     Grid panel=new Grid{Margin=new Thickness(19,3,19,12)};
     panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});panel.RowDefinitions.Add(new RowDefinition{Height=new GridLength(54)});panel.RowDefinitions.Add(new RowDefinition{Height=new GridLength(46)});panel.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
     frame=new Border{CornerRadius=new CornerRadius(28),BorderBrush=Liquid.Edge,BorderThickness=new Thickness(1),Background=Liquid.Lens,Child=panel,RenderTransformOrigin=new Point(.5,.5)};scale=new ScaleTransform(1,1);frame.RenderTransform=scale;animated=!test&&SystemParameters.ClientAreaAnimation; ApplyPrimaryPlacement();
     Border searchFrame=new Border{BorderThickness=new Thickness(0,0,0,1),BorderBrush=B("#37DAEBFF")};
     DockPanel sf=new DockPanel{LastChildFill=true};var glass=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 5 22 L 16 3 M 10 3 L 12 6 M 15 11 L 21 22 M 2 17 L 14 17 M 19 17 L 23 17"),Stroke=accent,StrokeThickness=2.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=26,Height=26,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0)};DockPanel.SetDock(glass,Dock.Left);sf.Children.Add(glass);
     var more=MakeButton(new Border{CornerRadius=new CornerRadius(12),Width=22,Height=22,BorderBrush=accent,BorderThickness=new Thickness(1.8),Child=new TextBlock{Text="•••",FontSize=9,Foreground=accent,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}},new Thickness(),34,34);
     more.ToolTip="Действия";DockPanel.SetDock(more,Dock.Right);sf.Children.Add(more);
     var actions=new ContextMenu{Background=Liquid.Panel,Foreground=primary,BorderBrush=Liquid.Edge,Padding=new Thickness(6)};
     var all=new MenuItem{Header="Все приложения"};all.Click+=delegate{category="Все";search.Clear();StyleCategories();DrawGrid();search.Focus();};actions.Items.Add(all);
     var quit=new MenuItem{Header="Закрыть     Esc"};quit.Click+=delegate{RequestClose();};actions.Items.Add(quit);
     more.Click+=delegate{actions.PlacementTarget=more;actions.IsOpen=true;};
     Grid searchBox=new Grid();hint=new TextBlock{Text="Приложения",Foreground=B("#B6DAE8FF"),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false,FontSize=24};searchBox.Children.Add(hint);
     search=new TextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=primary,FontSize=24,VerticalContentAlignment=VerticalAlignment.Center,CaretBrush=accent,Padding=new Thickness(0)};search.TextChanged+=delegate{hint.Visibility=String.IsNullOrEmpty(search.Text)?Visibility.Visible:Visibility.Collapsed;if(search.Text.Length!=0&&category!="Все"){category="Все";StyleCategories();}DrawGrid();};searchBox.Children.Add(search);sf.Children.Add(searchBox);searchFrame.Child=sf;Grid.SetRow(searchFrame,1);panel.Children.Add(searchFrame);
     var tabs=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
     foreach(var label in new[]{"Все","Разработка","Работа","Система","Общение","Игры","Творчество"}){
       string captured=label;var tab=MakeButton(new TextBlock{Text=label,FontSize=14,FontWeight=FontWeights.Medium,Margin=new Thickness(10,0,10,0)},new Thickness(0),double.NaN,27);tab.Margin=new Thickness(0,0,7,0);
       tab.Click+=delegate{search.Clear();category=captured;StyleCategories();DrawGrid();search.Focus();};categories.Add(label,tab);tabs.Children.Add(tab);}
     var tabScroller=new ScrollViewer{Content=tabs,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
     tabScroller.PreviewMouseWheel+=(o,e)=>{tabScroller.ScrollToHorizontalOffset(tabScroller.HorizontalOffset-e.Delta);e.Handled=true;};
     var strip=new Border{Child=tabScroller,BorderThickness=new Thickness(0,0,0,1),BorderBrush=B("#37DAEBFF")};Grid.SetRow(strip,2);panel.Children.Add(strip);StyleCategories();
     grid=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(4)};sc=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,Content=grid};sc.Resources.Add(typeof(ScrollBar),ScrollbarStyle());Grid.SetRow(sc,3);panel.Children.Add(sc);
     count=new TextBlock{Text="Загрузка приложений…",Foreground=mute,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,0)};Grid.SetRow(count,4);panel.Children.Add(count);
     Content=frame; if(resident){ShowActivated=false;Opacity=0;} if(animated){frame.Opacity=0;scale.ScaleX=.965;scale.ScaleY=.965;}
     if(!test){var clock=Stopwatch.StartNew();entries=DiskCatalog.Read();if(resident&&entries.Count==0)entries=DiskCatalog.Refresh(entries,null);CacheReadMs=clock.ElapsedMilliseconds;DrawGrid();GridBuildMs=clock.ElapsedMilliseconds-CacheReadMs;}
     PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){RequestClose();e.Handled=true;}else if(e.Key==Key.Enter && search.IsFocused && selected!=null){Open(selected);e.Handled=true;}else if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){search.Focus();e.Handled=true;}};
     // Close once focus moves to another app, but not during synthetic tests.
     if(!test&&!suppressOutside)Deactivated+=delegate{if(IsLoaded&&(!resident||residentShown&&(DateTime.UtcNow-shownAt).TotalMilliseconds>120))RequestClose(true);};
     Activated+=delegate{if(residentShown&&pendingSearchFocus)EnsureSearchFocus();};Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=PrimaryDisplayChanged;Closed+=delegate{closed=true;Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=PrimaryDisplayChanged;};Loaded+=delegate{if(resident){Dispatcher.BeginInvoke(new Action(delegate{Hide();Opacity=1; if(!test)LoadAsync();if(Ready!=null)Ready();}),DispatcherPriority.ApplicationIdle);}else{search.Focus();if(animated)AnimateOpen();if(!test)LoadAsync();}};
   }
   void FinishClose(){
     if(!resident){Close();return;}
     if(outsideTimer!=null){outsideTimer.Stop();outsideTimer=null;}Hide();residentShown=false;closing=false;pendingSearchFocus=false;
     frame.BeginAnimation(UIElement.OpacityProperty,null);scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);frame.Opacity=1;scale.ScaleX=1;scale.ScaleY=1;
     if(!String.IsNullOrEmpty(search.Text))search.Text="";
   }
   void StartOutsideWatcher(){if(suppressOutside)return;
     if(outsideTimer!=null)outsideTimer.Stop();leftWasDown=(GetAsyncKeyState(1)&0x8000)!=0;
     outsideTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
     outsideTimer.Tick+=delegate{if(!residentShown||closing)return;bool down=(GetAsyncKeyState(1)&0x8000)!=0;if(down&&!leftWasDown){POINT p;if(GetCursorPos(out p)){var pos=frame.PointFromScreen(new Point(p.X,p.Y));if(pos.X<0||pos.X>=frame.ActualWidth||pos.Y<0||pos.Y>=frame.ActualHeight)RequestClose(true);}}leftWasDown=down;};outsideTimer.Start();
   }
   [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p,uint flags);
   [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
   [DllImport("user32.dll",CharSet=CharSet.Auto)]static extern bool GetMonitorInfo(IntPtr h,ref MONITORINFO m);
   [StructLayout(LayoutKind.Sequential)]struct MONITORINFO{public int Size;public RECT Monitor,Work;public uint Flags;}
   static Rect PanelBounds(Rect primary){double width=Math.Min(1160,Math.Max(Math.Min(735,primary.Width*.81),primary.Width*.56)),height=Math.Min(645,Math.Max(Math.Min(490,primary.Height*.78),primary.Height*.605));return new Rect(primary.Left+(primary.Width-width)/2,primary.Top+(primary.Height-height)/2,width,height);}
   void ApplyPrimaryPlacement(){
     var panel=PanelBounds(SystemParameters.WorkArea);double mx=animated?Math.Ceiling(panel.Width*.08):0,my=animated?Math.Ceiling(panel.Height*.08):0;bool changed=Math.Abs(Width-panel.Width-2*mx)>1||Math.Abs(Height-panel.Height-2*my)>1;
     frame.Margin=new Thickness(mx,my,mx,my);MinWidth=Math.Min(480,panel.Width);MinHeight=Math.Min(380,panel.Height);Width=panel.Width+2*mx;Height=panel.Height+2*my;Left=panel.Left-mx;Top=panel.Top-my;
     if(changed&&grid!=null)DrawGrid();
   }
   void PrimaryDisplayChanged(object sender,EventArgs e){Dispatcher.BeginInvoke(new Action(delegate{if(!closed)ApplyPrimaryPlacement();}),DispatcherPriority.Normal);}
   bool NativePrimaryPlacement(){
     var primary=MonitorFromPoint(new POINT{X=0,Y=0},1);var m=new MONITORINFO{Size=Marshal.SizeOf(typeof(MONITORINFO))};RECT r;var h=new WindowInteropHelper(this).Handle;
     return primary!=IntPtr.Zero&&GetMonitorInfo(primary,ref m)&&(m.Flags&1)!=0&&GetWindowRect(h,out r)&&MonitorFromWindow(h,2)==primary&&r.L>=m.Monitor.L&&r.R<=m.Monitor.R&&r.T>=m.Monitor.T&&r.B<=m.Monitor.B;
   }
   static bool PrimaryMathFixture(){var work=new Rect(0,31,1920,1049);var panel=PanelBounds(work);var changed=PanelBounds(new Rect(0,0,2560,1440));return Math.Abs(panel.X+panel.Width/2-960)<.01&&Math.Abs(panel.Y+panel.Height/2-555.5)<.01&&panel.Left>0&&panel.Right<1920&&Math.Abs(changed.X+changed.Width/2-1280)<.01;}
   void EnsureSearchFocus(){
     if(!residentShown||closing||!pendingSearchFocus)return;
     var hwnd=new WindowInteropHelper(this).Handle;
     if(!IsActive&&GetForegroundWindow()!=hwnd)return;
     FocusManager.SetFocusedElement(this,search);search.Focus();Keyboard.Focus(search);
     if(search.IsKeyboardFocusWithin){pendingSearchFocus=false;search.CaretIndex=search.Text.Length;}
   }
   public string FocusFixture(){
     bool foreground=GetForegroundWindow()==new WindowInteropHelper(this).Handle;
     bool focused=Keyboard.FocusedElement==search&&search.IsKeyboardFocusWithin;
     string previous=search.Text;search.Text="Chrome";bool matched=selected!=null&&selected.Name=="Google Chrome"&&grid.Children.Count==1;search.Text=previous;
     bool stable=search.IsKeyboardFocusWithin;
     return " primaryPlacement="+NativePrimaryPlacement()+" primaryMath="+PrimaryMathFixture()+" foregroundFirst="+ForegroundAtFirstRender+" searchFocusFirst="+FocusAtFirstRender+" foregroundSettled="+foreground+" searchFocusSettled="+focused+" programmaticSearch="+matched+" focusAfterSearch="+stable;
   }
   public void Request(bool toggle,long requested){
     if(closed)return;
     if(residentShown){if(toggle)RequestClose();return;}
     if(closing||(!toggle&&(DateTime.UtcNow-lastOutside).TotalMilliseconds<350))return;
     ApplyPrimaryPlacement();residentShown=true;shownAt=DateTime.UtcNow;ShowActivated=true;pendingSearchFocus=true;FocusAtFirstRender=false;ForegroundAtFirstRender=false;
     if(animated){frame.Opacity=0;scale.ScaleX=.965;scale.ScaleY=.965;}else{frame.Opacity=1;scale.ScaleX=1;scale.ScaleY=1;}
     Show();if(!Activate())SetForegroundWindow(new WindowInteropHelper(this).Handle);EnsureSearchFocus();Dispatcher.BeginInvoke(new Action(EnsureSearchFocus),DispatcherPriority.Input);StartOutsideWatcher();
     long first=-1;EventHandler render=null;
     render=delegate{if(frame.Opacity>.03&&IsVisible){EnsureSearchFocus();first=(Stopwatch.GetTimestamp()-requested)*1000/Stopwatch.Frequency;ForegroundAtFirstRender=GetForegroundWindow()==new WindowInteropHelper(this).Handle;FocusAtFirstRender=Keyboard.FocusedElement==search&&search.IsKeyboardFocusWithin;CompositionTarget.Rendering-=render;}};
     CompositionTarget.Rendering+=render;
     if(animated)AnimateOpen();
     var done=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(animated?230:30)};
     done.Tick+=delegate{done.Stop();CompositionTarget.Rendering-=render;if(Timing!=null)Timing(first,(Stopwatch.GetTimestamp()-requested)*1000/Stopwatch.Frequency);};done.Start();
   }
   public bool ResidentVisible {get{return residentShown&&!closing;}}
   void StyleCategories(){foreach(var kv in categories)kv.Value.Background=kv.Key==category?B("#605AA3FD"):B("#236E98EE");}
   void AnimateOpen(){
     var ease=new CubicEase{EasingMode=EasingMode.EaseOut};var duration=TimeSpan.FromMilliseconds(243);
     frame.Opacity=1;scale.ScaleX=1;scale.ScaleY=1;
     frame.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(184)){EasingFunction=ease});
     foreach(var prop in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty})scale.BeginAnimation(prop,new DoubleAnimation(1.155,1,duration){EasingFunction=ease});
     sc.Opacity=0;     sc.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(214)){BeginTime=TimeSpan.FromMilliseconds(72),EasingFunction=ease});
     foreach(var button in categories.Values){button.Opacity=0;button.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(170)){BeginTime=TimeSpan.FromMilliseconds(34),EasingFunction=ease});}
   }
   void RequestClose(bool outside=false){if(closing||resident&&!residentShown)return; if(outside)lastOutside=DateTime.UtcNow;closing=true;if(!animated){FinishClose();return;}var duration=TimeSpan.FromMilliseconds(130);var ease=new QuadraticEase{EasingMode=EasingMode.EaseIn};var anim=new DoubleAnimation(frame.Opacity,0,duration){EasingFunction=ease};anim.Completed+=delegate{FinishClose();};frame.BeginAnimation(UIElement.OpacityProperty,anim);scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(scale.ScaleX,.98,duration){EasingFunction=ease});scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(scale.ScaleY,.98,duration){EasingFunction=ease});}
   static string Group(Entry e){string n=e.Name.ToLowerInvariant();
     if(new[]{"visual studio","github","android studio","codex","unity","docker","jetbrains","python"}.Any(n.Contains))return "Разработка";
     if(new[]{"chatgpt","telegram","discord","whatsapp","outlook","zoom","slack","teams","почта"}.Any(n.Contains))return "Общение";
     if(new[]{"blender","photoshop","illustrator","paint","фотограф","плеер","resolve","premiere","obs studio","figma"}.Any(n.Contains))return "Творчество";
     string[] game={"steam","epic games","rockstar","faceit","beamng","bodycam","counter-strike","wallpaper engine","game bar","xbox","gaming","minecraft","launcher","игр"};
     string[] sys={"windows","microsoft.windows","settings","control panel","file explorer","terminal","powershell","command prompt","calculator","notepad","snipping","defender","security","параметр","проводник","калькулятор","блокнот","безопасность","ножницы","диспетчер","часы","систем"};
     if(game.Any(x=>n.IndexOf(x,StringComparison.Ordinal)>=0)&&!n.Contains("blender-launcher")&&!n.Contains("launcherpatcher"))return "Игры";
     if(sys.Any(x=>n.IndexOf(x,StringComparison.Ordinal)>=0)&&!n.Contains("windowsapps\\openai"))return "Система";
     return "Работа";
   }
   Style ScrollbarStyle(){ Style style=new Style(typeof(ScrollBar));style.Setters.Add(new Setter(Control.WidthProperty,8.0));style.Setters.Add(new Setter(Control.OpacityProperty,0.38));return style;}
   Button MakeButton(object content,Thickness pad,double width,double height) {
     var b=new Button{Content=content,Padding=pad,Width=width,Height=height,Foreground=primary,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Cursor=Cursors.Hand};
     var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(13));border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);
     var template=new ControlTemplate(typeof(Button)){VisualTree=border};var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Control.BackgroundProperty,B("#30C8E1FF")));template.Triggers.Add(hover);var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};focus.Setters.Add(new Setter(Control.BackgroundProperty,B("#3C95C8FF")));template.Triggers.Add(focus); b.Template=template;
     Liquid.Hover(b,height>60?1.045:1.02);return b;
   }
   void LoadAsync(){
     var thread=new Thread(delegate(){try{
       List<Entry> before=entries;
       var actual=DiskCatalog.Refresh(before,delegate(List<Entry> pins){Dispatcher.BeginInvoke(new Action(delegate{if(!closed&&entries.Count==0&&pins.Count>0){entries=pins;DrawGrid();}}));});
       Dispatcher.BeginInvoke(new Action(delegate{if(closed)return;if(!DiskCatalog.Same(entries,actual)){entries=actual;DrawGrid();}}),DispatcherPriority.Background);
     }catch(Exception){Dispatcher.BeginInvoke(new Action(delegate{if(!closed&&entries.Count==0)count.Text="Не удалось загрузить список приложений.";}));}});
     thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
   }
   static int Priority(Entry e){string n=e.Name.ToLowerInvariant();string[] pin={"windis","калькулятор","терминал","медиаплеер","параметры","фотографии","блокнот","edge","chrome"};for(int i=0;i<pin.Length;i++)if(n.Contains(pin[i]))return i;return 100;}
   static bool DefaultVisible(Entry e){string n=e.Name.ToLowerInvariant();string[] hide={"documentation","readme","sample","developer command","developer powershell","application verifier","tools for","debuggable","support","uninstall","sdk","office language","spreadsheet compare","database compare"};return !hide.Any(z=>n.Contains(z));}
   static readonly ImageSource fallback=Catalogue.Asset("applications");
   void DrawGrid(){
     visible.Clear();grid.Children.Clear();string q=search.Text.Trim();var filtered=entries.Where(a=>q.Length==0?DefaultVisible(a)&&a.Icon!=null&&(category=="Все"||Group(a)==category):a.Icon!=null&&a.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).OrderBy(a=>q.Length==0?Priority(a):0).ThenBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToList();selected=filtered.FirstOrDefault();
     foreach(Entry entry in filtered){
       StackPanel tile=new StackPanel{Width=Math.Max(78,Math.Floor((Width-64)/7)-17),HorizontalAlignment=HorizontalAlignment.Center};
       if(entry.Icon!=null){var icon=new Image{Source=entry.Icon,Width=64,Height=64,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0)};RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);var plate=Liquid.AppIcon(icon,entry.Name,64,Catalogue.IsOriginal(entry));plate.Margin=new Thickness(0,3,0,7);tile.Children.Add(plate);visible.Add(entry,icon);}else{var mono=new Border{Width=64,Height=64,CornerRadius=new CornerRadius(14),Background=B("#44768EAA"),Margin=new Thickness(0,3,0,7),HorizontalAlignment=HorizontalAlignment.Center,Child=new TextBlock{Text=entry.Name.Substring(0,Math.Min(2,entry.Name.Length)).ToUpperInvariant(),Foreground=primary,FontSize=26,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};tile.Children.Add(mono);}
       tile.Children.Add(new TextBlock{Text=entry.Name,Foreground=primary,FontSize=13.5,FontWeight=FontWeights.Medium,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,MaxHeight=21,Margin=new Thickness(3,0,3,0)});
       var button=MakeButton(tile,new Thickness(0),Math.Max(84,Math.Floor((Width-frame.Margin.Left*2-58)/7)-6),101);button.Margin=new Thickness(3,3,3,3);button.ToolTip=entry.Name;Entry captured=entry;button.Click+=delegate{Open(captured);};grid.Children.Add(button);
     }
     count.Text=entries.Count==0?"Подготовка списка приложений…":filtered.Count==0?"Ничего не найдено":"";count.Visibility=count.Text==""?Visibility.Collapsed:Visibility.Visible;sc.ScrollToTop();
   }
   void Open(Entry e){if(Catalogue.Launch(e))RequestClose();else {count.Visibility=Visibility.Visible;count.Text="Не удалось запустить "+e.Name;}}
   public void TestMotion(Action<bool> result){
     animated=true;frame.Opacity=0;scale.ScaleX=.965;scale.ScaleY=.965;var watch=Stopwatch.StartNew();AnimateOpen();
     var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(285)};
     t.Tick+=delegate{t.Stop();long openMs=watch.ElapsedMilliseconds;bool shown=frame.Opacity>.99&&Math.Abs(scale.ScaleX-1)<.01&&Math.Abs(scale.ScaleY-1)<.01;
       watch.Restart();Closed+=delegate{long closeMs=watch.ElapsedMilliseconds;File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Motion-QA.txt"),"open settled="+shown+" after "+openMs+"ms; close event after "+closeMs+"ms; OS client animation preference="+SystemParameters.ClientAreaAnimation);result(shown&&closeMs>=100&&closeMs<1000);};RequestClose();};t.Start();
   }
   public bool TestUI(List<Entry> synthetic,string output) {
     var media=synthetic.FirstOrDefault(e=>AppArtwork.IsPlayer(e.Path));if(media!=null&&(!Catalogue.IsOriginal(media)||!Object.ReferenceEquals(media.Icon,Catalogue.Asset("music"))))return false;
     entries=synthetic;DrawGrid();if(grid.Children.Count!=synthetic.Count(v=>DefaultVisible(v)&&v.Icon!=null))return false;category="Игры";StyleCategories();DrawGrid();if(grid.Children.Count!=synthetic.Count(v=>DefaultVisible(v)&&v.Icon!=null&&Group(v)=="Игры"))return false;search.Text="Chrome";if(grid.Children.Count!=1 || selected.Name!="Google Chrome")return false;category="Все";StyleCategories();search.Text="";UpdateLayout();
     RenderTargetBitmap bm=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bm.Render(this);PngBitmapEncoder enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bm));using(var fs=File.Create(output))enc.Save(fs);return grid.Children.Count==synthetic.Count(v=>DefaultVisible(v)&&v.Icon!=null);
   }
 }
 public sealed class ResidentChannel:IDisposable {
   readonly EventWaitHandle open,toggle,stop; readonly Thread worker; readonly MainWindow window;
   static string Prefix {get{return "Local\\WinDis.Launchpad."+WindowsIdentity.GetCurrent().User.Value+".";}}
   public static string Name(string kind,string suffix=""){return Prefix+kind+suffix;}
   static EventWaitHandle NewEvent(string name){var sid=WindowsIdentity.GetCurrent().User;var sec=new EventWaitHandleSecurity();sec.SetAccessRuleProtection(true,false);sec.AddAccessRule(new EventWaitHandleAccessRule(sid,EventWaitHandleRights.FullControl,AccessControlType.Allow));bool created;return new EventWaitHandle(false,EventResetMode.AutoReset,name,out created,sec);}
   public static bool Signal(string kind,string suffix=""){try{using(var h=EventWaitHandle.OpenExisting(Name(kind,suffix),EventWaitHandleRights.Modify)){return h.Set();}}catch{return false;}}
   public ResidentChannel(MainWindow win,string suffix=""){window=win;open=NewEvent(Name("Open",suffix));toggle=NewEvent(Name("Toggle",suffix));stop=NewEvent(Name("Stop",suffix));worker=new Thread(Listen){IsBackground=true,Name="WinDis Launchpad IPC"};worker.Start();}
   void Listen(){try{var handles=new WaitHandle[]{stop,open,toggle};while(true){int i=WaitHandle.WaitAny(handles);if(i==0){window.Dispatcher.BeginInvoke(new Action(()=>Application.Current.Shutdown()));break;}long stamp=Stopwatch.GetTimestamp();bool toggleRequest=i==2;window.Dispatcher.BeginInvoke(new Action(()=>window.Request(toggleRequest,stamp)),DispatcherPriority.Send);}}catch{}}
   public void Dispose(){try{stop.Set();worker.Join(350);}catch{}open.Dispose();toggle.Dispose();stop.Dispose();}
 }
 public static class Program {
  [STAThread] public static int Main(string[] args) {
    if(args.Length>0&&args[0]=="--warm"){try{var sw=Stopwatch.StartNew();var old=DiskCatalog.Read();long read=sw.ElapsedMilliseconds;var fresh=DiskCatalog.Refresh(old,null);long total=sw.ElapsedMilliseconds;var again=DiskCatalog.Read();long reread=sw.ElapsedMilliseconds-total;File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Warm-QA.txt"),"Initial cache entries="+old.Count+"; initial read ms="+read+"; refreshed entries="+fresh.Count+"; real icons="+fresh.Count(e=>e.Icon!=null)+"; refresh total ms="+total+"; cached read ms="+reread+"; re-read count="+again.Count+"; matching="+DiskCatalog.Same(fresh,again));return fresh.Count>0&&DiskCatalog.Same(fresh,again)?0:4;}catch{return 5;}}
    if(args.Length>0&&args[0]=="--self-test") {
      if(Catalogue.Launch(new Entry{Name="WinDis stale test",Path="WinDis.Missing."+Guid.NewGuid().ToString("N")+"!App"}))return 6;var real=Catalogue.Get();int images=0, known=0;foreach(var e in real){if(Catalogue.IconFor(e)!=null)images++;if(e.Name=="Google Chrome"||e.Name=="Steam"||e.Name.StartsWith("Blender"))known++;}
      File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"QA.txt"),"Installed targets: "+real.Count+"; icons resolved: "+images+"; known apps: "+known+"; no apps launched.");
      if(real.Count<5||images<5||Catalogue.ShellName("Example_123!App")!="shell:AppsFolder\\Example_123!App")return 1;return 0;
    }
    Application a=new Application();
    if(args.Length>0&&args[0]=="--motion-test"){var main=new MainWindow(true);bool success=false;main.Loaded+=delegate{main.Dispatcher.BeginInvoke(new Action(delegate{main.TestMotion(v=>success=v);}),DispatcherPriority.ApplicationIdle);};a.Run(main);return success?0:3;}
    if(args.Length>0&&args[0]=="--ui-test"){
      var real=DiskCatalog.Read();if(real.Count==0)real=Catalogue.Get();if(!real.Any(e=>e.Name=="Google Chrome"))real.Add(new Entry{Name="Google Chrome",Path="Chrome",Icon=Catalogue.Asset("browser")});if(args.Contains("--gallery")){
         var allowed=new HashSet<string>{"WinDis","Калькулятор","Терминал","Медиаплеер","Параметры","Блокнот","Проводник","Часы","Камера","Звукозапись","Погода","Ножницы","Записки","Microsoft Store","Paint","Microsoft Edge","Visual Studio Code","Google Chrome","Календарь","Microsoft Word","Excel","Word","PowerPoint","Диспетчер задач","Панель управления","Настройки","XBOX","Game Bar","Безопасность Windows","Blender 5.2","Фотографии"};
         real=real.Where(e=>allowed.Contains(e.Name)).ToList();
      }
      foreach(var e in real)if(e.Icon==null)e.Icon=Catalogue.IconFor(e)??(e.Name=="Google Chrome"?Catalogue.Asset("browser"):null);
      var main=new MainWindow(true);bool success=false;main.Loaded+=delegate{main.Dispatcher.BeginInvoke(new Action(delegate{try{success=main.TestUI(real,System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Launchpad-QA.png"));}finally{main.Close();}}),DispatcherPriority.ApplicationIdle);};a.Run(main);return success?0:2;
    }
    bool latency=args.Contains("--latency-test");bool residentOnly=args.Contains("--resident")||latency;
    if(args.Contains("--stop")){ResidentChannel.Signal("Stop");return 0;}
    string requestKind=args.Contains("--toggle")?"Toggle":"Open";if(!residentOnly&&ResidentChannel.Signal(requestKind))return 0;
    string suffix=latency?".TEST."+Process.GetCurrentProcess().Id:"";
    bool singleFresh;using(var mutex=new Mutex(true,"Local\\WinDis.Launchpad.Single"+suffix,out singleFresh)){
      if(!singleFresh){if(!residentOnly)for(int i=0;i<100;i++){Thread.Sleep(25);if(ResidentChannel.Signal(requestKind))break;}return 0;}
      a.ShutdownMode=ShutdownMode.OnExplicitShutdown;
      var foregroundBeforePrewarm=MainWindow.CurrentForeground();var main=new MainWindow(false,true,latency);ResidentChannel channel=null;DispatcherTimer lifetime=null;var results=new List<string>();long ready=0;
      main.Timing=(first,settled)=>{if(latency)results.Add("firstVisible="+first+"ms; settled="+settled+"ms"+main.FocusFixture());};
      main.Ready=delegate{
        ready=(long)(DateTime.Now-Process.GetCurrentProcess().StartTime).TotalMilliseconds;if(latency)results.Add("prewarmNoForegroundChange="+(foregroundBeforePrewarm==MainWindow.CurrentForeground()));channel=new ResidentChannel(main,suffix);
        if(!residentOnly)main.Request(requestKind=="Toggle",Stopwatch.GetTimestamp());
        int dockIndex=Array.IndexOf(args,"--dock-pid");int parentPid;
        if(dockIndex>=0&&dockIndex+1<args.Length&&Int32.TryParse(args[dockIndex+1],out parentPid)){
          lifetime=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};lifetime.Tick+=delegate{try{using(var p=Process.GetProcessById(parentPid)){if(p.HasExited)a.Shutdown();}}catch{a.Shutdown();}};lifetime.Start();
        }
        if(latency){var th=new Thread(delegate(){Thread.Sleep(350);ResidentChannel.Signal("Toggle",suffix);Thread.Sleep(500);ResidentChannel.Signal("Toggle",suffix);Thread.Sleep(500);ResidentChannel.Signal("Toggle",suffix);Thread.Sleep(500);ResidentChannel.Signal("Toggle",suffix);Thread.Sleep(400);long cpu0;using(var z=Process.GetCurrentProcess())cpu0=z.TotalProcessorTime.Ticks;Thread.Sleep(2500);long cpu1;using(var z=Process.GetCurrentProcess())cpu1=z.TotalProcessorTime.Ticks;results.Add("hiddenIdleCPUms="+TimeSpan.FromTicks(cpu1-cpu0).TotalMilliseconds+" over 2500ms");
          main.Dispatcher.BeginInvoke(new Action(delegate{using(var p=Process.GetCurrentProcess()){p.Refresh();results.Insert(0,"coldReady="+ready+"ms; cacheRead="+main.CacheReadMs+"ms; gridBuild="+main.GridBuildMs+"ms; privateBytes="+p.PrivateMemorySize64+"; hidden="+(!main.ResidentVisible));}File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Latency-QA.txt"),results);a.Shutdown();}));});th.IsBackground=true;th.Start();}
      };
      try{a.Run(main);}finally{if(lifetime!=null)lifetime.Stop();if(channel!=null)channel.Dispose();}
      return 0;
    }
  }
 }
}
