using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class DesktopIcons {
    const string WidgetRouteName="WinDis.Desktop.WidgetGallery.v52";
    static readonly string[] AppPanels={"spotify","youtube","telegram","chatgpt","favorites","mixer","activity"};
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern uint RegisterWindowMessage(string name);
    static readonly uint WidgetRoute=RegisterWindowMessage(WidgetRouteName);
    static int ShowAppPanel(string id){
        int index=Array.IndexOf(AppPanels,id);
        if(index<0||WidgetRoute==0)return 2;
        var window=FindWindowEx(IntPtr.Zero,IntPtr.Zero,null,"WinDis Desktop Icons");
        return window!=IntPtr.Zero&&PostMessage(window,WidgetRoute,(IntPtr)(index+1),IntPtr.Zero)?0:3;
    }
    const string WidgetsEvent=@"Local\WinDisDesktopIcons.Widgets";
    WidgetBoard board;
    EventWaitHandle editWidgets,inspectWidgets;
    const string InspectEvent=@"Local\WinDisDesktopIcons.VerifyCards";
    RegisteredWaitHandle inspectWait;
    RegisteredWaitHandle widgetWait;

    void InitWidgets(){
        board=new WidgetBoard(root,false);
        board.LayoutChanged=ReflowForWidgets;
        board.RoomForIcons=SpaceForIcons;
        try{
            inspectWidgets=new EventWaitHandle(false,EventResetMode.AutoReset,InspectEvent);
            inspectWait=ThreadPool.RegisterWaitForSingleObject(inspectWidgets,delegate{
                if(!closing)Dispatcher.BeginInvoke(new Action(()=>{if(!closing)InspectBoard();}));
            },null,-1,false);
            editWidgets=new EventWaitHandle(false,EventResetMode.AutoReset,WidgetsEvent);
            widgetWait=ThreadPool.RegisterWaitForSingleObject(editWidgets,delegate{
                if(!closing)Dispatcher.BeginInvoke(new Action(()=>{if(!closing)board.Edit(null);}));
            },null,-1,false);
        }catch(UnauthorizedAccessException){}
    }
    bool SpaceForIcons(){
        if(board==null||!board.HasCards||lastCount<1)return true;
        string key=PrimaryKey();
        int remaining=lastCount;
        foreach(Rect cell in Cells(key))if(!WidgetOverlap(key,cell)&&--remaining==0)return true;
        return false;
    }
    void ReflowForWidgets(){
        // Reuse loaded visuals. Only a file-system change needs another enumeration and icon extraction.
        if(overflow!=0||selectionTiles.Count!=lastCount||dragTile!=null||boxing){signature="";Refresh();return;}
        string key=PrimaryKey();var panel=panels[key];
        if(!SpaceForIcons()){signature="";Refresh();return;}
        var before=placed.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.OrdinalIgnoreCase);
        var order=before.Keys.OrderByDescending(k=>primaryPriority.Contains(k)).ThenByDescending(k=>layout.ContainsKey(k)).ToList();
        if(order.Any(k=>!selectionTiles.ContainsKey(k))){signature="";Refresh();return;}
        placed.Clear();placedMonitor.Clear();
        foreach(string name in order){
            Slot slot;
            Rect want=before[name];
            if(layout.TryGetValue(name,out slot))
                want=Bound(key,new Point(slot.X*Math.Max(0,panel.Width-TileW),slot.Y*Math.Max(0,panel.Height-TileH)));
            Rect? fit=(!gridEnabled||IsCell(key,want))&&Fits(key,want,name)?(Rect?)want:NearestCell(key,want.Location,name);
            if(!fit.HasValue)fit=FirstFree(key,name);
            if(!fit.HasValue){signature="";Refresh();return;}
            placed[name]=fit.Value;placedMonitor[name]=key;
        }
        foreach(var pair in placed){
            Vector d=before[pair.Key].Location-pair.Value.Location;
            if(d.LengthSquared<.001)continue;
            var tile=selectionTiles[pair.Key];Canvas.SetLeft(tile,pair.Value.X);Canvas.SetTop(tile,pair.Value.Y);
            if(!SystemParameters.ClientAreaAnimation)continue;
            var tr=new TranslateTransform();tile.RenderTransform=tr;
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            tr.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(d.X,0,TimeSpan.FromMilliseconds(185)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            tr.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(d.Y,0,TimeSpan.FromMilliseconds(185)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        }
    }
    // Read-only check of the actual rendered desktop, including the native marquee exclusion path.
    void InspectBoard(){
        try{
            UpdateLayout();
            int surfaces=0,controls=0,bad=0;
            board.CheckInputs((point,button,matched)=>{
                var local=board.TranslatePoint(point,desktopCanvas);
                bool hit=matched&&TileAt(local)&&OverWidget(local)&&FromTile(desktopCanvas.InputHitTest(local) as DependencyObject);
                if(!hit)bad++;else if(button)controls++;else surfaces++;
            });
            string dir=Path.Combine(root,"QA","v52");Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,"active-input.txt"),"cards="+surfaces+" enabledButtons="+controls+" missed="+bad+
                " icons="+selectionTiles.Count+" overflow="+overflow+" desktopVisible="+IsVisible+" marqueeActive="+boxing+" dragging="+board.Dragging);
        }catch(Exception e){System.Diagnostics.Debug.WriteLine(e.Message);}
    }
    void CloseWidgets(){
        if(inspectWait!=null)inspectWait.Unregister(null);
        if(inspectWidgets!=null)inspectWidgets.Dispose();
        if(widgetWait!=null)widgetWait.Unregister(null);
        if(editWidgets!=null)editWidgets.Dispose();
        if(board!=null)board.Dispose();
    }
    void AttachBoard(){
        if(board==null)return;
        Panel.SetZIndex(board,25);
        desktopCanvas.Children.Add(board);
    }
    void FitBoard(int count){
        if(board==null)return;
        string key=PrimaryKey();
        var p=panels[key];
        board.ArrangeCards(p.Width,p.Height);
        // Prefer all files over a partial grid on a crowded desktop.
        if(board.HasCards&&Cells(key).Count(r=>!WidgetOverlap(key,r))<count)board.SuspendLayout();
        Canvas.SetLeft(board,Canvas.GetLeft(p)+board.X);
        Canvas.SetTop(board,Canvas.GetTop(p)+board.Y);
    }
    bool WidgetOverlap(string monitor,Rect r){
        if(board==null||!board.HasCards)return false;
        r.Inflate(4,4);
        return board.Intersects(r);
    }
    bool OverWidget(Point point){
        if(board==null||!board.HasCards||!board.IsVisible)return false;
        point.Offset(-Canvas.GetLeft(board)+board.X,-Canvas.GetTop(board)+board.Y);
        return board.Intersects(new Rect(point,new Size(.1,.1)));
    }
    // Render synthetic entries only. Exercise the same hit-testing and occupied cells
    // used by both native mouse messages and WPF selection events.
    void VerifyBoard(){
        if(!fixture)throw new InvalidOperationException();
        foreach(var watcher in watchers)watcher.EnableRaisingEvents=false;
        board=new WidgetBoard(root,true);
        AttachBoard();
        layout.Clear();primaryPriority.Clear();selection.Clear();
        gridEnabled=true;
        var panel=panels["fixture"];
        Width=1440;Height=900;desktopCanvas.Width=Width;desktopCanvas.Height=Height;
        panel.Width=Width-28;panel.Height=Height-128;
        signature="";Refresh();UpdateLayout();
        if(overflow!=0||!OverWidget(new Point(34,90))||TileAt(new Point(171,90))||
            placed.Values.Any(r=>WidgetOverlap("fixture",r))||
            BeginBox(new Point(28,92),System.Windows.Input.ModifierKeys.None))throw new Exception("Card/desktop input conflict");
        var image=new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit();image.DecodePixelWidth=1600;
        image.UriSource=new Uri(Path.Combine(root,"Desktop","WinDis-Night.png"));
        image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        image.EndInit();image.Freeze();
        desktopCanvas.Background=new System.Windows.Media.ImageBrush(image){Stretch=System.Windows.Media.Stretch.UniformToFill};
        string dir=Path.Combine(root,"QA","v52");Directory.CreateDirectory(dir);
        // Keep generated fixture diagnostics out of the desktop example.
        foreach(var item in selectionTiles)
            if(!item.Key.StartsWith("shell:")&&item.Key!=Path.Combine(dirs[0],"Projects"))item.Value.Visibility=Visibility.Hidden;
        Capture(Path.Combine(dir,"surface.png"));
        board.Toggle();signature="";Refresh();
        if(board.HasCards||OverWidget(new Point(34,90)))throw new Exception("Hidden widgets retain input");
        board.Toggle();signature="";Refresh();
        if(!board.HasCards||overflow!=0)throw new Exception("Could not restore cards");
    }
    static int TestWidgets(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        string dir=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","..","QA","v52"));
        Directory.CreateDirectory(dir);
        try{
            WidgetBoard.Test(dir);
            File.WriteAllText(Path.Combine(dir,"widgets.txt"),"PASS");
            return 0;
        }catch(Exception e){File.WriteAllText(Path.Combine(dir,"widgets.txt"),e.ToString());return 2;}
        finally{app.Shutdown();}
    }

    static int InteractiveCards(){
        string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..",".."));
        string dir=Path.Combine(root,"QA","v52","interaction");
        Directory.CreateDirectory(dir);
        var app=new Application();
        var w=new DesktopIcons(true,dir,false){Title="WinDis Widget Lab",ShowInTaskbar=true,ShowActivated=true};
        w.Width=Math.Min(1060,SystemParameters.WorkArea.Width-24);w.Height=Math.Min(720,SystemParameters.WorkArea.Height-42);
        w.Left=(SystemParameters.WorkArea.Width-w.Width)/2;w.Top=Math.Max(30,(SystemParameters.WorkArea.Height-w.Height)/2);
        w.panels["fixture"].Width=w.Width-28;w.panels["fixture"].Height=w.Height-128;
        w.board=new WidgetBoard(root,true);
        w.board.LayoutChanged=delegate{w.signature="";w.Refresh();};
        w.AttachBoard();w.signature="";w.Refresh();
        var photo=new System.Windows.Media.Imaging.BitmapImage();
        photo.BeginInit();photo.DecodePixelWidth=1200;
        photo.UriSource=new Uri(Path.Combine(root,"Desktop","WinDis-Night.png"));photo.EndInit();photo.Freeze();
        w.desktopCanvas.Background=new System.Windows.Media.ImageBrush(photo){Stretch=System.Windows.Media.Stretch.UniformToFill};
        var close=new Button{Content="Закрыть тест",Width=124,Height=29};
        close.Click+=delegate{w.Close();};
        Canvas.SetTop(close,7);Canvas.SetRight(close,10);w.desktopCanvas.Children.Add(close);
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape)w.Close();};
        w.Loaded+=delegate{SetWindowLong(w.hwnd,-20,GetWindowLong(w.hwnd,-20)|0x08000000);};
        var timeout=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMinutes(6)};
        timeout.Tick+=delegate{timeout.Stop();w.Close();};timeout.Start();
        return app.Run(w);
    }
}
