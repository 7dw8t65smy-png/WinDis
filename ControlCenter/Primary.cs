using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Interop;
using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WinDis.Controls {
 static class Program {
  [STAThread] static void Main(string[] args) { if(args.Contains("--tooltip-preview")){Environment.Exit(Ui.TooltipProof());return;} if(args.Contains("--desktop-runtime-probe")){File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"desktop-runtime-probe.txt"),DeskActions.Runtime());return;} if(args.Contains("--settings-status-probe")){var ds=DeskActions.Read();File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"settings-status-probe.txt"),"AppsUseLightTheme="+Personal.Value("AppsUseLightTheme",-1)+"\r\nSystemUsesLightTheme="+Personal.Value("SystemUsesLightTheme",-1)+"\r\nEnableTransparency="+Personal.Value("EnableTransparency",-1)+"\r\nVolume="+Audio.Get()+"\r\nMute="+Audio.GetMute()+"\r\nBrightness="+Display.Get()+"\r\nNetwork="+Network.Summary()+"\r\nDesktopMode="+ds.Mode+"\r\nOverlay="+ds.Overlay+"\r\nGrid="+ds.Grid);return;} if(args.Contains("--settings-audit")){SettingsAudit.Enabled=true;var testApp=new Application();Ui.InstallTheme(testApp);var testWindow=new SettingsWindow("appearance");Environment.Exit(testWindow.AuditRoutes());return;} if(args.Contains("--desktop-command-selftest")){Environment.Exit(DeskActions.SelfTest());return;} if(args.Contains("--outside-selftest")){Environment.Exit(OutsideClick.SelfTest());return;} if(args.Contains("--fixture-child")){System.Threading.Thread.Sleep(15000);return;} if(args.Contains("--exit-selftest")){Environment.Exit(ExitScope.SelfTest());return;} if(args.Contains("--placement-selftest")){Environment.Exit(CornerPlacement.SelfTest());return;} var anchor=CornerPlacement.PrimaryTarget();
   if(args.Contains("--tray-probe")){TrayApps.Probe();return;}
   if(args.Contains("--native-notifications")){Native.ShowNotifications();return;}
   if(args.Contains("--probe")){File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"probe-next.txt"),"Volume="+Audio.Get()+"\r\nBrightness="+Display.Get()+"\r\nNetwork="+Network.Summary()+"\r\nDarkApps="+Personal.Value("AppsUseLightTheme",1));return;}
   PanelLifetime life=null; bool qa=args.Contains("--snapshot")||args.Contains("--placement-probe"); bool isTray=args.Contains("--tray"); bool isSettings=args.Contains("--settings"); string mode=isTray?"tray":isSettings?"settings":args.Contains("--network-popup")?"network":args.Contains("--notifications")?"notifications":"control"; bool test=args.Contains("--panel-test")||args.Contains("--toggle-test"); if(!qa){life=new PanelLifetime(test?"Local\\WinDis.Panels.Fixture":"Local\\WinDis.Panels",mode);if(!life.Owner){life.Dispose();return;}} var app=new Application(){ShutdownMode=ShutdownMode.OnMainWindowClose};Ui.InstallTheme(app);
   var cat=args.FirstOrDefault(x=>x.StartsWith("--category="));cat=cat==null?"appearance":cat.Substring(11);
   Window w=args.Contains("--restore-dialog-preview")?(Window)new RestoreDialog(null):args.Contains("--exit-dialog-preview")?(Window)new ExitDialog(null,new TrayApps.App{Id="chatgpt",Name="ChatGPT"},3):args.Contains("--settings")? (Window)new SettingsWindow(cat) : args.Contains("--tray")?(Window)new TrayWindow():args.Contains("--network-popup")?(Window)new NetworkWindow():new QuickWindow(args.Contains("--notifications"));
   if(!args.Contains("--snapshot"))CornerPlacement.Attach(w,anchor,args.Contains("--settings"),args.Contains("--placement-probe"));
   if(args.Contains("--snapshot")){
    w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=SystemParameters.WorkArea.Left+24;w.Top=SystemParameters.WorkArea.Top+24;
    w.ContentRendered+=delegate{
     var bmp=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(w);
     var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
     string name=args.Contains("--restore-dialog-preview")?"restore-dialog-preview.png":args.Contains("--network-popup")?"network-popup-preview.png":args.Contains("--exit-dialog-preview")?"exit-dialog-preview.png":args.Contains("--tray")?"tray-preview.png":args.Contains("--settings")?"settings-"+cat+"-preview.png":args.Contains("--notifications")?"notifications-next-preview.png":"controls-next-preview.png";
     using(var f=File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name)))enc.Save(f);w.Close();
    };
   }
   if(!qa){GlassMotion.Attach(w,!isSettings,false);if(!isSettings&&!test)OutsideClick.Attach(w);}if(life!=null)life.Bind(w); try{app.Run(w);}finally{if(life!=null)life.Dispose();}
  }
  public static void OpenSettings(string category){
   Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"--settings --category="+category){UseShellExecute=true});
  }
 }
 static class CornerPlacement {
  [StructLayout(LayoutKind.Sequential)] internal struct POINT {public int X,Y;}
  [StructLayout(LayoutKind.Sequential)] internal struct RECT {public int L,T,R,B;public RECT(int l,int t,int r,int b){L=l;T=t;R=r;B=b;} public int W{get{return R-L;}}public int H{get{return B-T;}}}
  [StructLayout(LayoutKind.Sequential)] struct MONITORINFO {public int cbSize;public RECT Monitor,Work;public uint Flags;}
  internal sealed class Target {public RECT Monitor,Work;public int Dpi=96;public bool Primary;public string Describe(){return "monitor="+Monitor.L+","+Monitor.T+","+Monitor.R+","+Monitor.B+" work="+Work.L+","+Work.T+","+Work.R+","+Work.B+" dpi="+Dpi+" primary="+Primary;}}
  [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p,uint flags);
  [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr handle,ref MONITORINFO info);
  [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr h,int kind,out uint dpiX,out uint dpiY);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT rect);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
  public static Target CursorTarget() {
   try{POINT p;if(!GetCursorPos(out p))return null;return FromHandle(MonitorFromPoint(p,2));}catch{return null;}} public static Target PrimaryTarget(){try{var t=FromHandle(MonitorFromPoint(new POINT{X=0,Y=0},1));return t!=null&&t.Primary?t:null;}catch{return null;}} static Target FromHandle(IntPtr monitor){try{var data=new MONITORINFO();data.cbSize=Marshal.SizeOf(typeof(MONITORINFO));if(!GetMonitorInfo(monitor,ref data))return null;
    var target=new Target{Monitor=data.Monitor,Work=data.Work,Primary=(data.Flags&1)!=0};try{uint x,y;if(GetDpiForMonitor(monitor,0,out x,out y)==0&&x>0)target.Dpi=(int)x;}catch{}return target;
   }catch{return null;}
  }
  static int Scale(int dip,int dpi){return (int)Math.Round(dip*dpi/96.0);}
  internal static POINT Compute(Target t,int width,int height,bool center){
   int gap=Scale(14,t.Dpi);
   if(center)return new POINT{X=t.Work.L+Math.Max(0,(t.Work.W-width)/2),Y=t.Work.T+Math.Max(0,(t.Work.H-height)/2)};
   // TopBar is 31 DIP; work area may already reserve it via AppBar.
   int top=Math.Max(t.Work.T,t.Monitor.T+Scale(31,t.Dpi));
   return new POINT{X=Math.Max(t.Work.L+gap,t.Work.R-gap-width),Y=top+gap};
  }
  public static void Attach(Window window,Target target,bool center,bool probe){
   if(target==null)return;
   window.WindowStartupLocation=WindowStartupLocation.Manual;
   if(center){window.Width=Math.Min(window.Width,Math.Max(360,target.Work.W*96.0/target.Dpi-28));window.Height=Math.Min(window.Height,Math.Max(300,target.Work.H*96.0/target.Dpi-28));}
   else{window.MaxWidth=Math.Max(230,target.Work.W*96.0/target.Dpi-28);window.MaxHeight=Math.Max(170,target.Work.H*96.0/target.Dpi-55);}
   Action place=delegate{
    var h=new WindowInteropHelper(window).Handle;if(h==IntPtr.Zero)return;RECT r;if(!GetWindowRect(h,out r))return;
    POINT p=Compute(target,r.W,r.H,center);
    SetWindowPos(h,IntPtr.Zero,p.X,p.Y,0,0,0x1|0x4|0x10|0x200);
   };
   window.SourceInitialized+=delegate{
    // During initial handle creation the default DPI can still reflect another monitor.
    // Position using target-scaled desired dimensions first; later passes use actual device pixels.
    var h=new WindowInteropHelper(window).Handle;
    int width=(int)Math.Round(window.Width*target.Dpi/96.0);
    int height=Double.IsNaN(window.Height)?0:(int)Math.Round(window.Height*target.Dpi/96.0);
    var pos=Compute(target,width,height,center);
    SetWindowPos(h,IntPtr.Zero,pos.X,pos.Y,0,0,0x1|0x4|0x10|0x200);
   };
   window.ContentRendered+=delegate{
    place();
    window.Dispatcher.BeginInvoke(new Action(delegate{
     place();
     if(probe){
      RECT r;GetWindowRect(new WindowInteropHelper(window).Handle,out r);POINT expect=Compute(target,r.W,r.H,center);
      bool pass=Math.Abs(expect.X-r.L)<=2&&Math.Abs(expect.Y-r.T)<=2;
      File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"placement-live.txt"),target.Describe()+"\r\nwindow="+r.L+","+r.T+","+r.R+","+r.B+"\r\nexpected="+expect.X+","+expect.Y+"\r\n"+(pass?"PASS":"FAIL"));
      window.Close();
     }
    }),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
   };
  }
  public static int SelfTest(){
   var lines=new List<string>();bool all=true;
   Action<string,bool> test=delegate(string name,bool ok){all&=ok;lines.Add((ok?"PASS ":"FAIL ")+name);};
   var a=new Target{Monitor=new RECT(0,0,1920,1080),Work=new RECT(0,31,1920,1032),Dpi=96,Primary=true};
   var q=Compute(a,370,495,false);test("primary work-area reserved top",q.X==1536&&q.Y==45);
   var b=new Target{Monitor=new RECT(-2560,-240,0,1200),Work=new RECT(-2560,-240,0,1152),Dpi=144};
   q=Compute(b,555,743,false);test("left monitor negative coordinates 150% DPI",q.X==-576&&q.Y==-173);
   var c=new Target{Monitor=new RECT(1920,-1080,3840,0),Work=new RECT(1920,-1048,3800,0),Dpi=96};
   q=Compute(c,370,495,false);test("upper right monitor reserved work-area edge",q.X==3416&&q.Y==-1034);
   q=Compute(b,1365,930,true);test("settings geometry supports negative monitor",q.X==-1963&&q.Y==-9);var selected=new[]{b,a,c}.FirstOrDefault(t=>t.Primary);q=Compute(selected,370,495,false);test("primary selected despite negative secondary cursor",selected==a&&q.X==1536&&q.Y==45);q=Compute(selected,910,620,true);test("settings primary centered",q.X==505&&q.Y==221);
   File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"placement-selftest.txt"),lines.ToArray());return all?0:1;
  }
 }

 static class Ui {
  public static int TooltipProof(){
   var app=new Application();InstallTheme(app);
   var tip=new ToolTip{Content="WinDis — tooltip QA",Style=(Style)app.Resources[typeof(ToolTip)]};tip.ApplyTemplate();
   tip.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));tip.Arrange(new Rect(0,0,tip.DesiredSize.Width,tip.DesiredSize.Height));tip.UpdateLayout();
   int width=(int)Math.Ceiling(tip.ActualWidth),height=(int)Math.Ceiling(tip.ActualHeight);
   if(width<1||height<1)return 1;
   var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bitmap.Render(tip);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
   using(var f=File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tooltip-preview.png")))enc.Save(f);
   return 0;
  }

  public static Style FocusStyle(){
   var outer=new FrameworkElementFactory(typeof(Border));outer.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));outer.SetValue(Border.BorderBrushProperty,B("#7198CE"));outer.SetValue(Border.BorderThicknessProperty,new Thickness(1.5));outer.SetValue(Border.MarginProperty,new Thickness(-2));
   var style=new Style(typeof(Control));style.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(Control)){VisualTree=outer}));return style;
  }
  public static void InstallTheme(Application app){
   var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));border.SetValue(Border.BackgroundProperty,B("#29292B"));border.SetValue(Border.BorderBrushProperty,B("#57575C"));border.SetValue(Border.BorderThicknessProperty,new Thickness(1));border.SetValue(Border.PaddingProperty,new Thickness(11,7,11,7));
   var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(ContentPresenter.ContentSourceProperty,"Content");border.AppendChild(content);
   var tooltip=new Style(typeof(ToolTip));tooltip.Setters.Add(new Setter(Control.ForegroundProperty,Fore));tooltip.Setters.Add(new Setter(Control.FontFamilyProperty,new FontFamily("Segoe UI")));tooltip.Setters.Add(new Setter(Control.FontSizeProperty,12.0));tooltip.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(ToolTip)){VisualTree=border}));app.Resources[typeof(ToolTip)]=tooltip;
  }
  public static Border SettingsFrame(UIElement child){return new Border{Child=child,CornerRadius=new CornerRadius(25),BorderBrush=B("#66666B"),BorderThickness=new Thickness(1),Background=B("#252527")};}

  public static SolidColorBrush B(string v){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(v));b.Freeze();return b;}
  public static readonly Brush Fore=B("#FBFCFF"),Muted=B("#B7BCC7"),Subtle=B("#969EAD"),Tile=B("#333335"),Accent=B("#80CEFF"),Line=B("#494D58");
  public static TextBlock Text(string text,double size=14,Brush color=null,bool bold=false){return new TextBlock{Text=text,FontSize=size,FontFamily=new FontFamily("Segoe UI"),Foreground=color??Fore,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};}
  public static Border Card(UIElement child,double radius=16,Thickness? padding=null){return new Border{Child=child,Padding=padding??new Thickness(14),CornerRadius=new CornerRadius(radius),Background=Tile,BorderBrush=B("#25FFFFFF"),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,10)};}
  public static Button Btn(object content,Action click,Brush bg=null,double radius=12,double pad=10){
   var b=new Button{Content=content,Foreground=Fore,Background=bg??B("#444854"),Padding=new Thickness(pad),BorderThickness=new Thickness(0),Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center};
   var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
   var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Stretch);presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
   presenter.SetBinding(ContentPresenter.MarginProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});border.AppendChild(presenter);
   var template=new ControlTemplate(typeof(Button)){VisualTree=border};
   foreach(var state in new[]{Tuple.Create((DependencyProperty)UIElement.IsMouseOverProperty,"#565B68"),Tuple.Create((DependencyProperty)Button.IsPressedProperty,"#636A78"),Tuple.Create((DependencyProperty)UIElement.IsKeyboardFocusedProperty,"#515A6B")}){var t=new Trigger{Property=state.Item1,Value=true};t.Setters.Add(new Setter(Control.BackgroundProperty,B(state.Item2)));template.Triggers.Add(t);}
   b.Template=template;b.FocusVisualStyle=FocusStyle();b.Click+=delegate{click();};Liquid.Hover(b,1.018);return b;
  }
  public static Button TextButton(string text,Action click,Brush bg=null){var t=Text(text,12,Fore,true);t.TextAlignment=TextAlignment.Center;return Btn(t,click,bg);}
  public static Button Close(Window w){
   var glyph=new Grid{Width=13,Height=13,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   glyph.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M 2,2 L 11,11 M 11,2 L 2,11"),Stroke=Fore,StrokeThickness=1.6,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
   var b=Btn(glyph,delegate{w.Close();},B("#4B4F59"),15,0);b.Width=30;b.Height=30;b.HorizontalAlignment=HorizontalAlignment.Right;b.VerticalAlignment=VerticalAlignment.Top;b.ToolTip="Закрыть";return b;
  }
  public static Image Fluent(int code,double size,Brush color){
   foreach(var family in new[]{"Segoe Fluent Icons","Segoe MDL2 Assets"}){
    try{
     var type=new Typeface(new FontFamily(family),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
     GlyphTypeface actual;if(!type.TryGetGlyphTypeface(out actual)||!actual.CharacterToGlyphMap.ContainsKey(code))continue;
     var outline=actual.GetGlyphOutline(actual.CharacterToGlyphMap[code],24,24);var bounds=outline.Bounds;
     if(bounds.IsEmpty)continue;
     var group=new GeometryGroup();group.Children.Add(outline);group.Transform=new TranslateTransform(-bounds.X+(24-bounds.Width)/2,-bounds.Y+(24-bounds.Height)/2);
     var drawing=new DrawingGroup();drawing.Children.Add(new GeometryDrawing(Brushes.Transparent,null,new RectangleGeometry(new Rect(0,0,24,24))));drawing.Children.Add(new GeometryDrawing(color,null,group));drawing.Freeze();
     var src=new DrawingImage(drawing);src.Freeze();return new Image{Source=src,Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }catch{}
   }
   return new Image{Width=size,Height=size};
  }

  static Image SystemGlyph(string name,double size){
   int code=0;string color="#F3F6FB";switch(name){case "wifi":code=0xE701;color="#91C8FF";break;case "network":code=0xE839;color="#91C8FF";break;case "bluetooth":code=0xE702;break;case "brightness":code=0xE706;break;case "volume":code=0xE767;break;case "notifications":case "notification":code=0xEA8F;break;case "settings":code=0xE713;break;case "control":code=0xE9E9;break;}if(code!=0){var real=Fluent(code,size,B(color));if(real.Source!=null){real.HorizontalAlignment=HorizontalAlignment.Left;return real;}}string data=null;string tint="#F3F6FB";
   switch(name){
    case "wifi":data="M 3,9 Q 12,1 21,9 M 6,13 Q 12,8 18,13 M 9.5,16.5 Q 12,14 14.5,16.5 M 12,20 L 12,20.1";tint="#91C8FF";break;
    case "network":data="M 5,4 L 19,4 L 19,14 L 15,14 L 15,20 L 9,20 L 9,14 L 5,14 Z M 8,8 L 8,11 M 12,8 L 12,11 M 16,8 L 16,11";tint="#91C8FF";break;
    case "bluetooth":data="M 12,2 L 12,22 L 19,15 L 5,5 M 12,2 L 19,9 L 5,19";break;
    case "brightness":data="M 12,7 A 5,5 0 1 1 12,17 A 5,5 0 1 1 12,7 M 12,2 L 12,4 M 12,20 L 12,22 M 2,12 L 4,12 M 20,12 L 22,12 M 4.9,4.9 L 6.4,6.4 M 17.6,17.6 L 19.1,19.1 M 4.9,19.1 L 6.4,17.6 M 17.6,6.4 L 19.1,4.9";break;
    case "volume":data="M 3,9 L 7,9 L 12,5 L 12,19 L 7,15 L 3,15 Z M 15,9 Q 18,12 15,15 M 17,6 Q 23,12 17,18";break;
    case "notification":case "notifications":data="M 5,17 L 7,14 L 7,9 A 5,5 0 0 1 17,9 L 17,14 L 19,17 Z M 10,20 Q 12,22 14,20 M 12,3 L 12,4";break;
    case "settings":data="M 12,8 A 4,4 0 1 1 12,16 A 4,4 0 1 1 12,8 M 12,3 L 12,6 M 12,18 L 12,21 M 3,12 L 6,12 M 18,12 L 21,12 M 5.6,5.6 L 7.7,7.7 M 16.3,16.3 L 18.4,18.4 M 5.6,18.4 L 7.7,16.3 M 16.3,7.7 L 18.4,5.6";break;
    case "control":data="M 3,6 L 21,6 M 3,12 L 21,12 M 3,18 L 21,18 M 8,4 L 8,8 M 16,10 L 16,14 M 10,16 L 10,20";break;
    case "lock":data="M 6,10 L 18,10 L 18,21 L 6,21 Z M 8,10 L 8,7 A 4,4 0 0 1 16,7 L 16,10 M 12,14 L 12,17";break;
    case "desktop":data="M 3,4 L 21,4 L 21,17 L 3,17 Z M 12,17 L 12,21 M 8,21 L 16,21";break;
   }
   if(data==null)return null;
   var pen=new Pen(B(tint),1.65){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};pen.Freeze();
   var group=new DrawingGroup();group.Children.Add(new GeometryDrawing(Brushes.Transparent,null,new RectangleGeometry(new Rect(0,0,24,24))));group.Children.Add(new GeometryDrawing(null,pen,Geometry.Parse(data)));group.Freeze();
   var source=new DrawingImage(group);source.Freeze();return new Image{Source=source,Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
  }

  public static Image Icon(string name,double size){ var glyph=SystemGlyph(name,size);if(glyph!=null)return glyph;
   string path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets",name=="brand"?"brand":"icons-macos27",name=="brand"?"WinDis-256.png":name+".png");
   if(!File.Exists(path))   path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-v4",name+"@2x.png");
   if(!File.Exists(path))path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-v4",name+".png");
   if(!File.Exists(path))path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons",name+".png");
   var control=new Image{Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
   try{var bmp=new BitmapImage();bmp.BeginInit();bmp.UriSource=new Uri(System.IO.Path.GetFullPath(path));bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.EndInit();bmp.Freeze();control.Source=bmp;}catch{}
   RenderOptions.SetBitmapScalingMode(control,BitmapScalingMode.HighQuality);return control;
  }
  public static StackPanel Row(string icon,string title,string hint,double size=32){var row=new StackPanel{Orientation=Orientation.Horizontal};var i=Icon(icon,size);i.Margin=new Thickness(0,0,10,0);row.Children.Add(i);var txt=new StackPanel{VerticalAlignment=VerticalAlignment.Center};txt.Children.Add(Text(title,14,Fore,true));if(!String.IsNullOrEmpty(hint))txt.Children.Add(Text(hint,11,Muted));row.Children.Add(txt);return row;}
  public static Border Module(UIElement child,Thickness padding,double radius=20){return new Border{Child=child,Padding=padding,CornerRadius=new CornerRadius(radius),BorderBrush=Liquid.Edge,BorderThickness=new Thickness(1),Background=Liquid.Panel,Margin=new Thickness(0,0,0,8)};}

  public static Border Frame(UIElement child,Thickness pad){return new Border{CornerRadius=new CornerRadius(25),Padding=pad,BorderBrush=Liquid.Edge,BorderThickness=new Thickness(1),Background=Liquid.Lens,Child=child};}
  public static void Basic(Window w){w.WindowStyle=WindowStyle.None;w.AllowsTransparency=true;w.Background=Brushes.Transparent;w.ResizeMode=ResizeMode.NoResize;w.UseLayoutRounding=true;w.SnapsToDevicePixels=true;w.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){w.Close();e.Handled=true;}};}
  public static void NativeSettings(string uri,TextBlock status){if(SettingsAudit.Enabled){SettingsAudit.Record("native:"+uri);return;}try{Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}catch{status.Text="Не удалось открыть параметры Windows.";}}
  public static Slider MakeSlider(int value){
   var s=new Slider{Minimum=0,Maximum=100,Value=value,Height=22,TickFrequency=1,IsSnapToTickEnabled=true,Margin=new Thickness(0,8,0,0)};
   s.FocusVisualStyle=FocusStyle();try{s.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Slider.xaml")));}catch{}return s;
  }
  public static UIElement Level(string icon,string title,int value,Func<int,bool> setter,TextBlock status,Action detail,bool module=false){
   var stack=new StackPanel();var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var row=Row(icon,title,null,24);grid.Children.Add(row);var v=Text(value<0?"Недоступно":value+"%",12,Muted);Grid.SetColumn(v,1);grid.Children.Add(v);stack.Children.Add(grid);
   if(value<0){var hint=Text(title=="Яркость"?"Монитор не предоставляет управление подсветкой через Windows.":"Нет доступного аудиовыхода.",11,Muted);hint.Margin=new Thickness(0,8,0,0);stack.Children.Add(hint);if(detail!=null){var b=TextButton("Подробнее",detail,B("#454951"));b.Margin=new Thickness(0,8,0,0);stack.Children.Add(b);}}
   else{var s=MakeSlider(value);bool updating=false;s.ValueChanged+=delegate(object sender,RoutedPropertyChangedEventArgs<double> e){if(updating)return;int n=(int)e.NewValue;if(setter(n)){v.Text=n+"%";status.Text="";}else{status.Text="Windows не подтвердила изменение.";updating=true;s.Value=e.OldValue;updating=false;}};stack.Children.Add(s);}
   return module?Module(stack,new Thickness(12,9,12,9),20):Card(stack,16,new Thickness(13,11,13,11));
  }
 }
 sealed class StatusVisibility:System.Windows.Data.IValueConverter{public object Convert(object value,Type t,object p,System.Globalization.CultureInfo c){return String.IsNullOrEmpty(value as string)?Visibility.Collapsed:Visibility.Visible;}public object ConvertBack(object v,Type t,object p,System.Globalization.CultureInfo c){return System.Windows.Data.Binding.DoNothing;}}
 sealed class QuickWindow:Window {
  readonly StackPanel root=new StackPanel();readonly TextBlock status=Ui.Text("",11,Ui.Muted);
  public QuickWindow(bool notifications){
   Ui.Basic(this);Title=notifications?"WinDis — Уведомления":"WinDis — Пункт управления";Width=notifications?366:338;SizeToContent=SizeToContent.Height;ShowInTaskbar=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;
   Left=SystemParameters.WorkArea.Right-Width-18;Top=SystemParameters.WorkArea.Top+56;Content=root;
   if(notifications){
    var head=new Grid();var title=Ui.Text("Уведомления",19,Ui.Fore,true);title.Margin=new Thickness(2,0,38,0);head.Children.Add(title);head.Children.Add(Ui.Close(this));root.Children.Add(Ui.Module(head,new Thickness(12,9,10,9),16));
    var box=new StackPanel();box.Children.Add(Ui.Row("notifications","Центр уведомлений","История Windows",34));var hint=Ui.Text("Просмотр настоящих уведомлений приложений.",12,Ui.Muted);hint.Margin=new Thickness(0,8,0,10);box.Children.Add(hint);box.Children.Add(Ui.TextButton("Открыть центр уведомлений",delegate{Close();Native.ShowNotifications();},Ui.B("#665F7898")));root.Children.Add(Ui.Module(box,new Thickness(12),20));root.Children.Add(Ui.Module(Ui.TextButton("Настроить уведомления",delegate{Settings("notifications");},Brushes.Transparent),new Thickness(4),16));
   }else{
    // Escape and outside clicks close the panel. Each module has its own rounded backdrop.
    var top=new Grid{Margin=new Thickness(0,0,0,9)};top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
    var left=new StackPanel{Margin=new Thickness(0,0,4,0)};
    string network=Network.Summary();bool ethernet=network.StartsWith("Ethernet");bool wifi=network.StartsWith("Wi-Fi");
    left.Children.Add(Pill(ethernet?"network":"wifi",ethernet?"Ethernet":"Wi-Fi",ethernet||wifi?"Подключено":"Сеть",delegate{OpenMode("--network-popup");},ethernet||wifi));
    var bt=Pill("bluetooth","Bluetooth","Устройства",delegate{Settings("bluetooth");},true);bt.Margin=new Thickness(0);left.Children.Add(bt);
    top.Children.Add(left);
    var media=new Grid{Margin=new Thickness(0)};media.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});media.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
    var mediaTitle=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
    var music=Ui.Fluent(0xEC4F,21,Ui.Fore);var cover=new Border{CornerRadius=new CornerRadius(12),Width=42,Height=42,Background=Liquid.Paint("#44EAEBF4","#2B9397A9","#16F6F8FF"),Child=music,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(5,0,0,0)};mediaTitle.Children.Add(cover);
    var mt=Ui.Text("Воспроизведение",13,Ui.Fore,true);mt.Margin=new Thickness(5,10,0,0);mediaTitle.Children.Add(mt);media.Children.Add(mediaTitle);
    var playback=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,5,0,0)};
    playback.Children.Add(MediaButton(0xE892,0xB1,"Предыдущая композиция"));
    playback.Children.Add(MediaButton(0xE768,0xB3,"Воспроизведение / пауза"));
    playback.Children.Add(MediaButton(0xE893,0xB0,"Следующая композиция"));
    Grid.SetRow(playback,1);media.Children.Add(playback);
    var mediaCard=Ui.Module(media,new Thickness(10,9,10,7),31);mediaCard.Margin=new Thickness(4,0,0,0);Grid.SetColumn(mediaCard,1);top.Children.Add(mediaCard);root.Children.Add(top);
    var shortcuts=new Grid{Margin=new Thickness(0,0,0,9)};shortcuts.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(76)});shortcuts.ColumnDefinitions.Add(new ColumnDefinition());shortcuts.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(76)});
    AddShortcut(shortcuts,0,"notifications","Уведомления",delegate{OpenMode("--notifications");});
    AddShortcut(shortcuts,1,"control","Фокусирование",delegate{Settings("notifications");});
    AddShortcut(shortcuts,2,"settings","Система",delegate{Settings("appearance");});
    root.Children.Add(shortcuts);
    root.Children.Add(LevelPill("brightness","Дисплей",Display.Get(),Display.Set,delegate{Settings("display");}));
    root.Children.Add(LevelPill("volume","Звук",Audio.Get(),Audio.Set,delegate{Settings("sound");}));
    var edit=Ui.TextButton("Системные настройки",delegate{Settings("appearance");},Brushes.Transparent);edit.Padding=new Thickness(12,5,12,5);var settings=Ui.Module(edit,new Thickness(1),19);settings.HorizontalAlignment=HorizontalAlignment.Center;root.Children.Add(settings);
   }
   status.Margin=new Thickness(5,2,0,0);var binding=new System.Windows.Data.Binding("Text"){Source=status,Converter=new StatusVisibility()};status.SetBinding(UIElement.VisibilityProperty,binding);var message=Ui.Module(status,new Thickness(8),14);message.SetBinding(UIElement.VisibilityProperty,binding);root.Children.Add(message);

  }

  Border Pill(string glyph,string title,string hint,Action action,bool bright){
   var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
   var circle=new Border{Width=39,Height=39,CornerRadius=new CornerRadius(20),Background=bright?Ui.B("#FFFFFF"):Ui.B("#576171"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
   circle.Child=Ui.Fluent(glyph=="network"?0xE839:glyph=="bluetooth"?0xE702:0xE701,22,bright?Ui.B("#007AFF"):Ui.Fore);
   row.Children.Add(circle);var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center};var a=Ui.Text(title,13.5,Ui.Fore,true);words.Children.Add(a);words.Children.Add(Ui.Text(hint,12,Ui.Muted));Grid.SetColumn(words,1);row.Children.Add(words);
   var p=Ui.Btn(row,action,Brushes.Transparent,32,8);var border=Ui.Module(p,new Thickness(5),36);border.Margin=new Thickness(0,0,0,10);return border;
  }
  Button MediaButton(int glyph,byte key,string label){var button=Ui.Btn(Ui.Fluent(glyph,19,Ui.Fore),delegate{MediaKey.Send(key);},Brushes.Transparent,15,6);button.ToolTip=label;return button;}
  void AddShortcut(Grid row,int col,string icon,string text,Action action){
   var stack=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
   var circle=new Border{Width=36,Height=36,CornerRadius=new CornerRadius(18),Background=col==1?Ui.B("#41FFFFFF"):Brushes.Transparent,HorizontalAlignment=HorizontalAlignment.Center,Child=Ui.Fluent(icon=="settings"?0xE713:icon=="control"?0xE708:0xEA8F,col==1?19:24,Ui.Fore)};
   stack.Children.Add(circle);if(col==1){var caption=Ui.Text(text,12.5,Ui.Fore,true);caption.Margin=new Thickness(6,0,0,0);stack.Children.Add(caption);}
   var b=Ui.Btn(stack,action,Brushes.Transparent,34,4);b.ToolTip=text;System.Windows.Automation.AutomationProperties.SetName(b,text);var card=Ui.Module(b,new Thickness(4),34);card.Height=66;card.Margin=new Thickness(col==0?0:5,0,col==2?0:5,0);Grid.SetColumn(card,col);row.Children.Add(card);
  }
  UIElement LevelPill(string icon,string title,int value,Func<int,bool> setter,Action detail){
   var panel=new StackPanel();
   var head=new Grid();head.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});head.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var label=Ui.Text(title,14,Ui.Fore,true);head.Children.Add(label);var val=Ui.Text(value<0?"Недоступно":value+"%",12,Ui.Muted);Grid.SetColumn(val,1);head.Children.Add(val);panel.Children.Add(head);
   if(value<0){
     panel.Children.Clear();var row=new DockPanel();
     var iconImage=Ui.Fluent(icon=="brightness"?0xE7F4:0xE767,20,Ui.Fore);iconImage.Margin=new Thickness(0,0,12,0);row.Children.Add(iconImage);
     var arrow=Ui.Fluent(0xE76C,13,Ui.Muted);DockPanel.SetDock(arrow,Dock.Right);row.Children.Add(arrow);
     row.Children.Add(Ui.Text(icon=="brightness"?"Настройки дисплея":"Настройки звука",14,Ui.Fore,true));
     var b=Ui.Btn(row,detail,Brushes.Transparent,26,10);b.ToolTip=icon=="brightness"?"Монитор не поддерживает регулировку яркости через Windows":"Аудиоустройство недоступно";panel.Children.Add(b);
     return Ui.Module(panel,new Thickness(6,4,6,4),29);
   }
   else{
    var rail=new Grid{Height=24,Margin=new Thickness(0,3,0,0)};
    var low=Ui.Fluent(icon=="brightness"?0xE706:0xE993,14,Ui.Fore);low.HorizontalAlignment=HorizontalAlignment.Left;rail.Children.Add(low);
    var high=Ui.Fluent(icon=="brightness"?0xE706:0xE995,20,Ui.Fore);high.HorizontalAlignment=HorizontalAlignment.Right;rail.Children.Add(high);
    var slider=Ui.MakeSlider(value);System.Windows.Automation.AutomationProperties.SetName(slider,title);slider.Margin=new Thickness(20,0,26,0);slider.VerticalAlignment=VerticalAlignment.Center;rail.Children.Add(slider);
    bool updating=false;slider.ValueChanged+=delegate(object sender,RoutedPropertyChangedEventArgs<double> e){if(updating)return;int n=(int)e.NewValue;if(setter(n)){val.Text=n+"%";status.Text="";}else{status.Text="Windows не подтвердила изменение.";updating=true;slider.Value=e.OldValue;updating=false;}};
    panel.Children.Add(rail);
   }
   return Ui.Module(panel,new Thickness(17,10,17,9),28);
  }
  void OpenMode(string arg){try{Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,arg){UseShellExecute=true});Close();}catch{status.Text="Не удалось открыть WinDis." ;}}
  void Settings(string category){OpenMode("--settings --category="+category);}
 }
 static class MediaKey{
  [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
  public static void Send(byte key){if(key!=0xB0&&key!=0xB1&&key!=0xB3)return;keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);}
 }

 sealed class NetworkWindow:Window{
  readonly StackPanel root=new StackPanel();readonly TextBlock status=Ui.Text("",11,Ui.Muted);
  public NetworkWindow(){
   Ui.Basic(this);Title="WinDis — Сеть";Width=300;SizeToContent=SizeToContent.Height;ShowInTaskbar=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;
   Content=Ui.Module(root,new Thickness(14),22);
   var head=new Grid{Margin=new Thickness(0,0,0,10)};var row=Ui.Row(Network.Summary().StartsWith("Ethernet")?"network":"wifi","Сеть",null,28);row.Margin=new Thickness(0,0,34,0);head.Children.Add(row);head.Children.Add(Ui.Close(this));root.Children.Add(head);
   var adapters=Network.AdapterRows();
   foreach(var a in adapters){var card=new Grid{Margin=new Thickness(0,0,0,8)};card.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});card.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
    var words=new StackPanel();words.Children.Add(Ui.Text(a.Item1,13,Ui.Fore,true));words.Children.Add(Ui.Text(a.Item2,11,Ui.Muted));card.Children.Add(words);
    var right=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
    right.Children.Add(new Border{Width=7,Height=7,CornerRadius=new CornerRadius(4),Background=Ui.B(a.Item3?"#73D99C":"#858D9C"),Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center});right.Children.Add(Ui.Text(a.Item3?"Активен":"Не активен",11,Ui.Muted));Grid.SetColumn(right,1);card.Children.Add(right);root.Children.Add(card);
   }
   if(adapters.Count==0)root.Children.Add(Ui.Text("Сетевые адаптеры не найдены.",12,Ui.Muted));
   var line=new Border{Height=1,Background=Ui.B("#32D1E2FF"),Margin=new Thickness(0,4,0,8)};root.Children.Add(line);
   root.Children.Add(Ui.TextButton("Настройки сети…",delegate{try{Program.OpenSettings("network");Close();}catch{status.Text="Не удалось открыть настройки.";}},Ui.B("#405B6679")));
   status.Margin=new Thickness(0,4,0,0);root.Children.Add(status);
  }
 }

 sealed class PanelLifetime:IDisposable {
  readonly System.Threading.Mutex gate,active;
  readonly System.Threading.EventWaitHandle closeSignal,trayMarker;
  System.Threading.RegisteredWaitHandle wait;
  public bool Owner{get;private set;}
  public PanelLifetime(string scope,string mode){
   gate=new System.Threading.Mutex(false,scope+".Gate");
   active=new System.Threading.Mutex(false,scope+".Active");
   closeSignal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,scope+".Close");
   trayMarker=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,scope+".Mode."+mode);
   bool locked=false;
   try{
    try{locked=gate.WaitOne(6000);}catch(System.Threading.AbandonedMutexException){locked=true;}
    if(!locked)return;
    try{Owner=active.WaitOne(0);}catch(System.Threading.AbandonedMutexException){Owner=true;}
    if(!Owner){
      bool toggling=mode!="settings"&&trayMarker.WaitOne(0);
      closeSignal.Set();
      if(toggling)return;
      // Do not kill another panel; a confirmed exit operation is allowed to finish first.
      try{Owner=active.WaitOne(5500);}catch(System.Threading.AbandonedMutexException){Owner=true;}
    }
    if(Owner){closeSignal.Reset();trayMarker.Set();}
   }finally{if(locked)gate.ReleaseMutex();}
  }
  public void Bind(Window w){
   if(!Owner)return;
   wait=System.Threading.ThreadPool.RegisterWaitForSingleObject(closeSignal,delegate(object state,bool timeout){
    try{w.Dispatcher.BeginInvoke(new Action(delegate{w.Close();}));}catch{}
   },null,System.Threading.Timeout.Infinite,true);
  }
  public void Dispose(){
   if(wait!=null)wait.Unregister(null);
   if(Owner){try{trayMarker.Reset();active.ReleaseMutex();}catch{}Owner=false;}
   closeSignal.Dispose();trayMarker.Dispose();active.Dispose();gate.Dispose();
  }
 }
 static class OutsideClick {
  [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
  [DllImport("user32.dll")]static extern bool GetCursorPos(out CornerPlacement.POINT p);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out CornerPlacement.RECT rect);
  static bool Down(){return (GetAsyncKeyState(1)&0x8000)!=0;}
  internal static bool ShouldClose(CornerPlacement.RECT popup,CornerPlacement.POINT p,CornerPlacement.Target target,bool edge,bool modal){
   if(!edge||modal||target==null)return false;
   if(p.X>=popup.L&&p.X<popup.R&&p.Y>=popup.T&&p.Y<popup.B)return false;
   int strip=(int)Math.Round(31*target.Dpi/96.0);
   if(target.Primary&&p.X>=target.Monitor.L&&p.X<target.Monitor.R&&p.Y>=target.Monitor.T&&p.Y<target.Monitor.T+strip)return false;
   return true;
  }
  public static void Attach(Window w){
   var timer=new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(45)};
   bool wasDown=Down();w.ContentRendered+=delegate{wasDown=Down();timer.Start();};
   w.Closed+=delegate{timer.Stop();};
   timer.Tick+=delegate{
    bool down=Down();bool edge=down&&!wasDown;wasDown=down;if(!edge||!w.IsVisible)return;
    try{
     if(!w.IsEnabled||w.OwnedWindows.Cast<Window>().Any(x=>x.IsVisible))return;
     CornerPlacement.POINT p;CornerPlacement.RECT r;if(!GetCursorPos(out p)||!GetWindowRect(new WindowInteropHelper(w).Handle,out r))return;
     var target=CornerPlacement.CursorTarget();if(ShouldClose(r,p,target,true,false)){timer.Stop();w.Close();}
    }catch{}
   };
  }
  public static int SelfTest(){
   var lines=new List<string>();bool all=true;Action<string,bool> t=delegate(string name,bool ok){all&=ok;lines.Add((ok?"PASS ":"FAIL ")+name);};
   var a=new CornerPlacement.Target{Monitor=new CornerPlacement.RECT(0,0,1920,1080),Work=new CornerPlacement.RECT(0,31,1920,1080),Dpi=96,Primary=true};
   var r=new CornerPlacement.RECT(1556,45,1906,500);
   t("outside desktop click closes",ShouldClose(r,new CornerPlacement.POINT{X=400,Y=500},a,true,false));
   t("inside slider click ignored",!ShouldClose(r,new CornerPlacement.POINT{X=1700,Y=200},a,true,false));
   t("topbar arrow click delegated to coordinator",!ShouldClose(r,new CornerPlacement.POINT{X=1880,Y=16},a,true,false));
   t("held mouse does not retrigger",!ShouldClose(r,new CornerPlacement.POINT{X=400,Y=500},a,false,false));
   t("modal confirmation click ignored",!ShouldClose(r,new CornerPlacement.POINT{X=400,Y=500},a,true,true));
   var b=new CornerPlacement.Target{Monitor=new CornerPlacement.RECT(-2560,-240,0,1200),Work=new CornerPlacement.RECT(-2560,-194,0,1200),Dpi=144};
   var rb=new CornerPlacement.RECT(-550,-173,-21,550);
   t("negative secondary top strip is normal desktop click",ShouldClose(rb,new CornerPlacement.POINT{X=-50,Y=-220},b,true,false));
   t("negative DPI secondary desktop click closes",ShouldClose(rb,new CornerPlacement.POINT{X=-1000,Y=0},b,true,false));
   File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"outside-selftest.txt"),lines.ToArray());return all?0:1;
  }
 }

 static class GlassMotion {
  public static void Attach(Window w,bool transient,bool outsideClose){
   if(outsideClose&&transient){
    w.Deactivated+=delegate{
     w.Dispatcher.BeginInvoke(new Action(delegate{
      if(w.IsLoaded&&!w.IsActive&&!w.OwnedWindows.Cast<Window>().Any(x=>x.IsVisible))w.Close();
     }),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    };
   }
   if(!SystemParameters.ClientAreaAnimation)return;
   var element=w.Content as UIElement;var translate=new TranslateTransform(0,-7);var scale=new ScaleTransform(1,1);
   if(element!=null){var group=new TransformGroup();group.Children.Add(scale);group.Children.Add(translate);element.RenderTransformOrigin=new Point(.86,.05);element.RenderTransform=group;}
   w.Opacity=0;bool closing=false,allowed=false;
   w.ContentRendered+=delegate{
    if(closing)return;
    var a=new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)){DecelerationRatio=.65};
    w.BeginAnimation(Window.OpacityProperty,a);
    var ease=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut};
    translate.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(-7,0,TimeSpan.FromMilliseconds(211)){EasingFunction=ease});
    if(transient)foreach(var prop in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty})scale.BeginAnimation(prop,new System.Windows.Media.Animation.DoubleAnimation(.931,1,TimeSpan.FromMilliseconds(223)){EasingFunction=ease});
   };
   w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
    if(e.Cancel||allowed)return;e.Cancel=true;if(closing)return;closing=true;
    var a=new System.Windows.Media.Animation.DoubleAnimation(w.Opacity,0,TimeSpan.FromMilliseconds(120)){AccelerationRatio=.45};
    a.Completed+=delegate{allowed=true;w.Close();};
    w.BeginAnimation(Window.OpacityProperty,a,System.Windows.Media.Animation.HandoffBehavior.SnapshotAndReplace);
    translate.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(translate.Y,-5,TimeSpan.FromMilliseconds(120)));
   };
  }
 }

 static class ExitScope {
  internal sealed class Identity{public int Id,Session;public long Started;public string Path,Name,Sid;}
  internal sealed class Result{public int Targeted,Ended,Remaining,Unknown;}
  [DllImport("advapi32.dll",SetLastError=true)]static extern bool OpenProcessToken(IntPtr h,uint access,out IntPtr token);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
  [DllImport("user32.dll")]static extern bool EnumWindows(EnumWindowsProc cb,IntPtr l);
  delegate bool EnumWindowsProc(IntPtr h,IntPtr l);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
  [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
  static string Sid(Process p){
   IntPtr token=IntPtr.Zero;
   try{if(!OpenProcessToken(p.Handle,8,out token))return null;using(var identity=new System.Security.Principal.WindowsIdentity(token))return identity.User.Value;}
   catch{return null;}finally{if(token!=IntPtr.Zero)CloseHandle(token);}
  }
  internal static Identity Read(Process p){
   try{if(p.HasExited)return null;string path=p.MainModule.FileName;string sid=Sid(p);if(String.IsNullOrEmpty(path)||String.IsNullOrEmpty(sid))return null;
    return new Identity{Id=p.Id,Session=p.SessionId,Started=p.StartTime.ToUniversalTime().Ticks,Path=System.IO.Path.GetFullPath(path),Name=p.ProcessName,Sid=sid};
   }catch{return null;}
  }
  static bool Within(string path,string root){return path.StartsWith(root.TrimEnd(System.IO.Path.DirectorySeparatorChar)+System.IO.Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}
  internal static bool Match(Identity a,string chosenPath,string[] names,int session,string sid,string windowsPath,string windisPath){
   if(a==null||a.Session!=session||!String.Equals(a.Sid,sid,StringComparison.OrdinalIgnoreCase)||!names.Any(n=>String.Equals(n,a.Name,StringComparison.OrdinalIgnoreCase)))return false;
   if(Within(a.Path,windowsPath)||Within(a.Path,windisPath)||a.Name.StartsWith("WinDis",StringComparison.OrdinalIgnoreCase)||new[]{"explorer","dwm","svchost","csrss","winlogon","SecurityHealthSystray","MsMpEng"}.Any(n=>String.Equals(n,a.Name,StringComparison.OrdinalIgnoreCase)))return false;
   // Same executable or explicit helper within the verified installation directory.
   return String.Equals(a.Path,chosenPath,StringComparison.OrdinalIgnoreCase)||Within(a.Path,System.IO.Path.GetDirectoryName(chosenPath));
  }
  public static List<Identity> Capture(TrayApps.App app){
   var output=new List<Identity>();if(String.IsNullOrEmpty(app.Path)||!File.Exists(app.Path))return output;
   string[] names=TrayApps.GroupNames(app);string sid;
   using(var current=Process.GetCurrentProcess())sid=Sid(current);
   if(names.Length==0||String.IsNullOrEmpty(sid))return output;
   string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows),windis=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
   // Fast filter before opening any process handles.
   int session=Process.GetCurrentProcess().SessionId;
   foreach(var p in Process.GetProcesses())using(p)try{
    if(p.SessionId!=session||p.Id==Process.GetCurrentProcess().Id||!names.Any(n=>String.Equals(n,p.ProcessName,StringComparison.OrdinalIgnoreCase)))continue;
    var identity=Read(p);if(Match(identity,app.Path,names,session,sid,windows,windis))output.Add(identity);
   }catch{}
   return output;
  }
  internal static bool Same(Identity expected,Identity actual){
   return actual!=null&&actual.Id==expected.Id&&actual.Session==expected.Session&&actual.Started==expected.Started&&String.Equals(actual.Sid,expected.Sid,StringComparison.OrdinalIgnoreCase)&&String.Equals(actual.Path,expected.Path,StringComparison.OrdinalIgnoreCase)&&String.Equals(actual.Name,expected.Name,StringComparison.OrdinalIgnoreCase);
  }
  internal static Process Reopen(Identity id){
   try{var p=Process.GetProcessById(id.Id);if(Same(id,Read(p)))return p;p.Dispose();}catch{}return null;
  }
  static void Graceful(List<Identity> ids){
   var byPid=ids.ToDictionary(i=>i.Id);
   EnumWindows(delegate(IntPtr h,IntPtr l){
    try{if(!IsWindowVisible(h))return true;uint pid;GetWindowThreadProcessId(h,out pid);Identity id;
     if(byPid.TryGetValue((int)pid,out id))using(var p=Reopen(id)){if(p!=null)PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);}
    }catch{}return true;
   },IntPtr.Zero);
  }
  public static Result Execute(List<Identity> ids,bool force){
   var result=new Result{Targeted=ids.Count};
   Graceful(ids);
   System.Threading.Thread.Sleep(force?900:500);
   if(force)foreach(var id in ids)using(var p=Reopen(id)){
    if(p!=null)try{p.Kill();}catch{}
   }
   if(force)System.Threading.Thread.Sleep(300);
   foreach(var id in ids){try{using(var p=Process.GetProcessById(id.Id)){if(p.HasExited||p.StartTime.ToUniversalTime().Ticks!=id.Started){result.Ended++;continue;}var actual=Read(p);if(actual==null)result.Unknown++;else if(Same(id,actual))result.Remaining++;else result.Unknown++;}}catch(ArgumentException){result.Ended++;}catch{result.Unknown++;}}
   return result;
  }
  public static int SelfTest(){
   var checks=new List<string>();bool ok=true;Action<string,bool> t=delegate(string n,bool pass){ok&=pass;checks.Add((pass?"PASS ":"FAIL ")+n);};
   string basePath=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Fixtures","TrayExample.exe");
   var a=new Identity{Id=1,Session=3,Started=4,Path=basePath,Name="TrayExample",Sid="S-1-test"};
   var names=new[]{"TrayExample","TrayExampleHelper"};string w=@"C:\Windows";string wd=@"C:\ForbiddenWinDis";
   t("approved executable and current owner",Match(a,basePath,names,3,"S-1-test",w,wd));
   a.Path=@"C:\Windows\TrayExample.exe";t("Windows system directory excluded",!Match(a,basePath,names,3,"S-1-test",w,wd));a.Path=basePath;
   t("different session excluded",!Match(a,basePath,names,4,"S-1-test",w,wd));
   t("different owner excluded",!Match(a,basePath,names,3,"S-1-other",w,wd));
   a.Name="explorer";t("Explorer excluded even if in allowlist",!Match(a,basePath,new[]{"explorer"},3,"S-1-test",w,wd));a.Name="TrayExample";
   var changed=new Identity{Id=1,Session=3,Started=5,Path=basePath,Name="TrayExample",Sid="S-1-test"};t("PID reuse start-time mismatch rejected",!Same(a,changed));
   // Disposable copy of THIS executable, never a user's app. Fixture only.
   try{
    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(basePath));File.Copy(Process.GetCurrentProcess().MainModule.FileName,basePath,true);
    using(var child=Process.Start(new ProcessStartInfo(basePath,"--fixture-child"){UseShellExecute=false,CreateNoWindow=true})){
     System.Threading.Thread.Sleep(300);var id=Read(child);t("disposable fixture identity",id!=null&&String.Equals(id.Path,basePath,StringComparison.OrdinalIgnoreCase));
     if(id!=null){using(var p=Reopen(id)){t("verified PID can be reopened",p!=null);if(p!=null)p.Kill();}t("only fixture child terminated",child.WaitForExit(3000));}
     if(!child.HasExited){child.Kill();child.WaitForExit(3000);}
    }
    File.Delete(basePath);
   }catch(Exception e){t("disposable fixture "+e.GetType().Name,false);}
   File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"exit-selftest.txt"),checks.ToArray());return ok?0:1;
  }
 }
 sealed class ExitDialog:Window{
  public int Choice{get;private set;}
  public ExitDialog(Window owner,TrayApps.App app,int count){
   Owner=owner;Ui.Basic(this);Title="WinDis — Завершение приложения";Width=440;SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;Topmost=true;
   var box=new StackPanel();var head=new Grid{Margin=new Thickness(0,0,0,12)};head.Children.Add(Ui.Text("Завершить "+app.Name+"?",20,Ui.Fore,true));head.Children.Add(Ui.Close(this));box.Children.Add(head);
   var info=Ui.Text("Подтверждена группа процессов: "+count+". Закрытие приложения может привести к потере несохранённых данных.",13,Ui.Muted);info.Margin=new Thickness(0,0,0,12);box.Children.Add(info);
   if(app.Id=="chatgpt"){var warning=Ui.Text("Важно: ChatGPT будет полностью закрыт, активный голосовой звонок или работа Codex могут прерваться.",13,Ui.B("#FFB0A8"),true);warning.Margin=new Thickness(0,0,0,14);box.Children.Add(warning);}
   var graceful=Ui.TextButton("Закрыть окна обычным способом",delegate{Choice=1;Close();});graceful.Margin=new Thickness(0,0,0,8);box.Children.Add(graceful);
   var force=Ui.TextButton("Принудительно завершить процессы",delegate{Choice=2;Close();},Ui.B("#8E414A"));force.Margin=new Thickness(0,0,0,8);box.Children.Add(force);
   box.Children.Add(Ui.TextButton("Отмена",delegate{Close();},Ui.B("#414550")));Content=Ui.Frame(box,new Thickness(20));
  }
 }

 sealed class TrayWindow:Window {
  readonly StackPanel root=new StackPanel();
  readonly TextBlock message=Ui.Text("",11,Ui.Muted); readonly Dictionary<string,Border> appCards=new Dictionary<string,Border>(); bool busyExit,pendingClose;
  public TrayWindow(){
   Ui.Basic(this);Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(busyExit){pendingClose=true;e.Cancel=true;}};Title="WinDis — Фоновые приложения";Width=390;SizeToContent=SizeToContent.Height;ShowInTaskbar=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;Left=SystemParameters.WorkArea.Right-Width-18;Top=SystemParameters.WorkArea.Top+56;
   Content=Ui.Frame(root,new Thickness(16));
   var head=new Grid{Margin=new Thickness(2,0,2,12)};var title=new StackPanel();title.Children.Add(Ui.Text("WinDis  /  Система",10,Ui.Subtle,true));title.Children.Add(Ui.Text("Фоновые приложения",22,Ui.Fore,true));head.Children.Add(title);head.Children.Add(Ui.Close(this));root.Children.Add(head);
   var note=Ui.Text("Приложения текущего сеанса",11,Ui.Muted);note.Margin=new Thickness(2,0,2,10);root.Children.Add(note);
   var list=new StackPanel();var apps=TrayApps.Scan();
   foreach(var app in apps){
    var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
    var icon=TrayApps.Icon(app,29);icon.Margin=new Thickness(0,0,9,0);grid.Children.Add(icon);
    var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
    words.Children.Add(Ui.Text(app.Name,14,Ui.Fore,true));
    words.Children.Add(Ui.Text(app.Window!=IntPtr.Zero?"Окно доступно":"Работает в фоне",11,Ui.Muted));
    Grid.SetColumn(words,1);grid.Children.Add(words);
    var actions=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Orientation=Orientation.Horizontal}; if(app.Window!=IntPtr.Zero||TrayApps.CanLaunch(app)){
     var b=Ui.TextButton(app.Window!=IntPtr.Zero?"Показать":"Открыть",delegate{
      if(TrayApps.Open(app)){Close();}else message.Text="Не удалось открыть приложение. Используйте значки Windows.";
     },Ui.B("#334D5360"));b.Padding=new Thickness(7,6,7,6);b.VerticalAlignment=VerticalAlignment.Center;actions.Children.Add(b);
    }
    var exit=Ui.TextButton("Завершить",delegate{RequestExit(app);},Ui.B("#396D4851"));exit.Margin=new Thickness(4,0,0,0);exit.Padding=new Thickness(7,6,7,6);if(!String.IsNullOrEmpty(app.Path))actions.Children.Add(exit);Grid.SetColumn(actions,2);grid.Children.Add(actions);var card=new Border{Child=grid,Background=Ui.B("#15FFFFFF"),BorderBrush=Ui.B("#12FFFFFF"),BorderThickness=new Thickness(0,0,0,1),CornerRadius=new CornerRadius(10),Padding=new Thickness(9,8,9,8),Margin=new Thickness(0,0,0,4)};list.Children.Add(card);appCards[app.Id]=card;
   }
   if(apps.Count==0)list.Children.Add(Ui.Card(Ui.Text("Распознанные приложения не найдены.",13,Ui.Muted)));
   var scroll=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=415};try{scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=(Style)System.Windows.Markup.XamlReader.Parse(File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TrayScrollbar.xaml")));}catch{}root.Children.Add(scroll);
   message.Margin=new Thickness(2,4,0,0);root.Children.Add(message);
  }
  void RequestExit(TrayApps.App app){
   var ids=ExitScope.Capture(app);
   if(ids.Count==0){message.Text="Безопасно подтвердить процессы этой программы не удалось.";return;}
   var dialog=new ExitDialog(this,app,ids.Count);dialog.ShowDialog();if(dialog.Choice==0)return;
   bool force=dialog.Choice==2;message.Text="Завершаю подтверждённые процессы…";IsEnabled=false;busyExit=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate{
    ExitScope.Result result=null;try{result=ExitScope.Execute(ids,force);}catch{}
    Dispatcher.BeginInvoke(new Action(delegate{
     IsEnabled=true;busyExit=false;if(pendingClose){Close();return;}
     if(result==null){message.Text="Не удалось подтвердить завершение.";return;}
     var remaining=ExitScope.Capture(app).Count;
     message.Text="Завершено "+result.Ended+" из "+result.Targeted+". "+(remaining==0?"Подтверждённых процессов больше нет.":"Осталось подтверждённых процессов: "+remaining+".")+(result.Unknown>0?" Не удалось проверить: "+result.Unknown+".":""); if(remaining==0&&result.Unknown==0){Border card;if(appCards.TryGetValue(app.Id,out card)){var panel=card.Parent as Panel;if(panel!=null)panel.Children.Remove(card);appCards.Remove(app.Id);}}
    }));
   });
  }
 }
 static class TrayApps {
  internal sealed class App {public string Id,Name,IconName,Path;public IntPtr Window;}
  // Explicit recognition of mainstream and installed app families; helpers are grouped, never shown as separate services.
  static readonly string[][] catalog={
   new[]{"chatgpt","ChatGPT","chatgpt","ChatGPT"},
   new[]{"chrome","Google Chrome","chrome","chrome"},new[]{"edge","Microsoft Edge","edge","msedge"},
   new[]{"steam","Steam","steam","steam"},new[]{"epic","Epic Games","", "EpicGamesLauncher"},

   new[]{"telegram","Telegram","chat","Telegram"},new[]{"discord","Discord","","Discord"},
   new[]{"onedrive","OneDrive","","OneDrive"},new[]{"whatsapp","WhatsApp","","WhatsApp"},
   new[]{"spotify","Spotify","music","Spotify"},new[]{"wallpaper","Wallpaper Engine","","wallpaper64","wallpaper32"},
   new[]{"nvidia","NVIDIA Overlay","","NVIDIA Overlay"},new[]{"asus","ASUS DriverHub","","ASUS DriverHub"},
   new[]{"blender","Blender","blender","blender"},
   new[]{"signal","Signal","","Signal"},new[]{"zoom","Zoom","","Zoom"},new[]{"teams","Microsoft Teams","","ms-teams","Teams"},
   new[]{"wireguard","WireGuard","","wireguard"},new[]{"proton","Proton VPN","","ProtonVPN","Proton VPN"},
   new[]{"tailscale","Tailscale","","tailscale-ipn","tailscale-ui"},new[]{"clash","Clash","","clash-verge","Clash for Windows"},
   new[]{"qbittorrent","qBittorrent","","qbittorrent"},new[]{"vscode","Visual Studio Code","","Code"},
   new[]{"obs","OBS Studio","","obs64"},new[]{"firefox","Firefox","","firefox"}
  };
  delegate bool EnumProc(IntPtr h,IntPtr l);
  [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc cb,IntPtr l);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,uint cmd);
  [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr hwnd,int idx);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int sz);
  [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
  [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
  [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
  public static List<App> Scan(){
   int session=Process.GetCurrentProcess().SessionId;
   var windows=new Dictionary<int,IntPtr>();
   EnumWindows(delegate(IntPtr h,IntPtr ignored){
    try{
     if(!IsWindowVisible(h)||GetWindow(h,4)!=IntPtr.Zero||(GetWindowLong(h,-20)&0x80)!=0)return true;
     int cloaked;if(DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked!=0)return true;
     uint id;GetWindowThreadProcessId(h,out id);if(id!=0&&!windows.ContainsKey((int)id))windows[(int)id]=h;
    }catch{}return true;
   },IntPtr.Zero);
   var apps=new Dictionary<string,App>(StringComparer.OrdinalIgnoreCase);
   foreach(var p in Process.GetProcesses()){
    using(p)try{
     if(p.SessionId!=session||p.Id==Process.GetCurrentProcess().Id)continue;
     var info=catalog.FirstOrDefault(x=>x.Skip(3).Any(n=>String.Equals(n,p.ProcessName,StringComparison.OrdinalIgnoreCase)));
     if(info==null)continue; // do not infer identity or enumerate unknown/system processes
     App app;if(!apps.TryGetValue(info[0],out app)){app=new App{Id=info[0],Name=info[1],IconName=info[2]};apps.Add(info[0],app);}
     IntPtr hwnd;if(windows.TryGetValue(p.Id,out hwnd)&&app.Window==IntPtr.Zero)app.Window=hwnd;
     if(String.IsNullOrEmpty(app.Path))try{var path=p.MainModule.FileName;if(File.Exists(path))app.Path=path;}catch{}
    }catch{}
   }
   return apps.Values.OrderBy(x=>x.Id=="chatgpt"?0:1).ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
  }
  public static Image Icon(App app,double size){
   if(!String.IsNullOrEmpty(app.IconName)){
    var v=Ui.Icon(app.IconName,size);if(v.Source!=null)return v;
   }
   try{if(!String.IsNullOrEmpty(app.Path))using(var ico=System.Drawing.Icon.ExtractAssociatedIcon(app.Path)){
    if(ico!=null){var bmp=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(64,64));bmp.Freeze();var v=new Image{Source=bmp,Width=size,Height=size};RenderOptions.SetBitmapScalingMode(v,BitmapScalingMode.HighQuality);return v;}
   }}catch{}
   return Ui.Icon("applications",size);
  }
  public static string[] GroupNames(App app){var item=catalog.FirstOrDefault(x=>x[0]==app.Id);if(item==null)return new string[0];var names=item.Skip(3).ToList();if(app.Id=="steam")names.Add("steamwebhelper");if(app.Id=="epic")names.Add("EpicWebHelper");return names.ToArray();}
  public static bool CanLaunch(App app){return !String.IsNullOrEmpty(app.Path)&&app.Id!="asus"&&app.Id!="nvidia"&&app.Id!="wallpaper";}
  public static bool Open(App app){
   try{
    if(app.Window!=IntPtr.Zero&&IsWindow(app.Window)){if(IsIconic(app.Window))ShowWindowAsync(app.Window,9);return SetForegroundWindow(app.Window);}
    if(!CanLaunch(app)||!File.Exists(app.Path))return false;
    Process.Start(new ProcessStartInfo(app.Path){UseShellExecute=true});return true;
   }catch{return false;}
  }
  public static void Probe(){var apps=Scan();File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tray-probe.txt"),apps.Select(x=>x.Name+" | "+(x.Window!=IntPtr.Zero?"window":"background")+" | icon="+(Icon(x,32).Source!=null?"ok":"missing")).ToArray());}
 }

 static class SettingsAudit {
  public static bool Enabled;
  public static readonly List<string> Calls=new List<string>();
  public static readonly Dictionary<string,int> Theme=new Dictionary<string,int>{{"AppsUseLightTheme",1},{"SystemUsesLightTheme",0},{"EnableTransparency",1}};
  public static int Volume=42,Brightness=-1;public static bool Muted=false,ConfirmRestore=false;
  public static DesktopState Desktop=new DesktopState{Mode="WinDis",Overlay=true,Grid=true};
  public static void Record(string s){Calls.Add(s);}
  public static string WallpaperFixture(){return System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Desktop","WinDis-Wallpaper.png"));}
 }

 sealed class DesktopState {
  public string Mode;public bool Overlay;public bool? Grid;
 }
 static class DeskActions {
  static readonly string Root=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
  static readonly string Icons=System.IO.Path.Combine(Root,"Desktop","Icons");
  static readonly string OverlayExe=System.IO.Path.Combine(Icons,"WinDisDesktopIcons.exe");
  public sealed class Command{public string File,Args;public bool Wait,Hidden;}
  static string cachedPowerShell;
  public static string Runtime(){
   if(!String.IsNullOrEmpty(cachedPowerShell)&&File.Exists(cachedPowerShell))return cachedPowerShell;
   var programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
   string standalone=System.IO.Path.Combine(programFiles,"PowerShell","7","pwsh.exe");
   if(File.Exists(standalone))return cachedPowerShell=standalone;
   string native=System.IO.Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe");
   return cachedPowerShell=native;
  }

  public static DesktopState Read(){if(SettingsAudit.Enabled)return SettingsAudit.Desktop;
   var state=new DesktopState{Mode="Unknown"};
   try{string mode=File.ReadAllText(System.IO.Path.Combine(Icons,"desktop-mode.txt")).Trim();if(mode=="Windows"||mode=="WinDis")state.Mode=mode;}catch{}
   foreach(var p in Process.GetProcessesByName("WinDisDesktopIcons"))using(p)try{
    if(!p.HasExited&&String.Equals(System.IO.Path.GetFullPath(p.MainModule.FileName),OverlayExe,StringComparison.OrdinalIgnoreCase)){state.Overlay=true;break;}
   }catch{}
   if(state.Mode=="WinDis"&&state.Overlay)try{string v=File.ReadAllText(System.IO.Path.Combine(Icons,"grid-options.txt")).Trim();if(v=="1"||v=="0")state.Grid=v=="1";}catch(FileNotFoundException){state.Grid=false;}catch{}
   return state;
  }
  public static bool? ReadGrid(){if(SettingsAudit.Enabled)return SettingsAudit.Desktop.Grid;try{string v=File.ReadAllText(System.IO.Path.Combine(Icons,"grid-options.txt")).Trim();return v=="1"?(bool?)true:v=="0"?(bool?)false:null;}catch{return null;}} static string Quote(string s){return "\""+s+"\"";}
  public static Command Plan(string action,DesktopState state,bool confirmed){
   if(action=="mode-windis"||action=="mode-windows"){
    string script=System.IO.Path.Combine(Icons,"Set-DesktopMode.ps1");if(!File.Exists(script))return null;
    string runtime=SettingsAudit.Enabled?"verified-pwsh.exe":Runtime();if(String.IsNullOrEmpty(runtime))return null;return new Command{File=runtime,Args="-NoLogo -NoProfile -NonInteractive -File "+Quote(script)+" -Mode "+(action=="mode-windis"?"WinDis":"Windows"),Wait=true,Hidden=true};
   }
   if(action=="align"||action=="grid"){
    if(state.Mode!="WinDis"||!state.Overlay||!File.Exists(OverlayExe))return null;
    return new Command{File=OverlayExe,Args=action=="align"?"--align":"--toggle-grid",Wait=true,Hidden=true};
   }
   if(action=="explorer")return new Command{File="explorer.exe",Args="shell:MyComputerFolder"};
   if(action=="windows-settings")return new Command{File="ms-settings:",Args=""};
   if(action=="computer"){
    var finder=System.IO.Path.Combine(Root,"Finder","WinDisFinder.exe");return File.Exists(finder)?new Command{File=finder,Args="--computer"}:null;
   }
   if(action=="restore"&&confirmed){string file=System.IO.Path.Combine(Root,"Restore.vbs");return File.Exists(file)?new Command{File="wscript.exe",Args=Quote(file)}:null;}
   return null;
  }
  public static int Run(Command c){
   if(c==null)return -1; if(SettingsAudit.Enabled){SettingsAudit.Record("desk:"+c.File+"|"+c.Args);if(c.Args.EndsWith("-Mode WinDis"))SettingsAudit.Desktop=new DesktopState{Mode="WinDis",Overlay=true,Grid=true};else if(c.Args.EndsWith("-Mode Windows"))SettingsAudit.Desktop=new DesktopState{Mode="Windows",Overlay=false,Grid=null};else if(c.Args=="--toggle-grid")SettingsAudit.Desktop.Grid=!(SettingsAudit.Desktop.Grid??false);return 0;}
   var info=new ProcessStartInfo(c.File,c.Args??""){UseShellExecute=!c.Hidden,CreateNoWindow=c.Hidden,WindowStyle=c.Hidden?ProcessWindowStyle.Hidden:ProcessWindowStyle.Normal};
   var p=Process.Start(info);if(!c.Wait||p==null){if(p!=null)p.Dispose();return 0;}using(p){if(!p.WaitForExit(15000))return -2;return p.ExitCode;}
  }
  public static int SelfTest(){
   var lines=new List<string>();bool all=true;Action<string,bool> t=delegate(string label,bool pass){all&=pass;lines.Add((pass?"PASS ":"FAIL ")+label);};
   var win=new DesktopState{Mode="Windows",Overlay=false,Grid=null};var wd=new DesktopState{Mode="WinDis",Overlay=true,Grid=true};
   var c=Plan("mode-windis",win,false);t("mode WinDis exact script",c!=null&&c.Args.EndsWith("-Mode WinDis")&&c.Hidden&&c.Wait);
   c=Plan("mode-windows",wd,false);t("mode Windows exact script",c!=null&&c.Args.EndsWith("-Mode Windows")&&c.Hidden&&c.Wait);
   t("Windows mode blocks align",Plan("align",win,false)==null);t("Windows mode blocks grid",Plan("grid",win,false)==null);
   t("stopped overlay blocks grid",Plan("grid",new DesktopState{Mode="WinDis",Overlay=false},false)==null);
   c=Plan("align",wd,false);t("align route verified",c!=null&&c.Args=="--align");c=Plan("grid",wd,false);t("grid route verified",c!=null&&c.Args=="--toggle-grid");
   c=Plan("explorer",win,false);t("native Explorer route",c!=null&&c.File=="explorer.exe"&&c.Args=="shell:MyComputerFolder");
   c=Plan("windows-settings",win,false);t("native Settings route",c!=null&&c.File=="ms-settings:");
   c=Plan("computer",wd,false);t("WinDis Finder route",c!=null&&c.Args=="--computer");
   t("restore requires confirmation",Plan("restore",wd,false)==null);c=Plan("restore",wd,true);t("confirmed restore exact script",c!=null&&c.File=="wscript.exe"&&c.Args.EndsWith("Restore.vbs\""));
   t("unknown command denied",Plan("arbitrary",wd,true)==null);
   File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"desktop-command-selftest.txt"),lines.ToArray());return all?0:1;
  }
 }
 sealed class RestoreDialog:Window{
  public bool Confirmed;
  public RestoreDialog(Window owner){
   Owner=owner;Ui.Basic(this);Title="Восстановить оформление Windows";Width=430;SizeToContent=SizeToContent.Height;WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;Topmost=true;
   var panel=new StackPanel();var head=new Grid{Margin=new Thickness(0,0,0,15)};var title=Ui.Text("Вернуть оформление Windows?",19,Ui.Fore,true);title.Margin=new Thickness(0,0,34,0);head.Children.Add(title);head.Children.Add(Ui.Close(this));panel.Children.Add(head);
   var desc=Ui.Text("WinDis завершит работу и восстановит сохранённые системные параметры, панель задач, оформление и маршрутизацию папок. Ваши личные файлы и документы не удаляются.",13,Ui.Muted);desc.Margin=new Thickness(0,0,0,16);panel.Children.Add(desc);
   var restore=Ui.TextButton("Восстановить Windows",delegate{Confirmed=true;Close();},Ui.B("#82454D"));restore.Margin=new Thickness(0,0,0,9);panel.Children.Add(restore);
   panel.Children.Add(Ui.TextButton("Отмена",delegate{Close();},Ui.B("#42454C")));Content=Ui.Frame(panel,new Thickness(20));
  }
 }

 sealed class SettingsWindow:Window {
  readonly StackPanel sidebar=new StackPanel(),body=new StackPanel();
  readonly TextBlock notice=Ui.Text("",12,Ui.Muted);readonly TextBlock pageTitle=Ui.Text("",25,Ui.Fore,true);
  readonly Dictionary<string,Button> nav=new Dictionary<string,Button>();
  readonly string[][] categories={new[]{"appearance","settings","Оформление"},new[]{"desktop","desktop","Рабочий стол"},new[]{"sound","volume","Звук"},new[]{"display","brightness","Дисплей"},new[]{"network","wifi","Сеть"},new[]{"bluetooth","bluetooth","Bluetooth"},new[]{"notifications","notifications","Уведомления"},new[]{"privacy","lock","Конфиденциальность"}};
  public SettingsWindow(string category){
   Ui.Basic(this);Title="WinDis — Системные настройки";Width=Math.Min(910,SystemParameters.WorkArea.Width-36);Height=Math.Min(620,SystemParameters.WorkArea.Height-36);WindowStartupLocation=WindowStartupLocation.CenterScreen;ShowInTaskbar=true;
   var layout=new Grid();layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(220)});layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
   var left=new Border{Background=Liquid.Paint("#162E40","#1D2535","#252330"),CornerRadius=new CornerRadius(19),Margin=new Thickness(6),BorderThickness=new Thickness(1),BorderBrush=Liquid.Edge,Padding=new Thickness(10,12,8,10),Child=sidebar};layout.Children.Add(left);
   sidebar.Children.Add(Ui.Row("brand","WinDis","Системные настройки",38));
   var navHeader=Ui.Text("СИСТЕМА",10,Ui.Subtle,true);navHeader.Margin=new Thickness(10,25,0,10);sidebar.Children.Add(navHeader);
   foreach(var data in categories){string key=data[0];var item=Ui.Btn(Ui.Row(data[1],data[2],null,25),delegate{Navigate(key);},Brushes.Transparent,10,8);item.Margin=new Thickness(0,0,0,3);nav.Add(key,item);sidebar.Children.Add(item);}
   var main=new Grid{Margin=new Thickness(23,16,20,16)};main.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});main.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});main.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var header=new Grid{Margin=new Thickness(0,0,0,18)};header.Children.Add(pageTitle);header.Children.Add(Ui.Close(this));header.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(e.ButtonState==MouseButtonState.Pressed&&e.OriginalSource==pageTitle)try{DragMove();}catch{}};
   main.Children.Add(header);var scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};try{scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=(Style)System.Windows.Markup.XamlReader.Parse(File.ReadAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TrayScrollbar.xaml")));}catch{}Grid.SetRow(scroll,1);main.Children.Add(scroll);notice.Margin=new Thickness(0,8,0,0);Grid.SetRow(notice,2);main.Children.Add(notice);
   Grid.SetColumn(main,1);layout.Children.Add(main);Content=Ui.SettingsFrame(layout);Navigate(nav.ContainsKey(category)?category:"appearance");
  }
  bool changingTheme;
  void AudioTheme(){
   bool active=String.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\AppEvents\Schemes","","") as string,"WinDis.Glass",StringComparison.OrdinalIgnoreCase);
   string script=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Tools","SoundTheme.ps1"));
   var box=new StackPanel();
   box.Children.Add(Ui.Text("Системные звуки",15,Ui.Fore,true));
   var sub=Ui.Text(active?"Включена схема WinDis. Отключённые события остаются без звука.":"Короткие сигналы WinDis для уведомлений, ошибок и подключения устройств.",13,Ui.Muted);
   sub.Margin=new Thickness(0,4,0,12);box.Children.Add(sub);
   var toggle=Ui.TextButton(active?"Вернуть прежнюю схему":"Включить схему WinDis",async delegate{
     string mode=active?"Restore":"Apply";
     if(SettingsAudit.Enabled){SettingsAudit.Record("windis-audio:"+mode);return;}
     if(changingTheme)return;
     changingTheme=true;notice.Text="Обновление звуков…";
     try{
       var runtime=DeskActions.Runtime();
       bool ok=await System.Threading.Tasks.Task.Run(delegate{
        using(var p=Process.Start(new ProcessStartInfo(runtime,"-NoProfile -NonInteractive -File \""+script+"\" -Mode "+mode){UseShellExecute=false,CreateNoWindow=true})){
          p.WaitForExit();return p.ExitCode==0;
        }
       });
       if(box.IsVisible)Navigate("sound");
       notice.Text=ok?"Схема звуков обновлена.":"Не удалось сменить схему звуков.";
     }catch{notice.Text="Не удалось открыть средство настройки звуков.";}finally{changingTheme=false;}
   },Ui.B("#385D8C"));
   toggle.IsEnabled=File.Exists(script)&&File.Exists(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","State","original.json"))||SettingsAudit.Enabled;
   box.Children.Add(toggle);body.Children.Add(Ui.Card(box));
  }
  internal int AuditRoutes(){
   var checks=new List<string>();bool all=true;int routed=0,navCount=0,conditional=0;
   Action<string,bool> test=delegate(string label,bool ok){all&=ok;checks.Add((ok?"PASS ":"FAIL ")+label);};
   Action<string> go=delegate(string page){nav[page].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));navCount++;test("navigation "+page,body.Children.Count>0);};
   Func<string,Button> button=delegate(string text){return FindAll<Button>(body).FirstOrDefault(b=>ButtonName(b).IndexOf(text,StringComparison.OrdinalIgnoreCase)>=0);};
   Action<string,string> click=delegate(string label,string route){var b=button(label);int before=SettingsAudit.Calls.Count;if(b!=null&&b.IsEnabled)b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    bool ok=b!=null&&b.IsEnabled&&SettingsAudit.Calls.Skip(before).Any(x=>x.IndexOf(route,StringComparison.OrdinalIgnoreCase)>=0);
    test(label+" -> "+route,ok);routed++;
   };
   go("appearance");click("Тёмная тема приложений","theme:AppsUseLightTheme=0");click("Тёмная тема системы","theme:SystemUsesLightTheme=1");click("Эффекты прозрачности","theme:EnableTransparency=0");click("Расширенные параметры персонализации","native:ms-settings:personalization");
   go("desktop");click("Значки WinDis","-Mode WinDis");click("Значки Windows","-Mode Windows");
   // Rebuild real desktop controls in the fixture Windows mode and assert they're truly disabled.
   go("desktop");var align=button("Выровнять значки");var grid=button("Привязка к сетке");test("Windows mode UI disables align/grid",align!=null&&grid!=null&&!align.IsEnabled&&!grid.IsEnabled);conditional++;
   click("Значки WinDis","-Mode WinDis");go("desktop");
   click("Выровнять значки","--align");click("Привязка к сетке","--toggle-grid");
   var menu=FindAll<Border>(body).Select(b=>b.ContextMenu).FirstOrDefault(m=>m!=null);
   if(menu!=null){foreach(var item in menu.Items.OfType<MenuItem>()){int n=SettingsAudit.Calls.Count;item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));test("context "+item.Header,SettingsAudit.Calls.Count>n);routed++;}}
   else test("desktop context menu exists",false);
   click("Мой компьютер","WinDisFinder.exe");click("Проводник Windows","shell:MyComputerFolder");click("Системные параметры Windows","ms-settings:");
   SettingsAudit.ConfirmRestore=false;int old=SettingsAudit.Calls.Count;var restore=button("Восстановить Windows");if(restore!=null)restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));test("restore cancellation launches nothing",SettingsAudit.Calls.Skip(old).All(x=>!x.Contains("Restore.vbs")));conditional++;
   SettingsAudit.ConfirmRestore=true;click("Восстановить Windows","Restore.vbs");
   var wallpapers=FindAll<Button>(body).Where(x=>ButtonName(x).Contains("Применить обои")).ToList();for(int i=0;i<wallpapers.Count;i++){int n=SettingsAudit.Calls.Count;wallpapers[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));test("wallpaper "+i,SettingsAudit.Calls.Skip(n).Any(x=>x.StartsWith("wallpaper:")));routed++;}test("both wallpaper choices present",wallpapers.Count==2);
   click("Выбрать своё изображение","wallpaper:");click("Расширенные параметры рабочего стола","ms-settings:personalization-background");
   go("sound");var slider=FindAll<Slider>(body).FirstOrDefault();int volumeCount=SettingsAudit.Calls.Count;if(slider!=null)slider.Value=43;test("volume slider -> CoreAudio route",SettingsAudit.Calls.Skip(volumeCount).Contains("volume:43"));routed++;click("схему","windis-audio:");
   click("Выключить звук","mute:True");click("Включить звук","mute:False");click("Устройства ввода, вывода и микшер","ms-settings:sound");
   go("display");test("unsupported brightness no slider",!FindAll<Slider>(body).Any());conditional++;click("Разрешение, масштаб и частота обновления","ms-settings:display");
   SettingsAudit.Brightness=55;go("display");slider=FindAll<Slider>(body).FirstOrDefault();int bn=SettingsAudit.Calls.Count;if(slider!=null)slider.Value=56;test("supported brightness fixture -> WMI route",SettingsAudit.Calls.Skip(bn).Contains("brightness:56"));routed++;
   go("network");click("Настройка сетей","ms-settings:network");click("Параметры Wi-Fi","ms-settings:network-wifi");
   go("bluetooth");click("Bluetooth и устройства","ms-settings:bluetooth");
   go("notifications");click("Открыть центр уведомлений","native:notifications");click("Не беспокоить и параметры уведомлений","ms-settings:notifications");
   go("privacy");click("Конфиденциальность Windows","ms-settings:privacy");click("Безопасность Windows","ms-settings:windowsdefender");
   checks.Add("Routed control activations="+routed+"; navigation checks="+navCount+"; conditional checks="+conditional+"; no live writes");
   checks.AddRange(SettingsAudit.Calls.Select(x=>"ROUTE "+x));
   File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"settings-routed-audit.txt"),checks.ToArray());return all?0:1;
  }
  static IEnumerable<T> FindAll<T>(DependencyObject root) where T:DependencyObject{
   if(root==null)yield break;var current=root as T;if(current!=null)yield return current;
   foreach(object o in LogicalTreeHelper.GetChildren(root)){var child=o as DependencyObject;if(child==null)continue;foreach(var n in FindAll<T>(child))yield return n;}
  }
  static string ButtonName(Button b){var tooltip=b.ToolTip as string;return (tooltip??"")+" "+String.Join(" ",FindAll<TextBlock>(b).Select(x=>x.Text));}

  void Navigate(string key){
   foreach(var n in nav)n.Value.Background=n.Key==key?Ui.B("#464F60"):Brushes.Transparent;
   pageTitle.Text=key=="desktop"?"Рабочий стол и оболочка":categories.First(x=>x[0]==key)[2];body.Children.Clear();notice.Text="";
   switch(key){
    case "appearance":
     Intro("Светлая или тёмная тема Windows и прозрачность системных элементов. WinDis сохраняет собственный тёмный стиль.");
     var options=new StackPanel();options.Children.Add(Toggle("Тёмная тема приложений","Меняет стандартный режим Windows-приложений.",Personal.Value("AppsUseLightTheme",1)==0,delegate(bool on){return Personal.Set("AppsUseLightTheme",on?0:1);}));
     options.Children.Add(Toggle("Тёмная тема системы","Пуск, панель задач и элементы Windows.",Personal.Value("SystemUsesLightTheme",0)==0,delegate(bool on){return Personal.Set("SystemUsesLightTheme",on?0:1);}));
     options.Children.Add(Toggle("Эффекты прозрачности","Разрешает системные эффекты прозрачности.",Personal.Value("EnableTransparency",1)!=0,delegate(bool on){return Personal.Set("EnableTransparency",on?1:0);}));
     body.Children.Add(Ui.Card(options));NativeLink("Расширенные параметры персонализации","ms-settings:personalization");break;
    case "desktop":
     DesktopShell();Intro("Обои рабочего стола");
     Wallpaper("WinDis-Wallpaper.png","WinDis — основной");Wallpaper("WinDis-Landscape.png","WinDis — пейзаж");
     body.Children.Add(Ui.TextButton("Выбрать своё изображение…",delegate{if(SettingsAudit.Enabled){SettingsAudit.Record("file-picker");ApplyWallpaper(SettingsAudit.WallpaperFixture());return;}var dialog=new OpenFileDialog{Filter="Изображения|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true};if(dialog.ShowDialog(this)==true)ApplyWallpaper(dialog.FileName);}));NativeLink("Расширенные параметры рабочего стола","ms-settings:personalization-background");break;
    case "sound":
     Intro("Выход звука и системная громкость");body.Children.Add(Ui.Level("volume","Громкость",Audio.Get(),Audio.Set,notice,null));int mute=Audio.GetMute();if(mute>=0){var muteButton=Ui.TextButton(mute==1?"Включить звук":"Выключить звук",delegate{if(Audio.SetMute(mute==0)){Navigate("sound");notice.Text="Состояние звука обновлено.";}else notice.Text="Windows не подтвердила изменение.";});muteButton.Margin=new Thickness(0,0,0,10);body.Children.Add(muteButton);}AudioTheme();NativeLink("Устройства ввода, вывода и микшер","ms-settings:sound");break;
    case "display":
     Intro("Подсветка экрана и подробные параметры монитора");body.Children.Add(Ui.Level("brightness","Яркость",Display.Get(),Display.Set,notice,null));NativeLink("Разрешение, масштаб и частота обновления","ms-settings:display");break;
    case "network":
     Intro("Текущее подключение определяется Windows.");body.Children.Add(Ui.Card(Ui.Row(Network.Summary().StartsWith("Ethernet")?"network":"wifi",Network.Summary(),"Состояние активных сетевых интерфейсов",42)));
     NativeLink("Настройка сетей и Wi-Fi","ms-settings:network");NativeLink("Параметры Wi-Fi Windows","ms-settings:network-wifi");break;
    case "bluetooth":
     Intro("Для подключения и удаления устройств используется системный интерфейс Windows.");NativeLink("Bluetooth и устройства","ms-settings:bluetooth");break;
    case "notifications":
     Intro("WinDis открывает настоящую историю Windows, не читая и не сохраняя уведомления.");
     body.Children.Add(Ui.Card(Ui.Btn(Ui.Row("notifications","Открыть центр уведомлений","Оригинальная история Windows",40),delegate{Native.ShowNotifications();},Ui.B("#414754"),12,12)));
     NativeLink("Не беспокоить и параметры уведомлений","ms-settings:notifications");break;
    case "privacy":
     Intro("Доступ к камере, микрофону и конфиденциальным данным регулируется Windows. WinDis не меняет эти разрешения.");
     NativeLink("Конфиденциальность Windows","ms-settings:privacy");NativeLink("Безопасность Windows","ms-settings:windowsdefender");break;
   }
  }
  void DesktopShell(){
   var state=DeskActions.Read();var mode=state.Mode=="Unknown"?"Не определён":state.Mode;
   Intro("Режим рабочего стола, размещение значков и доступ к стандартным функциям Windows.");
   var modes=new StackPanel();modes.Children.Add(Ui.Text("Значки рабочего стола",15,Ui.Fore,true));
   var stat=Ui.Text("Сохранённый режим: "+mode+" · "+(state.Overlay?"оболочка WinDis запущена":"оболочка WinDis не запущена"),12,Ui.Muted);stat.Margin=new Thickness(0,4,0,12);modes.Children.Add(stat);
   var choices=new Grid();choices.ColumnDefinitions.Add(new ColumnDefinition());choices.ColumnDefinitions.Add(new ColumnDefinition());
   var a=Ui.TextButton((state.Mode=="WinDis"?"✓  ":"")+"Значки WinDis",delegate{DoDesktop("mode-windis");},state.Mode=="WinDis"?Ui.B("#3D638E"):Ui.B("#42454D"));a.Margin=new Thickness(0,0,5,0);choices.Children.Add(a);
   var b=Ui.TextButton((state.Mode=="Windows"?"✓  ":"")+"Значки Windows",delegate{DoDesktop("mode-windows");},state.Mode=="Windows"?Ui.B("#3D638E"):Ui.B("#42454D"));b.Margin=new Thickness(5,0,0,0);Grid.SetColumn(b,1);choices.Children.Add(b);modes.Children.Add(choices);body.Children.Add(Ui.Card(modes));
   var gridPanel=new StackPanel();gridPanel.Children.Add(Ui.Text("Расположение значков",15,Ui.Fore,true));
   bool allowed=state.Mode=="WinDis"&&state.Overlay;
   var explain=Ui.Text(allowed?(state.Grid.HasValue?(state.Grid.Value?"Привязка к сетке включена":"Привязка к сетке выключена"):"Состояние сетки не подтверждено"):"Доступно только при запущенном рабочем столе WinDis.",12,Ui.Muted);explain.Margin=new Thickness(0,4,0,10);gridPanel.Children.Add(explain);
   var gridRow=new Grid();gridRow.ColumnDefinitions.Add(new ColumnDefinition());gridRow.ColumnDefinitions.Add(new ColumnDefinition());
   var align=Ui.TextButton("Выровнять значки",delegate{DoDesktop("align");});align.Margin=new Thickness(0,0,5,0);align.IsEnabled=allowed;align.Opacity=allowed?1:.45;gridRow.Children.Add(align);
   var toggle=Ui.TextButton((state.Grid.HasValue&&state.Grid.Value?"✓  ":"")+"Привязка к сетке",delegate{DoDesktop("grid");},state.Grid.HasValue&&state.Grid.Value?Ui.B("#3D638E"):Ui.B("#42454D"));toggle.IsEnabled=allowed&&state.Grid.HasValue;toggle.Opacity=toggle.IsEnabled?1:.45;toggle.Margin=new Thickness(5,0,0,0);Grid.SetColumn(toggle,1);gridRow.Children.Add(toggle);gridPanel.Children.Add(gridRow);
   var layout=Ui.Card(gridPanel);var menu=new ContextMenu{Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),HasDropShadow=true};
   var m1=new MenuItem{Header="Выровнять значки",IsEnabled=allowed};m1.Click+=delegate{DoDesktop("align");};menu.Items.Add(m1);
   var m2=new MenuItem{Header="Привязка к сетке",IsEnabled=allowed&&state.Grid.HasValue,IsCheckable=true,IsChecked=state.Grid==true};m2.Click+=delegate{DoDesktop("grid");};menu.Items.Add(m2);
   StyleDesktopMenu(menu);layout.ContextMenu=menu;body.Children.Add(layout);
   var access=new StackPanel();
   access.Children.Add(Ui.Text("Системные инструменты",15,Ui.Fore,true));
   foreach(var item in new[]{Tuple.Create("computer","Мой компьютер — WinDis"),Tuple.Create("explorer","Проводник Windows"),Tuple.Create("windows-settings","Системные параметры Windows")}){
    string key=item.Item1;var btn=Ui.Btn(Ui.Row(key=="computer"?"computer":key=="explorer"?"finder":"settings",item.Item2,"Открыть  ↗",25),delegate{DoDesktop(key);},Ui.B("#3B3E46"),11,8);btn.Margin=new Thickness(0,8,0,0);access.Children.Add(btn);
   }
   body.Children.Add(Ui.Card(access));
   var restore=new StackPanel();restore.Children.Add(Ui.Text("Вернуть стандартное оформление",15,Ui.Fore,true));var warning=Ui.Text("Остановить WinDis и восстановить сохранённые параметры Windows.",12,Ui.Muted);warning.Margin=new Thickness(0,4,0,10);restore.Children.Add(warning);
   restore.Children.Add(Ui.TextButton("Восстановить Windows…",delegate{if(SettingsAudit.Enabled){if(SettingsAudit.ConfirmRestore)DoDesktop("restore",true);return;}var dialog=new RestoreDialog(this);dialog.ShowDialog();if(dialog.Confirmed)DoDesktop("restore",true);},Ui.B("#78464F")));body.Children.Add(Ui.Card(restore));
  }
  void DoDesktop(string key,bool confirmed=false){
   var before=DeskActions.Read();var cmd=DeskActions.Plan(key,before,confirmed);
   if(cmd==null){notice.Text="Команда недоступна в текущем режиме.";return;}
   if(SettingsAudit.Enabled){DeskActions.Run(cmd);return;}if(!cmd.Wait){try{DeskActions.Run(cmd);notice.Text="Команда открыта.";}catch{notice.Text="Не удалось запустить команду."; }return;}
   notice.Text="Передаю команду WinDis…";IsEnabled=false;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate{
    int code=-1;try{code=DeskActions.Run(cmd);}catch{}
    if(code==0&&key=="grid")for(int i=0;i<20;i++){if(DeskActions.ReadGrid()!=before.Grid)break;System.Threading.Thread.Sleep(120);}
    try{Dispatcher.BeginInvoke(new Action(delegate{
     IsEnabled=true;Navigate("desktop");var after=DeskActions.Read();
     if(code!=0){notice.Text=code==-2?"Команда ещё выполняется; проверьте состояние повторно.":"Команда не подтверждена.";return;}
     if(key=="grid")notice.Text=after.Grid!=before.Grid?"Состояние сетки обновлено.":"Команда передана; изменение сетки ещё не подтверждено.";
     else if(key=="align")notice.Text="Команда выравнивания передана рабочему столу WinDis.";
     else notice.Text="Режим: "+after.Mode+". "+(after.Overlay?"Рабочий стол WinDis запущен.":"Рабочий стол WinDis не запущен.");
    }));}catch{}
   });
  }
  void StyleDesktopMenu(ContextMenu menu){
   var bd=new FrameworkElementFactory(typeof(Border));bd.SetValue(Border.BackgroundProperty,Ui.B("#28282B"));bd.SetValue(Border.BorderBrushProperty,Ui.B("#77777C"));bd.SetValue(Border.BorderThicknessProperty,new Thickness(1));bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(14));bd.SetValue(Border.PaddingProperty,new Thickness(6));
   var presenter=new FrameworkElementFactory(typeof(ItemsPresenter));bd.AppendChild(presenter);menu.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=bd};
   var st=new Style(typeof(MenuItem));st.Setters.Add(new Setter(Control.ForegroundProperty,Ui.Fore));st.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(12,8,12,8)));st.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
   var outer=new FrameworkElementFactory(typeof(Border));outer.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));outer.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});outer.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
   var row=new FrameworkElementFactory(typeof(DockPanel));var check=new FrameworkElementFactory(typeof(TextBlock));check.SetValue(TextBlock.TextProperty,"✓");check.SetValue(TextBlock.WidthProperty,18.0);check.SetValue(UIElement.VisibilityProperty,Visibility.Hidden);check.Name="CheckMark";row.AppendChild(check);
   var text=new FrameworkElementFactory(typeof(ContentPresenter));text.SetValue(ContentPresenter.ContentSourceProperty,"Header");row.AppendChild(text);outer.AppendChild(row);var template=new ControlTemplate(typeof(MenuItem)){VisualTree=outer};
   var hover=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};hover.Setters.Add(new Setter(Control.BackgroundProperty,Ui.B("#48484D")));template.Triggers.Add(hover);
   var checkedTrigger=new Trigger{Property=MenuItem.IsCheckedProperty,Value=true};checkedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"CheckMark"));template.Triggers.Add(checkedTrigger);
   var disabled=new Trigger{Property=MenuItem.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,.45));template.Triggers.Add(disabled);st.Setters.Add(new Setter(Control.TemplateProperty,template));menu.ItemContainerStyle=st;foreach(var o in menu.Items){var item=o as MenuItem;if(item!=null)item.Style=st;}
  }

  void Intro(string text){var t=Ui.Text(text,13,Ui.Muted);t.Margin=new Thickness(0,0,0,14);body.Children.Add(t);}
  UIElement Toggle(string title,string subtitle,bool current,Func<bool,bool> apply){
   var grid=new Grid{Margin=new Thickness(0,0,0,16)};grid.ColumnDefinitions.Add(new ColumnDefinition());grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   var left=new StackPanel{Margin=new Thickness(0,0,12,0)};left.Children.Add(Ui.Text(title,15,Ui.Fore,true));left.Children.Add(Ui.Text(subtitle,12,Ui.Muted));grid.Children.Add(left);
   var toggle=new Border{Width=46,Height=26,CornerRadius=new CornerRadius(13),Padding=new Thickness(3),VerticalAlignment=VerticalAlignment.Center};
   var knob=new Border{Width=20,Height=20,CornerRadius=new CornerRadius(10),Background=Ui.Fore};toggle.Child=knob;
   Action update=delegate{toggle.Background=current?Ui.B("#418DDF"):Ui.B("#5D6270");knob.HorizontalAlignment=current?HorizontalAlignment.Right:HorizontalAlignment.Left;};update();
   var b=Ui.Btn(toggle,delegate{if(apply(!current)){current=!current;update();notice.Text="Параметр Windows сохранён."; }else notice.Text="Windows не подтвердила изменение." ;},Brushes.Transparent,13,0);b.ToolTip=title;b.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(b,1);grid.Children.Add(b);return grid;
  }
  void Wallpaper(string name,string title){
   string file=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Desktop",name));if(!File.Exists(file))return;
   var panel=new Grid();panel.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(168)});panel.ColumnDefinitions.Add(new ColumnDefinition());
   var img=new Image{Width=152,Height=82,Stretch=Stretch.UniformToFill,HorizontalAlignment=HorizontalAlignment.Left};try{var bmp=new BitmapImage();bmp.BeginInit();bmp.UriSource=new Uri(file);bmp.DecodePixelWidth=320;bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.EndInit();bmp.Freeze();img.Source=bmp;}catch{}panel.Children.Add(img);
   var content=new StackPanel{VerticalAlignment=VerticalAlignment.Center};content.Children.Add(Ui.Text(title,16,Ui.Fore,true));var btn=Ui.TextButton("Применить обои",delegate{ApplyWallpaper(file);});btn.Margin=new Thickness(0,10,0,0);content.Children.Add(btn);Grid.SetColumn(content,1);panel.Children.Add(content);body.Children.Add(Ui.Card(panel));
  }
  void ApplyWallpaper(string path){notice.Text=Personal.Wallpaper(path)?"Обои применены.":"Windows не подтвердила изменение обоев.";}
  void NativeLink(string title,string uri){var btn=Ui.Btn(Ui.Row("control",title,"Открыть системные детали Windows  ↗",29),delegate{Ui.NativeSettings(uri,notice);},Ui.Tile,14,12);btn.Margin=new Thickness(0,0,0,10);body.Children.Add(btn);}
 }
 static class Personal{
  const string key=@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
  public static int Value(string name,int fallback){if(SettingsAudit.Enabled)return SettingsAudit.Theme.ContainsKey(name)?SettingsAudit.Theme[name]:fallback;try{using(var r=Registry.CurrentUser.OpenSubKey(key))return r==null?fallback:Convert.ToInt32(r.GetValue(name,fallback));}catch{return fallback;}}
  public static bool Set(string name,int value){if(SettingsAudit.Enabled){SettingsAudit.Theme[name]=value;SettingsAudit.Record("theme:"+name+"="+value);return true;}try{using(var r=Registry.CurrentUser.CreateSubKey(key)){r.SetValue(name,value,RegistryValueKind.DWord);}IntPtr result;SendMessageTimeout((IntPtr)0xFFFF,0x1A,UIntPtr.Zero,"ImmersiveColorSet",2,120,out result);return Value(name,-1)==value;}catch{return false;}}
  public static bool Wallpaper(string file){if(SettingsAudit.Enabled){SettingsAudit.Record("wallpaper:"+file);return true;}return File.Exists(file)&&SystemParametersInfo(20,0,file,3);}
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool SystemParametersInfo(uint action,uint param,string value,uint flags);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr w,uint msg,UIntPtr wp,string lp,uint flag,uint timeout,out IntPtr result);
 }

    static class Network {
  public static List<Tuple<string,string,bool>> AdapterRows(){
   var rows=new List<Tuple<string,string,bool>>();try{
    foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
     if(n.NetworkInterfaceType!=NetworkInterfaceType.Wireless80211&&n.NetworkInterfaceType!=NetworkInterfaceType.Ethernet&&n.NetworkInterfaceType!=NetworkInterfaceType.GigabitEthernet&&n.NetworkInterfaceType!=NetworkInterfaceType.FastEthernetFx&&n.NetworkInterfaceType!=NetworkInterfaceType.FastEthernetT)continue;
     if((n.Name+" "+n.Description).IndexOf("Bluetooth",StringComparison.OrdinalIgnoreCase)>=0)continue; rows.Add(Tuple.Create(n.Name,n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211?"Wi-Fi":"Ethernet",n.OperationalStatus==OperationalStatus.Up));
    }
   }catch{}
   return rows.OrderByDescending(x=>x.Item3).ThenBy(x=>x.Item1).ToList();
  }

        public static string Summary() {
            try {
                var interfaces=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback && n.NetworkInterfaceType!=NetworkInterfaceType.Tunnel);
                if(interfaces.Any(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)) return "Wi-Fi подключён";
                if(interfaces.Any(n=>n.NetworkInterfaceType==NetworkInterfaceType.Ethernet))return "Ethernet подключён";
                return "Проверьте подключение";
            } catch {return "Параметры подключения";}
        }
    }
    static class Native {
        [DllImport("user32.dll")] static extern void keybd_event(byte bVk,byte scan,uint flags,UIntPtr extra);
        public static void ShowNotifications() {if(SettingsAudit.Enabled){SettingsAudit.Record("native:notifications");return;}
            keybd_event(0x5B,0,0,UIntPtr.Zero);
            keybd_event(0x4E,0,0,UIntPtr.Zero);
            keybd_event(0x4E,0,2,UIntPtr.Zero);
            keybd_event(0x5B,0,2,UIntPtr.Zero);
        }
    }
    static class Display {
        public static int Get() {if(SettingsAudit.Enabled)return SettingsAudit.Brightness;
            try {
                using(var search=new ManagementObjectSearcher("root\\WMI","SELECT * FROM WmiMonitorBrightness")) {
                    foreach(ManagementObject m in search.Get()) using(m) {if(Convert.ToBoolean(m["Active"]))return Convert.ToInt32(m["CurrentBrightness"]);}
                }
            }catch{} return -1;
        }
        public static bool Set(int level) {if(SettingsAudit.Enabled){SettingsAudit.Brightness=level;SettingsAudit.Record("brightness:"+level);return true;}
            try{
                using(var search=new ManagementObjectSearcher("root\\WMI","SELECT * FROM WmiMonitorBrightnessMethods")) {
                    foreach(ManagementObject m in search.Get())using(m){
                        if(!Convert.ToBoolean(m["Active"]))continue;
                        var ret=m.InvokeMethod("WmiSetBrightness",new object[]{(uint)0,(byte)level});return Convert.ToUInt32(ret)==0;
                    }
                }
            }catch{}return false;
        }
    }
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator {
        int EnumAudioEndpoints(int flow,int state,out IntPtr devs);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IMMDevice dev);
        int GetDevice(string id,out IMMDevice dev);
        int RegisterEndpointNotificationCallback(IntPtr callback);
        int UnregisterEndpointNotificationCallback(IntPtr callback);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice {
        [PreserveSig] int Activate(ref Guid iid,int ctx,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
        int OpenPropertyStore(int mode,out IntPtr store);int GetId(out IntPtr id);int GetState(out int state);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float level,ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level,ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level); [PreserveSig] int SetChannelVolumeLevel(uint channel,float level,ref Guid context); [PreserveSig] int SetChannelVolumeLevelScalar(uint channel,float level,ref Guid context); [PreserveSig] int GetChannelVolumeLevel(uint channel,out float level); [PreserveSig] int GetChannelVolumeLevelScalar(uint channel,out float level); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute,ref Guid context); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    static class Audio {
        static int WithEndpoint(Func<IAudioEndpointVolume,int> operation) {
            IMMDeviceEnumerator en=null; IMMDevice dev=null;object raw=null;
            try{ en=(IMMDeviceEnumerator)new MMDeviceEnumerator();if(en.GetDefaultAudioEndpoint(0,1,out dev)<0)return -1;
                Guid guid=typeof(IAudioEndpointVolume).GUID;if(dev.Activate(ref guid,23,IntPtr.Zero,out raw)<0)return -1;
                return operation((IAudioEndpointVolume)raw);
            } catch{return -1;} finally{
                if(raw!=null)Marshal.ReleaseComObject(raw);if(dev!=null)Marshal.ReleaseComObject(dev);if(en!=null)Marshal.ReleaseComObject(en);
            }
        }
        public static int Get(){if(SettingsAudit.Enabled)return SettingsAudit.Volume;return WithEndpoint(delegate(IAudioEndpointVolume endpoint){float level;return endpoint.GetMasterVolumeLevelScalar(out level)<0?-1:(int)Math.Round(level*100);});}
        public static int GetMute(){if(SettingsAudit.Enabled)return SettingsAudit.Muted?1:0;return WithEndpoint(delegate(IAudioEndpointVolume endpoint){bool mute;return endpoint.GetMute(out mute)<0?-1:mute?1:0;});} public static bool SetMute(bool mute){if(SettingsAudit.Enabled){SettingsAudit.Muted=mute;SettingsAudit.Record("mute:"+mute);return true;}return WithEndpoint(delegate(IAudioEndpointVolume endpoint){Guid ctx=Guid.Empty;return endpoint.SetMute(mute,ref ctx)<0?-1:0;})==0;} public static bool Set(int value){if(SettingsAudit.Enabled){SettingsAudit.Volume=value;SettingsAudit.Record("volume:"+value);return true;}return WithEndpoint(delegate(IAudioEndpointVolume endpoint){Guid ctx=Guid.Empty;return endpoint.SetMasterVolumeLevelScalar(value/100f,ref ctx)<0?-1:0;})==0;}
    }
}
