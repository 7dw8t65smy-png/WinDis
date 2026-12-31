using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinDis.Controls {
 sealed partial class SettingsWindow {
    readonly Stack<string> past=new Stack<string>(),future=new Stack<string>();
    string currentPage;
    ScrollViewer pageScroll;
    Button previous,next;
    readonly TextBox find=new TextBox{FontSize=13,Height=30,VerticalContentAlignment=VerticalAlignment.Center,
        BorderThickness=new Thickness(),Foreground=Ui.Fore,CaretBrush=Ui.Fore,Background=Brushes.Transparent};
    string[] keywords={
        "тема светлая темная тёмная эффекты прозрачность система",
        "значки обои стопки рисунок сетка проводник восстановить",
        "док dock иконки активные углы виджеты spotify спотифай telegram телеграм youtube ютуб chatgpt увеличение движение",
        "громкость выход микшер наушники звук схема аудио",
        "яркость разрешение монитор экран",
        "интернет wi-fi wifi ethernet","блютуз устройства","не беспокоить фокус","безопасность защита"
    };
    void Traffic(StackPanel tools,string glyph,string label,string color,Action action){
        var dot=Ui.Text(glyph,10,Ui.B("#BD292120"),true);dot.Opacity=0;dot.TextAlignment=TextAlignment.Center;
        var b=Ui.Btn(dot,action,Ui.B(color),7,0);b.Width=b.Height=13;b.ToolTip=label;b.Margin=new Thickness(0,0,9,0);
        b.MouseEnter+=delegate{dot.Opacity=1;};b.MouseLeave+=delegate{dot.Opacity=0;};
        tools.Children.Add(b);
    }
    void BuildNavigation(Grid layout){
        var sc=new ScrollViewer{Content=sidebar,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var left=new Border{Child=sc,CornerRadius=new CornerRadius(19),Margin=new Thickness(7),
            BorderBrush=Ui.B("#37FFFFFF"),BorderThickness=new Thickness(1),
            Background=Liquid.Paint("#F82F3037","#ED282831","#F5292930"),Padding=new Thickness(10,6,10,12)};
        layout.Children.Add(left);
        var tools=new StackPanel{Orientation=Orientation.Horizontal,Height=37,Background=Brushes.Transparent,Margin=new Thickness(9,0,0,7)};
        tools.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==tools)try{DragMove();}catch{}};
        Traffic(tools,"×","Закрыть","#FF6059",Close);
        Traffic(tools,"–","Свернуть","#FFBD36",()=>WindowState=WindowState.Minimized);
        Traffic(tools,"+","Изменить размер","#2EC94B",()=>{
            var r=SystemParameters.WorkArea;bool expand=Width<=910&&Height<=620;
            Width=Math.Min(expand?1110:910,r.Width-36);Height=Math.Min(expand?815:620,r.Height-36);
            Left=r.Left+(r.Width-Width)/2;Top=r.Top+(r.Height-Height)/2;
        });
        sidebar.Children.Add(tools);
        var searchGrid=new Grid();
        var glyph=Ui.Text("\uE721",14,Ui.Muted);
        glyph.FontFamily=new FontFamily("Segoe Fluent Icons");glyph.Margin=new Thickness(8,0,0,0);
        var hint=Ui.Text("Поиск по настройкам",13,Ui.Muted);hint.Margin=find.Margin=new Thickness(30,0,5,0);
        glyph.IsHitTestVisible=hint.IsHitTestVisible=false;
        searchGrid.Children.Add(glyph);searchGrid.Children.Add(hint);searchGrid.Children.Add(find);
        sidebar.Children.Add(new Border{Background=Ui.B("#1BFFFFFF"),CornerRadius=new CornerRadius(10),Child=searchGrid,
            Margin=new Thickness(0,0,0,16),BorderBrush=Ui.B("#13FFFFFF"),BorderThickness=new Thickness(1)});
        var identity=Ui.Row("brand","WinDis","Системные настройки",36);
        identity.Margin=new Thickness(5,0,0,15);sidebar.Children.Add(identity);
        var icons=new[]{"\uE790","\uE8B9","\uECAA","\uE767","\uE7F4","\uE701","\uE702","\uEA8F","\uE72E"};
        var colors=new[]{"#6662EE","#1B92ED","#7970FB","#ED5763","#3085EE","#208AFF","#1A8AFF","#EE454B","#439F80"};
        for(int i=0;i<categories.Length;i++){
            string key=categories[i][0],name=categories[i][2];
            var row=new DockPanel();
            var icon=Ui.Text(icons[i],14,Ui.Fore);icon.FontFamily=new FontFamily("Segoe Fluent Icons");icon.TextAlignment=TextAlignment.Center;
            var chip=new Border{Width=24,Height=24,CornerRadius=new CornerRadius(6),Child=icon,
                Margin=new Thickness(0,0,9,0),Background=Ui.B(colors[i])};
            row.Children.Add(chip);row.Children.Add(Ui.Text(name,13));
            var item=Ui.Btn(row,()=>Navigate(key),Brushes.Transparent,10,5);
            item.Margin=new Thickness(0,i==3||i==5?10:1,0,1);item.ToolTip=name;
            nav[key]=item;sidebar.Children.Add(item);
        }
        var none=Ui.Text("Ничего не найдено",13,Ui.Muted);none.Visibility=Visibility.Collapsed;sidebar.Children.Add(none);
        find.TextChanged+=delegate{
            string q=find.Text.Trim();hint.Visibility=q==""?Visibility.Visible:Visibility.Hidden;
            int matches=0;
            for(int i=0;i<categories.Length;i++){
                string[] item=categories[i];
                bool match=(item[2]+" "+keywords[i]).IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0;
                nav[item[0]].Visibility=match?Visibility.Visible:Visibility.Collapsed;if(match)matches++;
            }
            none.Visibility=matches==0?Visibility.Visible:Visibility.Collapsed;
            sc.ScrollToHome();
        };
        find.KeyDown+=(s,e)=>{
            if(e.Key!=Key.Enter)return;
            var first=categories.FirstOrDefault(c=>nav[c[0]].Visibility==Visibility.Visible);
            if(first!=null)Navigate(first[0]);e.Handled=true;
        };
        PreviewKeyDown+=(s,e)=>{
            Key k=e.Key==Key.System?e.SystemKey:e.Key;
            if(k==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){find.Focus();find.SelectAll();e.Handled=true;}
            if((k==Key.Left||k==Key.Right)&&Keyboard.Modifiers==ModifierKeys.Alt){History(k==Key.Left);e.Handled=true;}
        };
    }
    Button HistoryButton(string icon,string title,bool back){
        var label=Ui.Text(icon,14,Ui.Fore);label.FontFamily=new FontFamily("Segoe Fluent Icons");label.TextAlignment=TextAlignment.Center;
        var b=Ui.Btn(label,()=>History(back),Brushes.Transparent,15,0);b.Width=34;b.Height=31;b.ToolTip=title;return b;
    }
    void Header(Grid header){
        var arrows=new StackPanel{Orientation=Orientation.Horizontal};
        previous=HistoryButton("\uE76B","Назад",true);next=HistoryButton("\uE76C","Вперёд",false);
        arrows.Children.Add(previous);arrows.Children.Add(next);
        header.Children.Add(new Border{Background=Ui.B("#19FFFFFF"),CornerRadius=new CornerRadius(16),Child=arrows,
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center});
        pageTitle.FontSize=21;pageTitle.Margin=new Thickness(84,0,0,0);header.Children.Add(pageTitle);
        header.Background=Brushes.Transparent;
        header.MouseLeftButtonDown+=(s,e)=>{if(e.OriginalSource==pageTitle||e.OriginalSource==header)try{DragMove();}catch{}};
    }
    void History(bool back){
        var dest=back?past:future;
        if(dest.Count==0)return;
        (back?future:past).Push(currentPage);Navigate(dest.Pop(),true);
    }
    void ChangeSection(string key,bool history){
        if(currentPage!=key&&currentPage!=null){
            if(!history){past.Push(currentPage);future.Clear();}
            if(IsLoaded&&!SettingsAudit.Enabled&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast){
                var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
                var shift=new TranslateTransform();body.RenderTransform=shift;
                shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(history?-9:9,0,TimeSpan.FromMilliseconds(166)){
                    EasingFunction=ease,FillBehavior=FillBehavior.Stop});
                body.BeginAnimation(OpacityProperty,new DoubleAnimation(.5,1,TimeSpan.FromMilliseconds(150)){
                    EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            }
            pageScroll.ScrollToHome();
        }
        currentPage=key;
        previous.IsEnabled=past.Count!=0;next.IsEnabled=future.Count!=0;
        previous.Opacity=previous.IsEnabled?1:.33;next.Opacity=next.IsEnabled?1:.33;
    }
    int Preferences(int op,int n=0){
        if(SettingsAudit.Enabled){
            SettingsAudit.Record("dock:"+op+"="+n);
            return (100<<8)|4;
        }
        return DockPreferences.Request(op,n);
    }
    void OpenWidget(string key){
        string args=key==""?"--widgets":"--app-widgets "+key;
        if(SettingsAudit.Enabled){SettingsAudit.Record(args);return;}
        string exe=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Desktop","Icons","WinDisDesktopIcons.exe"));
        try{
            var state=DeskActions.Read();
            if(state.Mode!="WinDis"||!state.Overlay){notice.Text="Включите «Значки WinDis» в разделе «Рабочий стол».";return;}
            using(var p=Process.Start(new ProcessStartInfo(exe,args){UseShellExecute=false})){}
        }catch{notice.Text="Не удалось открыть галерею.";}
    }
    void DockPage(){
        var section=new StackPanel();
        var widgets=new DockPanel();
        var open=Ui.TextButton("Галерея виджетов",()=>OpenWidget(""),Ui.B("#2077E5"));
        open.Padding=new Thickness(14,7,14,7);DockPanel.SetDock(open,Dock.Right);widgets.Children.Add(open);
        widgets.Children.Add(Ui.Text("На рабочем столе",15,Ui.Fore,true));
        section.Children.Add(widgets);
        var hint=Ui.Text("Перетяните карточку за середину или потяните за край, чтобы изменить размер.",13,Ui.Muted);
        hint.Margin=new Thickness(0,7,0,13);section.Children.Add(hint);
        var chips=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=6};
        foreach(string name in new[]{"В работе","Spotify","YouTube","Telegram","ChatGPT","Микшер"}){
            string key=name=="В работе"?"activity":name=="Микшер"?"mixer":name.ToLowerInvariant();
            var b=Ui.TextButton(name,()=>OpenWidget(key),Ui.B("#4B4B50"));
            b.Margin=new Thickness(0,0,5,0);b.Padding=new Thickness(4,8,4,8);chips.Children.Add(b);
        }
        section.Children.Add(chips);
        body.Children.Add(Ui.Card(section));
        int state=Preferences(DockPreferences.Read);
        if(state==0){Intro("Запустите Dock и откройте этот раздел ещё раз.");return;}
        var dock=new StackPanel();
        var bar=new DockPanel{Margin=new Thickness(0,0,0,15)};
        var right=new StackPanel{Orientation=Orientation.Horizontal};
        DockPanel.SetDock(right,Dock.Right);bar.Children.Add(right);
        var size=Ui.Text("",14,Ui.Fore,true);
        Action<int> showSize=value=>size.Text="Размер Dock   "+value+"%";
        showSize(state>>8);bar.Children.Add(size);
        var presets=new Dictionary<int,Button>();
        foreach(int percent in new[]{70,85,100,115}){
            int n=percent;
            var option=Ui.TextButton(n+"%",()=>{
                if(Preferences(DockPreferences.Size,n)==0){notice.Text="Не удалось применить размер.";return;}
                foreach(var pair in presets)pair.Value.Background=Ui.B(pair.Key==n?"#2077E5":"#4A4A4E");
                showSize(n);notice.Text="Точную настройку можно выполнить, потянув разделитель Dock.";
            },Ui.B((state>>8)==n?"#2077E5":"#4A4A4E"));
            option.Padding=new Thickness(13,6,13,6);option.Margin=new Thickness(4,0,0,0);
            right.Children.Add(option);presets[n]=option;
        }
        dock.Children.Add(bar);
        dock.Children.Add(Toggle("Всегда показывать Dock","Скрывается в полноэкранном режиме.",(state&1)!=0,v=>Preferences(1,v?1:0)!=0,true));
        dock.Children.Add(Toggle("Увеличение под курсором","Соседние значки плавно меняют размер.",(state&4)!=0,v=>Preferences(3,v?1:0)!=0,true));
        dock.Children.Add(Toggle("Уменьшить движение","Отключает увеличение и анимацию панели.",(state&8)!=0,v=>Preferences(4,v?1:0)!=0,true));
        dock.Children.Add(Toggle("Светлая панель","Меняет цвет фона и индикаторов Dock.",(state&2)!=0,v=>Preferences(2,v?1:0)!=0,true));
        var angles=new DockPanel();
        var hot=Ui.TextButton("Активные углы…",()=>{if(Preferences(DockPreferences.Corners)==0)notice.Text="Попробуйте ещё раз после закрытия меню Dock.";});
        DockPanel.SetDock(hot,Dock.Right);angles.Children.Add(hot);
        angles.Children.Add(Ui.Text("Назначьте действия для углов экрана.",13,Ui.Muted));
        dock.Children.Add(angles);body.Children.Add(Ui.Card(dock));
        var shortcuts=Ui.Text("Обзор окон    Ctrl + Alt + M                 Поиск    Ctrl + Alt + Пробел",12,Ui.Subtle);
        shortcuts.TextAlignment=TextAlignment.Center;body.Children.Add(shortcuts);
    }
 }
}
