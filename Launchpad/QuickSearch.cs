using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinDis.Launchpad {
 public sealed partial class MainWindow {
    // Decimal arithmetic only. Never pass a query to a script engine or shell.
    sealed class Expression {
        string input;
        int pos;
        char Current{get{return pos<input.Length?input[pos]:'\0';}}
        bool Eat(char c){if(Current!=c)return false;pos++;return true;}
        decimal Sum(){
            decimal n=Product();
            while(true){if(Eat('+'))n+=Product();else if(Eat('-'))n-=Product();else return n;}
        }
        decimal Product(){
            decimal n=Value();
            while(true){if(Eat('*'))n*=Value();else if(Eat('/'))n/=Value();else return n;}
        }
        decimal Value(){
            if(Eat('-'))return -Value();
            if(Eat('+'))return Value();
            decimal n;
            if(Eat('(')){
                n=Sum();if(!Eat(')'))throw new FormatException();
            }else{
                int start=pos;
                while(char.IsDigit(Current)||Current=='.')pos++;
                n=decimal.Parse(input.Substring(start,pos-start),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture);
            }
            return Eat('%')?n/100:n;
        }
        public static string Calculate(string query){
            if(query.Length<2||query.Length>96||!query.Any(char.IsDigit))return null;
            string q=query.Replace(" ","").Replace(',','.').Replace('×','*').Replace('÷','/').Replace('−','-');
            if(q.IndexOfAny("+-*/%=".ToCharArray())<0||q.Any(c=>!char.IsDigit(c)&&"()+-*/%.=".IndexOf(c)<0))return null;
            if(q.StartsWith("="))q=q.Substring(1);
            try{
                var parser=new Expression{input=q};
                var result=parser.Sum();
                return parser.pos==q.Length?result.ToString("0.############################",CultureInfo.GetCultureInfo("ru-RU")):null;
            }catch(FormatException){return null;}catch(ArithmeticException){return null;}
        }
    }
    sealed class Shortcut {
        public string Name,Terms,Glyph,Component,Args;
        public Shortcut(string title,string terms,string icon,string exe,string args){
            Name=title;Terms=terms;Glyph=icon;Component=exe;Args=args;
        }
    }
    static string Quote(string dir){return "\""+dir+"\"";}
    static readonly Shortcut[] shortcuts={
        new Shortcut("Загрузки","downloads загрузки","\uE896",@"Finder\WinDisFinder.exe",Quote(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"))),
        new Shortcut("Документы","documents документы","\uE8A5",@"Finder\WinDisFinder.exe",Quote(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))),
        new Shortcut("Рабочий стол","desktop рабочий стол","\uE7F4",@"Finder\WinDisFinder.exe",Quote(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))),
        new Shortcut("Изменить виджеты","widgets виджеты галерея таймер","\uECA5",@"Desktop\Icons\WinDisDesktopIcons.exe","--widgets"),
        new Shortcut("Микшер громкости","микшер громкость звук mixer sound","\uE767",@"ControlCenter\WinDis.ControlCenter.exe","--mixer"),
        new Shortcut("Настройки рабочего стола","настройки обои wallpaper","\uE713",@"ControlCenter\WinDis.ControlCenter.exe","--settings --category=desktop"),
        new Shortcut("Корзина","trash корзина","\uE74D",@"Trash\WinDis.Trash.exe",""),
        new Shortcut("Обзор окон","обзор окна mission control","",@"Launchpad\WinDis.Launchpad.exe","--overview"),
        new Shortcut("Виджет Spotify","spotify спотифай","\uE8D6",@"Desktop\Icons\WinDisDesktopIcons.exe","--app-widgets spotify"),
        new Shortcut("Виджет YouTube","youtube ютуб","\uE768",@"Desktop\Icons\WinDisDesktopIcons.exe","--app-widgets youtube"),
        new Shortcut("Виджет Telegram","telegram телеграм","\uE724",@"Desktop\Icons\WinDisDesktopIcons.exe","--app-widgets telegram"),
        new Shortcut("Виджет ChatGPT","chatgpt чатгпт","\uE8BD",@"Desktop\Icons\WinDisDesktopIcons.exe","--app-widgets chatgpt"),
        new Shortcut("Мой компьютер","finder файлы мой компьютер","\uE770",@"Finder\WinDisFinder.exe","--computer")
    };
    Action quick;
    void OpenShortcut(Shortcut target){
        try{
            string exe=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..",target.Component));
            Process.Start(new ProcessStartInfo(exe,target.Args){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false});
            RequestClose();
        }catch{count.Text="Не удалось открыть «"+target.Name+"»";count.Visibility=Visibility.Visible;}
    }
    void ShowActions(string q){
        quick=null;
        if(q.Length<2)return;
        var answer=Expression.Calculate(q);
        if(answer!=null){
            AddAction("\uE8EF","=  "+answer,"Скопировать",delegate{
                try{Clipboard.SetText(answer);RequestClose();}
                catch{count.Text="Буфер обмена занят";count.Visibility=Visibility.Visible;}
            });
            return;
        }
        foreach(var item in shortcuts.Where(s=>(s.Terms+" "+s.Name).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0&&(!s.Args.StartsWith("--app-widgets",StringComparison.Ordinal)||filtered.Count==0)).Take(3)){
            AddAction(item.Glyph,item.Name,"Открыть",()=>OpenShortcut(item));
        }
    }
    void AddAction(string symbol,string text,string label,Action run){
        bool first=quick==null;
        if(first)quick=run;
        var line=new DockPanel{Width=Math.Max(220,InnerWidth-130)};
        line.Children.Add(new TextBlock{Text=symbol,FontFamily=new FontFamily("Segoe Fluent Icons"),Foreground=accent,
            FontSize=23,Width=40,VerticalAlignment=VerticalAlignment.Center});
        var tip=new TextBlock{Text=first?label+"   ↵":label,Foreground=mute,FontSize=13,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(tip,Dock.Right);line.Children.Add(tip);
        line.Children.Add(new TextBlock{Text=text,Foreground=primary,FontSize=17,Margin=new Thickness(0,0,12,0),
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
        var button=MakeButton(line,new Thickness(0),Math.Max(250,InnerWidth-76),54);
        button.Margin=new Thickness(3,4,3,4);
        if(first)button.Background=B("#424C92DA");
        button.Click+=delegate{run();};grid.Children.Add(button);
    }
    bool SearchTest(){
        if(Expression.Calculate("2*(7+3)")!="20"||Expression.Calculate("3÷0")!=null||
            Expression.Calculate("=1,5 + 2.5")!="4"||Expression.Calculate("400 × 15%")!="60"||
            Expression.Calculate("notepad.exe")!=null||Expression.Calculate("3+4x")!=null)return false;
        search.Text="виджеты";if(quick==null||grid.Children.Count<1)return false;
        search.Text="(10+2)/4";if(quick==null||grid.Children.Count!=1)return false;
        search.Clear();return quick==null;
    }
 }
}
