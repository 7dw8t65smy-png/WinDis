using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WinDis.Finder {
 public sealed partial class FinderWindow {
    // Suspended tabs hold ordinary data only. There is one selector, preview, icon worker
    // and filesystem watcher for the whole Finder window.
    sealed class FolderTab{
        public string Folder="",Query="",Sort="Name";
        public bool Descending,Icons=true;
        public int Tag,Page,Index;
        public double Scroll;
        public List<string> History=new List<string>();
        public HashSet<string> Selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }
    readonly List<FolderTab> folderTabs=new List<FolderTab>();
    readonly Stack<FolderTab> closedTabs=new Stack<FolderTab>();
    FolderTab activeTab;
    RowDefinition pathHeight;
    ScrollViewer tabScroll;
    StackPanel tabPanel;
    void InstallTabs(Grid layout,Border bar){
        activeTab=new FolderTab();folderTabs.Add(activeTab);
        pathHeight=layout.RowDefinitions[1];
        var stack=new DockPanel{LastChildFill=true};
        tabPanel=new StackPanel{Orientation=Orientation.Horizontal};
        tabScroll=new ScrollViewer{Visibility=Visibility.Collapsed,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Height=37,Content=tabPanel,Margin=new Thickness(9,0,9,0)};
        tabScroll.PreviewMouseWheel+=(s,e)=>{tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset-Math.Sign(e.Delta)*146);e.Handled=true;};
        DockPanel.SetDock(tabScroll,Dock.Top);stack.Children.Add(tabScroll);stack.Children.Add(bar);
        Grid.SetRow(stack,1);layout.Children.Add(stack);
    }
    static string TabName(string path){
        if(String.IsNullOrEmpty(path))return "Finder";
        if(path==Files.Computer)return "Мой компьютер";
        string name=Path.GetFileName(path.TrimEnd('\\'));
        return String.IsNullOrEmpty(name)?path:name;
    }
    void DrawTabs(){
        tabPanel.Children.Clear();
        bool many=folderTabs.Count>1;
        tabScroll.Visibility=many?Visibility.Visible:Visibility.Collapsed;
        pathHeight.Height=new GridLength(many?76:39);
        if(!many)return;
        int n=0;
        foreach(var tab in folderTabs){
            var group=new DockPanel{LastChildFill=true};
            bool on=tab==activeTab;
            var chip=new Border{Child=group,Background=on?B("#414149"):B("#28282C"),
                BorderThickness=new Thickness(1),BorderBrush=on?B("#5A5A63"):B("#34343A"),
                CornerRadius=new CornerRadius(10),Margin=new Thickness(2,0,2,4),Width=167,
                ToolTip=tab.Folder,Cursor=Cursors.Hand};
            var close=Tool("×","Закрыть вкладку",delegate{CloseTab(tab);});close.Width=27;close.Height=25;
            DockPanel.SetDock(close,Dock.Right);group.Children.Add(close);
            var icon=new Image{Source=tab.Folder==Files.Computer?DriveIcon:FolderIcon,Width=20,Height=20,Margin=new Thickness(9,0,4,0)};
            DockPanel.SetDock(icon,Dock.Left);group.Children.Add(icon);
            var caption=new TextBlock{Text=TabName(tab.Folder),Foreground=on?Ink:Sub,FontWeight=on?FontWeights.SemiBold:FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis,FontSize=12,VerticalAlignment=VerticalAlignment.Center};
            group.Children.Add(caption);
            chip.MouseLeftButtonUp+=(s,e)=>{if(!e.Handled&&tab!=activeTab){e.Handled=true;SwitchTab(tab,null);}};
            chip.MouseDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Middle){e.Handled=true;CloseTab(tab);}};
            chip.MouseEnter+=delegate{if(!on)chip.Background=B("#36363D");};
            chip.MouseLeave+=delegate{if(!on)chip.Background=B("#28282C");};
            var menu=DarkMenu();var dup=new MenuItem{Header="Дублировать вкладку"};
            dup.Click+=delegate{NewTab(tab.Folder);};menu.Items.Add(dup);
            var discard=new MenuItem{Header="Закрыть вкладку"};discard.Click+=delegate{CloseTab(tab);};menu.Items.Add(discard);
            chip.ContextMenu=menu;tabPanel.Children.Add(chip);n++;
        }
        var active=activeTab;
        Dispatcher.BeginInvoke(new Action(delegate{
            if(!IsLoaded||activeTab!=active||folderTabs.Count<2)return;
            var index=folderTabs.IndexOf(active);
            if(index>=0&&index<tabPanel.Children.Count)((FrameworkElement)tabPanel.Children[index]).BringIntoView();
        }),DispatcherPriority.Loaded);
    }
    void SaveTab(){
        var t=activeTab;t.Folder=current;t.Tag=filterTag;t.Page=page;t.Query=search.Text;t.Sort=sort;t.Descending=descending;t.Icons=iconView;
        t.Index=ix;t.History=new List<string>(history);
        t.Selected=new HashSet<string>(selection.Select(r=>r.Path),StringComparer.OrdinalIgnoreCase);
        var viewer=FindScroll(ActiveSelector());t.Scroll=viewer==null?0:viewer.VerticalOffset;
    }
    void RememberClosed(FolderTab t){
        if(closedTabs.Count>=12){
            var keep=closedTabs.Take(11).Reverse().ToArray();closedTabs.Clear();
            foreach(var tab in keep)closedTabs.Push(tab);
        }
        closedTabs.Push(t);
    }
    void CommitTab(FolderTab t,FolderTab remove){
        SaveTab();
        if(remove!=null&&folderTabs.Remove(remove))RememberClosed(remove);
        if(!folderTabs.Contains(t))folderTabs.Insert(Math.Max(0,folderTabs.IndexOf(activeTab)+1),t);
        if(closedTabs.Count>0&&closedTabs.Peek()==t)closedTabs.Pop();
        activeTab=t;history.Clear();history.AddRange(t.History);ix=t.Index;sort=t.Sort;descending=t.Descending;
    }
    void DisplayActiveTab(FolderTab restored,string reveal,CancellationTokenSource request){
        bool refresh=activeTab.Folder!=current||restored!=null;
        activeTab.Folder=current;
        if(refresh)DrawTabs();
        if(reveal!=null&&iconView&&selection.Count==1){
            page=Math.Max(0,visibleRows.IndexOf(selection.First())/PageSize);ShowTiles();
        }
        if(restored==null&&reveal==null)return;
        Dispatcher.BeginInvoke(new Action(delegate{
            if(request!=nav||request.IsCancellationRequested||!IsLoaded)return;
            var list=ActiveSelector();
            if(reveal!=null&&selection.Count==1)list.ScrollIntoView(selection.First());
            else{var view=FindScroll(list);if(view!=null)view.ScrollToVerticalOffset(restored==null?0:restored.Scroll);}
            list.Focus();
        }),DispatcherPriority.Loaded);
    }
    void SwitchTab(FolderTab tab,FolderTab remove){
        if(tab==null||tab==activeTab||fileDragging||marqueeActive||operationPending)return;
        Navigate(tab.Folder,false,-1,tab,remove);
    }
    void NewTab(string path){
        if(String.IsNullOrEmpty(path))path=current;
        if(String.IsNullOrEmpty(path))return;
        if(folderTabs.Count>=32){status.Text="Закройте одну из 32 вкладок";return;}
        var tab=new FolderTab{Folder=path,Icons=iconView,Sort=sort,Descending=descending};
        tab.History.Add(path);SwitchTab(tab,null);
    }
    void SwitchRelative(int step){
        int total=folderTabs.Count;if(total<=1)return;
        int index=(folderTabs.IndexOf(activeTab)+total+step)%total;
        SwitchTab(folderTabs[index],null);
    }
    void CloseTab(FolderTab tab){
        if(operationPending||fileDragging||marqueeActive)return;
        if(folderTabs.Count==1){Close();return;}
        if(activeTab!=tab){
            if(folderTabs.Remove(tab)){RememberClosed(tab);DrawTabs();}return;
        }
        int index=folderTabs.IndexOf(tab);
        SwitchTab(folderTabs[index+1<folderTabs.Count?index+1:index-1],tab);
    }
    bool BrowserShortcut(KeyEventArgs e){
        var mods=Keyboard.Modifiers;Key key=e.Key==Key.System?e.SystemKey:e.Key;
        if(mods==ModifierKeys.Control){
            switch(key){
                case Key.T:if(!e.IsRepeat)NewTab(null);return true;
                case Key.W:if(!e.IsRepeat)CloseTab(activeTab);return true;
                case Key.Tab:SwitchRelative(1);return true;
                case Key.J:if(!e.IsRepeat)Appearance();return true;
                case Key.Enter:if(!(Keyboard.FocusedElement is TextBoxBase)&&selection.Count==1&&selection.First().IsFolder){NewTab(selection.First().Path);return true;}break;
                case Key.Add:case Key.OemPlus:AdjustSize(8);return true;
                case Key.Subtract:case Key.OemMinus:AdjustSize(-8);return true;
                case Key.D0:case Key.NumPad0:AdjustSize(DefaultIconSize-iconDimension);return true;
            }
        }
        if(mods==(ModifierKeys.Control|ModifierKeys.Shift)){
            if(key==Key.Tab){SwitchRelative(-1);return true;}
            if(key==Key.N){if(!e.IsRepeat)NameDialog(false);return true;}
            if(key==Key.T){if(!e.IsRepeat&&closedTabs.Count>0&&folderTabs.Count<32)SwitchTab(closedTabs.Peek(),null);return true;}
        }
        if(mods==ModifierKeys.Alt){
            if(key==Key.Left){GoHistory(-1);return true;}
            if(key==Key.Right){GoHistory(1);return true;}
            if(key==Key.Up){Up();return true;}
        }
        if(key==Key.F2&&mods==ModifierKeys.None&&!(Keyboard.FocusedElement is TextBoxBase)){
            if(!e.IsRepeat)NameDialog(true);return true;
        }
        return false;
    }
    async Task WaitForTab(Func<bool> ready,string description){
        for(int i=0;i<180;i++){if(ready())return;await Task.Delay(20);}
        throw new Exception("Timeout at "+description);
    }
    async Task ExerciseTabs(string root,string sub){
        await WaitForTab(()=>current==root,"first");
        SetView(true);search.Text="Проект";sort="Modified";descending=true;Filter();
        if(visibleRows.Count<2)throw new Exception("initial filter");
        selection.Add(visibleRows[0]);ApplySelection(tiles);
        var first=activeTab;
        NewTab(sub);await WaitForTab(()=>current==sub&&folderTabs.Count==2,"create");
        if(search.Text!=""||selection.Count!=0||history.Count!=1)throw new Exception("new tab state");
        SetView(false);Navigate(root,true);await WaitForTab(()=>current==root,"navigate");GoHistory(-1);
        await WaitForTab(()=>current==sub,"history");
        SwitchRelative(-1);await WaitForTab(()=>activeTab==first,"restore");
        if(!iconView||search.Text!="Проект"||sort!="Modified"||selection.Count!=1||history.Count!=1)throw new Exception("lost state");
        CloseTab(activeTab);await WaitForTab(()=>folderTabs.Count==1,"close");
        if(iconView||current!=sub||history.Count!=2)throw new Exception("switched view state");
        SwitchTab(closedTabs.Peek(),null);await WaitForTab(()=>activeTab==first,"reopen");
        search.Clear();ApplyStyle(91,2,false);await Task.Delay(250);UpdateLayout();
        Action<string> snapshot=name=>{
            UpdateLayout();
            var bm=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            bm.Render((Visual)Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bm));
            using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name)))png.Save(file);
        };
        snapshot("Finder-Tabs-QA.png");
        ToggleInspector();await Task.Delay(215);
        if(!ShowingDetails||details.Children.Count<6||shownItem==null)throw new Exception("details did not open");
        snapshot("Finder-Details-QA.png");
        selection.Clear();ApplySelection(tiles);
        await WaitForTab(()=>shownItem==null,"inspector refresh");
        ToggleInspector();
        if(ShowingDetails||browserArea.Margin.Right!=0)throw new Exception("closed inspector");
        Width=886;Height=585;ApplyStyle(88,2,false);await Task.Delay(250);
        snapshot("Finder-Compact-QA.png");
        AdjustSize(DefaultIconSize-iconDimension);
        if(iconDimension!=79)throw new Exception("inconsistent icon default");
        await ExerciseNames(root);
    }
    public static int TestTabs(){
        string temp=Path.Combine(Path.GetTempPath(),"WinDis-Tabs-"+Guid.NewGuid().ToString("N"));
        var folders=new[]{"Проекты","Проектирование","Документы","Изображения","Загрузки","Музыка","Видео","Библиотека","Материалы","Дизайн","Черновики","Рабочий стол"};
        Directory.CreateDirectory(temp);bool pass=false;
        try{
            string root=Path.Combine(temp,"Рабочая область","Домой");Directory.CreateDirectory(root);
            foreach(string name in folders)Directory.CreateDirectory(Path.Combine(root,name));
            var app=new Application();
            var win=new FinderWindow(root,new FavoriteStore(Path.Combine(temp,"favorites.txt"))){ShowInTaskbar=false,Left=-30000,Top=-30000,WindowStartupLocation=WindowStartupLocation.Manual};
            win.Loaded+=async delegate{
                try{await win.ExerciseTabs(root,Path.Combine(root,folders[0]));pass=true;}
                catch(Exception e){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Tabs-error.txt"),e.ToString());}
                finally{win.Close();}
            };
            app.Run(win);
        }finally{
            string root=Path.Combine(temp,"Рабочая область","Домой");
            foreach(string name in folders.Concat(new[]{"Новая папка","Новое имя"})){
                string path=Path.Combine(root,name);if(Directory.Exists(path))Directory.Delete(path);
            }
            if(Directory.Exists(root))Directory.Delete(root);
            string parent=Path.Combine(temp,"Рабочая область");
            if(Directory.Exists(parent))Directory.Delete(parent);
            Directory.Delete(temp);
        }
        return pass?0:28;
    }
 }
}
