using System; using System.IO; using System.Linq; using System.Collections.Generic; using System.Diagnostics; using System.Runtime.InteropServices; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Interop; using System.Windows.Threading; using System.Windows.Input; using System.Windows.Media.Effects;
using Screen=System.Windows.Forms.Screen;using System.Globalization;
partial class DesktopIcons:Window{
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);[DllImport("user32.dll")]static extern bool GetCursorPos(out NPOINT p);[DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);[DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flags);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,System.Text.StringBuilder text,int n);[DllImport("user32.dll")]static extern IntPtr WindowFromPoint(NPOINT p);[DllImport("user32.dll")]static extern int GetSystemMetrics(int index);[StructLayout(LayoutKind.Sequential)]struct NPOINT{public int X,Y;}[DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr h,ref NPOINT point);[DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);[DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")]static extern IntPtr GetShellWindow();[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int n);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
 [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr h,int index,int value);
 [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h); [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")]static extern IntPtr GetTopWindow(IntPtr h); [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint c); [DllImport("user32.dll")]static extern int GetWindowTextLength(IntPtr h); [StructLayout(LayoutKind.Sequential)]struct RECT{public int L,T,R,B;} [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out RECT r); [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
 [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int cmd);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
 [StructLayout(LayoutKind.Sequential)]struct SIZE{public int cx,cy;}
 [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]interface IShellItemImageFactory{[PreserveSig]int GetImage(SIZE size,uint flags,out IntPtr bitmap);}
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellItemImageFactory factory);
 class Entry{public List<Entry> Stack;public string Path,Name,Key,Art;public bool Folder,App,Trash,Computer;public ImageSource Graphic;public FileAttributes Attributes;public long Version;}
 readonly string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..",".."));
 readonly string config=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"label-options.txt");
 readonly Dictionary<string,bool> labels=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,ImageSource> cache=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);readonly Dictionary<string,Entry> entryCache=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
 readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();readonly List<string> fixtureLaunches=new List<string>();
 readonly Dictionary<string,Canvas> panels=new Dictionary<string,Canvas>(); readonly Dictionary<string,Slot> layout=new Dictionary<string,Slot>(StringComparer.OrdinalIgnoreCase);readonly Dictionary<string,Slot> legacyLayout=new Dictionary<string,Slot>(StringComparer.OrdinalIgnoreCase);readonly Dictionary<string,Slot> primaryLayouts=new Dictionary<string,Slot>(StringComparer.OrdinalIgnoreCase);readonly HashSet<string> primaryPriority=new HashSet<string>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string,Rect> placed=new Dictionary<string,Rect>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string,string> placedMonitor=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase); string layoutFile,legacyLayoutFile,gridFile; bool gridEnabled,backgroundVerified,backgroundRight;ContextMenu backgroundMenu; readonly Brush backgroundHitBrush=new SolidColorBrush(Color.FromArgb(1,0,0,0)); Canvas desktopCanvas; string monitorSignature=""; int overflow; const double TileW=132,TileH=126,Gap=8; Border dragTile; Entry dragEntry; Point pointerStart,offset,originalPoint; bool moving; class Slot{public string Monitor; public double X,Y;} readonly Dictionary<string,Screen> screens=new Dictionary<string,Screen>(); readonly Dictionary<string,string> positions=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase); readonly string positionFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"display-options.txt"); string diag="";IntPtr cachedShell,lastAuditForeground;DateTime nextFullAudit=DateTime.MinValue,nextMonitorCheck=DateTime.MinValue,nextFlagCheck=DateTime.MinValue;int cachedOrdinaryAbove;string cachedForegroundClass="";bool backgroundDisabled;
 readonly DispatcherTimer poll=new DispatcherTimer(),debounce=new DispatcherTimer(),dockDragTimer=new DispatcherTimer();bool oleDockDrag;
 readonly bool fixture,probe;readonly string[] dirs;
 const string AlignEvent="Local\\WinDisDesktopIconsGrid.Align";const string ToggleEvent="Local\\WinDisDesktopIconsGrid.Toggle";System.Threading.EventWaitHandle alignEvent,toggleEvent;System.Threading.RegisteredWaitHandle alignWait,toggleWait;bool alignPending,togglePending;IntPtr hwnd;bool active=true,closing,menuOpen;int lastCount; string signature="";
 public DesktopIcons(bool test,string fixtureDir,bool diagnosticProbe){
  fixture=test;probe=diagnosticProbe;legacyLayoutFile=test?fixtureDir+".legacy-layout.txt":Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"icon-layout-v1.txt");layoutFile=test?fixtureDir+".layout.txt":Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"primary-icon-layout-v1.txt");gridFile=test?fixtureDir+".grid.txt":Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"grid-options.txt");Title="WinDis Desktop Icons";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;ShowActivated=false;ShowInTaskbar=false;Background=Brushes.Transparent;Topmost=false;FontFamily=new FontFamily("Segoe UI");
  dirs=test?new[]{fixtureDir}:new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)};
  dirs=dirs.Where(p=>!String.IsNullOrEmpty(p)&&Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  desktopCanvas=new Canvas{Background=null};Content=desktopCanvas;AttachSelection();if(!fixture&&!probe){stacks=File.Exists(stacksFile);InitWidgets();}desktopCanvas.PreviewMouseRightButtonDown+=BackgroundDown;desktopCanvas.PreviewMouseRightButtonUp+=BackgroundUp;BuildPanels();if(fixture)SetBackgroundMode(true);
  if(!fixture&&!probe){LoadLabels();LoadPositions();} if(!probe){LoadLayout();LoadGrid();Refresh();}
  SourceInitialized+=(s,e)=>{hwnd=new WindowInteropHelper(this).Handle;if(!fixture)SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x80|0x08000000|(probe?0x20:0));HwndSource.FromHwnd(hwnd).AddHook(BackgroundHitTest);};
  Loaded+=(s,e)=>{if(!fixture){if(!probe){Watch();InitCommands();}poll.Interval=TimeSpan.FromMilliseconds(300);poll.Tick+=(a,b)=>CheckDesktop();poll.Start();CheckDesktop();}};
  dockDragTimer.Interval=TimeSpan.FromMilliseconds(40);dockDragTimer.Tick+=(s,e)=>DockDragTick();debounce.Interval=TimeSpan.FromMilliseconds(400);debounce.Tick+=(s,e)=>{debounce.Stop();Refresh();};
  Closed+=(s,e)=>{closing=true;CloseWidgets();poll.Stop();debounce.Stop();dockDragTimer.Stop();if(alignWait!=null)alignWait.Unregister(null);if(toggleWait!=null)toggleWait.Unregister(null);if(alignEvent!=null)alignEvent.Dispose();if(toggleEvent!=null)toggleEvent.Dispose();foreach(var w in watchers)w.Dispose();};
 }
 void BuildPanels(){
  desktopCanvas.Children.Clear();panels.Clear();screens.Clear();
  Width=SystemParameters.PrimaryScreenWidth;Height=SystemParameters.PrimaryScreenHeight;Left=0;Top=0;
  if(probe){Width=1;Height=1;Left=0;Top=0;} if(fixture){Width=900;Height=550;Left=100;Top=100;Background=new SolidColorBrush(Color.FromRgb(45,66,117));AddPanel(desktopCanvas,"fixture",0,0,Width,Height);}
  else{Screen screen=Screen.PrimaryScreen;if(screen==null)throw new InvalidOperationException("Windows primary display unavailable");screens[screen.DeviceName]=screen;AddPanel(desktopCanvas,screen.DeviceName,0,0,Width,Height);}
  Panel.SetZIndex(selectionBox,2000);desktopCanvas.Children.Add(selectionBox);
  AttachBoard();monitorSignature=MonitorSignature();signature="";
 }
 string MonitorSignature(){var p=Screen.PrimaryScreen;return p==null?"none":p.DeviceName+":"+p.Bounds.ToString()+":"+SystemParameters.PrimaryScreenWidth+":"+SystemParameters.PrimaryScreenHeight;} string PrimaryKey(){return fixture?"fixture":Screen.PrimaryScreen.DeviceName;} static bool InsideBounds(System.Drawing.Rectangle b,int x,int y){return x>=b.Left&&x<b.Right&&y>=b.Top&&y<b.Bottom;} bool InsidePrimary(NPOINT p){var display=Screen.PrimaryScreen;return display!=null&&InsideBounds(display.Bounds,p.X,p.Y);}
 void AddPanel(Canvas canvas,string key,double x,double y,double width,double height){
  var panel=new Canvas{Width=Math.Max(0,width-28),Height=Math.Max(0,height-128),ClipToBounds=true,Background=null};
  Canvas.SetLeft(panel,x+10);Canvas.SetTop(panel,y+48);canvas.Children.Add(panel);panels[key]=panel;
 }
 void LoadGrid(){gridEnabled=false;try{if(File.Exists(gridFile))gridEnabled=File.ReadAllText(gridFile).Trim()=="1";}catch{}} void SaveGrid(){if(probe)return;try{string temp=gridFile+".tmp";File.WriteAllText(temp,gridEnabled?"1":"0");if(File.Exists(gridFile))File.Replace(temp,gridFile,null);else File.Move(temp,gridFile);}catch(Exception ex){if(!fixture)System.Media.SystemSounds.Beep.Play();try{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"drag-save-error.txt"),ex.Message);}catch{}}} void SetBackgroundMode(bool verified){
  if(verified&&!probe&&DateTime.UtcNow>=nextFlagCheck){nextFlagCheck=DateTime.UtcNow.AddSeconds(2);backgroundDisabled=!fixture&&File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"disable-background-context.flag"));}bool allowed=verified&&!probe&&!backgroundDisabled;
  if(backgroundVerified==allowed)return;
  backgroundVerified=allowed;
  desktopCanvas.Background=allowed?backgroundHitBrush:null;
  if(!allowed){EndBox(true);backgroundRight=false;if(desktopCanvas.IsMouseCaptured)desktopCanvas.ReleaseMouseCapture();if(backgroundMenu!=null&&backgroundMenu.IsOpen)backgroundMenu.IsOpen=false;}
 }
 bool TileAt(Point p){
  if(OverWidget(p))return true;
  foreach(var pair in placed){string key;if(!placedMonitor.TryGetValue(pair.Key,out key)||!panels.ContainsKey(key))continue;var panel=panels[key];if(panel.Visibility!=Visibility.Visible)continue;Rect r=pair.Value;r.Offset(Canvas.GetLeft(panel),Canvas.GetTop(panel));if(r.Contains(p))return true;}return false;
 }
 bool FromTile(DependencyObject source){DependencyObject d=source;while(d!=null&&d!=desktopCanvas){var b=d as Border;if(b!=null&&b.Tag as string=="WinDisTile")return true;try{d=VisualTreeHelper.GetParent(d);}catch{return false;}}return false;}
 IntPtr BackgroundHitTest(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){
  if(message==WidgetRoute&&WidgetRoute!=0&&!fixture&&!probe&&board!=null){
    int id=unchecked((int)w.ToInt64())-1;handled=true;
    if(id>=0&&id<AppPanels.Length&&!closing)Dispatcher.BeginInvoke(new Action(()=>{if(!closing)board.Edit(AppPanels[id]);}));
    if(id==40&&!closing){long date=l.ToInt64();Dispatcher.BeginInvoke(new Action(()=>{if(!closing)board.OpenAgenda(date);}));}
    return IntPtr.Zero;
  }
  if(!backgroundVerified||board!=null&&board.Dragging)return IntPtr.Zero;
  if(SelectionMessage(h,message,l)){handled=true;return IntPtr.Zero;}
  if(message==0x204&&boxing){EndBox(true);handled=true;return IntPtr.Zero;}
  if(message==0x204||message==0x205){ // actual WM_RBUTTONDOWN/UP, no global hook
   long value=l.ToInt64();var native=new NPOINT{X=(short)(value&65535),Y=(short)((value>>16)&65535)};
   ClientToScreen(h,ref native);var local=desktopCanvas.PointFromScreen(new Point(native.X,native.Y));
   if(message==0x204&&!TileAt(local)&&dragTile==null){ChooseTiles(new string[0]);backgroundRight=true;handled=true;return IntPtr.Zero;}
   if(message==0x205&&backgroundRight){backgroundRight=false;handled=true;Dispatcher.BeginInvoke(new Action(OpenBackgroundMenu));return IntPtr.Zero;}
  }
  if(message!=0x84||fixture)return IntPtr.Zero; // WM_NCHITTEST
  long packed=l.ToInt64();var screenPoint=new Point((short)(packed&65535),(short)((packed>>16)&65535));Point p=desktopCanvas.PointFromScreen(screenPoint);
  if(TileAt(p)||dragTile!=null||menuOpen)return IntPtr.Zero;
  // A verified, bottom-most desktop must receive the initial press on empty space.
  handled=true;return new IntPtr(1);

 }
 void BackgroundDown(object sender,MouseButtonEventArgs e){
  if(!backgroundVerified||dragTile!=null||OverWidget(e.GetPosition(desktopCanvas))||FromTile(e.OriginalSource as DependencyObject))return;
  backgroundRight=true;desktopCanvas.CaptureMouse();e.Handled=true;
 }
 void BackgroundUp(object sender,MouseButtonEventArgs e){
  if(!backgroundRight)return;backgroundRight=false;
  if(desktopCanvas.IsMouseCaptured)desktopCanvas.ReleaseMouseCapture();
  if(!backgroundVerified)return;
  OpenBackgroundMenu();e.Handled=true;
 }
 void OpenBackgroundMenu(){
  if(!backgroundVerified)return;
  var m=new ContextMenu{PlacementTarget=desktopCanvas,Placement=fixture?System.Windows.Controls.Primitives.PlacementMode.RelativePoint:System.Windows.Controls.Primitives.PlacementMode.MousePoint,HorizontalOffset=fixture?20:0,VerticalOffset=fixture?20:0};
  Menu(m,"Выровнять все значки",()=>AlignAll());GridMenu(m);StackChoice(m);
  m.Items.Add(new Separator());
  if(board!=null){
    Menu(m,"Изменить виджеты…",()=>board.Edit(null));
    Menu(m,"Вернуть виджеты на сетку",()=>board.ResetLayout());
    Menu(m,board.Hidden?"Показать виджеты":"Скрыть виджеты",()=>board.Toggle());
    m.Items.Add(new Separator());
  }
  Menu(m,"Обновить рабочий стол",()=>{signature="";Refresh();});
  Menu(m,"Открыть папку рабочего стола",()=>Launch("explorer.exe","shell:Desktop"));m.Items.Add(new Separator());Menu(m,"Параметры экрана",()=>Launch("ms-settings:display",""));Menu(m,"Персонализация",()=>Launch("ms-settings:personalization",""));
  m.Opened+=(s,e)=>menuOpen=true;m.Closed+=(s,e)=>{menuOpen=false;backgroundRight=false;};
  WinDisMenuTheme.Apply(m,true);backgroundMenu=m;m.IsOpen=true;
 }void GridMenu(ContextMenu m){var i=new MenuItem{Header="Привязка к сетке",IsCheckable=true,IsChecked=gridEnabled};i.Click+=(s,e)=>{m.IsOpen=false;SetGrid(i.IsChecked);};m.Items.Add(i);} void SetGrid(bool enabled){if(gridEnabled==enabled)return;gridEnabled=enabled;SaveGrid();if(enabled)AlignAll();else{signature="";Refresh();}}  static string PrimaryLayoutKey(string monitor,string key){return monitor+"\0"+key;}
 void ReadLayoutFile(string path,Dictionary<string,Slot> target,bool perPrimary){
  if(!File.Exists(path))return;
  try{foreach(string line in File.ReadAllLines(path)){var a=line.Split('\t');double x,y;if(a.Length!=4||!Double.TryParse(a[2],NumberStyles.Float,CultureInfo.InvariantCulture,out x)||!Double.TryParse(a[3],NumberStyles.Float,CultureInfo.InvariantCulture,out y)||Double.IsNaN(x)||Double.IsNaN(y)||Double.IsInfinity(x)||Double.IsInfinity(y))continue;
    string key=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(a[0]));target[perPrimary?PrimaryLayoutKey(a[1],key):key]=new Slot{Monitor=a[1],X=Clamp(x,0,1),Y=Clamp(y,0,1)};
  }}catch{}
 }
 void LoadLayout(){legacyLayout.Clear();primaryLayouts.Clear();ReadLayoutFile(legacyLayoutFile,legacyLayout,false);ReadLayoutFile(layoutFile,primaryLayouts,true);LoadEffectiveLayout();}
 void LoadEffectiveLayout(){
  layout.Clear();primaryPriority.Clear();string monitor=PrimaryKey();
  // Preserve old normalized positions from whichever original monitor they were on,
  // but map them onto the one selected primary. Never rewrite the legacy file.
  foreach(var pair in legacyLayout){Slot selected;bool existing=primaryLayouts.TryGetValue(PrimaryLayoutKey(monitor,pair.Key),out selected);if(!existing)selected=pair.Value;if(existing||String.Equals(pair.Value.Monitor,monitor,StringComparison.OrdinalIgnoreCase))primaryPriority.Add(pair.Key);layout[pair.Key]=new Slot{Monitor=monitor,X=selected.X,Y=selected.Y};}
  string prefix=monitor+"\0";foreach(var pair in primaryLayouts.Where(v=>v.Key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))){string key=pair.Key.Substring(prefix.Length);layout[key]=new Slot{Monitor=monitor,X=pair.Value.X,Y=pair.Value.Y};primaryPriority.Add(key);}
 }
 void SaveLayout(){if(probe)return;try{string temp=layoutFile+".tmp";File.WriteAllLines(temp,primaryLayouts.OrderBy(v=>v.Key,StringComparer.OrdinalIgnoreCase).Select(v=>Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(v.Key.Substring(v.Key.IndexOf('\0')+1)))+"\t"+v.Value.Monitor+"\t"+v.Value.X.ToString("R",CultureInfo.InvariantCulture)+"\t"+v.Value.Y.ToString("R",CultureInfo.InvariantCulture)));if(File.Exists(layoutFile))File.Replace(temp,layoutFile,null);else File.Move(temp,layoutFile);}catch(Exception ex){if(!fixture)System.Media.SystemSounds.Beep.Play();try{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"drag-save-error.txt"),ex.Message);}catch{}}} static double Clamp(double x,double min,double max){return Math.Max(min,Math.Min(max,x));}
 Rect Bound(string monitor,Point pos){var panel=panels[monitor];return new Rect(Clamp(pos.X,0,Math.Max(0,panel.Width-TileW)),Clamp(pos.Y,0,Math.Max(0,panel.Height-TileH)),TileW,TileH);}
 bool Fits(string monitor,Rect r,string ignore){var p=panels[monitor];if(p.Width<TileW||p.Height<TileH||WidgetOverlap(monitor,r))return false;foreach(var o in placed){if(String.Equals(o.Key,ignore,StringComparison.OrdinalIgnoreCase)||placedMonitor[o.Key]!=monitor)continue;Rect padded=o.Value;padded.Inflate(Gap/2,Gap/2);if(padded.IntersectsWith(r))return false;}return true;}
 IEnumerable<Rect> Cells(string monitor){var p=panels[monitor];for(double x=p.Width-TileW;x>=0;x-=TileW+Gap)for(double y=0;y+TileH<=p.Height;y+=TileH+Gap)yield return new Rect(x,y,TileW,TileH);} Rect? NearestCell(string monitor,Point desired,string ignore){Rect? result=null;double best=Double.PositiveInfinity;foreach(var cell in Cells(monitor)){if(!Fits(monitor,cell,ignore))continue;double dx=cell.X-desired.X,dy=cell.Y-desired.Y,score=dx*dx+dy*dy;if(score<best){best=score;result=cell;}}return result;} bool IsCell(string monitor,Rect r){return Cells(monitor).Any(c=>Math.Abs(c.X-r.X)<0.01&&Math.Abs(c.Y-r.Y)<0.01);} Rect? FirstFree(string monitor,string ignore){
  var p=panels[monitor];foreach(var r in Cells(monitor))if(Fits(monitor,r,ignore))return r;if(gridEnabled)return null;
  for(double y=0;y+TileH<=p.Height;y+=12)for(double x=Math.Max(0,p.Width-TileW);x>=0;x-=12){var r=new Rect(x,y,TileW,TileH);if(Fits(monitor,r,ignore))return r;}return null;
 }
 void SetSlot(string key,string monitor,Rect rect){var p=panels[monitor];placed[key]=rect;placedMonitor[key]=monitor;var slot=new Slot{Monitor=monitor,X=rect.X/Math.Max(1,p.Width-TileW),Y=rect.Y/Math.Max(1,p.Height-TileH)};layout[key]=slot;primaryLayouts[PrimaryLayoutKey(monitor,key)]=slot;primaryPriority.Add(key);}
 bool PlaceDrop(string key,string monitor,Point pos){if(!panels.ContainsKey(monitor))return false;var r=Bound(monitor,pos);if(gridEnabled){var cell=NearestCell(monitor,r.Location,key);if(!cell.HasValue)return false;r=cell.Value;}else if(!Fits(monitor,r,key))return false;SetSlot(key,monitor,r);SaveLayout();return true;}
 void ResetPosition(Entry e){layout.Remove(e.Key);signature="";Refresh();} void AlignAll(){var entries=DesktopEntries().ToList();var oldRect=new Dictionary<string,Rect>(placed,StringComparer.OrdinalIgnoreCase);var oldMonitor=new Dictionary<string,string>(placedMonitor,StringComparer.OrdinalIgnoreCase);var ordered=entries.OrderBy(e=>oldMonitor.ContainsKey(e.Key)?oldMonitor[e.Key]:Display(e)).ThenByDescending(e=>oldRect.ContainsKey(e.Key)?oldRect[e.Key].X:Double.MinValue).ThenBy(e=>oldRect.ContainsKey(e.Key)?oldRect[e.Key].Y:Double.MaxValue).ToList();placed.Clear();placedMonitor.Clear();foreach(var e in ordered){string monitor=oldMonitor.ContainsKey(e.Key)&&panels.ContainsKey(oldMonitor[e.Key])?oldMonitor[e.Key]:Display(e);var p=panels[monitor];Point desired=oldRect.ContainsKey(e.Key)?oldRect[e.Key].Location:new Point(p.Width-TileW,0);var r=NearestCell(monitor,desired,e.Key);if(!r.HasValue){foreach(string other in panels.Keys){r=NearestCell(other,new Point(panels[other].Width-TileW,0),e.Key);if(r.HasValue){monitor=other;break;}}}if(r.HasValue)SetSlot(e.Key,monitor,r.Value);else layout.Remove(e.Key);}SaveLayout();signature="";Refresh();}
 void MoveTile(Entry e){if(panels.Count<2)return;var keys=panels.Keys.OrderBy(k=>k,StringComparer.Ordinal).ToList();var next=keys[(keys.IndexOf(Display(e))+1)%keys.Count];var slot=FirstFree(next,e.Key);if(!slot.HasValue)return;SetSlot(e.Key,next,slot.Value);SaveLayout();signature="";Refresh();}
 string PanelAt(Point global){foreach(var q in panels){var p=q.Value;double x=Canvas.GetLeft(p),y=Canvas.GetTop(p);if(global.X>=x-10&&global.X<=x+p.Width+18&&global.Y>=y-48&&global.Y<=y+p.Height+80)return q.Key;}return placedMonitor.ContainsKey(dragEntry.Key)?placedMonitor[dragEntry.Key]:Display(dragEntry);}
 void StartDrag(Border tile,Entry e,MouseButtonEventArgs a){if(a.ClickCount==2&&Keyboard.Modifiers==ModifierKeys.None){a.Handled=true;if(e.Stack==null)Open(e);return;}if(!placed.ContainsKey(e.Key))return;if(!PressTile(e.Key,Keyboard.Modifiers)){a.Handled=true;return;}dragTile=tile;dragEntry=e;moving=false;pointerStart=a.GetPosition(desktopCanvas);offset=a.GetPosition(tile);var r=placed[e.Key];originalPoint=r.Location;tile.CaptureMouse();a.Handled=true;}
 void MoveDrag(Border tile,MouseEventArgs a){if(dragTile!=tile||a.LeftButton!=MouseButtonState.Pressed)return;var p=a.GetPosition(desktopCanvas);if(!fixture&&(p.X<0||p.Y<0||p.X>=Width||p.Y>=Height)){CancelDrag(tile);if(tile.IsMouseCaptured)tile.ReleaseMouseCapture();a.Handled=true;return;}if(!moving){if(Math.Abs(p.X-pointerStart.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(p.Y-pointerStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;moving=true;tile.Cursor=Cursors.SizeAll;Panel.SetZIndex(tile,1000);if(!fixture)dockDragTimer.Start();}var monitor=placedMonitor[dragEntry.Key];var panel=panels[monitor];var dest=Bound(monitor,new Point(p.X-Canvas.GetLeft(panel)-offset.X,p.Y-Canvas.GetTop(panel)-offset.Y));if(selection.Count>1)PreviewGroup(dragEntry.Key,dest.Location);else{Canvas.SetLeft(tile,dest.X);Canvas.SetTop(tile,dest.Y);}a.Handled=true;if(!fixture)TryDockHandoff();}
 void FinishDrag(Border tile,MouseButtonEventArgs a){if(dragTile!=tile)return;var entry=dragEntry;bool wasMoving=moving;if(wasMoving){var global=a.GetPosition(desktopCanvas);string target=PanelAt(global);var p=panels[target];var pos=new Point(global.X-Canvas.GetLeft(p)-offset.X,global.Y-Canvas.GetTop(p)-offset.Y);if(!(selection.Count>1?PlaceGroup(entry.Key,target,pos):PlaceDrop(entry.Key,target,pos)))ResetGroup();}else if(collapseOnClick)ChooseTiles(new[]{entry.Key});dragTile=null;dragEntry=null;moving=false;dockDragTimer.Stop();tile.Cursor=Cursors.Hand;tile.ReleaseMouseCapture();if(wasMoving){signature="";Refresh();}else if(entry.Stack!=null&&Keyboard.Modifiers==ModifierKeys.None)ToggleStack(entry);a.Handled=true;}
 void CancelDrag(Border tile){if(dragTile!=tile)return;if(!fixture&&TryDockHandoff())return;ResetGroup();dragTile=null;dragEntry=null;moving=false;dockDragTimer.Stop();tile.Cursor=Cursors.Hand;Canvas.SetLeft(tile,originalPoint.X);Canvas.SetTop(tile,originalPoint.Y);Panel.SetZIndex(tile,0);} bool LocalExisting(string path){
  try{if(String.IsNullOrEmpty(path)||path.Length<3||!Char.IsLetter(path[0])||path[1]!=':'||path[2]!='\\')return false;
   var drive=new DriveInfo(Path.GetPathRoot(path));if(drive.DriveType!=DriveType.Fixed&&drive.DriveType!=DriveType.Removable)return false;
   var a=File.GetAttributes(path);return (a&FileAttributes.ReparsePoint)==0;
  }catch{return false;}
 }
 bool EligibleDockEntry(Entry e){
  if(e==null||e.Stack!=null||e.Trash||e.Computer||!LocalExisting(e.Path))return false;
  if(Directory.Exists(e.Path))return true;
  string ext=Path.GetExtension(e.Path);
  if(ext.Equals(".exe",StringComparison.OrdinalIgnoreCase))return File.Exists(e.Path); // receiver verifies PE validity
  if(ext.Equals(".lnk",StringComparison.OrdinalIgnoreCase)){string target=LinkTarget(e.Path);return LocalExisting(target)&&(Directory.Exists(target)||(File.Exists(target)&&Path.GetExtension(target).Equals(".exe",StringComparison.OrdinalIgnoreCase)));}
  // Dock FileDrop receiver intentionally accepts EXE/shortcut-to-EXE/folder only.
  return false;
 }
 static bool LeftPressed(){return (GetAsyncKeyState(GetSystemMetrics(23)!=0?2:1)&0x8000)!=0;}
 bool NearDockBand(NPOINT p){var screen=Screen.PrimaryScreen;if(screen==null)return false;var b=screen.Bounds;return InsideBounds(b,p.X,p.Y)&&p.Y>=b.Bottom-180;}
 bool DockAt(NPOINT point){
  if(!NearDockBand(point))return false;
  string path=Path.GetFullPath(Path.Combine(root,"Dock","WinDis.Dock.exe"));var ids=new HashSet<uint>();
  Process[] processes;try{processes=Process.GetProcessesByName("WinDis.Dock");}catch{return false;}
  foreach(var proc in processes){using(proc){try{if(!proc.HasExited&&String.Equals(Path.GetFullPath(proc.MainModule.FileName),path,StringComparison.OrdinalIgnoreCase))ids.Add((uint)proc.Id);}catch{}}}
  if(ids.Count==0)return false;IntPtr h=WindowFromPoint(point);if(h==IntPtr.Zero)return false;IntPtr rootH=GetAncestor(h,2);if(rootH!=IntPtr.Zero)h=rootH;
  uint pid;GetWindowThreadProcessId(h,out pid);if(!ids.Contains(pid)||!IsWindowVisible(h)||IsIconic(h))return false;
  var title=new System.Text.StringBuilder(80);GetWindowText(h,title,title.Capacity);if(title.ToString()!="WinDis Dock")return false;
  int cloak=0;try{DwmGetWindowAttribute(h,14,out cloak,4);}catch{}RECT r;
  return cloak==0&&GetWindowRect(h,out r)&&point.X>=r.L&&point.X<r.R&&point.Y>=r.T&&point.Y<r.B;
 }
 void DockDragTick(){
  if(dragTile==null||!moving||oleDockDrag){dockDragTimer.Stop();return;}
  NPOINT position;if(!LeftPressed()||!GetCursorPos(out position)||!InsidePrimary(position)){var tile=dragTile;CancelDrag(tile);if(tile.IsMouseCaptured)tile.ReleaseMouseCapture();return;}
  TryDockHandoff();
 }
 bool TryDockHandoff(){
  if(fixture||selection.Count>1||oleDockDrag||dragTile==null||!moving||!LeftPressed())return false;
  NPOINT pt;if(!GetCursorPos(out pt)||!NearDockBand(pt)||!EligibleDockEntry(dragEntry)||!DockAt(pt))return false;
  var tile=dragTile;var entry=dragEntry;
  // Release our custom tile capture before starting the standard WPF OLE transfer.
  // Never alter persisted desktop position for the handoff, even on successful pin.
  dragTile=null;dragEntry=null;moving=false;dockDragTimer.Stop();tile.Cursor=Cursors.Hand;Panel.SetZIndex(tile,0);Canvas.SetLeft(tile,originalPoint.X);Canvas.SetTop(tile,originalPoint.Y);tile.ReleaseMouseCapture();
  oleDockDrag=true;QueryContinueDragEventHandler guard=(sender,args)=>{
    if(args.EscapePressed){args.Action=DragAction.Cancel;args.Handled=true;return;}
    if((args.KeyStates&DragDropKeyStates.LeftMouseButton)==0){NPOINT pos;if(!GetCursorPos(out pos)||!DockAt(pos)){args.Action=DragAction.Cancel;args.Handled=true;}}
  };
  tile.QueryContinueDrag+=guard;
  try{var data=new DataObject(DataFormats.FileDrop,new[]{entry.Path});DragDrop.DoDragDrop(tile,data,DragDropEffects.Copy);}
  catch{System.Media.SystemSounds.Beep.Play();}
  finally{tile.QueryContinueDrag-=guard;oleDockDrag=false;signature="";Refresh();}
  return true;
 } string Display(Entry e){return PrimaryKey();} void LoadPositions(){if(!File.Exists(positionFile))return;try{foreach(string line in File.ReadAllLines(positionFile)){var a=line.Split('\t');if(a.Length==2)positions[System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(a[0]))]=a[1];}}catch{}} void SavePositions(){if(fixture)return;string temp=positionFile+".tmp";File.WriteAllLines(temp,positions.Select(v=>Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(v.Key))+"\t"+v.Value));if(File.Exists(positionFile))File.Replace(temp,positionFile,null);else File.Move(temp,positionFile);} void MoveDisplay(Entry e){var keys=panels.Keys.OrderBy(k=>k,StringComparer.Ordinal).ToList();int i=keys.IndexOf(Display(e));positions[e.Key]=keys[(i+1)%keys.Count];SavePositions();Refresh();} void Watch(){foreach(string p in dirs){try{var w=new FileSystemWatcher(p);w.NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Attributes|NotifyFilters.LastWrite;w.Created+=Changed;w.Deleted+=Changed;w.Changed+=Changed;w.Renamed+=Renamed;w.Error+=(s,e)=>Schedule();w.EnableRaisingEvents=true;watchers.Add(w);}catch{}}}
 void Changed(object s,FileSystemEventArgs e){Schedule();}void Renamed(object s,RenamedEventArgs e){Schedule();}
 int refreshQueued;
 void Schedule(){
  if(closing||System.Threading.Interlocked.Exchange(ref refreshQueued,1)!=0)return;
  Dispatcher.BeginInvoke(new Action(()=>{
    System.Threading.Interlocked.Exchange(ref refreshQueued,0);
    debounce.Stop();debounce.Start();
  }),DispatcherPriority.Background);
 }
 void InitCommands(){try{alignEvent=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,AlignEvent);toggleEvent=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,ToggleEvent);alignWait=System.Threading.ThreadPool.RegisterWaitForSingleObject(alignEvent,(s,t)=>{if(!closing)Dispatcher.BeginInvoke(new Action(()=>{alignPending=true;ProcessCommands();}));},null,-1,false);toggleWait=System.Threading.ThreadPool.RegisterWaitForSingleObject(toggleEvent,(s,t)=>{if(!closing)Dispatcher.BeginInvoke(new Action(()=>{togglePending=!togglePending;ProcessCommands();}));},null,-1,false);}catch{}} void ProcessCommands(){if(closing||menuOpen||dragTile!=null||backgroundRight)return;if(alignPending){alignPending=false;AlignAll();}if(togglePending){togglePending=false;SetGrid(!gridEnabled);}} static int SignalCommand(string name){try{using(var h=System.Threading.EventWaitHandle.OpenExisting(name)){h.Set();return 0;}}catch(System.Threading.WaitHandleCannotBeOpenedException){return 2;}catch{return 3;}} void CheckDesktop(){if(hwnd==IntPtr.Zero||closing)return;SelectionTick();if(board!=null&&board.Dragging){if((GetAsyncKeyState(27)&0x8000)!=0)board.CancelGesture();else if(!LeftPressed())board.FinishPointer();return;}if(boxing)return;ProcessCommands();if(backgroundRight&&(GetAsyncKeyState(GetSystemMetrics(23)!=0?1:2)&0x8000)==0)backgroundRight=false;if(menuOpen||dragTile!=null||backgroundRight||oleDockDrag||board!=null&&board.Dragging)return;if(!probe&&DateTime.UtcNow>=nextMonitorCheck){nextMonitorCheck=DateTime.UtcNow.AddSeconds(2);if(MonitorSignature()!=monitorSignature){cachedShell=IntPtr.Zero;nextFullAudit=DateTime.MinValue;BuildPanels();LoadEffectiveLayout();Refresh();}}if(TryDesktopZOrder())return;SafeDesktopCheck();} void SafeDesktopCheck(){if(hwnd==IntPtr.Zero||closing)return;SetBackgroundMode(false);var fg=GetForegroundWindow();var cls=new System.Text.StringBuilder(128);GetClassName(fg,cls,cls.Capacity);string c=cls.ToString();bool desk=fg==hwnd||c=="Progman"||c=="WorkerW"||c=="SHELLDLL_DefView"||c=="SysListView32"||c=="#32768"&&active;bool desired=desk||menuOpen;
  var open=new List<RECT>();if(desired&&!menuOpen){IntPtr h=GetTopWindow(IntPtr.Zero);int k=0;while(h!=IntPtr.Zero&&k++<2500){if(h!=hwnd&&IsWindowVisible(h)&&!IsIconic(h)&&(GetWindowLong(h,-20)&(0x80|0x08000000))==0){var cbuf=new System.Text.StringBuilder(128);GetClassName(h,cbuf,cbuf.Capacity);var name=cbuf.ToString();int cloak=0;try{DwmGetWindowAttribute(h,14,out cloak,4);}catch{} RECT r;if(cloak==0&&GetWindowTextLength(h)>0&&name!="Progman"&&name!="WorkerW"&&name!="Shell_TrayWnd"&&name!="Shell_SecondaryTrayWnd"&&GetWindowRect(h,out r)&&r.R-r.L>50&&r.B-r.T>50)open.Add(r);}h=GetWindow(h,2);}} if(!menuOpen){foreach(var v in panels){var screen=screens[v.Key];var b=screen.Bounds;bool covered=open.Any(r=>r.L<b.Right&&r.R>b.Left&&r.T<b.Bottom&&r.B>b.Top);var visibility=desired&&!covered?Visibility.Visible:Visibility.Hidden;if(board!=null)board.Visibility=visibility;if(v.Value.Visibility!=visibility)v.Value.Visibility=visibility;}} if(desired!=active||(desired&&(!IsWindowVisible(hwnd)||IsIconic(hwnd)))||(!desired&&IsWindowVisible(hwnd))){active=desired;if(desired){ShowWindow(hwnd,4);SetWindowPos(hwnd,new IntPtr(-2),0,0,0,0,0x53);}else ShowWindow(hwnd,0);} string state="mode=safe; foreground="+c+"; desktop="+desired+"; topmost="+((GetWindowLong(hwnd,-20)&8)!=0)+"; visible="+IsWindowVisible(hwnd)+"; backgroundRmb="+backgroundVerified+"; widgets="+(board!=null&&board.HasCards)+"; overflow="+overflow+"; panels="+String.Join(",",panels.Select(v=>v.Key+":"+v.Value.Visibility+":"+v.Value.Children.Count));if(state!=diag){diag=state;try{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,(probe?"zorder-probe.txt":"zorder-diagnostic.txt")),state);}catch{diag="";}}
 }
 bool DesktopHost(IntPtr h){return h!=IntPtr.Zero&&IsWindowVisible(h)&&FindWindowEx(h,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero;}
 IntPtr FindDesktopHost(){
   IntPtr system=GetShellWindow();if(DesktopHost(system)){cachedShell=system;return system;}
   if(DesktopHost(cachedShell))return cachedShell;
   var h=GetTopWindow(IntPtr.Zero);int scan=0;while(h!=IntPtr.Zero&&scan++<3000){if(DesktopHost(h)){cachedShell=h;return h;}h=GetWindow(h,2);}cachedShell=IntPtr.Zero;return IntPtr.Zero;
 }
 bool OrdinaryVisible(IntPtr h,IntPtr shell){
   if(h==hwnd||h==shell||!IsWindowVisible(h)||IsIconic(h)||(GetWindowLong(h,-20)&(0x80|0x08000000|8))!=0||GetWindowTextLength(h)<=0)return false;
   int cloak=0;try{DwmGetWindowAttribute(h,14,out cloak,4);}catch{}RECT r;
   return cloak==0&&GetWindowRect(h,out r)&&r.R-r.L>50&&r.B-r.T>50;
 }
 bool TryDesktopZOrder(){
   IntPtr shell=FindDesktopHost();if(shell==IntPtr.Zero)return false;
   IntPtr pred=GetWindow(shell,3);if(pred==IntPtr.Zero)return false;
   if(pred!=hwnd&&(GetWindowLong(pred,-20)&8)!=0)return false;
   if((GetWindowLong(hwnd,-20)&8)!=0)SetWindowPos(hwnd,new IntPtr(-2),0,0,0,0,0x13|0x200);
   if(!IsWindowVisible(hwnd)||IsIconic(hwnd))ShowWindow(hwnd,4);
   bool repositioned=false;
   if(GetWindow(shell,3)!=hwnd){pred=GetWindow(shell,3);if(pred==IntPtr.Zero||pred==hwnd||(GetWindowLong(pred,-20)&8)!=0||!SetWindowPos(hwnd,pred,0,0,0,0,0x13|0x200|0x40))return false;repositioned=true;}
   if(GetWindow(hwnd,2)!=shell||(GetWindowLong(hwnd,-20)&8)!=0)return false;
   // The overlay is immediately above the independently verified desktop host.
   // Safety check is still performed every tick, but only windows BELOW that host
   // can violate the invariant. The ordinary-above count is merely diagnostic.
   IntPtr win=GetWindow(shell,2);int scan=0;while(win!=IntPtr.Zero&&scan++<3000){if(OrdinaryVisible(win,shell))return false;win=GetWindow(win,2);}if(win!=IntPtr.Zero)return false;
   IntPtr fg=GetForegroundWindow();DateTime now=DateTime.UtcNow;
   if(repositioned||fg!=lastAuditForeground||now>=nextFullAudit){
      lastAuditForeground=fg;nextFullAudit=now.AddSeconds(3);var cls=new System.Text.StringBuilder(128);GetClassName(fg,cls,cls.Capacity);cachedForegroundClass=cls.ToString();
      int above=0;win=GetTopWindow(IntPtr.Zero);scan=0;
      while(win!=IntPtr.Zero&&win!=hwnd&&scan++<3000){if(OrdinaryVisible(win,shell))above++;win=GetWindow(win,2);}
      cachedOrdinaryAbove=above;
   }
   if(GetWindow(hwnd,2)!=shell||(GetWindowLong(hwnd,-20)&8)!=0||!IsWindowVisible(hwnd))return false;SetBackgroundMode(true);active=true;if(board!=null&&board.Visibility!=Visibility.Visible)board.Visibility=Visibility.Visible;foreach(var panel in panels.Values)if(panel.Visibility!=Visibility.Visible)panel.Visibility=Visibility.Visible;
   string state="mode=zorder; foreground="+cachedForegroundClass+"; shell="+shell+"; nextIsShell=True; ordinaryAbove="+cachedOrdinaryAbove+"; ordinaryBelow=0; topmost=False; visible="+IsWindowVisible(hwnd)+"; backgroundRmb="+backgroundVerified+"; widgets="+(board!=null&&board.HasCards)+"; overflow="+overflow+"; panels="+String.Join(",",panels.Select(v=>v.Key+":"+v.Value.Visibility+":"+v.Value.Children.Count));
   // First write per process is mandatory. Guard requires a post-start timestamp,
   // not a periodic heartbeat. Never churn the file for identical state.
   if(state!=diag){diag=state;try{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,probe?"zorder-probe.txt":"zorder-diagnostic.txt"),state);}catch{diag="";}}
   return true;
 } void LoadLabels(){if(!File.Exists(config))return;try{foreach(string line in File.ReadAllLines(config)){string[] parts=line.Split('\t');if(parts.Length!=2)continue;labels[System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(parts[0]))]=parts[1]=="1";}}catch{}}
 void SaveLabels(){if(fixture)return;string temp=config+".tmp";File.WriteAllLines(temp,labels.Select(v=>Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(v.Key))+"\t"+(v.Value?"1":"0")));if(File.Exists(config))File.Replace(temp,config,null);else File.Move(temp,config);}
 string Asset(string key){
  if(key=="windis")return Path.Combine(root,"assets","brand","WinDis-256.png");
  string path=Path.Combine(root,"assets","icons-macos27",key+".png");
  if(File.Exists(path))return path;
  path=Path.Combine(root,"assets","icons-v3",key+"@2x.png");
  return File.Exists(path)?path:Path.Combine(root,"assets","icons-v2",key+".png");
 }
 ImageSource BitmapFile(string file){try{var b=new BitmapImage();b.BeginInit();b.DecodePixelWidth=160;b.CacheOption=BitmapCacheOption.OnLoad;b.UriSource=new Uri(file);b.EndInit();b.Freeze();return b;}catch{return null;}}
 ImageSource ShellArt(string path){IShellItemImageFactory factory=null;IntPtr bmp=IntPtr.Zero;try{var iid=typeof(IShellItemImageFactory).GUID;if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out factory)!=0)return null;if(factory.GetImage(new SIZE{cx=192,cy=192},4|1,out bmp)!=0||bmp==IntPtr.Zero)return null;var b=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());b.Freeze();return b;}catch{return null;}finally{if(bmp!=IntPtr.Zero)DeleteObject(bmp);if(factory!=null)Marshal.ReleaseComObject(factory);}}
 string LinkTarget(string path){try{Type t=Type.GetTypeFromProgID("WScript.Shell");object sh=Activator.CreateInstance(t);object link=t.InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,sh,new object[]{path});string target=(string)link.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,link,null);Marshal.FinalReleaseComObject(link);Marshal.FinalReleaseComObject(sh);return target??"";}catch{return "";}}
 Entry Make(string p,FileAttributes attributes,long stamp){
  bool folder=(attributes&FileAttributes.Directory)!=0;string name=Path.GetFileName(p);string ext=Path.GetExtension(p).ToLowerInvariant();bool shortcut=!folder&&(ext==".lnk"||ext==".url");string t=ext==".lnk"?LinkTarget(p):p;
  string art=folder?"folder":null;
  if(shortcut&&Directory.Exists(t)){art="folder";folder=true;}
  if(!folder&&String.Equals(t,Path.Combine(root,"WinDis.exe"),StringComparison.OrdinalIgnoreCase))art="windis";
  bool app=!folder&&(shortcut||ext==".exe")&&(art!=null||Path.GetExtension(t).Equals(".exe",StringComparison.OrdinalIgnoreCase));
  return new Entry{Path=p,Key=p,Name=shortcut?Path.GetFileNameWithoutExtension(p):name,Folder=folder,App=app,Art=art??"",Graphic=null,Attributes=attributes,Version=stamp};
 }
 IEnumerable<Entry> GetEntries(){
  var ret=new List<Entry>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  foreach(string d in dirs){try{foreach(string p in Directory.EnumerateFileSystemEntries(d)){try{
    var a=File.GetAttributes(p);if((a&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;seen.Add(p);
    string ext=Path.GetExtension(p);long stamp=(ext.Equals(".lnk",StringComparison.OrdinalIgnoreCase)||ext.Equals(".url",StringComparison.OrdinalIgnoreCase))?File.GetLastWriteTimeUtc(p).Ticks:0;
    Entry cached;
    if(!entryCache.TryGetValue(p,out cached)||cached.Attributes!=a||cached.Version!=stamp){cache.Remove(p);cached=Make(p,a,stamp);entryCache[p]=cached;}
    ret.Add(cached);
  }catch{}}}catch{}}
  foreach(var stale in entryCache.Keys.Where(k=>!seen.Contains(k)).ToArray()){entryCache.Remove(stale);cache.Remove(stale);}
  ret.Add(new Entry{Key="shell:MyComputerFolder",Name="Мой компьютер",Computer=true,App=false,Art="computer",Path="shell:MyComputerFolder"});
  ret.Add(new Entry{Key="shell:RecycleBinFolder",Name="Корзина",Trash=true,App=true,Art="trash",Path="shell:RecycleBinFolder"});
  return ret.OrderByDescending(e=>e.Folder).ThenBy(e=>e.Trash).ThenBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase);
 } ImageSource Graphic(Entry e){ImageSource img;string k=e.Art!=""?"asset:"+e.Art:e.Path; if(cache.TryGetValue(k,out img))return img;
  if(e.Art!="")img=BitmapFile(Asset(e.Art));else{string source=e.Path;if(Path.GetExtension(source).Equals(".lnk",StringComparison.OrdinalIgnoreCase)){string target=LinkTarget(source);if(target!=""&&File.Exists(target))source=target;else source="";}img=source!=""?ShellArt(source):null;}
  if(img==null)img=BitmapFile(Asset(e.Folder?"folder":"file"));if(img!=null)cache[k]=img;return img;
 }
 bool Label(Entry e){bool b;return labels.TryGetValue(e.Key,out b)?b:e.Art=="windis"||!(e.App||e.Trash);}
 void Refresh(){if(boxing||dragTile!=null||oleDockDrag||board!=null&&board.Dragging){debounce.Stop();debounce.Start();return;}var items=DesktopEntries().ToList();lastCount=items.Count;string sig=(gridEnabled?"grid|":"free|")+String.Join("|",items.Select(e=>e.Key+"="+(e.Stack==null?"":e.Name+e.Stack[0].Key+e.Stack[0].Version)+Label(e)+"@"+Display(e)+":"+e.Art+":"+e.Version+":"+e.App+":"+e.Folder));if(sig==signature)return;signature=sig;
  FitBoard(items.Count);
  selectionTiles.Clear();tileItems.Clear();placed.Clear();placedMonitor.Clear();overflow=0;foreach(var panel in panels.Values)panel.Children.Clear();
  bool changed=false;foreach(var e in items.OrderByDescending(a=>primaryPriority.Contains(a.Key)).ThenByDescending(a=>layout.ContainsKey(a.Key))){
    string monitor=Display(e);Slot slot;Rect? r=null;
    if(layout.TryGetValue(e.Key,out slot)){var p=panels[monitor];Rect want=Bound(monitor,new Point(slot.X*Math.Max(0,p.Width-TileW),slot.Y*Math.Max(0,p.Height-TileH)));if(gridEnabled)r=NearestCell(monitor,want.Location,e.Key);else if(Fits(monitor,want,e.Key))r=want;}
    if(!r.HasValue)r=FirstFree(monitor,e.Key);
    if(!r.HasValue){foreach(string other in panels.Keys){r=FirstFree(other,e.Key);if(r.HasValue){monitor=other;break;}}}
    if(!r.HasValue){overflow++;continue;}
    // Temporary avoidance must not move the saved layout when widgets are hidden again.
    if(slot!=null&&(stacks||board!=null&&board.HasCards)){
      placed[e.Key]=r.Value;placedMonitor[e.Key]=monitor;
    }else{
    var before=slot;bool hadPrimarySlot=primaryLayouts.ContainsKey(PrimaryLayoutKey(monitor,e.Key));SetSlot(e.Key,monitor,r.Value);var after=layout[e.Key];if(before==null||!hadPrimarySlot||before.Monitor!=after.Monitor||Math.Abs(before.X-after.X)>1e-8||Math.Abs(before.Y-after.Y)>1e-8)changed=true;}
    e.Graphic=Graphic(e);var tile=Tile(e);Canvas.SetLeft(tile,r.Value.X);Canvas.SetTop(tile,r.Value.Y);panels[monitor].Children.Add(tile);
  }
  selection.IntersectWith(placed.Keys);
  if(changed)SaveLayout();
 }
 Border Tile(Entry e){var b=new Border{Width=TileW,Height=TileH,CornerRadius=new CornerRadius(10),Margin=new Thickness(0),Background=new SolidColorBrush(Color.FromArgb(1,0,0,0)),Cursor=Cursors.Hand,FlowDirection=FlowDirection.LeftToRight,ToolTip=e.Name};System.Windows.Automation.AutomationProperties.SetName(b,e.Name);
  var st=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
  var im=new Image{Source=e.Graphic,Width=80,Height=80,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,0,4)};RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);if(e.Stack!=null)st.Children.Add(StackGlyph(e));else if(e.App&&!e.Trash){im.Width=im.Height=76;im.Margin=new Thickness(0);var art=Liquid.AppIcon(im,e.Name,76,e.Art=="windis");art.Margin=new Thickness(0,1,0,7);st.Children.Add(art);}else st.Children.Add(im);
  var text=new TextBlock{Text=e.Name,FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.Wrap,LineHeight=16,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,MaxHeight=32,MaxWidth=128,Visibility=Label(e)?Visibility.Visible:Visibility.Hidden};
  text.Effect=new DropShadowEffect{BlurRadius=4,ShadowDepth=1,Opacity=.85,Color=Colors.Black};st.Children.Add(text);b.Child=st;b.Tag="WinDisTile";

  b.MouseLeftButtonDown+=(s,a)=>StartDrag(b,e,a);b.MouseMove+=(s,a)=>MoveDrag(b,a);b.MouseLeftButtonUp+=(s,a)=>FinishDrag(b,a);b.LostMouseCapture+=(s,a)=>CancelDrag(b);
  if(e.Stack!=null)return WireStack(b,e);
  var menu=new ContextMenu{PlacementTarget=b};Menu(menu,"Открыть",()=>Open(e));if(!e.Trash&&!e.Computer)Menu(menu,"Показать в Проводнике",()=>Launch("explorer.exe","/select,\""+e.Path+"\""));Menu(menu,Label(e)?"Скрыть подпись":"Показать подпись",()=>{labels[e.Key]=!Label(e);SaveLabels();Refresh();});Menu(menu,"Вернуть автоматическую позицию",()=>ResetPosition(e));Menu(menu,"Выровнять все значки",()=>AlignAll());GridMenu(menu);if(panels.Count>1)Menu(menu,"На другой монитор",()=>MoveTile(e));if(!e.Trash&&!e.Computer){
    menu.Items.Add(new Separator());
    var remove=new MenuItem{Header=!e.Folder&&RemovalMenu.IsLink(e.Path)?RemovalMenu.Only:"Удалить…",Foreground=new SolidColorBrush(Color.FromRgb(255,136,137))};
    remove.Click+=delegate{menu.IsOpen=false;if(!fixture&&!probe)RemovalMenu.Open(e.Path,false,()=>{if(!closing)Refresh();});};menu.Items.Add(remove);
    if(!e.Folder&&RemovalMenu.Candidate(e.Path)){
      var full=new MenuItem{Header=RemovalMenu.Full,Foreground=new SolidColorBrush(Color.FromRgb(255,136,137))};
      full.Click+=delegate{menu.IsOpen=false;if(!fixture&&!probe)RemovalMenu.Open(e.Path,true,()=>{if(!closing)Refresh();});};menu.Items.Add(full);
    }
  }
  menu.Items.Add(new Separator());Menu(menu,"Отключить значки WinDis",()=>Close());menu.Opened+=(s,a)=>menuOpen=true;menu.Closed+=(s,a)=>menuOpen=false;WireSelection(b,e,menu);WinDisMenuTheme.Apply(menu,true);b.ContextMenu=menu;return b;}
 void Menu(ContextMenu m,string caption,Action action){var i=new MenuItem{Header=caption};i.Click+=(s,e)=>{m.IsOpen=false;action();};m.Items.Add(i);}
 static string TrashTarget(string projectRoot){string f=Path.Combine(projectRoot,"Trash","WinDis.Trash.exe");return File.Exists(f)?f:"shell:RecycleBinFolder";} void Open(Entry e){if(fixture)return;if(e.Trash){string bin=TrashTarget(root);if(bin=="shell:RecycleBinFolder")Launch("explorer.exe","shell:RecycleBinFolder");else Launch(bin,"");return;}if(e.Computer){string f=Path.Combine(root,"Finder","WinDisFinder.exe");if(File.Exists(f)){Launch(f,"--computer");return;}}if(e.Folder&&!Path.GetExtension(e.Path).Equals(".lnk",StringComparison.OrdinalIgnoreCase)){string finder=Path.Combine(root,"Finder","WinDisFinder.exe");if(File.Exists(finder)){Launch(finder,"\""+e.Path+"\"");return;}}Launch(e.Path,"");}
 void Launch(string path,string arg){if(fixture){fixtureLaunches.Add(path);return;}try{Process.Start(new ProcessStartInfo(path,arg){UseShellExecute=true});}catch{System.Media.SystemSounds.Beep.Play();}}
 void Capture(string p){UpdateLayout();var bmp=new RenderTargetBitmap((int)Width,(int)Height,96,96,PixelFormats.Pbgra32);bmp.Render((Visual)Content);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(p))enc.Save(f);}
 [STAThread]static int Main(string[] args){if(args.Length==2&&args[0]=="--app-widgets")return ShowAppPanel(args[1]);if(args.Length==1&&args[0]=="--verify-active")return SignalCommand(InspectEvent);if(args.Length==1&&args[0]=="--gesture-test")return WidgetBoard.MotionProfile(Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","..")));if(args.Length==1&&args[0]=="--widget-lab")return InteractiveCards();if(args.Length==1&&(args[0]=="--media-test"||args[0]=="--weather-test"))return WidgetBoard.ProbeSources(Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","..")),args[0]=="--weather-test");if(args.Length==1&&args[0]=="--widgets")return SignalCommand(WidgetsEvent);if(args.Length==1&&args[0]=="--widgets-test")return TestWidgets();if(args.Length==1&&args[0]=="--align")return SignalCommand(AlignEvent);if(args.Length==1&&args[0]=="--toggle-grid")return SignalCommand(ToggleEvent);bool test=args.Length==2&&args[0]=="--fixture";bool probe=args.Length==1&&args[0]=="--probe";bool created;using(var m=new System.Threading.Mutex(true,test?"Local\\WinDisDesktopIconsPrimaryFixture":probe?"Local\\WinDisDesktopIconsPrimaryProbe":"Local\\WinDisDesktopIcons",out created)){if(!created)return 0;
  var app=new Application();var w=new DesktopIcons(test,test?args[1]:null,probe);
  if(test){w.Loaded+=(s,e)=>{try{if(w.panels.Count!=1)throw new Exception("Primary panel count failed");
var primaryRect=new System.Drawing.Rectangle(0,0,1920,1080);var secondaryRect=new System.Drawing.Rectangle(-1920,0,1920,1080);
if(!InsideBounds(primaryRect,1919,1079)||InsideBounds(primaryRect,-1,50)||!InsideBounds(secondaryRect,-1919,50))throw new Exception("Primary/negative-secondary geometry failed");
if(PrimaryLayoutKey("displayA","same") == PrimaryLayoutKey("displayB","same"))throw new Exception("Per-primary layout keys collided");string primaryFixtureLink=Path.Combine(args[1],"Demo.lnk");
if(w.legacyLayout.ContainsKey(primaryFixtureLink)){var saved=w.legacyLayout[primaryFixtureLink];var actual=w.placed[primaryFixtureLink];if(!w.primaryPriority.Contains(primaryFixtureLink)||Math.Abs(actual.X-saved.X*(w.panels["fixture"].Width-TileW))>0.01||Math.Abs(actual.Y-saved.Y*(w.panels["fixture"].Height-TileH))>0.01)throw new Exception("Primary legacy slot displaced by secondary preference");}w.Capture(Path.Combine(args[1],"preview.png"));w.VerifyBox(args[1]);w.Refresh();int count=w.lastCount;var first=w.GetEntries().First(x=>x.Folder);var occupied=w.placed.First(x=>x.Key!=first.Key).Value;if(w.PlaceDrop(first.Key,"fixture",occupied.Location))throw new Exception("Overlap accepted");var desired=new Point(280,70);if(!w.PlaceDrop(first.Key,"fixture",desired))throw new Exception("Free drop refused");w.signature="";w.Refresh();Rect moved=w.placed[first.Key];if(Math.Abs(moved.X-desired.X)>0.01||Math.Abs(moved.Y-desired.Y)>0.01)throw new Exception("Drop position incorrect");w.layout.Clear();w.LoadLayout();w.signature="";w.Refresh();moved=w.placed[first.Key];if(Math.Abs(moved.X-desired.X)>0.01||Math.Abs(moved.Y-desired.Y)>0.01)throw new Exception("Position not restored");var clamped=w.Bound("fixture",new Point(-9999,9999));if(clamped.X!=0||clamped.Bottom>w.panels["fixture"].Height)throw new Exception("Clamp failed");w.Capture(Path.Combine(args[1],"drag-preview.png"));w.Refresh();count=w.lastCount;
w.SetGrid(true);if(!w.gridEnabled||!w.placed.All(v=>w.IsCell(w.placedMonitor[v.Key],v.Value)))throw new Exception("Grid align failed");
w.gridEnabled=false;w.LoadGrid();if(!w.gridEnabled)throw new Exception("Grid persistence failed");
if(!w.PlaceDrop(first.Key,"fixture",new Point(280,70)))throw new Exception("Grid drop failed");if(!w.IsCell("fixture",w.placed[first.Key]))throw new Exception("Grid missed cell");w.signature="";w.Refresh();var snapped=w.placed[first.Key];
foreach(var pair in w.placed)if(!w.Fits(w.placedMonitor[pair.Key],pair.Value,pair.Key))throw new Exception("Grid overlap");
w.Capture(Path.Combine(args[1],"grid-preview.png"));w.Refresh();count=w.lastCount;w.SetGrid(false);w.gridEnabled=true;w.LoadGrid();if(w.gridEnabled)throw new Exception("Grid off persistence failed");if(w.placed[first.Key]!=snapped)throw new Exception("Grid off moved icon");var item=w.GetEntries().First(x=>x.Folder);var cachedItem=w.GetEntries().First(x=>x.Key==item.Key);if(!Object.ReferenceEquals(item,cachedItem))throw new Exception("Unchanged entry cache failed");var linkItem=w.GetEntries().First(x=>x.Name=="Demo");File.SetLastWriteTimeUtc(linkItem.Path,DateTime.UtcNow.AddSeconds(5));var refreshedLink=w.GetEntries().First(x=>x.Name=="Demo");if(Object.ReferenceEquals(linkItem,refreshedLink)||linkItem.Version==refreshedLink.Version)throw new Exception("Shortcut metadata invalidation failed");if(!w.Label(item))throw new Exception("Folder default");var trash=w.GetEntries().First(x=>x.Trash);if(w.Label(trash))throw new Exception("Trash default");
if(w.EligibleDockEntry(trash)||!w.EligibleDockEntry(item))throw new Exception("Dock handoff folder/virtual eligibility");
var appLink=w.GetEntries().First(x=>x.Name=="Demo");var textFile=w.GetEntries().First(x=>x.Name=="Notes.txt");
if(!w.EligibleDockEntry(appLink)||w.EligibleDockEntry(textFile))throw new Exception("Dock handoff lnk/document eligibility");if(TrashTarget(args[1])!="shell:RecycleBinFolder")throw new Exception("Native Trash fallback failed");string actualTrash=TrashTarget(w.root);if(actualTrash=="shell:RecycleBinFolder"||!File.Exists(actualTrash))throw new Exception("Custom Trash route failed");var appEntry=w.GetEntries().First(x=>x.Name=="Demo");if(w.Label(appEntry)||!appEntry.App)throw new Exception("App default");w.labels[trash.Key]=true;if(!w.Label(trash))throw new Exception("Label toggle");w.Watch();File.WriteAllText(Path.Combine(args[1],"future.txt"),"fixture");
int rightMessagePoint=(20<<16)|20;PostMessage(w.hwnd,0x204,new IntPtr(2),new IntPtr(rightMessagePoint));PostMessage(w.hwnd,0x205,IntPtr.Zero,new IntPtr(rightMessagePoint));var verify=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1.6)};verify.Tick+=(a,b)=>{verify.Stop();try{if(w.lastCount!=count+1)throw new Exception("Watcher did not refresh");
if(w.backgroundMenu==null||!w.backgroundMenu.IsOpen)throw new Exception("Posted native background RMB did not open menu");
var align=w.backgroundMenu.Items.OfType<MenuItem>().FirstOrDefault();var toggle=w.backgroundMenu.Items.OfType<MenuItem>().FirstOrDefault(i=>i.IsCheckable);
if(align==null||toggle==null||toggle.IsChecked!=w.gridEnabled)throw new Exception("Context commands absent or bad checked state");
WinDisMenuTheme.Render(w.backgroundMenu,Path.Combine(args[1],"background-menu.png"));
var tile=w.panels.Values.SelectMany(p=>p.Children.Cast<UIElement>()).OfType<Border>().First(t=>t.ContextMenu.Items.OfType<MenuItem>().Any(i=>(string)i.Header==RemovalMenu.Only));
if(!tile.ContextMenu.Items.OfType<MenuItem>().Any(i=>(string)i.Header==RemovalMenu.Full)||!RemovalMenu.Root.TrimEnd('\\').Equals(w.root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))throw new Exception("Missing full shortcut removal command");
WinDisMenuTheme.Render(tile.ContextMenu,Path.Combine(args[1],"tile-menu.png"));
toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));if(!w.gridEnabled)throw new Exception("RMB grid command failed");
w.OpenBackgroundMenu();align=w.backgroundMenu.Items.OfType<MenuItem>().First();align.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));if(!w.placed.All(v=>w.IsCell(w.placedMonitor[v.Key],v.Value)))throw new Exception("RMB align command failed");w.OpenBackgroundMenu();var display=w.backgroundMenu.Items.OfType<MenuItem>().FirstOrDefault(x=>(x.Header as string)=="Параметры экрана");var personalization=w.backgroundMenu.Items.OfType<MenuItem>().FirstOrDefault(x=>(x.Header as string)=="Персонализация");if(display==null||personalization==null)throw new Exception("Desktop settings menu routes missing");display.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));personalization.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));if(!w.fixtureLaunches.SequenceEqual(new[]{"ms-settings:display","ms-settings:personalization"}))throw new Exception("Desktop settings URI route failed");
w.CheckStacks();w.VerifyBoard();File.WriteAllText(Path.Combine(args[1],"test-result.txt"),"PASS: virtual desktop stacks, free drag, overlap rejected, clamp, layout reload, nearest grid alignment, grid drop, grid toggle persistent on/off, no overlap, labels, watched future entry, background native RMB menu and commands, custom/native Trash routing, rounded dark background/tile menus, synthetic Dock handoff eligibility, unchanged metadata reuse and shortcut invalidation, standard display/personalization URI routes (stub), primary-only panel/negative-secondary bounds and independent per-primary keys and preserved primary slot precedence");}catch(Exception x){File.WriteAllText(Path.Combine(args[1],"test-result.txt"),x.ToString());}finally{w.Close();}};verify.Start();return;}catch(Exception x){File.WriteAllText(Path.Combine(args[1],"test-result.txt"),x.ToString());w.Close();}};}
  app.Run(w);if(test){var report=Path.Combine(args[1],"test-result.txt");if(!File.Exists(report)||!File.ReadAllText(report).StartsWith("PASS"))return 1;}}return 0;}
}



















