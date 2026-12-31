using System;
using System.IO;using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using Screen=System.Windows.Forms.Screen;
using Button=System.Windows.Controls.Button;
using Application=System.Windows.Application;
using MessageBox=System.Windows.MessageBox;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
// Hint the glyphs at actual physical pixel size. Cache each run until its text or
// monitor changes. No intermediate scaling in a transparent layered window.
sealed class BarCaption : FrameworkElement
{
    readonly string family;
    readonly System.Drawing.FontStyle style;
    readonly double fontSize;
    Color ink;
    public void SetInk(Color next){if(ink!=next){ink=next;mask=null;InvalidateMeasure();InvalidateVisual();}}
    BitmapSource mask;
    string value;
    double density;
    public string Text {
        get{return value;}
        set{
            if(this.value==value)return;
            this.value=value;mask=null;
            System.Windows.Automation.AutomationProperties.SetName(this,value??"");
            InvalidateMeasure();InvalidateVisual();
        }
    }
    public BarCaption(string label,double size,FontWeight weight,Color color){
        family=weight==FontWeights.Bold?"Segoe UI":"Segoe UI Semibold";
        style=weight==FontWeights.Bold?System.Drawing.FontStyle.Bold:System.Drawing.FontStyle.Regular;
        fontSize=size;ink=color;Text=label;
        VerticalAlignment=VerticalAlignment.Center;HorizontalAlignment=HorizontalAlignment.Center;
        IsHitTestVisible=false;SnapsToDevicePixels=true;UseLayoutRounding=true;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.NearestNeighbor);
    }
    protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi){
        base.OnDpiChanged(oldDpi,newDpi);mask=null;InvalidateMeasure();InvalidateVisual();
    }
    protected override Size MeasureOverride(Size available){
        double scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
        if(mask==null||scale!=density)Build(scale);
        return new Size(mask.PixelWidth/density,mask.PixelHeight/density);
    }
    protected override void OnRender(DrawingContext dc){
        if(mask!=null)dc.DrawImage(mask,new Rect(0,0,mask.PixelWidth/density,mask.PixelHeight/density));
    }
    void Build(double scale){
        density=scale;
        float px=(float)Math.Round(fontSize*scale,MidpointRounding.AwayFromZero);
        using(var font=new System.Drawing.Font(family,px,style,System.Drawing.GraphicsUnit.Pixel))
        using(var format=System.Drawing.StringFormat.GenericTypographic)
        using(var src=new System.Drawing.Bitmap((int)(px*Math.Max(1,value.Length+2)),(int)(px*2+6),System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
            int w,h;
            using(var g=System.Drawing.Graphics.FromImage(src)){
                g.Clear(System.Drawing.Color.White);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.TextContrast=3;
                const System.Windows.Forms.TextFormatFlags flags=System.Windows.Forms.TextFormatFlags.NoPadding|
                    System.Windows.Forms.TextFormatFlags.SingleLine|System.Windows.Forms.TextFormatFlags.NoPrefix;
                var m=System.Windows.Forms.TextRenderer.MeasureText(g,value,font,src.Size,flags);
                w=Math.Min(src.Width,Math.Max(1,m.Width+4));
                h=Math.Min(src.Height,Math.Max(1,m.Height+2));
                System.Windows.Forms.TextRenderer.DrawText(g,value,font,new System.Drawing.Point(2,1),System.Drawing.Color.Black,System.Drawing.Color.White,flags);
            }
            var data=src.LockBits(new System.Drawing.Rectangle(0,0,src.Width,src.Height),
                System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            byte[] raw=new byte[data.Stride*h],pixels=new byte[w*h*4];
            int stride=data.Stride;
            try{Marshal.Copy(data.Scan0,raw,0,raw.Length);}finally{src.UnlockBits(data);}
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int k=(y*w+x)*4,j=y*stride+x*4;
                // Keep ClearType's fitted stems, attenuate colour fringes on translucent material.
                int mono=(raw[j]+2*raw[j+1]+raw[j+2]+2)/4;
                double sub=ink.R<120?0.5:0;
                double t=(255-mono)/255.0;
                int a=(int)Math.Round(255*Math.Max(0,Math.Min(1,0.5+(t-0.5)*1.04)));
                int lo=Math.Min(raw[j],Math.Min(raw[j+1],raw[j+2]));
                int extra=(int)Math.Min(255-a,Math.Round((mono-lo)*sub));
                pixels[k+3]=(byte)(a+extra);
                for(int c=0;c<3;c++){
                    int ch=c==0?ink.B:c==1?ink.G:ink.R;
                    double edge=extra+(raw[j+c]-mono)*sub;
                    pixels[k+c]=(byte)Math.Max(0,Math.Min(a+extra,Math.Round(ch*a/255.0+edge*.72)));
                }
            }
            mask=BitmapSource.Create(w,h,96*scale,96*scale,PixelFormats.Pbgra32,null,pixels,w*4);
            mask.Freeze();
        }
    }
}

