using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class DesktopIcons
{
    readonly Dictionary<string,Border> selectionTiles=new Dictionary<string,Border>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Entry> tileItems=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> selection=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> beforeBox=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly SolidColorBrush selectedFill=new SolidColorBrush(Color.FromArgb(99,55,137,239));
    readonly SolidColorBrush selectedEdge=new SolidColorBrush(Color.FromArgb(184,198,229,255));
    readonly SolidColorBrush hoverFill=new SolidColorBrush(Color.FromArgb(35,255,255,255));
    readonly SolidColorBrush idleFill=new SolidColorBrush(Color.FromArgb(1,0,0,0));
    readonly Border selectionBox=new Border{
        IsHitTestVisible=false,CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),
        BorderBrush=new SolidColorBrush(Color.FromArgb(228,179,221,255)),
        Background=new SolidColorBrush(Color.FromArgb(47,51,146,255)),Visibility=Visibility.Collapsed
    };
    bool boxing,boxMoved,collapseOnClick;
    Point boxAnchor;
    ModifierKeys boxMods;
    void AttachSelection(){
        desktopCanvas.LostMouseCapture+=(s,e)=>{if(boxing&&!desktopCanvas.IsMouseCaptured)EndBox(true);};
        desktopCanvas.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(boxing||!backgroundVerified||FromTile(e.OriginalSource as DependencyObject))return;
            if(BeginBox(e.GetPosition(desktopCanvas),Keyboard.Modifiers))e.Handled=true;
        };
        desktopCanvas.PreviewMouseMove+=(s,e)=>{
            if(!boxing)return;
            UpdateBox(e.GetPosition(desktopCanvas));e.Handled=true;
        };
        desktopCanvas.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!boxing)return;
            UpdateBox(e.GetPosition(desktopCanvas));EndBox(false);e.Handled=true;
        };
    }
    void PaintTile(string key){
        Border b;if(!selectionTiles.TryGetValue(key,out b))return;
        bool selected=selection.Contains(key);
        b.Background=selected?selectedFill:b.IsMouseOver?hoverFill:idleFill;
        b.BorderBrush=selected?selectedEdge:Brushes.Transparent;
    }
    void ChooseTiles(IEnumerable<string> keys){
        var next=new HashSet<string>(keys,StringComparer.OrdinalIgnoreCase);
        var changed=new HashSet<string>(selection,StringComparer.OrdinalIgnoreCase);
        changed.SymmetricExceptWith(next);
        selection.Clear();selection.UnionWith(next);
        foreach(var key in changed)PaintTile(key);
    }
    bool PressTile(string key,ModifierKeys mods){
        collapseOnClick=false;
        if((mods&ModifierKeys.Control)!=0&&selection.Remove(key)){PaintTile(key);return false;}
        if((mods&(ModifierKeys.Control|ModifierKeys.Shift))!=0){selection.Add(key);PaintTile(key);}
        else if(!selection.Contains(key))ChooseTiles(new[]{key});
        else collapseOnClick=selection.Count>1;
        return true;
    }
    bool BeginBox(Point p,ModifierKeys mods){
        if(!backgroundVerified||boxing||dragTile!=null||menuOpen||backgroundRight||oleDockDrag||TileAt(p))return false;
        boxAnchor=p;boxMods=mods;boxMoved=false;
        beforeBox.Clear();beforeBox.UnionWith(selection);
        boxing=true;
        if((mods&(ModifierKeys.Control|ModifierKeys.Shift))==0)ChooseTiles(new string[0]);
        if(!fixture)desktopCanvas.CaptureMouse();
        return true;
    }
    void UpdateBox(Point current){
        if(!boxing)return;
        if(!boxMoved&&Math.Abs(current.X-boxAnchor.X)<SystemParameters.MinimumHorizontalDragDistance&&
            Math.Abs(current.Y-boxAnchor.Y)<SystemParameters.MinimumVerticalDragDistance)return;
        boxMoved=true;
        var end=new Point(Clamp(current.X,0,Width),Clamp(current.Y,0,Height));
        var area=new Rect(boxAnchor,end);
        Canvas.SetLeft(selectionBox,area.Left);Canvas.SetTop(selectionBox,area.Top);
        selectionBox.Width=Math.Max(1,area.Width);selectionBox.Height=Math.Max(1,area.Height);
        selectionBox.Visibility=Visibility.Visible;
        var hits=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var kv in placed){
            Canvas panel;
            if(!panels.TryGetValue(placedMonitor[kv.Key],out panel)||panel.Visibility!=Visibility.Visible)continue;
            var bounds=kv.Value;
            bounds.Offset(Canvas.GetLeft(panel),Canvas.GetTop(panel));
            bounds.Inflate(-9,-7);
            if(area.IntersectsWith(bounds))hits.Add(kv.Key);
        }
        if((boxMods&ModifierKeys.Control)!=0)hits.SymmetricExceptWith(beforeBox);
        else if((boxMods&ModifierKeys.Shift)!=0)hits.UnionWith(beforeBox);
        ChooseTiles(hits);
    }
    void EndBox(bool cancel){
        if(!boxing)return;
        boxing=false;selectionBox.Visibility=Visibility.Collapsed;
        if(cancel)ChooseTiles(beforeBox);
        beforeBox.Clear();
        if(desktopCanvas.IsMouseCaptured)desktopCanvas.ReleaseMouseCapture();
    }
    // Coordinates in mouse messages are client pixels. Convert to the same DIPs as the icon panels.
    bool SelectionMessage(IntPtr h,int message,IntPtr l){
        if(message!=0x201&&message!=0x203&&(!boxing||(message!=0x200&&message!=0x202)))return false;
        long value=l.ToInt64();
        var pt=new NPOINT{X=(short)(value&65535),Y=(short)((value>>16)&65535)};
        ClientToScreen(h,ref pt);
        Point p=desktopCanvas.PointFromScreen(new Point(pt.X,pt.Y));
        if(message==0x201||message==0x203)return boxing||BeginBox(p,fixture?ModifierKeys.None:Keyboard.Modifiers);
        UpdateBox(p);if(message==0x202)EndBox(false);
        return true;
    }
    void SelectionTick(){
        if(!boxing||fixture)return;
        if((GetAsyncKeyState(27)&0x8000)!=0){EndBox(true);return;}
        if(!LeftPressed())EndBox(false);
    }
    Vector GroupOffset(string anchor,Point desired,bool snap){
        var first=placed[anchor];var panel=panels[placedMonitor[anchor]];
        var bounds=first;
        foreach(var key in selection)bounds.Union(placed[key]);
        Vector d=desired-first.Location;
        if(snap){
            d.X=Math.Round(d.X/(TileW+Gap))*(TileW+Gap);
            d.Y=Math.Round(d.Y/(TileH+Gap))*(TileH+Gap);
        }
        d.X=Clamp(d.X,-bounds.Left,panel.Width-bounds.Right);
        d.Y=Clamp(d.Y,-bounds.Top,panel.Height-bounds.Bottom);
        if(snap){
            d.X=Math.Truncate((d.X+Math.Sign(d.X)*0.01)/(TileW+Gap))*(TileW+Gap);
            d.Y=Math.Truncate((d.Y+Math.Sign(d.Y)*0.01)/(TileH+Gap))*(TileH+Gap);
        }
        return d;
    }
    void PreviewGroup(string key,Point destination){
        Vector offset=GroupOffset(key,destination,false);
        foreach(var item in selection){
            var b=selectionTiles[item];var origin=placed[item];
            Canvas.SetLeft(b,origin.X+offset.X);Canvas.SetTop(b,origin.Y+offset.Y);Panel.SetZIndex(b,999);
        }
    }
    bool PlaceGroup(string anchor,string monitor,Point destination){
        if(selection.Any(k=>!placed.ContainsKey(k)||placedMonitor[k]!=monitor))return false;
        Vector delta=GroupOffset(anchor,destination,gridEnabled);
        var plan=new Dictionary<string,Rect>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in selection){
            var rect=placed[item];rect.Offset(delta);
            if(WidgetOverlap(monitor,rect)||gridEnabled&&!IsCell(monitor,rect))return false;
            var padded=rect;padded.Inflate(Gap/2,Gap/2);
            if(placed.Any(p=>!selection.Contains(p.Key)&&placedMonitor[p.Key]==monitor&&padded.IntersectsWith(p.Value)))return false;
            plan[item]=rect;
        }
        foreach(var pair in plan)SetSlot(pair.Key,monitor,pair.Value);
        SaveLayout();return true;
    }
    void ResetGroup(){
        foreach(var key in selection){
            Border b;if(!selectionTiles.TryGetValue(key,out b)||!placed.ContainsKey(key))continue;
            var rect=placed[key];Panel.SetZIndex(b,0);Canvas.SetLeft(b,rect.X);Canvas.SetTop(b,rect.Y);
        }
    }
    void WireSelection(Border b,Entry e,ContextMenu menu){
        selectionTiles[e.Key]=b;tileItems[e.Key]=e;b.BorderThickness=new Thickness(1);PaintTile(e.Key);
        b.MouseEnter+=delegate{PaintTile(e.Key);};b.MouseLeave+=delegate{PaintTile(e.Key);};
        b.PreviewMouseRightButtonDown+=delegate{if(!selection.Contains(e.Key))ChooseTiles(new[]{e.Key});};
        var single=menu.Items.OfType<FrameworkElement>().ToArray();
        var copy=new MenuItem{Header="Копировать выбранное"};
        var clear=new MenuItem{Header="Снять выделение"};
        copy.Click+=delegate{
            if(fixture||probe)return;
            try{
                var paths=new System.Collections.Specialized.StringCollection();
                paths.AddRange(selection.Select(k=>tileItems[k].Path).ToArray());
                Clipboard.SetFileDropList(paths);
            }catch{MessageBox.Show("Не удалось скопировать выбранные объекты.","WinDis");}
        };
        clear.Click+=delegate{ChooseTiles(new string[0]);};
        menu.Items.Add(copy);menu.Items.Add(clear);
        Action arrange=delegate{
            bool group=selection.Count>1&&selection.Contains(e.Key);
            foreach(var item in single)item.Visibility=group?Visibility.Collapsed:Visibility.Visible;
            clear.Visibility=copy.Visibility=group?Visibility.Visible:Visibility.Collapsed;
            copy.Header="Копировать выбранное ("+selection.Count+")";
            copy.IsEnabled=group&&selection.All(k=>tileItems.ContainsKey(k)&&tileItems[k].Stack==null&&!tileItems[k].Trash&&!tileItems[k].Computer);
        };
        menu.Opened+=delegate{arrange();};arrange();
    }

    void VerifyBox(string dir){
        if(!fixture||placed.Count<3)throw new Exception("Insufficient selection fixture");
        var panel=panels["fixture"];
        var first=placed.OrderByDescending(p=>p.Value.X).ThenBy(p=>p.Value.Y).First();
        var end=new Point(first.Value.X+Canvas.GetLeft(panel)+40,first.Value.Y+Canvas.GetTop(panel)+40);
        var origin=new Point(first.Value.X+Canvas.GetLeft(panel)-2,first.Value.Y+Canvas.GetTop(panel)-2);
        if(!BeginBox(origin,ModifierKeys.None))throw new Exception("Selection not started");
        UpdateBox(end);EndBox(false);
        if(!selection.SetEquals(new[]{first.Key}))throw new Exception("Selection origin or DPI offset incorrect");
        PressTile(first.Key,ModifierKeys.Control);
        if(selection.Count!=0)throw new Exception("Ctrl click did not toggle");
        if(!BeginBox(new Point(Width-1,Height-1),ModifierKeys.None))throw new Exception("Reverse drag");
        UpdateBox(new Point(1,1));
        if(selection.Count!=placed.Count)throw new Exception("Reverse marquee missed tile");
        EndBox(true);
        if(selection.Count!=0)throw new Exception("Marquee cancellation");
        ChooseTiles(new[]{first.Key});
        BeginBox(new Point(Width-1,Height-1),ModifierKeys.Control);
        UpdateBox(new Point(1,1));EndBox(false);
        if(selection.Count!=placed.Count-1||selection.Contains(first.Key))throw new Exception("Ctrl marquee");
        var old=placed.ToDictionary(p=>p.Key,p=>p.Value);
        ChooseTiles(placed.Keys);
        var desired=first.Value.Location+new Vector(-90,0);
        if(!PlaceGroup(first.Key,"fixture",desired)||placed.Any(p=>p.Value.X!=old[p.Key].X-90))throw new Exception("Group move");
        if(!PlaceGroup(first.Key,"fixture",first.Value.Location))throw new Exception("Group restore");
        ChooseTiles(new string[0]);
        // Use the same signed native client coordinates as the real message hook.
        Action<int,Point> send=(msg,pt)=>{
            var native=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.Transform(pt);
            var pos=new IntPtr(((int)native.Y<<16)|((int)native.X&65535));bool handled=false;
            BackgroundHitTest(hwnd,msg,IntPtr.Zero,pos,ref handled);
            if(!handled)throw new Exception("Native selection message ignored");
        };
        var a=new Point(Width-1,1);var b=new Point(Width-255,Height-42);
        send(0x201,a);send(0x200,b);
        if(!boxing||selection.Count<2||selectionBox.Visibility!=Visibility.Visible)throw new Exception("Native marquee");
        Capture(Path.Combine(dir,"marquee.png"));
        send(0x202,b);
        if(boxing||selection.Count<2||selectionBox.Visibility!=Visibility.Collapsed)throw new Exception("Mouse release");
        send(0x201,a);send(0x202,a);
        if(selection.Count!=0)throw new Exception("Empty click");
    }
}
