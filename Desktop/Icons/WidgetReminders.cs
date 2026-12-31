using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

internal sealed partial class WidgetBoard {
    public sealed class Reminder {
        public string Title="";
        public bool Done,Notified;
        public long DueTicks;
        public DateTime Due(){
            return DueTicks<=0||DueTicks>DateTime.MaxValue.Ticks?DateTime.MinValue:
                new DateTime(DueTicks,DateTimeKind.Utc).ToLocalTime();
        }
        public string Schedule(){
            var time=Due();
            if(time==DateTime.MinValue)return "";
            return time.ToString(time.Date==DateTime.Today?"HH:mm":time.Year==DateTime.Today.Year?"dd.MM HH:mm":"dd.MM.yy HH:mm",Russian);
        }
        public bool Pending(){return !Done&&!Notified&&DueTicks>0&&DueTicks<=DateTime.MaxValue.Ticks;}
        public Reminder Copy(){return (Reminder)MemberwiseClone();}
    }
    static bool ParseDue(string value,DateTime local,out long ticks){
        ticks=0;
        value=value.Trim();
        if(value=="")return true;
        DateTime time;
        if(!DateTime.TryParseExact(value,new[]{"H:mm","HH:mm","d.M.yyyy H:mm","dd.MM.yyyy HH:mm"},
                Russian,DateTimeStyles.AllowWhiteSpaces,out time))return false;
        if(!value.Contains(".")){
            time=local.Date+time.TimeOfDay;
            if(time<=local)time=time.AddDays(1);
        }
        if(time<=local||TimeZoneInfo.Local.IsInvalidTime(time))return false;
        ticks=time.ToUniversalTime().Ticks;
        return true;
    }
    Window taskToast;
    Dictionary<Reminder,Reminder> editingReminders;
    bool HasDeadline(DateTime date){
        return settings.Tasks.Any(t=>!t.Done&&t.DueTicks>0&&t.Due().Date==date.Date);
    }
    void ChangeTask(Reminder item,bool done,long time){
        item.Done=done;item.DueTicks=time;item.Notified=false;
        Reminder draft;
        if(editingReminders!=null&&editingReminders.TryGetValue(item,out draft)){
            draft.Done=done;draft.DueTicks=time;draft.Notified=false;
        }
        Save();Paint("month");Paint("tasks");Tick(DateTime.UtcNow);
    }
    bool PollTasks(DateTime utc){
        Reminder due=null;bool pending=false;
        foreach(var item in settings.Tasks){
            if(!item.Pending())continue;
            if(item.DueTicks>utc.Ticks){pending=true;continue;}
            if(due==null||item.DueTicks<due.DueTicks)due=item;
        }
        if(due==null)return pending;
        if(taskToast!=null)return true;
        due.Notified=true;
        Reminder draft;
        if(editingReminders!=null&&editingReminders.TryGetValue(due,out draft))draft.Notified=true;
        Save();Paint("tasks");
        if(!test)AlertTask(due);
        return true;
    }
    void AlertTask(Reminder item){
        if(!settings.Quiet)Play(AlertSound());
        var area=SystemParameters.WorkArea;
        var popup=taskToast=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,ShowInTaskbar=false,ShowActivated=false,
            Background=Brushes.Transparent,Topmost=true,ResizeMode=ResizeMode.NoResize,Width=337,Height=146,
            Left=area.Right-352,Top=area.Top+112};
        var c=new Canvas();
        At(c,Text("Напоминания   ·   "+item.Schedule(),13,Accent,270,false,true),17,13);
        var label=At(c,Text(item.Title,15,Ink,295,false,true),17,41);label.TextWrapping=TextWrapping.Wrap;label.MaxHeight=44;
        label.ToolTip=item.Title;
        IconControl(c,"\uE711","Закрыть",popup.Close,293,10,27,GrayGlass,12);
        At(c,ActionButton("Через 5 мин","Отложить",()=>{
            if(settings.Tasks.Contains(item))ChangeTask(item,false,DateTime.UtcNow.AddMinutes(5).Ticks);
            popup.Close();
        },143,32,Fog,13),16,96);
        At(c,ActionButton("Готово","Отметить выполненным",()=>{
            if(settings.Tasks.Contains(item))ChangeTask(item,true,item.DueTicks);
            popup.Close();
        },146,32,Solid("#FF197EED"),13),172,96);
        var surface=new Border{Child=c,Background=Liquid.Panel,BorderBrush=Rim,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(23)};
        popup.Content=surface;
        var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(24)};
        timeout.Tick+=delegate{popup.Close();};
        popup.Closed+=delegate{
            timeout.Stop();taskToast=null;
            if(!disposed)Dispatcher.BeginInvoke(new Action(()=>Tick(DateTime.UtcNow)));
        };
        popup.Show();Liquid.Pop(surface);timeout.Start();
    }
    void EditTasks(){
        Canvas c;var win=Popup("tasks","Напоминания",527,out c);
        var list=new StackPanel{Width=333};
        var scroll=At(c,new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Width=353,Height=210},20,56);
        At(c,Text("Название",12,Sub,280),21,278);
        var field=At(c,Field("",150,350),20,299);
        At(c,Text("Когда напомнить",12,Sub,315),21,342);
        var date=At(c,Field("",18,172),20,363);
        var hint=At(c,Text("ДД.ММ.ГГГГ ЧЧ:ММ",12,Sub,160),32,371);hint.IsHitTestVisible=false;
        date.TextChanged+=delegate{hint.Visibility=date.Text==""?Visibility.Visible:Visibility.Collapsed;};
        var help=At(c,Text("Можно указать только время. Пустое поле оставляет дело без уведомления.",12,Sub,350),21,405);
        help.TextWrapping=TextWrapping.Wrap;
        At(c,ActionButton("+15 мин","Через 15 минут",()=>date.Text=DateTime.Now.AddMinutes(15).ToString("dd.MM.yyyy HH:mm"),84,32,GrayGlass,12),198,364);
        At(c,ActionButton("Без даты","Очистить дату",()=>date.Clear(),81,32,GrayGlass,12),289,364);
        editingReminders=settings.Tasks.ToDictionary(t=>t,t=>t.Copy());
        var draft=settings.Tasks.Select(t=>editingReminders[t]).ToList();
        win.Closed+=delegate{editingReminders=null;};
        Reminder editing=null;
        Action redraw=null;
        Action reset=()=>{editing=null;field.Clear();date.Clear();};
        redraw=()=>{
            list.Children.Clear();
            if(draft.Count==0)list.Children.Add(Text("Добавьте дело в поле ниже.",14,Sub,310));
            foreach(var item in draft){
                var row=new Canvas{Height=47,Width=332};
                IconControl(row,item.Done?"\uE73E":"\uEA3A","Выполнено",()=>{item.Done=!item.Done;redraw();},0,6,32,null,17,item.Done?Blue:Sub);
                var title=At(row,Text(item.Title,14,item.Done?Sub:Ink,218),38,2);
                title.ToolTip=item.Title;if(item.Done)title.TextDecorations=TextDecorations.Strikethrough;
                At(row,Text(item.DueTicks>0?item.Schedule():"Без даты",11,Sub,208),38,23);
                IconControl(row,"\uE70F","Изменить дело",()=>{
                    editing=item;field.Text=item.Title;
                    date.Text=item.DueTicks==0?"":item.Due().ToString("dd.MM.yyyy HH:mm");
                    field.Focus();field.SelectAll();
                },261,6,30,GrayGlass,13);
                IconControl(row,"\uE711","Убрать из списка",()=>{if(editing==item)reset();draft.Remove(item);redraw();},298,6,30,null,11,Sub);
                list.Children.Add(row);
            }
        };
        Func<bool> add=()=>{
            help.Foreground=Red;
            if(String.IsNullOrWhiteSpace(field.Text)){
                if(editing==null&&date.Text.Trim()=="")return true;
                help.Text="Введите название дела.";return false;
            }
            if(editing==null&&draft.Count>=50){help.Text="В списке уже 50 дел.";return false;}
            long due;
            if(editing!=null&&editing.DueTicks!=0&&date.Text.Trim()==editing.Due().ToString("dd.MM.yyyy HH:mm"))due=editing.DueTicks;
            else if(!ParseDue(date.Text,DateTime.Now,out due)){
                help.Text="Проверьте время. Укажите будущую дату с временем или только ЧЧ:ММ.";date.Focus();return false;
            }
            var item=editing??new Reminder();
            if(item.DueTicks!=due)item.Notified=false;
            item.Title=field.Text.Trim();item.DueTicks=due;
            if(editing==null)draft.Add(item);
            reset();redraw();scroll.ScrollToEnd();field.Focus();
            help.Foreground=Sub;help.Text="Нажмите «Готово», чтобы сохранить список.";return true;
        };
        IconControl(c,"\uE710","Добавить в список",()=>add(),19,464,34,GrayGlass,16);
        field.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;add();}};
        At(c,ActionButton("Отменить","Отменить",win.Close,101,33,Fog,13),151,464);
        At(c,ActionButton("Готово","Сохранить",()=>{
            if(!add())return;
            if(taskToast!=null)taskToast.Close();
            settings.Tasks=draft;Save();Paint("tasks");Paint("month");win.Close();Tick(DateTime.UtcNow);
        },110,33,Solid("#FF197EED"),13),261,464);
        redraw();ShowEditor(win,field);
    }
    void Reminders(Canvas c,double w,double h){
        int n=settings.Tasks.Count(t=>!t.Done);
        At(c,Text("Напоминания",16,Blue,w-91,false,true),16,12);
        At(c,Text(n.ToString(),16,Blue,32,true,true),w-86,12);
        IconControl(c,"\uE710","Добавить дело",EditTasks,w-45,9,29,GrayGlass,13,Blue);
        if(settings.Tasks.Count==0)At(c,Text("Нажмите +, чтобы добавить дело",14,Sub,w-32,true),16,h*.53);
        int row=0;
        foreach(var item in settings.Tasks.OrderBy(t=>t.Done).ThenBy(t=>t.DueTicks>0?t.DueTicks:long.MaxValue).Take(Math.Max(1,(int)((h-46)/32)))){
            double y=43+row++*32;
            IconControl(c,item.Done?"\uE73E":"\uEA3A","Отметить",()=>ChangeTask(item,!item.Done,item.DueTicks),10,y,28,null,16,item.Done?Blue:Sub);
            string time=item.Schedule();
            double extra=time.Length==0?0:time.Length>11?99:time.Length>5?78:45;
            var line=At(c,Text(item.Title,14,item.Done?Sub:Ink,w-62-extra),43,y+4);
            if(time.Length>0){
                var label=At(c,Text(time,12,!item.Done&&item.Notified?Red:Sub,extra),w-19-extra,y+6);
                label.TextAlignment=TextAlignment.Right;
            }
            if(item.Done)line.TextDecorations=TextDecorations.Strikethrough;
            line.ToolTip=item.Title;SeparatorLine(c,43,y+29,w-62);
        }
    }
}
