using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinDis {
partial class DockWindow {
    static readonly string[] actions={"Нет действия","Обзор окон","Быстрый поиск","Launchpad","Виджеты","Пункт управления","Микшер громкости","Открыть Finder"};
    int[] corners={0,0,0,0};
    bool cornersActive;
    int entered=-1;
    DateTime enteredAt;
    bool performed;
    void LoadCorners(string[] lines){
        string line=lines.FirstOrDefault(x=>x.StartsWith("corners="));
        if(line==null)return;
        string[] fields=line.Substring(8).Split(',');
        if(fields.Length!=4)return;
        for(int i=0;i<4;i++){int n;if(Int32.TryParse(fields[i],out n)&&n>=0&&n<actions.Length)corners[i]=n;}
        cornersActive=corners.Any(v=>v>0);
    }
    static int Corner(RECT area,POINT p,int distance){
        if(p.X<area.Left||p.Y<area.Top||p.X>=area.Right||p.Y>=area.Bottom)return -1;
        int x=p.X-area.Left<distance?0:area.Right-p.X<=distance?1:-1;
        if(x<0)return -1;
        if(p.Y-area.Top<distance)return x;
        if(area.Bottom-p.Y<=distance)return x+2;
        return -1;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    static bool CornerBlocked(){
        // Hidden windows don't always receive WPF mouse/modifier state changes.
        return GetAsyncKeyState(1)<0||GetAsyncKeyState(2)<0||GetAsyncKeyState(4)<0||
            GetAsyncKeyState(16)<0||GetAsyncKeyState(17)<0||GetAsyncKeyState(18)<0||
            GetAsyncKeyState(91)<0||GetAsyncKeyState(92)<0;
    }
    bool CheckCorner(POINT p,DateTime now){
        int index=Corner(cachedMonitor,p,performed?18:5);
        if(index<0||corners[index]==0){entered=-1;performed=false;return false;}
        if(entered!=index){entered=index;enteredAt=now;performed=false;}
        if(performed)return true;
        if(dialogOpen||menuOpen||internalDragging||externalDragging||adjusting||
            CornerBlocked()){enteredAt=now;return true;}
        if((now-enteredAt).TotalMilliseconds<340)return true;
        performed=true;
        if(!ForegroundFullscreen())InvokeCorner(corners[index]);
        return true;
    }
    void InvokeCorner(int action){
        if(smoke||action<=0||action>=actions.Length)return;
        if(action==3){OpenLaunchpad();return;}
        string file,args="";
        if(action==1||action==2){file=Companion("Launchpad","WinDis.Launchpad.exe",null);args=action==1?"--overview":"--spotlight";}
        else if(action==4){file=Companion(@"Desktop\Icons","WinDisDesktopIcons.exe",null);args="--widgets";}
        else if(action==7){file=Companion("Finder","WinDisFinder.exe",null);}
        else{file=Companion("ControlCenter","WinDis.ControlCenter.exe",null);if(action==6)args="--mixer";}
        if(file==null)return;
        try{Process.Start(new ProcessStartInfo(file,args){UseShellExecute=false,WorkingDirectory=System.IO.Path.GetDirectoryName(file)});}catch{}
    }
    void ChangeCorners(){
        if(dialogOpen)return;
        dialogOpen=true;ResetLens();
        try{
            var work=SystemParameters.WorkArea;
            var win=new Window{Title="Активные углы WinDis",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                ShowInTaskbar=false,AllowsTransparency=true,Background=Brushes.Transparent,Owner=this,Topmost=true,
                Width=Math.Min(558,work.Width-18),Height=Math.Min(389,work.Height-16),
                WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Segoe UI")};
            var canvas=new Canvas{Width=556,Height=387};
            var frame=new Border{Child=new Viewbox{Child=canvas},Background=Liquid.Lens,BorderBrush=Liquid.Edge,
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(25)};
            win.Content=frame;
            Action<FrameworkElement,double,double> put=(e,x,y)=>{Canvas.SetLeft(e,x);Canvas.SetTop(e,y);canvas.Children.Add(e);};
            put(new TextBlock{Text="Активные углы",FontSize=21,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White},23,15);
            put(new TextBlock{Text="Задержите указатель в углу основного экрана на мгновение.\nВо время перетаскивания и полноэкранных игр углы отключены.",FontSize=13,
                Foreground=ColorBrush("#FFCAD0DE")},24,54);
            var screen=new Border{Width=510,Height=209,Background=Liquid.Paint("#4E5090","#20233A","#343255"),BorderThickness=new Thickness(1),
                BorderBrush=ColorBrush("#72FFFFFF"),CornerRadius=new CornerRadius(18)};
            put(screen,23,106);
            int[] draft=(int[])corners.Clone();
            var labels=new[]{"Левый верхний","Правый верхний","Левый нижний","Правый нижний"};
            Func<string,double,Action,Button> button=(name,width,invoke)=>{
                var b=new Button{Width=width,Height=34,Background=ColorBrush("#EA2A2B38"),Foreground=Brushes.White,
                    FontWeight=FontWeights.SemiBold,FontSize=13,Cursor=Cursors.Hand,Content=name};
                var border=new FrameworkElementFactory(typeof(Border));
                border.SetValue(Border.CornerRadiusProperty,new CornerRadius(13));
                border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
                var cp=new FrameworkElementFactory(typeof(ContentPresenter));
                cp.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
                border.AppendChild(cp);b.Template=new ControlTemplate(typeof(Button)){VisualTree=border};
                b.Click+=delegate{invoke();};if(!reduceMotion)Liquid.Hover(b,1.025);return b;
            };
            for(int i=0;i<4;i++){
                int at=i;double x=i%2==0?38:310,y=i<2?118:240;
                put(new TextBlock{Text=labels[i],FontSize=12,Foreground=Brushes.White,Opacity=.84,Margin=new Thickness(7,0,0,0)},x,y);
                Button pick=null;
                pick=button(actions[draft[i]]+"   ▾",205,()=>{
                    var menu=DarkMenu();menu.PlacementTarget=pick;
                    for(int j=0;j<actions.Length;j++){
                        int choice=j;var item=new MenuItem{Header=actions[j],IsChecked=choice==draft[at],IsCheckable=true};
                        item.Click+=delegate{draft[at]=choice;pick.Content=actions[choice]+"   ▾";};
                        menu.Items.Add(item);
                    }
                    menu.IsOpen=true;
                });
                put(pick,x,y+21);
            }
            put(button("Отменить",109,win.Close),292,333);
            var done=button("Готово",117,()=>{corners=draft;cornersActive=corners.Any(v=>v!=0);entered=-1;performed=false;SaveOptions();win.Close();});
            done.Background=ColorBrush("#FF167AF4");put(done,413,333);
            win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)win.Close();};
            win.Loaded+=delegate{if(!reduceMotion)Liquid.Pop(frame);};
            win.ShowDialog();
        }finally{dialogOpen=false;lastPointer=DateTime.UtcNow;}
    }
    static string CornerTest(){
        var r=new RECT{Left=0,Top=0,Right=1920,Bottom=1080};
        bool valid=Corner(r,new POINT{X=0,Y=0},5)==0&&Corner(r,new POINT{X=1919,Y=1},5)==1
            &&Corner(r,new POINT{X=1,Y=1078},5)==2&&Corner(r,new POINT{X=1919,Y=1079},5)==3
            &&Corner(r,new POINT{X=1920,Y=0},5)==-1&&Corner(r,new POINT{X=200,Y=3},5)==-1;
        return " corners="+valid;
    }
}
}
