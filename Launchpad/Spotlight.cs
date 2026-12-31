using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WinDis.Launchpad {
 public sealed partial class MainWindow {
    public static int Spotlight(bool testing){
        const string signal="Spotlight";
        if(!testing&&ResidentChannel.Signal(signal))return 0;
        bool first;
        using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,ResidentChannel.Name(testing?"SearchTest":signal),out first)){
            if(!first){if(!testing)quit.Set();return 0;}
            var app=new Application();
            var palette=new SearchWindow(testing);
            var wait=ThreadPool.RegisterWaitForSingleObject(quit,delegate{if(!palette.Done)palette.Dispatcher.BeginInvoke(new Action(palette.Close));},null,-1,true);
            try{app.Run(palette);return palette.Status;}finally{wait.Unregister(null);}
        }
    }
    sealed class SearchWindow:Window {
        sealed class Result{
            internal string Name,Meta,Glyph;
            internal Action Go;
            internal Entry App;
            internal Result(string title,string detail,string glyph,Action action){Name=title;Meta=detail;Glyph=glyph;Go=action;}
        }
        readonly bool fixture;
        internal volatile bool Done;
        internal int Status;
        readonly string root=System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
        readonly TextBox query;
        readonly TextBlock hint,foot;
        readonly StackPanel matches;
        readonly ScrollViewer scroll;
        readonly List<Border> groups=new List<Border>(),tiles=new List<Border>();
        readonly List<Result> items=new List<Result>();
        List<Entry> apps=new List<Entry>();
        readonly string[] sections={"Все","Приложения","Файлы","Команды"};
        int section,highlight;
        CancellationTokenSource pending;
        static readonly Brush white=Brushes.White,muted=ColorBrush("#FFBDBCC6"),focus=ColorBrush("#FF196FD5"),glass=ColorBrush("#22FFFFFF");
        static Brush ColorBrush(string text){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(text));b.Freeze();return b;}
        static TextBlock Label(string text,double size,Brush ink,bool bold=false){
            return new TextBlock{Text=text,FontSize=size,Foreground=ink,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        static TextBlock Sign(string symbol,double size,Brush ink){
            var t=Label(symbol,size,ink);t.FontFamily=new FontFamily("Segoe Fluent Icons");t.TextAlignment=TextAlignment.Center;
            t.Width=size+14;return t;
        }
        static void Set(DockPanel parent,UIElement child,Dock side){
            DockPanel.SetDock(child,side);parent.Children.Add(child);
        }
        public SearchWindow(bool test){
            fixture=test;
            Title="Быстрый поиск WinDis";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;ShowInTaskbar=false;Background=Brushes.Transparent;Topmost=!test;ShowActivated=!test;
            var area=SystemParameters.WorkArea;Width=Math.Min(668,area.Width-18);Height=Math.Min(513,area.Height-18);
            Left=test?-30000:Math.Round(area.Left+(area.Width-Width)/2);
            Top=test?-30000:Math.Max(area.Top+10,Math.Round(area.Top+(area.Height-Height)*.36));
            FontFamily=new FontFamily("Segoe UI");UseLayoutRounding=true;
            var body=new DockPanel{Margin=new Thickness(10,6,10,9)};
            var panel=new Border{Child=body,Background=Liquid.Lens,BorderBrush=Liquid.Edge,CornerRadius=new CornerRadius(26),BorderThickness=new Thickness(1)};
            Content=panel;
            var bar=new DockPanel{Height=56,Margin=new Thickness(6,0,9,0)};Set(body,bar,Dock.Top);
            var magnifier=Sign("\uE721",23,muted);magnifier.Margin=new Thickness(1,0,9,0);Set(bar,magnifier,Dock.Left);
            var dismiss=new Border{Child=Label("Esc",12,muted),CornerRadius=new CornerRadius(8),Padding=new Thickness(8,4,8,4),
                Background=glass,VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
            dismiss.MouseLeftButtonUp+=delegate{Close();};Set(bar,dismiss,Dock.Right);
            var box=new Grid{Margin=new Thickness(0,0,12,0)};
            hint=Label("Поиск в WinDis",23,ColorBrush("#99E9E9EF"));hint.IsHitTestVisible=false;box.Children.Add(hint);
            query=new TextBox{FontSize=23,MaxLength=210,Background=Brushes.Transparent,CaretBrush=white,Foreground=white,
                BorderThickness=new Thickness(0),Padding=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(query,"Быстрый поиск");
            box.Children.Add(query);bar.Children.Add(box);
            var filters=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(8,5,0,9)};
            Set(body,filters,Dock.Top);
            for(int i=0;i<sections.Length;i++){
                int index=i;
                var chip=new Border{Padding=new Thickness(13,5,13,6),CornerRadius=new CornerRadius(14),Cursor=Cursors.Hand,
                    Child=Label(sections[i],12,white,true),Margin=new Thickness(0,0,4,0)};
                chip.MouseLeftButtonUp+=delegate{Select(index);};filters.Children.Add(chip);groups.Add(chip);
            }
            foot=Label("",12,muted);foot.Margin=new Thickness(13,8,8,3);Set(body,foot,Dock.Bottom);
            Set(body,new Border{Height=1,Background=glass},Dock.Bottom);
            matches=new StackPanel();scroll=new ScrollViewer{Content=matches,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,1,1,4)};
            body.Children.Add(scroll);
            PreviewKeyDown+=KeyAction;query.TextChanged+=delegate{RefreshMatches();};
            Closed+=delegate{Done=true;CancelFiles();};
            Deactivated+=delegate{if(!fixture&&!Done&&IsLoaded)Close();};
            Loaded+=async delegate{
                if(fixture){try{await Test();}catch(Exception e){Status=31;File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Spotlight-error.txt"),e.ToString());}finally{Close();}return;}
                Activate();Keyboard.Focus(query);Select(0);Liquid.Pop(panel);
                var catalog=await Task.Run(()=>DiskCatalog.Read(false));
                if(Done)return;
                if(catalog.Count==0)catalog=await Task.Run(()=>Catalogue.Get());
                if(Done)return;
                apps=catalog;RefreshMatches();
            };
        }
        void Select(int index){
            section=index;
            for(int i=0;i<groups.Count;i++){
                groups[i].Background=i==index?glass:Brushes.Transparent;
                ((TextBlock)groups[i].Child).Foreground=i==index?white:muted;
            }
            RefreshMatches();query.Focus();
        }
        void KeyAction(object sender,KeyEventArgs e){
            if(e.Key==Key.Escape){Close();e.Handled=true;return;}
            if(e.Key==Key.Tab){Select((section+((Keyboard.Modifiers&ModifierKeys.Shift)!=0?3:1))%4);e.Handled=true;return;}
            if(e.Key==Key.Down||e.Key==Key.Up){
                if(items.Count>0)Highlight((highlight+(e.Key==Key.Up?items.Count-1:1))%items.Count,true);
                e.Handled=true;return;
            }
            if(e.Key==Key.Enter){e.Handled=true;Execute(highlight);return;}
        }
        void Execute(int index){
            if(fixture||Done||index<0||index>=items.Count)return;
            try{items[index].Go();if(!Done)Close();}
            catch{foot.Text="Не удалось выполнить действие. Проверьте доступность программы или файла.";}
        }
        void Highlight(int index,bool keyboard){
            if(index<0||index>=items.Count)return;
            if(highlight>=0&&highlight<tiles.Count)tiles[highlight].Background=Brushes.Transparent;
            highlight=index;tiles[index].Background=focus;
            if(keyboard)tiles[index].BringIntoView();
        }
        void Add(Result result){
            int index=items.Count;items.Add(result);
            var line=new DockPanel{Margin=new Thickness(11,0,13,0)};
            ImageSource image=result.App==null?null:DiskCatalog.SearchIcon(result.App);
            UIElement glyph=image!=null?(UIElement)new Image{Source=image,Width=31,Height=31}:Sign(result.Glyph,18,white);
            Set(line,new Border{Width=34,Height=34,Child=glyph,Background=image==null?glass:Brushes.Transparent,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,11,0)},Dock.Left);
            var meta=Label(result.Meta,12,ColorBrush("#D7E2E7EF"));meta.MaxWidth=Math.Max(60,Width*.31);meta.Margin=new Thickness(10,0,0,0);Set(line,meta,Dock.Right);
            line.Children.Add(Label(result.Name,15,white,true));
            var face=new Border{Child=line,Height=48,Background=Brushes.Transparent,CornerRadius=new CornerRadius(13),
                Cursor=Cursors.Hand,Margin=new Thickness(0,1,0,1)};
            face.MouseMove+=delegate{if(highlight!=index)Highlight(index,false);};
            face.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;Execute(index);};
            matches.Children.Add(face);tiles.Add(face);
        }
        static string SwapLayout(string s){
            const string en="qwertyuiop[]asdfghjkl;'zxcvbnm,.";
            const string ru="йцукенгшщзхъфывапролджэячсмитьбю";
            char[] converted=s.ToLowerInvariant().ToCharArray();
            for(int i=0;i<converted.Length;i++){
                int a=en.IndexOf(converted[i]),b=ru.IndexOf(converted[i]);
                if(a>=0)converted[i]=ru[a];else if(b>=0)converted[i]=en[b];
            }
            return new string(converted);
        }
        static int Match(string name,string input,string other){
            if(input.Length==0)return 5;
            if(name.Equals(input,StringComparison.CurrentCultureIgnoreCase))return 0;
            if(name.StartsWith(input,StringComparison.CurrentCultureIgnoreCase))return 1;
            if(name.IndexOf(input,StringComparison.CurrentCultureIgnoreCase)>=0)return 2;
            if(name.IndexOf(other,StringComparison.CurrentCultureIgnoreCase)>=0)return 3;
            return 10;
        }
        static string Conversion(string s){
            string[] p=s.ToLowerInvariant().Replace("→"," ").Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            if(p.Length<2||p.Length>4)return null;
            decimal n;
            if(!Decimal.TryParse(p[0].Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out n)||Math.Abs(n)>1000000000m)return null;
            string target="",from=p[1].Trim('°');decimal value;
            switch(from){
                case "км":case "km":value=n*.621371192m;target="миль";break;
                case "mi":case "миль":case "мили":value=n*1.609344m;target="км";break;
                case "см":case "cm":value=n/2.54m;target="дюйм.";break;
                case "in":case "дюйм":case "дюймов":value=n*2.54m;target="см";break;
                case "c":case "с":value=n*1.8m+32;target="°F";break;
                case "f":value=(n-32)/1.8m;target="°C";break;
                case "кг":case "kg":value=n/0.45359237m;target="фунт.";break;
                case "lb":case "lbs":value=n*.45359237m;target="кг";break;
                default:return null;
            }
            if(p.Length>2){
                string to=p[p.Length-1].Trim('°');
                if(!target.ToLowerInvariant().Trim('°').StartsWith(to)&&!((to=="км"||to=="km")&&target=="км")&&
                   !(to=="mi"&&target=="миль")&&!(to=="in"&&target=="дюйм.")&&!(to=="lb"&&target=="фунт.")&&
                   !(to=="cm"&&target=="см")&&!(to=="kg"&&target=="кг")&&!(to=="с"&&target=="°C"))return null;
            }
            return value.ToString("0.####",CultureInfo.GetCultureInfo("ru-RU"))+" "+target;
        }
        void RunComponent(string component,string args){
            string image=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,component));
            Process.Start(new ProcessStartInfo(image,args){WorkingDirectory=System.IO.Path.GetDirectoryName(image),UseShellExecute=false});
        }
        void RefreshMatches(){
            CancelFiles();
            string term=query.Text.Trim(),other=SwapLayout(term);
            hint.Visibility=term.Length==0?Visibility.Visible:Visibility.Hidden;
            items.Clear();tiles.Clear();matches.Children.Clear();scroll.ScrollToHome();highlight=0;
            string result=Expression.Calculate(term)??Conversion(term);
            if(section==0&&result!=null)Add(new Result("= "+result,"Enter · скопировать","\uE8EF",()=>Clipboard.SetText(result)));
            bool all=section==0;
            if((all&&term.Length>0)||section==3){
                bool matchingApp=all&&apps.Any(e=>Match(e.Name,term,other)<10);
                foreach(var shortcut in shortcuts.Where(s=>Match(s.Terms+" "+s.Name,term,other)<10&&(!matchingApp||!s.Args.StartsWith("--app-widgets",StringComparison.Ordinal))).Take(10))
                    Add(new Result(shortcut.Name,"Команда",shortcut.Glyph,()=>RunComponent(shortcut.Component,shortcut.Args)));
            }
            if(all||section==1){
                var entries=apps.Where(e=>Match(e.Name,term,other)<10&&(term.Length>0||section==1||DefaultVisible(e)))
                    .OrderBy(e=>Match(e.Name,term,other)).ThenBy(e=>Priority(e)).ThenBy(e=>e.Name).Take(section==1?100:term.Length>0?7:4);
                foreach(var app in entries)Add(new Result(app.Name,"Приложение","\uECAA",()=>{if(!Catalogue.Launch(app))throw new IOException();}){App=app});
            }
            if(all&&term.Length==0)foreach(var shortcut in shortcuts.Take(5))Add(new Result(shortcut.Name,"Быстрый переход",shortcut.Glyph,()=>RunComponent(shortcut.Component,shortcut.Args)));
            if(items.Count>0)Highlight(0,false);
            SetFoot();
            if((all||section==2)&&term.Length>=2){
                if(fixture)return;
                pending=new CancellationTokenSource();SearchFiles(term,other,pending.Token);
            }
        }
        void SetFoot(){
            foot.Text=items.Count>0?"↑ ↓  Выбор      Enter  Открыть      Tab  Сменить раздел":
                section==2&&query.Text.Trim().Length<2?"Введите хотя бы два символа для поиска файлов":"Совпадений нет";
        }
        void CancelFiles(){if(pending!=null){pending.Cancel();pending.Dispose();pending=null;}}
        static IEnumerable<string> Locations(){
            return new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)}.Distinct(StringComparer.OrdinalIgnoreCase);
        }
        static List<string> FindFiles(IEnumerable<string> folders,string term,string other,CancellationToken cancel){
            var found=new List<string>();
            foreach(string path in folders){
                if(String.IsNullOrEmpty(path)||path.StartsWith(@"\\")||cancel.IsCancellationRequested)continue;
                int left=700;
                try{
                    foreach(var file in Directory.EnumerateFileSystemEntries(path)){
                        if(cancel.IsCancellationRequested||--left<0||found.Count>=14)break;
                        if(Match(System.IO.Path.GetFileName(file),term,other)>=10)continue;
                        var attributes=File.GetAttributes(file);
                        if((attributes&(FileAttributes.Hidden|FileAttributes.System))==0)found.Add(file);
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return found;
        }
        async void SearchFiles(string term,string other,CancellationToken cancel){
            try{
                await Task.Delay(165,cancel);
                var files=await Task.Run(()=>FindFiles(Locations(),term,other,cancel),cancel);
                if(cancel.IsCancellationRequested||Done)return;
                bool first=items.Count==0;
                foreach(string file in files){
                    string parent=System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file));
                    Add(new Result(System.IO.Path.GetFileName(file),"В Finder · "+parent,"\uE8A5",()=>RunComponent(@"Finder\WinDisFinder.exe","--reveal "+Quote(file))));
                }
                if(first&&items.Count>0)Highlight(0,false);SetFoot();
                if(section==2)foot.Text="Рабочий стол, Загрузки, Документы и Изображения  ·  Enter  Показать в Finder";
            }catch(OperationCanceledException){}catch(Exception){if(!Done)foot.Text="Не удалось проверить локальные папки";}
        }
        async Task Test(){
            apps=new List<Entry>{new Entry{Name="Календарь",Path="Calendar"},new Entry{Name="Заметки",Path="Notes"}};
            Select(0);query.Text="(180 + 20) × 15%";
            if(items.Count==0||items[0].Name!="= 30"||Conversion("0 °C")!="32 °F"||Conversion("2 in")!="5,08 см")throw new Exception("math");
            query.Text="rfktylfhm";if(items.Count!=1||items[0].Name!="Календарь")throw new Exception("layout");
            query.Text="виджеты";if(items.Count!=1||items[0].Name!="Изменить виджеты")throw new Exception("actions");
            var list=FindFiles(new[]{System.IO.Path.Combine(root,"Finder")},"WinDisFinder.cs","WinDisFinder.cs",CancellationToken.None);
            if(list.Count!=1)throw new Exception("file search");
            query.Clear();Select(3);await Task.Delay(80);UpdateLayout();
            var image=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            image.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var output=File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Spotlight-QA.png")))png.Save(output);
            Status=0;
        }
    }
 }
}
