using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Power=System.Windows.Forms;

internal sealed partial class WidgetBoard {
    Window editor;
    void OpenWidget(string key){
        if(editor!=null){editor.Activate();return;}
        if(key=="activity"){RefreshActivity();return;}
        if(key=="mixer"){OpenMixer();return;}
        if(AppKey(key)){if(key=="favorites")FavoriteEditor();else OpenService(key);return;}
        switch(key){
            case "month":EditDay(DateTime.Today);break;
            case "sky":EditText("sky","Погода",settings.City,"Город",80,false,
                "Запрос погоды отправляется в Open-Meteo.\nОчистите поле, чтобы отключить прогноз.",
                value=>{bool same=settings.City==value;settings.City=value;Save();SyncSources();if(same)RefreshWeather(true);});break;
            case "clock":ToggleAnalog();break;
            case "world":Edit(key);break;
            case "timer":EditDuration();break;
            case "music":if(InMusicActivity)RefreshActivity();else ChoosePlayer();break;
            case "disk":if(!test)OpenDrive();break;
            case "photos":OpenPhoto();break;
            case "note":EditText("note","Заметка",settings.Note,"Текст заметки",500,true,"Ctrl + Enter для сохранения",
                value=>{settings.Note=value;Save();Paint("note");});break;
            case "tasks":EditTasks();break;
            case "battery":if(!test)OpenLink("ms-settings:batterysaver");break;
            case "system":if(!test)OpenLink("taskmgr.exe");break;
        }
    }
    internal void OpenAgenda(long code){
        if(editor!=null){editor.Activate();return;}
        if(code==0){EditTasks();return;}
        DateTime day;
        if(DateTime.TryParseExact(code.ToString(System.Globalization.CultureInfo.InvariantCulture),"yyyyMMdd",
            System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out day))EditDay(day);
    }
    void EditDay(DateTime day){
        EditText("month",day.ToString("d MMMM yyyy",Russian),DayNote(day),"Заметка на день",320,true,
            "Хранится на этом компьютере. Ctrl + Enter для сохранения.",value=>{
                if(value=="")settings.DayNotes.Remove(DayKey(day));else settings.DayNotes[DayKey(day)]=value;
                Save();Paint("month");
            });
    }
    Window Popup(string key,string title,double height,out Canvas c){
        if(editor!=null)editor.Close();
        var area=SystemParameters.WorkArea;
        var win=editor=new Window{
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            Background=Brushes.Transparent,AllowsTransparency=true,Title=title+" · WinDis",
            Width=Math.Min(394,area.Width-16),Height=Math.Min(height,area.Height-24),
            WindowStartupLocation=WindowStartupLocation.Manual,FontFamily=new FontFamily("Segoe UI")};
        c=new Canvas{Width=392,Height=height-2};
        var frame=new Border{Child=new Viewbox{Child=c},Background=Liquid.Panel,BorderBrush=Rim,
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(24)};
        win.Content=frame;
        double x=area.Left+(area.Width-win.Width)/2,y=area.Top+(area.Height-win.Height)/2;
        if(IsLoaded&&tiles.ContainsKey(key)){
            var b=tiles[key];Point pt=b.PointToScreen(new Point());
            var source=PresentationSource.FromVisual(b);
            if(source!=null){
                pt=source.CompositionTarget.TransformFromDevice.Transform(pt);
                x=pt.X+b.Width+10;
                if(x+win.Width>area.Right-10)x=pt.X-win.Width-10;
                y=pt.Y;
            }
        }
        win.Left=Limit(x,area.Left+8,area.Right-win.Width-8);
        win.Top=Limit(y,area.Top+10,area.Bottom-win.Height-10);
        var header=At(c,new Border{Width=330,Height=50,Background=Brushes.Transparent},6,4);
        header.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)win.DragMove();};
        At(c,Text(title,19,Ink,314,false,true),21,15).IsHitTestVisible=false;
        IconControl(c,"\uE711","Закрыть",win.Close,345,14,28,GrayGlass,12);
        win.Closed+=delegate{if(editor==win)editor=null;};
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;win.Close();}};
        return win;
    }
    void ShowEditor(Window win,FrameworkElement input){
        if(test){win.ShowActivated=false;win.Left=win.Top=-30000;}
        win.Show();if(!test)win.Activate();input.Focus();
        if(input is TextBox)((TextBox)input).SelectAll();
        if(!test)Liquid.Pop((FrameworkElement)win.Content);
    }
    void EditText(string key,string title,string value,string hint,int limit,bool multiline,string desc,Action<string> save){
        Canvas c;double height=multiline?316:215;
        var win=Popup(key,title,height,out c);
        var text=At(c,Field(value,limit,352),20,58);
        text.Tag=key;text.ToolTip=hint;
        System.Windows.Automation.AutomationProperties.SetName(text,hint);
        if(multiline){
            text.Height=151;text.AcceptsReturn=true;text.VerticalContentAlignment=VerticalAlignment.Top;
            text.TextWrapping=TextWrapping.Wrap;text.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        }
        var placeholder=At(c,Text(hint,14,Sub,302),31,65);placeholder.IsHitTestVisible=false;
        Action refresh=()=>placeholder.Visibility=text.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        text.TextChanged+=delegate{refresh();};refresh();
        var caption=At(c,Text(desc,12,Sub,353),21,multiline?219:103);caption.TextWrapping=TextWrapping.Wrap;
        Action done=()=>{string v=text.Text.Trim();win.Close();save(v);};
        At(c,ActionButton("Отменить","Отменить",win.Close,101,33,Fog,13),151,height-54);
        At(c,ActionButton("Готово","Сохранить",done,110,33,Solid("#FF197EED"),13),261,height-54);
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter&&(!multiline||Keyboard.Modifiers==ModifierKeys.Control)){e.Handled=true;done();}};
        ShowEditor(win,text);
    }
    void EditDuration(){
        Canvas c;var win=Popup("timer","Таймер",240,out c);
        At(c,Text("Минуты",13,Sub,147,true),23,56);
        At(c,Text("Секунды",13,Sub,147,true),220,56);
        var minutes=At(c,Field(settings.Minutes.ToString("00"),2,147),23,78);
        var seconds=At(c,Field(settings.ExtraSeconds.ToString("00"),2,147),220,78);
        Figure(c,":",172,75,47,30,Sub,true);
        minutes.TextAlignment=seconds.TextAlignment=TextAlignment.Center;
        minutes.FontSize=seconds.FontSize=25;minutes.Height=seconds.Height=51;
        var hint=At(c,Text("Задайте от 1 секунды до 99 минут 59 секунд",13,Sub,360,true),16,142);
        bool applied=false;
        Action<bool> use=startTimer=>{
            int m,n;
            if(applied)return;
            if(!Int32.TryParse(minutes.Text,out m)||!Int32.TryParse(seconds.Text,out n)||m<0||m>99||n<0||n>59||m+n==0){
                hint.Text="Проверьте минуты и секунды";hint.Foreground=Red;return;
            }
            applied=true;settings.Minutes=m;settings.ExtraSeconds=n;win.Close();ResetTimer();if(startTimer)ToggleTimer();
        };
        At(c,ActionButton("Сбросить","Сбросить",()=>{win.Close();ResetTimer();},107,34,Fog,13),20,184);
        At(c,ActionButton("Сохранить","Сохранить",()=>use(false),111,34,Fog,13),139,184);
        At(c,ActionButton("Запустить","Запустить",()=>use(true),111,34,Solid("#FF168954"),13),261,184);
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;use(true);}};
        ShowEditor(win,minutes);
    }
    [StructLayout(LayoutKind.Sequential)]struct MemoryStatus{
        public uint Size,Load;public ulong Total,Available,Page,FreePage,Virtual,FreeVirtual,Extended;
    }
    [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll")]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
    long prevIdle,prevTime;
    double usage=-1,ram;
    readonly DispatcherTimer stats=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(4)};
    TextBlock cpuLabel,ramLabel;Border cpuBar,ramBar;double gaugeWidth;
    void StopStats(){stats.Stop();stats.Tick-=SampleStats;prevTime=0;}
    void SyncStats(){
        if(test||disposed||!HasCards||!tiles.ContainsKey("system")){StopStats();return;}
        if(!stats.IsEnabled){stats.Tick+=SampleStats;SampleStats(null,null);stats.Start();}
    }
    void SampleStats(object sender,EventArgs args){
        long idle,kernel,user;
        if(GetSystemTimes(out idle,out kernel,out user)){
            long total=kernel+user;
            if(prevTime>0&&total>prevTime)usage=Limit(1-(idle-prevIdle)/(double)(total-prevTime),0,1);
            prevTime=total;prevIdle=idle;
        }
        var mem=new MemoryStatus{Size=(uint)Marshal.SizeOf(typeof(MemoryStatus))};
        if(GlobalMemoryStatusEx(ref mem))ram=mem.Load*.01;
        UpdateStats();
    }
    void UpdateStats(){
        if(cpuLabel==null)return;
        cpuLabel.Text=usage<0?"—":Math.Round(usage*100)+"%";ramLabel.Text=Math.Round(ram*100)+"%";
        cpuBar.Width=Math.Max(0,usage)*gaugeWidth;ramBar.Width=ram*gaugeWidth;
    }
    void SystemCard(Canvas c,double w,double h){
        At(c,Text("СИСТЕМА",11,Green,w-30,false,true),15,13);
        gaugeWidth=w-30;
        At(c,Text("ЦП",14,Ink,55,false,true),15,h*.28);
        At(c,Text("Память",14,Ink,69,false,true),15,h*.62);
        cpuLabel=At(c,Text("—",14,Sub,53),w-68,h*.28);cpuLabel.TextAlignment=TextAlignment.Right;
        ramLabel=At(c,Text("—",14,Sub,53),w-68,h*.62);ramLabel.TextAlignment=TextAlignment.Right;
        cpuBar=Bar(c,15,h*.28+26,gaugeWidth,7,Green,0);
        ramBar=Bar(c,15,h*.62+26,gaugeWidth,7,Blue,0);UpdateStats();
    }
    void Battery(Canvas c,double w,double h){
        var battery=Power.SystemInformation.PowerStatus;
        bool ac=battery.PowerLineStatus==Power.PowerLineStatus.Online;
        bool available=(battery.BatteryChargeStatus&Power.BatteryChargeStatus.NoSystemBattery)==0&&battery.BatteryLifePercent>=0&&battery.BatteryLifePercent<=1;
        double level=available?battery.BatteryLifePercent:0;
        At(c,Text("ПИТАНИЕ",11,Green,w-27,false,true),14,13);
        if(!available){
            Symbol(c,"\uE7E8",w/2-24,h/2-29,36,Green);
            At(c,Text(ac?"От сети":"Нет батареи",14,Ink,w-20,true,true),10,h-47);return;
        }
        Figure(c,Math.Round(level*100)+"%",14,h/2-45,w-20,34,Ink);
        Bar(c,14,h/2+11,w-28,9,level<.2?Red:Green,level);
        At(c,Text(ac?"От сети":"От батареи",13,Sub,w-24),14,h-43);
    }
}