public partial class TopBar : Window {
 [StructLayout(LayoutKind.Sequential)] struct RECT {public int L,T,R,B;}
 [StructLayout(LayoutKind.Sequential)] struct APPBARDATA {public int cbSize;public IntPtr hWnd;public uint uCallbackMessage;public uint uEdge;public RECT rc;public IntPtr lParam;}
 [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint op, ref APPBARDATA data);
 [StructLayout(LayoutKind.Sequential)] struct POINT{public int X,Y;}[DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);[DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);[DllImport("user32.dll")] static extern int GetSystemMetrics(int index);[DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);[DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);[DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int count,[Out] IntPtr[] layouts);[DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr wp,IntPtr lp);[DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);[DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);[StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO{public uint cbSize,flags;public IntPtr active,focus,capture,menuOwner,moveSize,caret;public RECT caretRect;}[DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref GUITHREADINFO info);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT rc);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h); [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder s,int n);
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
 [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
 [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
 readonly string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
 readonly bool demo,testing;readonly System.Collections.Generic.List<string> launchLog=new System.Collections.Generic.List<string>();readonly uint ownPid=(uint)Process.GetCurrentProcess().Id;
 readonly DispatcherTimer timer=new DispatcherTimer();readonly DispatcherTimer layoutTimer=new DispatcherTimer();readonly DispatcherTimer desktopHealthTimer=new DispatcherTimer();readonly System.Collections.Generic.Queue<DateTime> recoverAttempts=new System.Collections.Generic.Queue<DateTime>();int missingEpisodeAttempts;string lastHealthMode="";
 readonly System.Collections.Generic.List<Button> glyphButtons=new System.Collections.Generic.List<Button>();BarCaption clock,layoutText;Border layoutBadge;Button layoutButton,trayButton;ContextMenu layoutMenu,brandMenu;Button brandButton;long lastLayout=-1;long testRequestedLayout=-1;LayoutTarget lastTarget;DateTime lastTargetAt;IntPtr lastLayoutForeground,lastFullscreenForeground;long lastMinute=-1;DateTime nextClassCheck=DateTime.MinValue;bool lastFullscreenDesktop;static readonly CultureInfo ClockCulture=CultureInfo.GetCultureInfo("ru-RU");readonly System.Collections.Generic.Dictionary<string,Process> ownProcessCache=new System.Collections.Generic.Dictionary<string,Process>(StringComparer.OrdinalIgnoreCase);class LayoutTarget{public IntPtr Root,Focus;public uint Thread,Pid;}
 IntPtr hwnd;
 uint msg,taskbarMsg;
 bool registered, positioning, full;
 const uint ABM_NEW=0,ABM_REMOVE=1,ABM_QUERYPOS=2,ABM_SETPOS=3;
 static readonly Brush White=new SolidColorBrush(Color.FromRgb(12,16,24)); // high-contrast ink on light material
 public TopBar(bool preview,bool testMode=false) {
   demo=preview;testing=testMode;Title="WinDis — меню";WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;ShowInTaskbar=false; ShowActivated=false;Topmost=true; Background=Brushes.Transparent; FontFamily=new FontFamily("Segoe UI"); FontSize=14;UseLayoutRounding=true;SnapsToDevicePixels=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);TextOptions.SetTextHintingMode(this,TextHintingMode.Fixed);Width=SystemParameters.PrimaryScreenWidth;Height=28;Left=0;Top=0;
   // A single alpha step keeps the appbar clickable, without a visible strip.
   var tint=new SolidColorBrush(Color.FromArgb(1,255,255,255));
   var bg=new Border{Background=tint,BorderThickness=new Thickness(0)};
   var grid=new Grid();bg.Child=grid; grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var left=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
   var brand=MakeButton("WinDis",null);brand.FontWeight=FontWeights.Bold;var menu=new System.Windows.Controls.ContextMenu{Background=new SolidColorBrush(Color.FromRgb(248,248,250)),Foreground=White,FontSize=14};
   Item(menu,"Настройки WinDis",()=>OpenSettings());Item(menu,"Проводник Windows",()=>Launch("explorer.exe","shell:MyComputerFolder"));WinDisMenuTheme.Apply(menu,false);brandMenu=menu;brandButton=brand;brand.ContextMenu=menu;AttachDismissal(menu,brand);brand.Click+=(s,e)=>{Toggle(brand,menu);};brand.PreviewMouseRightButtonUp+=(s,e)=>{if(menu.IsOpen){menu.IsOpen=false;e.Handled=true;}};
   SetBrand(brand);left.Children.Add(brand);BuildMenus(left);Fit(Width);SizeChanged+=delegate{Fit(ActualWidth);};
   Grid.SetColumn(left,0);grid.Children.Add(left);
   var right=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)};
   var tray=TrayChevron();tray.ToolTip="Запущенные приложения";trayButton=tray;System.Windows.Automation.AutomationProperties.SetName(tray,"Скрытые приложения");right.Children.Add(tray);

   layoutText=new BarCaption("—",11,FontWeights.Bold,Colors.White);
   layoutBadge=new Border{Width=24,Height=18,CornerRadius=new CornerRadius(4),Margin=new Thickness(0),VerticalAlignment=VerticalAlignment.Center,Background=new SolidColorBrush(Color.FromArgb(232,15,19,30)),Child=layoutText,Focusable=false,ToolTip="Раскладка клавиатуры активного окна"};
   System.Windows.Automation.AutomationProperties.SetName(layoutBadge,"Раскладка клавиатуры");layoutButton=MakeButton("",()=>OpenLayoutMenu());layoutButton.Width=34;layoutButton.Height=26;layoutButton.Padding=new Thickness(0);layoutButton.Margin=new Thickness(1,0,1,0);layoutButton.Content=layoutBadge;layoutButton.ToolTip=layoutBadge.ToolTip;System.Windows.Automation.AutomationProperties.SetName(layoutButton,"Раскладка клавиатуры");right.Children.Add(layoutButton);right.Children.Add(GlyphButton("Сеть","network",()=>OpenNetwork())); StatusStrip(right);
   clock=new BarCaption("",14.7,FontWeights.SemiBold,Color.FromRgb(12,16,24));var date=MakeButton("",LaunchNotifications);date.Padding=new Thickness(7,2,5,2);date.Content=clock;date.ToolTip="Уведомления";System.Windows.Automation.AutomationProperties.SetName(date,"Дата и уведомления");right.Children.Add(date);Grid.SetColumn(right,2);grid.Children.Add(right); Content=bg;
   SourceInitialized+=(s,e)=>{hwnd=new WindowInteropHelper(this).Handle;int style=GetWindowLong(hwnd,-20);SetWindowLong(hwnd,-20,style|0x80|0x08000000|(testing?0x20:0));msg=RegisterWindowMessage("WinDisTopBar.AppBar");taskbarMsg=RegisterWindowMessage("TaskbarCreated");HwndSource.FromHwnd(hwnd).AddHook(WndProc);if(!testing&&!demo){searchKey=RegisterHotKey(hwnd,SearchHotkey,0x4003,0x20);overviewKey=RegisterHotKey(hwnd,OverviewHotkey,0x4003,0x4D);}if(!testing)Position();};
   Loaded+=(s,e)=>{if(!testing)Position();ApplyContrast();}; Closed+=(s,e)=>{if(overviewKey)UnregisterHotKey(hwnd,OverviewHotkey);if(searchKey)UnregisterHotKey(hwnd,SearchHotkey);timer.Stop();layoutTimer.Stop();desktopHealthTimer.Stop();ClearOwnProcesses();if(registered){var d=Data();SHAppBarMessage(ABM_REMOVE,ref d);registered=false;}};
   timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=(s,e)=>Tick();timer.Start();Tick();layoutTimer.Interval=TimeSpan.FromMilliseconds(350);layoutTimer.Tick+=(s,e)=>UpdateKeyboardLayout();layoutTimer.Start();UpdateKeyboardLayout();if(!demo&&!testing){desktopHealthTimer.Interval=TimeSpan.FromSeconds(10);desktopHealthTimer.Tick+=(s,e)=>CheckDesktopHealth();desktopHealthTimer.Start();}
 }
 // HKL's low word is the language identifier; never inspect keystrokes or alter layouts.
 public static string KeyboardTag(long hkl){
   int id=(int)(hkl&0xffff);int primary=id&0x3ff;
   if(id==0)return "—";
   if(primary==0x19)return "РУ";
   if(primary==0x09)return "EN";
   try{string iso=CultureInfo.GetCultureInfo(id).TwoLetterISOLanguageName;
     if(!String.IsNullOrEmpty(iso)&&iso.Length==2&&iso!="iv")return iso.ToUpperInvariant();
   }catch(CultureNotFoundException){}
   return "—";
 }
 static string KeyboardName(long hkl){
   int id=(int)(hkl&0xffff);
   if(id==0)return "не удалось определить";
   try{return CultureInfo.GetCultureInfo(id).DisplayName;}catch(CultureNotFoundException){return "неизвестный язык";}
 }
 public static long ReadForegroundLayout(){
   IntPtr fg=GetForegroundWindow();if(fg==IntPtr.Zero)return 0;
   uint pid;uint thread=GetWindowThreadProcessId(fg,out pid);if(thread==0)return 0;
   return GetKeyboardLayout(thread).ToInt64();
 }
 LayoutTarget CurrentTarget(){
   IntPtr fg=GetForegroundWindow();if(fg==IntPtr.Zero)return null;uint pid;uint thread=GetWindowThreadProcessId(fg,out pid);if(thread==0||pid==ownPid)return null;
   return BuildTarget(fg,thread,pid);
 }
 LayoutTarget BuildTarget(IntPtr fg,uint thread,uint pid){
   IntPtr root=GetAncestor(fg,2);if(root==IntPtr.Zero)root=fg;IntPtr focus=FocusFor(root,thread,pid);
   return new LayoutTarget{Root=root,Focus=focus,Thread=thread,Pid=pid};
 } static bool TargetValid(IntPtr h,uint thread,uint pid){if(h==IntPtr.Zero||!IsWindow(h))return false;uint actual;uint t=GetWindowThreadProcessId(h,out actual);return t==thread&&actual==pid;}
 static IntPtr FocusFor(IntPtr root,uint thread,uint pid){
   var info=new GUITHREADINFO{cbSize=(uint)Marshal.SizeOf(typeof(GUITHREADINFO))};
   if(GetGUIThreadInfo(thread,ref info)&&TargetValid(info.focus,thread,pid)&&GetAncestor(info.focus,2)==root)return info.focus;
   return TargetValid(root,thread,pid)?root:IntPtr.Zero;
 }
 public static IntPtr[] LoadedLayouts(){
   int n=GetKeyboardLayoutList(0,null);if(n<=0)return new IntPtr[0];
   var a=new IntPtr[n];int got=GetKeyboardLayoutList(a.Length,a);
   var list=new System.Collections.Generic.List<IntPtr>();for(int i=0;i<got&&i<a.Length;i++)if(a[i]!=IntPtr.Zero&&!list.Contains(a[i]))list.Add(a[i]);return list.ToArray();
 }
 static string PickerName(long hkl){
   int id=(int)(hkl&0xffff);try{return CultureInfo.GetCultureInfo(id).NativeName;}catch(CultureNotFoundException){return "Неизвестная раскладка";}
 }
 void UpdateKeyboardLayout(){
   // Read the foreground HKL every 250ms for responsiveness, but resolve the
   // root/focused HWND and allocate target metadata only when the foreground changes.
   // The actual picker still captures and validates a fresh target before switching.
   IntPtr fg=GetForegroundWindow();uint pid=0,thread=0;long value=0;
   if(fg!=IntPtr.Zero)thread=GetWindowThreadProcessId(fg,out pid);
   if(pid==ownPid&&lastLayout!=-1)return;
   if(thread!=0&&pid!=ownPid){
     if(lastTarget==null||lastLayoutForeground!=fg||lastTarget.Thread!=thread||lastTarget.Pid!=pid){lastTarget=BuildTarget(fg,thread,pid);lastLayoutForeground=fg;}
     lastTargetAt=DateTime.UtcNow;value=GetKeyboardLayout(thread).ToInt64();
   }
   if(value==lastLayout)return;lastLayout=value;
   layoutText.Text=KeyboardTag(value);layoutBadge.ToolTip="Раскладка активного окна: "+KeyboardName(value)+". Нажми для выбора.";
   layoutButton.ToolTip=layoutBadge.ToolTip;System.Windows.Automation.AutomationProperties.SetName(layoutButton,"Раскладка клавиатуры: "+layoutText.Text);
 } void OpenLayoutMenu(){if(brandMenu!=null)brandMenu.IsOpen=false;if(layoutMenu!=null&&layoutMenu.IsOpen){layoutMenu.IsOpen=false;return;}
   // TopBar is WS_EX_NOACTIVATE. Capture the foreground app before any popup.
   LayoutTarget selectedTarget=CurrentTarget();if(selectedTarget==null&&DateTime.UtcNow-lastTargetAt<TimeSpan.FromSeconds(2))selectedTarget=lastTarget;
   long current=selectedTarget!=null?GetKeyboardLayout(selectedTarget.Thread).ToInt64():lastLayout;
   var loaded=LoadedLayouts();var menu=new ContextMenu{PlacementTarget=layoutButton,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,Background=new SolidColorBrush(Color.FromRgb(248,248,250)),Foreground=White,FontSize=14};
   layoutMenu=menu;
   if(loaded.Length==0){menu.Items.Add(new MenuItem{Header="Windows не вернула список раскладок",IsEnabled=false});}
   var duplicateNames=new System.Collections.Generic.Dictionary<string,int>();
   foreach(var h in loaded){string name=PickerName(h.ToInt64());int count;duplicateNames.TryGetValue(name,out count);duplicateNames[name]=count+1;}
   foreach(var h in loaded){IntPtr chosen=h;long value=h.ToInt64();string name=PickerName(value);
     string label=KeyboardTag(value)+"   "+name;if(duplicateNames[name]>1)label+=" · "+((uint)value).ToString("X8");
     var item=new MenuItem{Header=label,IsCheckable=true,IsChecked=value==current,IsEnabled=testing||selectedTarget!=null,StaysOpenOnClick=false,ToolTip="Раскладка "+((uint)value).ToString("X8")};
     item.Click+=(s,e)=>{menu.IsOpen=false;RequestLayout(selectedTarget,chosen);};menu.Items.Add(item);
   }
   WinDisMenuTheme.Apply(menu,true);AttachDismissal(menu,layoutButton);if(!testing)menu.IsOpen=true;
 }
 void RequestLayout(LayoutTarget target,IntPtr chosen){
   if(testing){testRequestedLayout=chosen.ToInt64();return;}
   // Loaded layouts can change while the menu is open. Do not select an unloaded HKL.
   if(Array.IndexOf(LoadedLayouts(),chosen)<0||target==null||!TargetValid(target.Root,target.Thread,target.Pid)){System.Media.SystemSounds.Beep.Play();return;}
   LayoutTarget foreground=CurrentTarget();uint foregroundPid;GetWindowThreadProcessId(GetForegroundWindow(),out foregroundPid);
   // Abort if another app was activated during selection, instead of changing it.
   if(foreground!=null&&(foreground.Root!=target.Root||foreground.Thread!=target.Thread||foreground.Pid!=target.Pid)){System.Media.SystemSounds.Beep.Play();return;}
   if(foreground==null&&foregroundPid!=ownPid){System.Media.SystemSounds.Beep.Play();return;}
   if(GetKeyboardLayout(target.Thread)==chosen)return;
   IntPtr focus=FocusFor(target.Root,target.Thread,target.Pid);
   if(focus==IntPtr.Zero||!PostMessage(focus,0x0050,IntPtr.Zero,chosen)){System.Media.SystemSounds.Beep.Play();layoutButton.ToolTip="Windows не приняла запрос смены раскладки";return;}
   // WM_INPUTLANGCHANGEREQUEST is only a request. Poll the real foreground HKL
   // rather than optimistically claiming that the target accepted it.
 }
 // ContextMenu on a WS_EX_NOACTIVATE surface cannot rely on focus-loss dismissal.
 // StaysOpen=true deliberately avoids taking capture from other applications.
 // While open only, observe physical button edges; never consume or log mouse/key input.
 static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
 static Rect ScreenBounds(FrameworkElement element){
   try{if(element==null||PresentationSource.FromVisual(element)==null||element.ActualWidth<=0||element.ActualHeight<=0)return Rect.Empty;
     Point a=element.PointToScreen(new Point(0,0));Point b=element.PointToScreen(new Point(element.ActualWidth,element.ActualHeight));return new Rect(a,b);
   }catch{return Rect.Empty;}
 }
 static bool ShouldDismiss(bool leftEdge,Point screen,Rect popup,Rect anchor){
   return leftEdge&&!popup.IsEmpty&&!popup.Contains(screen)&&(anchor.IsEmpty||!anchor.Contains(screen));
 }
 void AttachDismissal(ContextMenu menu,FrameworkElement anchor){
   menu.PlacementTarget=anchor;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.HorizontalOffset=0;menu.VerticalOffset=2;menu.StaysOpen=true;
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
   bool previousLeft=false,previousEsc=false;
   menu.Opened+=(s,e)=>{currentMenu=menu;if(!testing)Liquid.Pop(menu);previousLeft=Down(GetSystemMetrics(23)!=0?2:1);previousEsc=Down(0x1B);if(!testing)timer.Start();};
   menu.Closed+=(s,e)=>{timer.Stop();if(currentMenu==menu)currentMenu=null;};
   timer.Tick+=(s,e)=>{
     if(!menu.IsOpen){timer.Stop();return;}
     bool left=Down(GetSystemMetrics(23)!=0?2:1),escape=Down(0x1B);
     bool leftEdge=left&&!previousLeft,escapeEdge=escape&&!previousEsc;
     previousLeft=left;previousEsc=escape;
     if(escapeEdge){menu.IsOpen=false;return;}
     if(leftEdge){POINT p;if(GetCursorPos(out p)&&ShouldDismiss(true,new Point(p.X,p.Y),ScreenBounds(menu),ScreenBounds(anchor)))menu.IsOpen=false;}
   };
   menu.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape){menu.IsOpen=false;e.Handled=true;}};
 }
 static void Pump(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
 static Button ButtonAncestor(DependencyObject d){while(d!=null){var b=d as Button;if(b!=null)return b;try{d=VisualTreeHelper.GetParent(d);}catch{return null;}}return null;}
 static void TestHit(FrameworkElement content,Button b){
   var p=b.TranslatePoint(new Point(0,0),content);double width=b.ActualWidth,height=b.ActualHeight;
   foreach(Point q in new[]{new Point(p.X+width/2,p.Y+height/2),new Point(p.X+2,p.Y+height/2),new Point(p.X+width-2,p.Y+height/2)})
     {var hit=content.InputHitTest(q) as DependencyObject;if(ButtonAncestor(hit)!=b)throw new Exception("Button InputHitTest failed: "+System.Windows.Automation.AutomationProperties.GetName(b)+" at "+q+" hit="+(hit==null?"null":hit.GetType().Name)+" visible="+b.IsVisible+" template="+(b.Template!=null));}
 }
 static void Invoke(Button b){
   var peer=new System.Windows.Automation.Peers.ButtonAutomationPeer(b);
   var provider=(System.Windows.Automation.Provider.IInvokeProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke);
   provider.Invoke();var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);
 }
 static int LayoutSelfTest(string output){
   try{
    if(KeyboardTag(0x04190419)!="РУ"||KeyboardTag(0x04090409)!="EN"||KeyboardTag(0x08090809)!="EN"||KeyboardTag(0x04150415)!="PL"||KeyboardTag(0x04070407)!="DE"||KeyboardTag(0)!="—")throw new Exception("Culture mapping failed");
    var app=new Application();var w=new TopBar(true,true);w.Opacity=0;w.Topmost=false;w.Left=-10000;w.Top=-10000;w.Show();w.UpdateLayout();
    var content=(FrameworkElement)w.Content;double width=SystemParameters.PrimaryScreenWidth;content.Measure(new Size(width,28));content.Arrange(new Rect(0,0,width,28));content.UpdateLayout();
    if(w.layoutBadge.ActualWidth!=24||w.layoutBadge.ActualHeight!=18)throw new Exception("Badge geometry failed");
    if(w.glyphButtons.Count!=3)throw new Exception("Glyph count failed");foreach(var g in w.glyphButtons){var gp=g.TranslatePoint(new Point(0,0),content);if(g.ActualWidth!=32||g.ActualHeight!=26||gp.X<0||gp.X+32>width||gp.Y<0||gp.Y+26>28)throw new Exception("Glyph geometry failed");}var p=w.layoutBadge.TranslatePoint(new Point(0,0),content);if(p.X<0||p.X+24>width||p.Y<0||p.Y+18>28)throw new Exception("Badge outside topbar");
    long current=ReadForegroundLayout();if(w.layoutText.Text!=KeyboardTag(current)){w.UpdateKeyboardLayout();current=ReadForegroundLayout();}
    foreach(var b in w.glyphButtons)TestHit(content,b);TestHit(content,w.trayButton);TestHit(content,w.layoutButton);
    Invoke(w.trayButton);foreach(var b in w.glyphButtons)Invoke(b);if(w.launchLog.Count!=4)throw new Exception("Four click routes did not invoke");
    if(!w.launchLog[0].Contains("--tray")||!w.launchLog[1].Contains("--network-popup")||!w.launchLog[2].Contains("--spotlight")||!w.launchLog[3].Contains("ControlCenter")||w.menus.Count!=7)throw new Exception("Menu click routes failed");
    Invoke(w.layoutButton);var options=w.layoutMenu.Items.OfType<MenuItem>().Where(a=>a.IsCheckable).ToArray();var actualLayouts=LoadedLayouts();
    if(options.Length!=actualLayouts.Length||options.Length==0)throw new Exception("Layout popup did not list loaded layouts");
    if(options.Count(a=>a.IsChecked)!=1||!options[Array.FindIndex(actualLayouts,x=>x.ToInt64()==w.lastLayout)].IsChecked)throw new Exception("Current layout check mark incorrect");
    var other=options.FirstOrDefault(a=>!a.IsChecked)??options[0];other.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));if(w.testRequestedLayout==-1)throw new Exception("Layout selection route missing");
    if(String.IsNullOrEmpty(w.ResolveDesktopPowerShell())||!File.Exists(w.ResolveDesktopPowerShell()))throw new Exception("Verified desktop PowerShell runtime missing");if(ShouldRecover("Windows",false,false,0,0)||ShouldRecover("WinDis",true,true,0,0)||ShouldRecover("WinDis",false,true,2,0)||ShouldRecover("WinDis",true,false,0,2)||!ShouldRecover("WinDis",false,true,0,0)||!ShouldRecover("WinDis",true,false,1,1))throw new Exception("Recovery throttle safety gates failed");
    if(w.brandMenu.Items.Count!=2)throw new Exception("WinDis menu not simplified");
    foreach(string caption in new[]{"Настройки WinDis","Проводник Windows"}){
      var item=w.brandMenu.Items.OfType<MenuItem>().FirstOrDefault(a=>(a.Header as string)==caption);
      if(item==null)throw new Exception("Menu item missing: "+caption);item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
    if(w.launchLog.Count!=6||!w.launchLog[4].Contains("--settings --category=desktop")||w.launchLog[5]!="explorer.exe shell:MyComputerFolder")throw new Exception("Simplified settings/native Explorer routes failed: "+String.Join("|",w.launchLog));
    WinDisMenuTheme.Render(w.brandMenu,output+".menu.png");WinDisMenuTheme.Render(w.layoutMenu,output+".layout-menu.png");
    if(w.UseLayoutRounding!=true||w.SnapsToDevicePixels!=true||TextOptions.GetTextFormattingMode(w)!=TextFormattingMode.Display||TextOptions.GetTextRenderingMode(w)!=TextRenderingMode.Grayscale)throw new Exception("Crisp text options not active");
    var samplePopup=new Rect(10,32,220,72);var sampleAnchor=new Rect(10,0,60,31);
    if(ShouldDismiss(false,new Point(500,500),samplePopup,sampleAnchor)||ShouldDismiss(true,new Point(50,50),samplePopup,sampleAnchor)||ShouldDismiss(true,new Point(20,15),samplePopup,sampleAnchor)||!ShouldDismiss(true,new Point(500,500),samplePopup,sampleAnchor)||ShouldDismiss(true,new Point(500,500),Rect.Empty,sampleAnchor))throw new Exception("Outside click gate failed");
    // Open a real popup only on the test-only invisible, click-through, nonactivating window.
    // No physical input is generated and no production entry point is called.
    w.Left=0;w.Top=0;w.UpdateLayout();w.brandMenu.Opacity=0;w.brandMenu.Focusable=false;
    w.brandMenu.IsOpen=true;Pump();Rect anchor=ScreenBounds(w.brandButton),popup=ScreenBounds(w.brandMenu);
    if(!w.brandMenu.IsOpen||popup.IsEmpty||anchor.IsEmpty||popup.Top+1<anchor.Bottom)throw new Exception("Native popup below-anchor placement failed: anchor="+anchor+", popup="+popup);
    w.brandMenu.IsOpen=false;Pump();
    if(w.brandMenu.IsOpen)throw new Exception("Native popup close failed");
    // Repeated routed brand click toggles without requiring focus or simulated physical input.
    w.brandButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();if(!w.brandMenu.IsOpen)throw new Exception("Brand open route failed");
    w.brandButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();if(w.brandMenu.IsOpen)throw new Exception("Brand toggle close failed");
    w.UpdateKeyboardLayout();var targetBefore=w.lastTarget;var foregroundBefore=w.lastLayoutForeground;w.UpdateKeyboardLayout();
    if(foregroundBefore==w.lastLayoutForeground&&targetBefore!=null&&!Object.ReferenceEquals(targetBefore,w.lastTarget))throw new Exception("Unchanged foreground allocation regression");
    long minuteBefore=w.lastMinute;string clockBefore=w.clock.Text;w.Tick();if(minuteBefore==w.lastMinute&&clockBefore!=w.clock.Text)throw new Exception("Unchanged clock redraw");
    var png=new RenderTargetBitmap((int)width,28,96,96,PixelFormats.Pbgra32);png.Render(content);byte[] blank=new byte[4],bottom=new byte[4];png.CopyPixels(new Int32Rect((int)width/2,15,1,1),blank,4,0);png.CopyPixels(new Int32Rect((int)width/2,27,1,1),bottom,4,0);if(blank[3]!=1||bottom[3]!=1)throw new Exception("Background alpha out of bounds: "+blank[3]+"/"+bottom[3]);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(png));using(var f=File.Create(output+".png"))enc.Save(f);
    w.Width=1440;w.UpdateLayout();w.ApplyContrast(Path.Combine(w.root,"Desktop","WinDis-Night.png"));w.UpdateLayout();
    var night=new RenderTargetBitmap(1440,28,96,96,PixelFormats.Pbgra32);night.Render(content);
    var nightPng=new PngBitmapEncoder();nightPng.Frames.Add(BitmapFrame.Create(night));using(var f=File.Create(output+".night.png"))nightPng.Save(f);
    File.WriteAllText(output,"PASS: foreground metadata cache and minute-only clock formatting, verified installed PowerShell resolver; crisp pixel-rounded WPF Display/Grayscale, dark rounded simplified menu + checked layout popup rendered; outside-click/anchor conditions, real invisible popup below anchor, routed repeat-click close; settings/native Explorer routes stubbed; bounded recovery gates; transparent background; blank alpha="+blank[3]+", bottom="+bottom[3]+" (0–255); hinted native pixel glyphs and 18 DIP status vectors; 5 live WPF button InputHitTest center/edge, automation Invoke 4 stubbed launch routes + picker, actual loaded layouts="+options.Length+" with checked current and stubbed selection; RU/EN/UK English/PL/DE/unknown mapping; foreground language tag="+KeyboardTag(current)+"; displayed="+w.layoutText.Text+"; badge geometry="+w.layoutBadge.ActualWidth+"x"+w.layoutBadge.ActualHeight+" at "+p.X+","+p.Y+" within "+width+"x28; no live topbar shown.");
    w.Close();return 0;
   }catch(Exception e){File.WriteAllText(output,e.ToString());return 1;}
 }
 Button TrayChevron(){
   var b=MakeButton("",()=>OpenTray());b.Width=26;b.Height=26;b.Padding=new Thickness(0);
   var c=new Canvas{Width=18,Height=18,IsHitTestVisible=false};Glyph(c,"M 5 10.5 L 9 6.5 L 13 10.5",false);
   b.Content=c;return b;
 }
 Button GlyphButton(string label,string kind,Action action){
   var b=MakeButton("",action);b.Width=32;b.Height=26;b.Padding=new Thickness(0);b.ToolTip=label;
   System.Windows.Automation.AutomationProperties.SetName(b,label);
   var c=new Canvas{Width=18,Height=18,IsHitTestVisible=false,SnapsToDevicePixels=true,UseLayoutRounding=true};
   if(kind=="network"){
     Glyph(c,"M0.25 6 Q9 -1.5 17.75 6 L16 8 Q9 2 2 8 Z M3.15 9.3 Q9 4.2 14.85 9.3 L13.1 11.3 Q9 7.7 4.9 11.3 Z M6.1 12.6 Q9 10 11.9 12.6 L9 15.8 Z",true);
   }else if(kind=="search"){
     Glyph(c,"M 13 8 A 5 5 0 1 1 3 8 A 5 5 0 1 1 13 8 M 11.6 11.6 L 15.7 15.7",false);
   }else if(kind=="control"){
     // Even/odd contours form the hollow switch and the cutout on the active switch.
     Glyph(c,"F0 M5 2 H13 A3 3 0 0 1 13 8 H5 A3 3 0 0 1 5 2 Z M5 3.35 H13 A1.65 1.65 0 0 1 13 6.65 H5 A1.65 1.65 0 0 1 5 3.35 Z M5 10 H13 A3 3 0 0 1 13 16 H5 A3 3 0 0 1 5 10 Z M14.65 13 A1.65 1.65 0 1 1 11.35 13 A1.65 1.65 0 1 1 14.65 13 Z",true);
     Glyph(c,"M6.6 5 A1.35 1.35 0 1 1 3.9 5 A1.35 1.35 0 1 1 6.6 5 Z",true);
   }else{
     Glyph(c,"M 3.5 14.5 H 16.5 L 14.5 12 V 8.5 A 4.5 4.5 0 0 0 5.5 8.5 V 12 Z M 8 16.5 Q 10 19 12 16.5 M 10 2 V 4",false);
   }
   b.Content=c;glyphButtons.Add(b);return b;
 }
 void Glyph(Canvas c,string data,bool fill){
   var p=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stroke=White,StrokeThickness=fill?0:1.75,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,Fill=fill?White:Brushes.Transparent};c.Children.Add(p);
 }
 Button MakeButton(string t,Action act) {var b=new Button{Content=t,Foreground=White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(11,2,11,2),Cursor=System.Windows.Input.Cursors.Hand,VerticalAlignment=VerticalAlignment.Center,Template=ButtonTemplate()};if(act!=null)b.Click+=(s,e)=>{CloseMenus(b==layoutButton?layoutMenu:null);act();};b.Height=26;
   var hover=new SolidColorBrush(Colors.Transparent);
   b.Background=hover;
   Action<bool> highlight=over=>{
     var to=Color.FromArgb((byte)(over?36:0),16,26,52);
     if(!SystemParameters.ClientAreaAnimation){hover.Color=to;return;}
     hover.BeginAnimation(SolidColorBrush.ColorProperty,new System.Windows.Media.Animation.ColorAnimation(to,TimeSpan.FromMilliseconds(over?90:150)));
   };
   b.MouseEnter+=delegate{highlight(true);};b.MouseLeave+=delegate{highlight(false);};return b;}
 ControlTemplate ButtonTemplate() {var t=new ControlTemplate(typeof(Button));var bd=new FrameworkElementFactory(typeof(Border));bd.Name="bg";bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));bd.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);cp.SetValue(ContentPresenter.MarginProperty,new TemplateBindingExtension(Control.PaddingProperty));bd.AppendChild(cp);t.VisualTree=bd;return t;}
 void Item(System.Windows.Controls.ContextMenu m,string caption,Action action){var i=new System.Windows.Controls.MenuItem{Header=caption};i.Click+=(s,e)=>{m.IsOpen=false;action();};m.Items.Add(i);}
 void Launch(string path,string arg){if(testing){launchLog.Add(path+" "+(arg??""));return;}try{Process.Start(new ProcessStartInfo(path,arg??""){UseShellExecute=true});}catch(Exception){System.Media.SystemSounds.Beep.Play();}}
 string DesktopModePath(){return Path.Combine(root,"Desktop","Icons","desktop-mode.txt");}
 string ReadDesktopMode(){try{string p=DesktopModePath();if(!File.Exists(p))return "WinDis";string mode=File.ReadAllText(p).Trim();return mode.Equals("WinDis",StringComparison.OrdinalIgnoreCase)?"WinDis":"Windows";}catch{return "Windows";}}
 MenuItem DesktopModeItem(ContextMenu menu,string caption,string mode){var item=new MenuItem{Header=caption,IsCheckable=true};item.Click+=(s,e)=>SetDesktopMode(mode);menu.Items.Add(item);return item;}

 void SetDesktopMode(string mode){if(mode!="WinDis"&&mode!="Windows")return;missingEpisodeAttempts=0;RunDesktopMode(mode);}
 string ResolveDesktopPowerShell(){
   var ps7=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","pwsh.exe");
   return File.Exists(ps7)?ps7:Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe");
 }
 void RunDesktopMode(string mode){
   if(mode!="WinDis"&&mode!="Windows"&&mode!="Recover")return;
   string script=Path.Combine(root,"Desktop","Icons","Set-DesktopMode.ps1");
   string ps=ResolveDesktopPowerShell();
   string args="-NoLogo -NoProfile -NonInteractive -File \""+script+"\" -Mode "+mode;
   if(testing){launchLog.Add("hidden:"+ps+" "+args);return;}
   if(!File.Exists(script)||String.IsNullOrEmpty(ps)||!File.Exists(ps)){if(mode!="Recover")System.Media.SystemSounds.Beep.Play();return;}
   try{Process.Start(new ProcessStartInfo(ps,args){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden});}catch{if(mode!="Recover")System.Media.SystemSounds.Beep.Play();}
 }
 void ClearOwnProcesses(){foreach(var p in ownProcessCache.Values)p.Dispose();ownProcessCache.Clear();}
 bool OwnProcessRunning(string relative){
   Process cached;
   if(ownProcessCache.TryGetValue(relative,out cached)){
      try{if(!cached.HasExited)return true;}catch{}
      cached.Dispose();ownProcessCache.Remove(relative);
   }
   string path=Path.GetFullPath(Path.Combine(root,"Desktop","Icons",relative));string name=Path.GetFileNameWithoutExtension(path);
   Process[] candidates;try{candidates=Process.GetProcessesByName(name);}catch{return false;}
   Process match=null;try{foreach(Process proc in candidates){try{if(match==null&&!proc.HasExited&&String.Equals(Path.GetFullPath(proc.MainModule.FileName),path,StringComparison.OrdinalIgnoreCase))match=proc;}catch{}}}
   finally{foreach(Process proc in candidates)if(proc!=match)proc.Dispose();}
   if(match==null)return false;ownProcessCache[relative]=match;return true;
 } static bool ShouldRecover(string mode,bool overlay,bool guard,int episode,int recent){return mode=="WinDis"&&(!overlay||!guard)&&episode<2&&recent<2;}
 void CheckDesktopHealth(){
   if(demo||testing)return;
   string mode=ReadDesktopMode();if(mode!=lastHealthMode){lastHealthMode=mode;missingEpisodeAttempts=0;if(mode!="WinDis")ClearOwnProcesses();}
   if(mode!="WinDis")return;
   bool overlay=OwnProcessRunning("WinDisDesktopIcons.exe"),guard=OwnProcessRunning("WinDis.DesktopGuard.exe");
   if(overlay&&guard){missingEpisodeAttempts=0;return;}
   DateTime now=DateTime.UtcNow;while(recoverAttempts.Count>0&&now-recoverAttempts.Peek()>=TimeSpan.FromMinutes(5))recoverAttempts.Dequeue();
   if(!ShouldRecover(mode,overlay,guard,missingEpisodeAttempts,recoverAttempts.Count)||!File.Exists(Path.Combine(root,"Desktop","Icons","Set-DesktopMode.ps1"))||String.IsNullOrEmpty(ResolveDesktopPowerShell()))return;
   // At most two attempts in this missing-process episode and any rolling five minutes.
   // The Recover script must recheck desired mode and own process paths before acting.
   recoverAttempts.Enqueue(now);missingEpisodeAttempts++;RunDesktopMode("Recover");
 }
 void OpenFiles(){string p=Path.Combine(root,"Finder","WinDisFinder.exe");string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);if(File.Exists(p))Launch(p,"\""+docs+"\"");else Launch("explorer.exe","\""+docs+"\"");}
 void DesktopCommand(string arg){string p=Path.Combine(root,"Desktop","Icons","WinDisDesktopIcons.exe");if(File.Exists(p))Launch(p,arg);}
 void OpenTray(){string p=Path.Combine(root,"ControlCenter","WinDis.ControlCenter.exe");if(File.Exists(p))Launch(p,"--tray");else Launch("ms-settings:notifications",null);}
 void OpenNetwork(){string p=Path.Combine(root,"ControlCenter","WinDis.ControlCenter.exe");if(File.Exists(p))Launch(p,"--network-popup");else Launch("ms-settings:network",null);}
 void OpenSettings(){string p=Path.Combine(root,"ControlCenter","WinDis.ControlCenter.exe");if(File.Exists(p))Launch(p,"--settings --category=desktop");else Launch("ms-settings:",null);}
 void OpenComputer(){string p=Path.Combine(root,"Finder","WinDisFinder.exe");if(File.Exists(p))Launch(p,"--computer");else Launch("explorer.exe",null);}
 void OpenOverview(){Launch(Path.Combine(root,"Launchpad","WinDis.Launchpad.exe"),"--overview");}
 const int SearchHotkey=0x5D1,OverviewHotkey=0x5D2;
 bool searchKey,overviewKey;
 [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 void OpenSpotlight(){
   string p=Path.Combine(root,"Launchpad","WinDis.Launchpad.exe");
   if(File.Exists(p))Launch(p,"--spotlight");else Launch("search-ms:",null);
 }
 void OpenLaunchpad(){string p=Path.Combine(root,"Launchpad","WinDis.Launchpad.exe");if(File.Exists(p))Launch(p,null);else Launch("search-ms:",null);}
 void LaunchNotifications(){string p=Path.Combine(root,"ControlCenter","WinDis.ControlCenter.exe"); if(File.Exists(p))Launch(p,"--notifications");else Launch("ms-settings:notifications",null);}
 void Companion(string folder,string preferred,string fallback){
   string dir=Path.Combine(root,folder),p=Path.Combine(dir,preferred);if(File.Exists(p)){Launch(p,null);return;} if(Directory.Exists(dir)){string[] names=Directory.GetFiles(dir,"*.exe");foreach(string f in names)if(Path.GetFileName(f).StartsWith("WinDis",StringComparison.OrdinalIgnoreCase)){Launch(f,null);return;}}
   Launch(fallback,null);
 }
 APPBARDATA Data(){return new APPBARDATA{cbSize=Marshal.SizeOf(typeof(APPBARDATA)),hWnd=hwnd,uCallbackMessage=msg,uEdge=1};}
 // Use a tiny local wallpaper sample, never a screen capture. Each caption keeps
 // the higher-contrast ink as the wallpaper transitions from light to dark.
 void ApplyContrast(string sample=null){
   try{
     string file=sample??(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper","") as string);
     if(String.IsNullOrEmpty(file)||file.StartsWith(@"\\")||!Path.IsPathRooted(file)||!File.Exists(file))return;
     var source=new BitmapImage();
     using(var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
       source.BeginInit();source.StreamSource=stream;source.DecodePixelWidth=256;
       source.CacheOption=BitmapCacheOption.OnLoad;source.EndInit();source.Freeze();
     }
     var pic=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
     int w=pic.PixelWidth,h=pic.PixelHeight;
     double sw=SystemParameters.PrimaryScreenWidth,sh=SystemParameters.PrimaryScreenHeight;
     double scale=Math.Max(sw/w,sh/h);
     int y=Math.Min(h-1,Math.Max(0,(int)((14+(h*scale-sh)/2)/scale)));
     byte[] row=new byte[w*4];pic.CopyPixels(new Int32Rect(0,y,w,1),row,w*4,0);
     foreach(Button b in menus.Concat(glyphButtons).Concat(new[]{trayButton,clock.Parent as Button,battery.Parent as Button})){
       if(b==null||!b.IsVisible||b.ActualWidth<1)continue;
       double center=b.TranslatePoint(new Point(b.ActualWidth*.5,0),this).X;
       int index=Math.Max(0,Math.Min(w-1,(int)((center+(w*scale-sw)/2)/scale)))*4;
       double light=.0722*Math.Pow(row[index]/255.0,2.2)+.7152*Math.Pow(row[index+1]/255.0,2.2)+.2126*Math.Pow(row[index+2]/255.0,2.2);
       Color color=light<.20?Colors.White:Color.FromRgb(10,14,20);
       var text=b.Content as BarCaption;
       if(text!=null){text.SetInk(color);continue;}
       var brush=new SolidColorBrush(color);brush.Freeze();
       var canvas=b.Content as Canvas;
       if(canvas!=null)foreach(var shape in canvas.Children.OfType<System.Windows.Shapes.Path>()){
          if(shape.StrokeThickness==0)shape.Fill=brush;else shape.Stroke=brush;
       }
       if(b.Content==battery)battery.Foreground=brush;
     }
   }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(NotSupportedException){}catch(System.Runtime.InteropServices.COMException){}
 }
 void Position(){if(hwnd==IntPtr.Zero||positioning)return;positioning=true;try{
   var b=Screen.PrimaryScreen.Bounds;uint dpi=96;try{dpi=GetDpiForWindow(hwnd);if(dpi==0)dpi=96;}catch(EntryPointNotFoundException){}
   int px=(int)Math.Round(28*dpi/96.0); var d=Data();d.rc=new RECT{L=b.Left,T=b.Top,R=b.Right,B=b.Top+px};
   if(!demo){
    if(!registered)registered=SHAppBarMessage(ABM_NEW,ref d)!=UIntPtr.Zero;
    if(registered){SHAppBarMessage(ABM_QUERYPOS,ref d);d.rc.B=d.rc.T+px;SHAppBarMessage(ABM_SETPOS,ref d);}
   }
   SetWindowPos(hwnd,new IntPtr(-1),d.rc.L,d.rc.T,d.rc.R-d.rc.L,d.rc.B-d.rc.T,0x10|0x40);
   }finally{positioning=false;}
 }
 IntPtr WndProc(IntPtr h,int m,IntPtr w,IntPtr l,ref bool handled){if(m==0x312&&w.ToInt32()==OverviewHotkey&&overviewKey){handled=true;Dispatcher.BeginInvoke(new Action(OpenOverview));return IntPtr.Zero;}if(m==0x312&&w.ToInt32()==SearchHotkey&&searchKey){handled=true;Dispatcher.BeginInvoke(new Action(OpenSpotlight));return IntPtr.Zero;}if(m==0x1A&&w.ToInt32()==20){Dispatcher.BeginInvoke(new Action(()=>ApplyContrast()));}else if((uint)m==taskbarMsg){registered=false;Position();}else if((uint)m==msg&&w.ToInt32()==1&&!positioning){Dispatcher.BeginInvoke(new Action(Position));}else if(m==0x7e||m==0x02e0){Dispatcher.BeginInvoke(new Action(Position));Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>ApplyContrast()));}return IntPtr.Zero;}
 void Tick(){
  DateTime now=DateTime.Now;long minute=now.Ticks/TimeSpan.TicksPerMinute;if(minute!=lastMinute){lastMinute=minute;string day=now.ToString("ddd, d MMM",ClockCulture);clock.Text=Char.ToUpper(day[0],ClockCulture)+day.Substring(1).TrimEnd('.')+".   "+now.ToString("HH:mm");UpdatePower();}
  if(hwnd==IntPtr.Zero||demo)return; var fg=GetForegroundWindow();RECT r;var b=Screen.PrimaryScreen.Bounds;
  if(fg!=lastFullscreenForeground||DateTime.UtcNow>=nextClassCheck){lastFullscreenForeground=fg;nextClassCheck=DateTime.UtcNow.AddSeconds(5);var cls=new System.Text.StringBuilder(128);GetClassName(fg,cls,cls.Capacity);string cn=cls.ToString();lastFullscreenDesktop=cn=="Progman"||cn=="WorkerW"||cn=="Shell_TrayWnd"||cn=="Shell_SecondaryTrayWnd";}bool f=!lastFullscreenDesktop&&fg!=IntPtr.Zero&&fg!=hwnd&&!IsIconic(fg)&&GetWindowRect(fg,out r)&&r.L<=b.Left&&r.T<=b.Top&&r.R>=b.Right&&r.B>=b.Bottom;
  if(f!=full){full=f;SetWindowPos(hwnd,new IntPtr(f? -2:-1),0,0,0,0,0x13|(f?0x80u:0x40u));}
 }
 [STAThread] static int Main(string[] args){if(args.Length==2&&args[0]=="--layout-selftest")return LayoutSelfTest(args[1]);
  if(Array.IndexOf(args,"--selftest")>=0){Console.WriteLine("WinDis native top menu: .NET/WPF available.");return 0;}
  bool preview=Array.IndexOf(args,"--preview-exit")>=0;
  bool created;using(var m=new System.Threading.Mutex(true,"Local\\WinDisTopMenu",out created)){if(!created)return 0;
  var app=new Application();var w=new TopBar(preview);if(preview){var t=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};t.Tick+=(s,e)=>{t.Stop();w.Close();};t.Start();}
  app.Run(w);}return 0;
 }
}


















