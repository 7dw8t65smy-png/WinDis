using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Web.Script.Serialization;

namespace WinDis.Controls {
 sealed partial class QuickWindow {
    // Read a single snapshot only while opening the date panel. Saving is always
    // delegated to the desktop owner so it cannot overwrite newer widget edits.
    public sealed class AgendaItem {
        public string Title{get;set;}
        public bool Done{get;set;}
        public long DueTicks{get;set;}
        public DateTime When(){
            return DueTicks<=0||DueTicks>DateTime.MaxValue.Ticks?DateTime.MinValue:
                new DateTime(DueTicks,DateTimeKind.Utc).ToLocalTime();
        }
    }
    public sealed class AgendaData {
        public Dictionary<string,string> DayNotes{get;set;}
        public List<AgendaItem> Tasks{get;set;}
    }
    static string Day(DateTime date){return date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    static AgendaData LoadAgenda(){
        var data=new AgendaData();
        if(MixerPane.Snapshot){
            data.DayNotes=new Dictionary<string,string>{{Day(DateTime.Today),"Эскизы и материалы к встрече"}};
            data.Tasks=new List<AgendaItem>{new AgendaItem{Title="Обсудить дизайн",DueTicks=DateTime.Today.AddHours(15).ToUniversalTime().Ticks},
                new AgendaItem{Title="Выбрать обои",DueTicks=DateTime.Today.AddHours(17).ToUniversalTime().Ticks}};
        }else try{
            string file=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinDis","widgets.json");
            if(File.Exists(file)&&new FileInfo(file).Length<=1048576)
                data=new JavaScriptSerializer().Deserialize<AgendaData>(File.ReadAllText(file))??new AgendaData();
        }catch{}
        if(data.DayNotes==null)data.DayNotes=new Dictionary<string,string>();
        data.Tasks=(data.Tasks??new List<AgendaItem>()).Where(t=>t!=null&&!t.Done&&!String.IsNullOrWhiteSpace(t.Title))
            .OrderBy(t=>t.When()==DateTime.MinValue?DateTime.MaxValue:t.When()).ToList();
        return data;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp);
    void EditAgenda(DateTime date){
        if(MixerPane.Snapshot)return;
        var target=FindWindow(null,"WinDis Desktop Icons");
        uint id=RegisterWindowMessage("WinDis.Desktop.WidgetGallery.v52");
        int code=date==DateTime.MinValue?0:date.Year*10000+date.Month*100+date.Day;
        if(target!=IntPtr.Zero&&id!=0&&PostMessage(target,id,(IntPtr)41,(IntPtr)code)){Close();return;}
        status.Text="Для записей включите значки WinDis в настройках рабочего стола.";
    }
    static Button DateAction(string label,Action run,bool active=false){
        var b=Ui.TextButton(label,run,active?Ui.B("#187CF1"):Ui.B("#22FFFFFF"));
        b.Padding=new Thickness(9,6,9,6);b.Height=29;return b;
    }
    void Agenda(){
        var ru=CultureInfo.GetCultureInfo("ru-RU");var data=LoadAgenda();var today=DateTime.Today;
        var date=today;
        var calendar=new StackPanel();
        var header=new DockPanel{Margin=new Thickness(1,0,1,7)};
        var caption=Ui.Text("",17,Ui.Fore,true);
        Action draw=null;
        Action<int> month=by=>{
            if(by!=0&&((date.Year==1&&by<0)||(date.Year>=9998&&by>0)))return;
            date=by==0?DateTime.Today:new DateTime(date.Year,date.Month,1).AddMonths(by);
            draw();
        };
        var actions=new StackPanel{Orientation=Orientation.Horizontal};
        actions.Children.Add(DateAction("‹",()=>month(-1)));
        var now=DateAction("Сегодня",()=>month(0));now.Margin=new Thickness(5,0,5,0);actions.Children.Add(now);
        actions.Children.Add(DateAction("›",()=>month(1)));
        DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);header.Children.Add(caption);calendar.Children.Add(header);
        var cells=new UniformGrid{Rows=7,Columns=7,Height=210};
        calendar.Children.Add(cells);
        var agenda=new StackPanel();
        draw=()=>{
            var first=new DateTime(date.Year,date.Month,1);
            caption.Text=ru.TextInfo.ToTitleCase(first.ToString("MMMM yyyy",ru));
            cells.Children.Clear();agenda.Children.Clear();
            foreach(string name in new[]{"ПН","ВТ","СР","ЧТ","ПТ","СБ","ВС"}){
                var t=Ui.Text(name,10,Ui.Subtle,true);t.TextAlignment=TextAlignment.Center;cells.Children.Add(t);
            }
            int offset=((int)first.DayOfWeek+6)%7;
            for(int i=0;i<42;i++){
                DateTime day=first.AddDays(i-offset);
                var content=new Grid();
                bool current=day==date,highlight=day==today;
                var text=Ui.Text(day.Day.ToString(),13,current?Ui.Fore:highlight?Ui.Accent:day.Month!=date.Month?Ui.Subtle:Ui.Fore,current||highlight);
                text.TextAlignment=TextAlignment.Center;if(!current&&day.Month!=date.Month)text.Opacity=.53;
                content.Children.Add(text);
                if(data.DayNotes.ContainsKey(Day(day))||data.Tasks.Any(t=>t.When().Date==day)){
                    content.Children.Add(new Border{Width=4,Height=4,VerticalAlignment=VerticalAlignment.Bottom,
                        Background=current?Ui.Fore:Ui.Accent,CornerRadius=new CornerRadius(2)});
                }
                var b=Ui.Btn(content,()=>{date=day;draw();},current?Ui.B("#217DEC"):Brushes.Transparent,14,0);
                b.Margin=new Thickness(6,1,6,1);b.ToolTip=day.ToString("d MMMM",ru);cells.Children.Add(b);
            }
            var dateTitle=Ui.Text(date.ToString("dddd, d MMMM",ru),14,Ui.Fore,true);
            dateTitle.Margin=new Thickness(4,0,0,7);agenda.Children.Add(dateTitle);
            string memo;data.DayNotes.TryGetValue(Day(date),out memo);
            var prompt=Ui.Text(String.IsNullOrWhiteSpace(memo)?"Добавить запись на день":memo.Replace('\n',' ').Replace('\r',' '),13,Ui.Accent);
            prompt.TextWrapping=TextWrapping.NoWrap;prompt.TextTrimming=TextTrimming.CharacterEllipsis;
            agenda.Children.Add(Ui.Btn(prompt,()=>EditAgenda(date),Ui.B("#1BFFFFFF"),9,8));
            var tasks=data.Tasks.Where(t=>t.When().Date==date).ToList();
            var projects=Ui.Text((tasks.Count==0?"Напоминания":"На этот день  ·  "+tasks.Count)+"   ›",13,Ui.Fore,true);
            agenda.Children.Add(Ui.Btn(projects,()=>EditAgenda(DateTime.MinValue),Brushes.Transparent,9,7));
            foreach(var item in (tasks.Count>0?tasks:data.Tasks.Where(t=>t.When()>=today||t.When()==DateTime.MinValue)).Take(2)){
                DateTime when=item.When();
                var line=new DockPanel();
                string time=when==DateTime.MinValue?"":when.Date==date?when.ToString("HH:mm"):when.ToString("dd.MM  HH:mm");
                var due=Ui.Text(time,12,Ui.Subtle);due.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(due,Dock.Right);
                var name=Ui.Text(item.Title,13,Ui.Fore);name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
                line.Children.Add(due);line.Children.Add(name);agenda.Children.Add(Ui.Btn(line,()=>EditAgenda(DateTime.MinValue),Brushes.Transparent,8,5));
            }
        };
        draw();
        root.Children.Add(Ui.Module(calendar,new Thickness(12,10,12,11),22));
        root.Children.Add(Ui.Module(agenda,new Thickness(12),20));
        var footer=new DockPanel();
        var prefs=DateAction("Настройки",()=>Settings("notifications"));DockPanel.SetDock(prefs,Dock.Right);
        footer.Children.Add(prefs);
        var history=DateAction("Уведомления Windows",()=>{Close();Native.ShowNotifications();});history.Margin=new Thickness(0,0,7,0);
        footer.Children.Add(history);root.Children.Add(Ui.Module(footer,new Thickness(9),17));
        if(SystemParameters.WorkArea.Height<695){
            Content=null;Content=new ScrollViewer{Content=root,MaxHeight=Math.Max(290,SystemParameters.WorkArea.Height-72),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        }
    }
 }
}
