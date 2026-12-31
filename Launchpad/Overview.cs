using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WinDis.Launchpad {
 // DWM composites other windows directly into this non-layered destination.
 // No bitmap of a user's window is copied, retained, or written to disk.
 internal sealed class Overview:Window {
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct Dimensions{public int Width,Height;}
    [StructLayout(LayoutKind.Sequential)]struct Properties{
        public uint Flags;public Bounds Target,Source;public byte Alpha;
        public int Visible,ClientOnly;
    }
    delegate bool Callback(IntPtr window,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumWindows(Callback callback,IntPtr arg);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr hwnd,uint what);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder name,int size);
    [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr hwnd,int code,out int value,int size);
    [DllImport("dwmapi.dll")]static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr source,out IntPtr thumbnail);
    [DllImport("dwmapi.dll")]static extern int DwmQueryThumbnailSourceSize(IntPtr thumb,out Dimensions size);
    [DllImport("dwmapi.dll")]static extern int DwmUpdateThumbnailProperties(IntPtr thumb,ref Properties p);
    [DllImport("dwmapi.dll")]static extern int DwmUnregisterThumbnail(IntPtr thumb);
    sealed class Item {
        public IntPtr Handle,Thumb;
        public uint Process;
        public string Title;
        public Border Frame,Slot;
        public TextBlock Label;
        public bool Collapsed;
    }
    const int PerPage=12;
    readonly List<Item> windows=new List<Item>();
    readonly Canvas scene=new Canvas();
    readonly bool fixture;
    int page,selected,columns;
    bool closed;
    IntPtr dest;
    static readonly Brush White=Brushes.White,Secondary=Brush("#FFCCCCD4"),Selected=Brush("#FF65ADFF");
    static Brush Brush(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
    static TextBlock Text(string text,double size,Brush ink){
        return new TextBlock{Text=text,FontSize=size,Foreground=ink,FontFamily=new FontFamily("Segoe UI"),
            FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    void Put(FrameworkElement el,double x,double y){
        Canvas.SetTop(el,Math.Round(y));Canvas.SetLeft(el,Math.Round(x));scene.Children.Add(el);
    }
    void Chip(string caption,double width,double x,double y,Action action){
        var b=new Border{Child=Text(caption,13,White),Cursor=Cursors.Hand,Background=Brush("#553E4660"),Width=width,Height=33,
            BorderBrush=Brush("#49FFFFFF"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=new Thickness(0,6,0,0)};
        b.MouseEnter+=delegate{b.Background=Brush("#88467BCE");};
        b.MouseLeave+=delegate{b.Background=Brush("#553E4660");};
        b.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;action();};
        Put(b,x,y);
    }
    void Collect(){
        windows.Clear();
        var name=new StringBuilder(160);var title=new StringBuilder(350);
        EnumWindows((h,arg)=>{
            if(h==dest||!IsWindowVisible(h))return true;
            int bits=GetWindowLong(h,-20);
            if((bits&(0x80|0x08000000))!=0||((bits&0x40000)==0&&GetWindow(h,4)!=IntPtr.Zero))return true;
            if(GetWindowText(h,title,title.Capacity)==0)return true;
            GetClassName(h,name,name.Capacity);
            string cls=name.ToString();
            if(cls=="Progman"||cls=="WorkerW"||cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd"||cls=="Windows.UI.Core.CoreWindow")return true;
            int cloak;
            try{if(DwmGetWindowAttribute(h,14,out cloak,4)==0&&cloak!=0)return true;}catch{}
            uint process;GetWindowThreadProcessId(h,out process);
            windows.Add(new Item{Handle=h,Process=process,Title=title.ToString(),Collapsed=IsIconic(h)});
            return windows.Count<120;
        },IntPtr.Zero);
    }
    void ClearThumbs(){
        foreach(var item in windows){
            if(item.Thumb!=IntPtr.Zero){DwmUnregisterThumbnail(item.Thumb);item.Thumb=IntPtr.Zero;}
            item.Frame=item.Slot=null;item.Label=null;
        }
    }
    bool Valid(Item action){
        uint pid;
        return action.Handle!=IntPtr.Zero&&IsWindow(action.Handle)&&GetWindowThreadProcessId(action.Handle,out pid)!=0&&pid==action.Process;
    }
    bool Connect(Item item){
        if(!Valid(item)||item.Slot==null)return false;
        try{
            if(DwmRegisterThumbnail(dest,item.Handle,out item.Thumb)!=0)return false;
            Dimensions size;
            if(DwmQueryThumbnailSourceSize(item.Thumb,out size)!=0||size.Width<1||size.Height<1)return false;
            var slot=item.Slot;Point p=slot.TranslatePoint(new Point(),scene);
            double f=Math.Min((slot.ActualWidth-4)/size.Width,(slot.ActualHeight-4)/size.Height);
            double w=size.Width*f,h=size.Height*f;
            double x=p.X+(slot.ActualWidth-w)/2,y=p.Y+(slot.ActualHeight-h)/2;
            var matrix=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
            var a=matrix.Transform(new Point(x,y));var b=matrix.Transform(new Point(x+w,y+h));
            var state=new Properties{Flags=1|4|8|16,Visible=1,Alpha=255,ClientOnly=0,Target=new Bounds{
                Left=(int)Math.Round(a.X),Top=(int)Math.Round(a.Y),Right=(int)Math.Round(b.X),Bottom=(int)Math.Round(b.Y)}};
            return DwmUpdateThumbnailProperties(item.Thumb,ref state)==0;
        }catch{return false;}
    }
    void Draw(){
        ClearThumbs();scene.Children.Clear();
        int pages=Math.Max(1,(windows.Count+PerPage-1)/PerPage);
        page=Math.Max(0,Math.Min(page,pages-1));
        int begin=page*PerPage,n=Math.Min(PerPage,windows.Count-begin);
        int startY=92;
        double width=ActualWidth,height=ActualHeight;
        var heading=Text("Обзор окон",21,White);heading.Width=286;
        Put(heading,(width-heading.Width)/2,37);
        Chip("Закрыть   Esc",119,width-149,35,Close);
        if(pages>1){
            Chip("‹",35,31,34,()=>ChoosePage(-1));Chip("›",35,129,34,()=>ChoosePage(1));
            Put(Text((page+1)+" / "+pages,13,White),77,41);
        }
        if(n==0){Put(Text("Нет открытых окон",18,Secondary),width/2-91,height/2);return;}
        columns=n==1?1:n<=4?2:n<=9?3:4;
        int lines=(n+columns-1)/columns;
        double dx=(width-70)/columns,dy=(height-startY-47)/lines;
        double tw=Math.Min(dx-22,n==1?width*.72:dx),th=Math.Min(dy-49,n==1?height*.62:dy);
        for(int i=0;i<n;i++){
            int index=begin+i;var item=windows[index];
            var slot=item.Slot=new Border{Margin=new Thickness(7),CornerRadius=new CornerRadius(10),Background=Brush("#6623293C"),IsHitTestVisible=false};
            var frame=item.Frame=new Border{Width=tw,Height=th,Background=Brush("#75111521"),BorderThickness=new Thickness(2),
                BorderBrush=Brush("#55747A8C"),CornerRadius=new CornerRadius(18),Child=slot,Cursor=Cursors.Hand};
            double x=35+(i%columns)*dx+(dx-tw)*.5;
            if(i/columns==lines-1&&n%columns!=0)x+=(columns-n%columns)*dx/2;
            double y=startY+(i/columns)*dy+(dy-th-39)*.5;
            frame.MouseMove+=delegate{if(selected!=index)FocusItem(index);};
            frame.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;ActivateItem(index);};
            var name=item.Label=Text((item.Collapsed?"Свёрнуто · ":"")+item.Title,14,White);
            name.Width=tw-9;name.Cursor=Cursors.Hand;
            name.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;ActivateItem(index);};
            Put(frame,x,y);Put(name,x+4,y+th+7);
        }
        var instructions=Text("Стрелки для выбора     ·     Enter для перехода     ·     Esc для возврата",13,Secondary);
        instructions.Width=Math.Max(0,width-30);Put(instructions,15,height-38);
        scene.UpdateLayout();
        foreach(var item in windows.Where(t=>t.Slot!=null)){
            if(!Connect(item)){
                var label=Text(item.Title,17,Secondary);label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(12);
                item.Slot.Child=label;
            }
        }
        FocusItem(Math.Max(begin,Math.Min(selected,begin+n-1)));
        if(SystemParameters.ClientAreaAnimation&&!fixture)
            scene.BeginAnimation(OpacityProperty,new DoubleAnimation(.72,1,TimeSpan.FromMilliseconds(157)){FillBehavior=FillBehavior.Stop});
    }
    void FocusItem(int index){
        if(windows.Count==0)return;
        selected=(index+windows.Count)%windows.Count;
        if(page!=selected/PerPage){page=selected/PerPage;Draw();return;}
        foreach(var item in windows.Where(i=>i.Frame!=null)){
            bool focused=item==windows[selected];
            item.Frame.BorderBrush=focused?Selected:Brush("#55747A8C");
            item.Label.Foreground=focused?Selected:White;
        }
    }
    void ChoosePage(int direction){
        int count=(windows.Count+PerPage-1)/PerPage;
        if(count>1)FocusItem(((page+direction+count)%count)*PerPage);
    }
    void ActivateItem(int index){
        if(fixture||closed||index<0||index>=windows.Count)return;
        var target=windows[index];
        if(!Valid(target)){ClearThumbs();Collect();Draw();return;}
        if(IsIconic(target.Handle))ShowWindowAsync(target.Handle,9);
        SetForegroundWindow(target.Handle);
        if(!closed)Close();
    }
    Overview(bool test){
        fixture=test;Title="Обзор окон WinDis";
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.Manual;
        ShowActivated=!fixture;Left=Top=test?-30000:0;
        Width=test?1080:SystemParameters.PrimaryScreenWidth;Height=test?670:SystemParameters.PrimaryScreenHeight;
        Background=Liquid.Paint("#191B31","#141420","#171932");
        Content=scene;scene.Background=Brushes.Transparent;
        scene.MouseLeftButtonUp+=(s,e)=>{if(!e.Handled&&!fixture)Close();};
        Closed+=delegate{closed=true;ClearThumbs();};
        Deactivated+=delegate{if(!fixture&&!closed)Close();};
        PreviewKeyDown+=(s,e)=>{
            switch(e.Key){
                case Key.Escape:Close();break;
                case Key.Left:FocusItem(selected-1);break;
                case Key.Right:FocusItem(selected+1);break;
                case Key.Tab:FocusItem(selected+((Keyboard.Modifiers&ModifierKeys.Shift)!=0?-1:1));break;
                case Key.Up:FocusItem(selected-columns);break;
                case Key.Down:FocusItem(selected+columns);break;
                case Key.PageDown:ChoosePage(1);break;
                case Key.PageUp:ChoosePage(-1);break;
                case Key.Enter:ActivateItem(selected);break;
                default:return;
            }
            e.Handled=true;
        };
        Loaded+=delegate{
            dest=new WindowInteropHelper(this).Handle;
            if(!fixture){Collect();Draw();Activate();Focus();}
        };
    }
    async Task Test(){
        var sources=new List<Window>();
        try{
            for(int i=0;i<3;i++){
                var win=new Window{Width=520,Height=300,Title="WinDis Test "+i,Left=-30000,Top=-30000,WindowStartupLocation=WindowStartupLocation.Manual,
                    WindowStyle=WindowStyle.None,ShowActivated=false,ShowInTaskbar=false,Background=Brush("#2E3A59"),Content=Text("Тест "+i,25,White)};
                win.Show();sources.Add(win);
                var h=new WindowInteropHelper(win).Handle;uint pid;GetWindowThreadProcessId(h,out pid);
                windows.Add(new Item{Title=win.Title,Handle=h,Process=pid});
            }
            await Task.Delay(100);Draw();
            if(windows.Count(i=>i.Thumb!=IntPtr.Zero&&i.Slot.Child==null)!=3)throw new Exception("DWM preview registration");
            FocusItem(1);if(selected!=1)throw new Exception("selection");
            ClearThumbs();if(windows.Any(t=>t.Thumb!=IntPtr.Zero))throw new Exception("thumbnail leak");
            windows.Clear();
            for(int i=0;i<16;i++)windows.Add(new Item{Title="Пример "+i});
            selected=0;Draw();ChoosePage(1);if(page!=1||selected!=12)throw new Exception("paging");
            FocusItem(0);if(page!=0)throw new Exception("return");
        }finally{ClearThumbs();foreach(var w in sources)w.Close();}
    }
    public static int Run(bool fixture){
        const string name="Overview";
        if(!fixture&&ResidentChannel.Signal(name))return 0;
        bool first;
        using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,ResidentChannel.Name(fixture?"OverviewTest":name),out first)){
            if(!first){if(!fixture)quit.Set();return 0;}
            var app=new Application();var screen=new Overview(fixture);int code=0;
            var wait=ThreadPool.RegisterWaitForSingleObject(quit,delegate{if(!screen.closed)screen.Dispatcher.BeginInvoke(new Action(screen.Close));},null,-1,true);
            try{
                if(fixture)screen.Loaded+=async delegate{
                    try{await screen.Test();}
                    catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Overview-error.txt"),ex.ToString());code=32;}
                    finally{screen.Close();}
                };
                app.Run(screen);return code;
            }finally{wait.Unregister(null);}
        }
    }
 }
}