static class WinDisMenuTheme
{
 static SolidColorBrush Brush(byte r,byte g,byte b){return new SolidColorBrush(Color.FromRgb(r,g,b));}
 public static void Apply(ContextMenu menu,bool checks){
  menu.Background=Brushes.Transparent;menu.Foreground=Brush(240,241,244);menu.FontFamily=new FontFamily("Segoe UI");menu.FontSize=14;menu.FontWeight=FontWeights.Normal;
  menu.BorderThickness=new Thickness(0);menu.Padding=new Thickness(0);menu.HasDropShadow=false;menu.SnapsToDevicePixels=true;menu.UseLayoutRounding=true;
  TextOptions.SetTextFormattingMode(menu,TextFormattingMode.Display);TextOptions.SetTextRenderingMode(menu,TextRenderingMode.Grayscale);
  var root=new FrameworkElementFactory(typeof(Border));root.SetValue(Border.BackgroundProperty,Liquid.Panel);root.SetValue(Border.BorderBrushProperty,Liquid.Edge);root.SetValue(Border.BorderThicknessProperty,new Thickness(1));root.SetValue(Border.CornerRadiusProperty,new CornerRadius(16));root.SetValue(Border.PaddingProperty,new Thickness(6));
  var presenter=new FrameworkElementFactory(typeof(ItemsPresenter));root.AppendChild(presenter);menu.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=root};
  var row=new FrameworkElementFactory(typeof(Border));row.Name="row";row.SetValue(Border.BackgroundProperty,Brushes.Transparent);row.SetValue(Border.CornerRadiusProperty,new CornerRadius(5));row.SetValue(Border.PaddingProperty,new Thickness(9,5,12,5));row.SetValue(FrameworkElement.MinHeightProperty,30.0);
  var dock=new FrameworkElementFactory(typeof(DockPanel));dock.SetValue(DockPanel.LastChildFillProperty,true);row.AppendChild(dock);
  var tick=new FrameworkElementFactory(typeof(TextBlock));tick.Name="tick";tick.SetValue(TextBlock.TextProperty,"✓");tick.SetValue(TextBlock.ForegroundProperty,Brush(248,249,250));tick.SetValue(TextBlock.FontWeightProperty,FontWeights.SemiBold);tick.SetValue(FrameworkElement.WidthProperty,checks?20.0:0.0);tick.SetValue(UIElement.VisibilityProperty,Visibility.Hidden);tick.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);tick.SetValue(DockPanel.DockProperty,Dock.Left);dock.AppendChild(tick);
  var header=new FrameworkElementFactory(typeof(ContentPresenter));header.SetValue(ContentPresenter.ContentSourceProperty,"Header");header.SetValue(ContentPresenter.RecognizesAccessKeyProperty,true);header.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);dock.AppendChild(header);
  var template=new ControlTemplate(typeof(MenuItem)){VisualTree=row};
  var hover=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,Brush(30,109,223),"row"));template.Triggers.Add(hover);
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
