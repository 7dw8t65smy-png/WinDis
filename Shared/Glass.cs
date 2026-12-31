using System;
using System.Linq;

using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

using System.Windows.Media.Animation;

using Microsoft.Win32;

// Local shell surfaces only. No screen capture or snapshots of other windows.
internal static class Liquid {
 public static readonly bool Enabled=ReadEffects();
 static bool ReadEffects(){try{return !SystemParameters.HighContrast && (int)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","EnableTransparency",1)!=0;}catch{return false;}
 }
 public static Brush Paint(string a,string b,string c) {
   var v=new LinearGradientBrush{StartPoint=new Point(.07,0),EndPoint=new Point(.56,1)};
   v.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(a),0));
   v.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(b),.38));
   v.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c),1));v.Freeze();return v;
 }
 // HWND-wide accent blur also paints empty space on layered windows.
 // WPF clips these light layers to the exact contour of each control.
 static Brush Material(string top,string middle,string bottom,string gleam,string reflection){
   var group=new DrawingGroup();
   var rect=new RectangleGeometry(new Rect(0,0,1,1));
   group.Children.Add(new GeometryDrawing(Paint(top,middle,bottom),null,rect));
   Action<string,Point,double,double> light=(hex,center,x,y)=>{
      var c=(Color)ColorConverter.ConvertFromString(hex);
      var brush=new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B)){
         RadiusX=x, RadiusY=y, Center=center, GradientOrigin=center
      };
      group.Children.Add(new GeometryDrawing(brush,null,rect));
   };
   light(gleam,new Point(.28,-.14),.7,.56);
   light(reflection,new Point(.8,1.22),.57,.77);
   var result=new DrawingBrush(group){Stretch=Stretch.Fill};
   result.Freeze();return result;
 }
 public static readonly Brush Edge=Paint("#9AFFFFFF","#37DFE9FF","#65D3DEED");
 public static readonly Brush Panel=Enabled?Material("#DB33353A","#DE232327","#E1242428","#21FFFFFF","#12D2C7EE"):Paint("#353538","#27272A","#272729");
 public static readonly Brush Lens=Enabled?Material("#DA33313F","#E120202A","#E422222B","#19D4DCFF","#154C50C4"):Paint("#2D2C36","#25252E","#202128");
 public static readonly Brush LightRail=Enabled?Material("#CCDBE6F4","#B7C2D0E5","#C4ADBED6","#32FFFFFF","#1DFFD8D7"):Brushes.LightSteelBlue;
 public static readonly Brush Rail=Enabled?Material("#D34B4B5B","#DB262631","#D4313040","#21FFFFFF","#22B0A0F4"):Paint("#474750","#29292F","#35353B");
 // Preserve the source artwork. Windows logos without a background get an inset tile.
 static readonly Brush WhiteTile=Paint("#FFFFFFFF","#FFF5F7FD","#FFD6D9E2");
 static readonly Brush InkTile=Paint("#FF4C515B","#FF25272C","#FF12131A");
 static readonly Brush Shine=Paint("#42FFFFFF","#05FFFFFF","#050B101C");
 sealed class IconStats {public bool Full,Light;public double Inner;}
 static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Media.Imaging.BitmapSource,IconStats> iconStats=
   new System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Media.Imaging.BitmapSource,IconStats>();
 static IconStats Inspect(System.Windows.Media.Imaging.BitmapSource source){
   bool full=false,light=false;double inner=.80;
   try{
      var img=new System.Windows.Media.Imaging.FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
      int w=img.PixelWidth,h=img.PixelHeight;
      if(w>0&&h>0&&w<=256&&h<=256){
       var px=new byte[4*w*h];img.CopyPixels(px,w*4,0);int brightness=0,k=0,extent=0;
       for(int y=0;y<h;y+=Math.Max(1,h/24))for(int x=0;x<w;x+=Math.Max(1,w/24)){
          int i=4*(y*w+x);if(px[i+3]<120)continue;
          if(x==0&&y==0)full=true;
          brightness+=px[i]+px[i+1]+px[i+2];k++;
          extent=Math.Max(extent,Math.Max(Math.Abs(2*x-w),Math.Abs(2*y-h)));
       }
       light=k>0&&brightness>k*3*198;
       if(extent<Math.Min(w,h)*.68)inner=1.06;
      }
   }catch{}
   return new IconStats{Full=full,Light=light,Inner=inner};
 }
 public static FrameworkElement AppIcon(Image icon,string caption,double side,bool original){
   string n=(caption??"").ToLowerInvariant();
   bool native=original||n=="windis"||n=="chatgpt"||n=="калькулятор"||n=="терминал"||n=="параметры";
   var source=icon.Source as System.Windows.Media.Imaging.BitmapSource;
   bool full=false,light=false;double inner=.80;
   if(source!=null&&!native){
      var stats=iconStats.GetValue(source,Inspect);
      full=stats.Full;light=stats.Light;inner=stats.Inner;
   }
   var slot=new Grid{Width=side,Height=side,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
   RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
   double s=Math.Round(side*.94),r=s*.241;
   if(native){slot.Children.Add(icon);return slot;}
   var shell=new Grid{Width=s,Height=s,Clip=new RectangleGeometry(new Rect(0,0,s,s),r,r)};
   bool dark=light||n.Contains("nvidia")||n.Contains("steam")||n.Contains("epic games")||n.Contains("xbox");
   shell.Background=dark?InkTile:WhiteTile;
   icon.Width=icon.Height=full?s:Math.Round(s*inner);
   shell.Children.Add(icon);shell.Children.Add(new Border{Background=Shine,BorderBrush=Edge,BorderThickness=new Thickness(.8),CornerRadius=new CornerRadius(r),IsHitTestVisible=false});
   slot.Children.Add(shell);return slot;
 }
 public static void Hover(Button b,double factor) {
   if(!SystemParameters.ClientAreaAnimation)return;
   var tr=new ScaleTransform();b.RenderTransformOrigin=new Point(.5,.5);b.RenderTransform=tr;
   Action<double,int> to=delegate(double v,int ms){
     var a=new DoubleAnimation(v,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
     tr.BeginAnimation(ScaleTransform.ScaleXProperty,a);tr.BeginAnimation(ScaleTransform.ScaleYProperty,a);
   };
   b.MouseEnter+=delegate{to(factor,140);};b.MouseLeave+=delegate{to(1,155);};
   b.PreviewMouseLeftButtonDown+=delegate{to(.963,75);};b.PreviewMouseLeftButtonUp+=delegate{to(b.IsMouseOver?factor:1,140);};
   b.LostMouseCapture+=delegate{to(b.IsMouseOver?factor:1,140);};
 }
 public static void Pop(FrameworkElement b) {
   if(!SystemParameters.ClientAreaAnimation)return;
   var k=new ScaleTransform(1,1);b.RenderTransform=k;b.RenderTransformOrigin=new Point(.5,0);
   var d=TimeSpan.FromMilliseconds(170);var e=new CubicEase{EasingMode=EasingMode.EaseOut};
   b.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,d){EasingFunction=e,FillBehavior=FillBehavior.Stop});
   k.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(.966,1,d){EasingFunction=e,FillBehavior=FillBehavior.Stop});
   k.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(.93,1,d){EasingFunction=e,FillBehavior=FillBehavior.Stop});
 }
}