static class WinDisMenuTheme
{
 static SolidColorBrush Brush(byte r,byte g,byte b){return new SolidColorBrush(Color.FromRgb(r,g,b));}
 public static void Apply(ContextMenu menu,bool checks){
  menu.Background=Brushes.Transparent;menu.Foreground=Brush(240,241,244);menu.FontFamily=new FontFamily("Segoe UI");menu.FontSize=14;menu.FontWeight=FontWeights.Normal;
  menu.BorderThickness=new Thickness(0);menu.Padding=new Thickness(0);menu.HasDropShadow=false;menu.SnapsToDevicePixels=true;menu.UseLayoutRounding=true;
  TextOptions.SetTextFormattingMode(menu,TextFormattingMode.Display);TextOptions.SetTextRenderingMode(menu,TextRenderingMode.Grayscale);
  var root=new FrameworkElementFactory(typeof(Border));root.SetValue(Border.BackgroundProperty,Brush(41,43,49));root.SetValue(Border.BorderBrushProperty,Brush(72,75,84));root.SetValue(Border.BorderThicknessProperty,new Thickness(1));root.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));root.SetValue(Border.PaddingProperty,new Thickness(6));
  var presenter=new FrameworkElementFactory(typeof(ItemsPresenter));root.AppendChild(presenter);menu.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=root};
  var row=new FrameworkElementFactory(typeof(Border));row.Name="row";row.SetValue(Border.BackgroundProperty,Brushes.Transparent);row.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));row.SetValue(Border.PaddingProperty,new Thickness(9,5,12,5));row.SetValue(FrameworkElement.MinHeightProperty,30.0);
  var dock=new FrameworkElementFactory(typeof(DockPanel));dock.SetValue(DockPanel.LastChildFillProperty,true);row.AppendChild(dock);
  var tick=new FrameworkElementFactory(typeof(TextBlock));tick.Name="tick";tick.SetValue(TextBlock.TextProperty,"✓");tick.SetValue(TextBlock.ForegroundProperty,Brush(248,249,250));tick.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);tick.SetValue(FrameworkElement.WidthProperty,checks?20.0:0.0);tick.SetValue(UIElement.VisibilityProperty,Visibility.Hidden);tick.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);tick.SetValue(DockPanel.DockProperty,Dock.Left);dock.AppendChild(tick);
  var header=new FrameworkElementFactory(typeof(ContentPresenter));header.SetValue(ContentPresenter.ContentSourceProperty,"Header");header.SetValue(ContentPresenter.RecognizesAccessKeyProperty,true);header.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);dock.AppendChild(header);
  var template=new ControlTemplate(typeof(MenuItem)){VisualTree=row};
  var hover=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,Brush(61,75,101),"row"));template.Triggers.Add(hover);
  var check=new Trigger{Property=MenuItem.IsCheckedProperty,Value=true};check.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"tick"));check.Setters.Add(new Setter(FrameworkElement.WidthProperty,20.0,"tick"));template.Triggers.Add(check);
  var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.42,"row"));template.Triggers.Add(disabled);
  var style=new Style(typeof(MenuItem));style.Setters.Add(new Setter(Control.TemplateProperty,template));style.Setters.Add(new Setter(Control.ForegroundProperty,Brush(240,241,244)));style.Setters.Add(new Setter(Control.FontSizeProperty,14.0));style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty,checks?210.0:178.0));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));style.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
  var sep=new FrameworkElementFactory(typeof(Border));sep.SetValue(Border.BackgroundProperty,Brush(77,80,89));sep.SetValue(FrameworkElement.HeightProperty,1.0);sep.SetValue(FrameworkElement.MarginProperty,new Thickness(8,5,8,5));
  var separatorStyle=new Style(typeof(Separator));separatorStyle.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(Separator)){VisualTree=sep}));
  menu.Resources[typeof(MenuItem)]=style;menu.Resources[typeof(Separator)]=separatorStyle;
  foreach(object child in menu.Items){var item=child as MenuItem;if(item!=null)item.Style=style;var separator=child as Separator;if(separator!=null)separator.Style=separatorStyle;}
 }
 public static void Render(ContextMenu menu,string path){
  menu.ApplyTemplate();menu.Measure(new Size(400,500));var width=Math.Max(1,(int)Math.Ceiling(menu.DesiredSize.Width));var height=Math.Max(1,(int)Math.Ceiling(menu.DesiredSize.Height));
  menu.Arrange(new Rect(0,0,width,height));menu.UpdateLayout();
  var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(menu);byte[] corner=new byte[4],middle=new byte[4];
  bmp.CopyPixels(new Int32Rect(0,0,1,1),corner,4,0);bmp.CopyPixels(new Int32Rect(width/2,4,1,1),middle,4,0);
  if(width<160||height<45||corner[3]>15||middle[3]<200||middle[0]>100||middle[1]>100||middle[2]>100)throw new Exception("Dark rounded menu pixels invalid "+width+"x"+height+", corner="+corner[3]+", center="+middle[0]+","+middle[1]+","+middle[2]+","+middle[3]);
  var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var f=File.Create(path))enc.Save(f);
 }
}
