using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Web.Script.Serialization;

internal sealed partial class WidgetBoard:Canvas, IDisposable {
    const int Unit=156, Gap=10, Step=Unit+Gap;
    static readonly CultureInfo Russian=CultureInfo.GetCultureInfo("ru-RU");
    static readonly Dictionary<string,string> Names=new Dictionary<string,string>{
        {"month","Календарь"},{"sky","Погода"},{"clock","Часы"},{"timer","Таймер"},
        {"music","Сейчас играет"},{"disk","Хранилище"},{"note","Заметка"},{"world","Мировые часы"},
        {"tasks","Напоминания"},{"system","Система"},{"battery","Аккумулятор"},{"photos","Фото"},
        {"spotify","Spotify"},{"youtube","YouTube"},{"telegram","Telegram"},{"chatgpt","ChatGPT"},{"favorites","Избранные приложения"},{"mixer","Звук приложений"},{"activity","В работе"}
    };
    public sealed class Options {
        public Dictionary<string,Placement> Positions=new Dictionary<string,Placement>();
        public Dictionary<string,int> Tints=new Dictionary<string,int>();
        public string Front="";
        public bool Snap=true,Analog,EmbeddedVideo=true;
        public List<string> Order=new List<string>{"month","sky","clock","timer","music"};
        public string Note="",City="",Zone="UTC",Style="Сумерки";
        public bool Hidden,Right,Quiet;
        public int Size=100,Minutes=5,Tone;
        public DateTime End=DateTime.MinValue;
        public int Paused,ExtraSeconds;
        public List<Bookmark> Bookmarks=new List<Bookmark>();
        public List<string> Album=new List<string>();
        public bool FitPhoto,Slides;
        public List<string> FavoriteIds=new List<string>();
        public List<Reminder> Tasks=new List<Reminder>();
        public Dictionary<string,string> DayNotes=new Dictionary<string,string>();
        public void Validate(){
            Tints=(Tints??new Dictionary<string,int>()).Where(p=>Names.ContainsKey(p.Key)&&p.Value>0&&p.Value<TintBrushes.Length).ToDictionary(p=>p.Key,p=>p.Value);
            Positions=(Positions??new Dictionary<string,Placement>()).Where(p=>Names.ContainsKey(p.Key)&&p.Value!=null&&p.Value.Valid).ToDictionary(p=>p.Key,p=>p.Value);
            Order=(Order??new List<string>()).Where(k=>k!=null&&Names.ContainsKey(k)).Distinct().ToList();
            Bookmarks=(Bookmarks??new List<Bookmark>()).Where(i=>i!=null&&i.Valid()).GroupBy(i=>i.App).SelectMany(g=>g.Take(6)).ToList();
            Album=CleanAlbum(Album);
            FavoriteIds=(FavoriteIds??new List<string>()).Where(v=>!String.IsNullOrEmpty(v)&&v.Length<=768).Distinct().Take(12).ToList();
            Tasks=(Tasks??new List<Reminder>()).Where(t=>t!=null&&!String.IsNullOrWhiteSpace(t.Title)).Take(50).ToList();
            DayNotes=(DayNotes??new Dictionary<string,string>()).Where(p=>p.Key.Length==10&&!String.IsNullOrWhiteSpace(p.Value)).ToDictionary(p=>p.Key,p=>p.Value);
            Tone=Math.Max(0,Math.Min(AlertFiles.Length-1,Tone));
            ExtraSeconds=Math.Max(0,Math.Min(59,ExtraSeconds));
            Minutes=Math.Min(99,Math.Max(ExtraSeconds>0?0:1,Minutes));
            Paused=Math.Max(0,Math.Min(99*60+59,Paused));
            Size=Size==85||Size==115?Size:100;
            Note=(Note??"").Trim(); City=(City??"").Trim();
            if(Note.Length>500)Note=Note.Substring(0,500);
            if(City.Length>80)City="";
            if(End!=DateTime.MinValue)End=End.ToUniversalTime();
        }
    }
    readonly string root,config;
    readonly bool test;
    bool disposed,compact;
    Options settings=new Options();
    readonly Dictionary<string,Border> tiles=new Dictionary<string,Border>();
    readonly Dictionary<string,Rect> bounds=new Dictionary<string,Rect>();
    readonly DispatcherTimer pulse=new DispatcherTimer(DispatcherPriority.Background);
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=10};
    static readonly Brush Ink=Brushes.White, Sub=Solid("#CDD0D9E7"), Warm=Solid("#FFFFAC45");
    static readonly Brush Accent=Solid("#FF8ABFFF"),ActionBlue=Solid("#FF086BD9");
    static readonly Brush Rim=Liquid.Paint("#84FFFFFF","#30DAE2FF","#66D7E0FF");
    static readonly Brush Night=Liquid.Paint("#DF343542","#D01B1C2A","#DC292938");
    static readonly Brush Twilight=Liquid.Paint("#E643526D","#D02A334C","#D01C2334");
    static readonly Brush Paper=Liquid.Paint("#ED494233","#D72F2C2B","#D6212124");
    static readonly Brush Sky=Liquid.Paint("#EB4476AA","#E137699A","#DF345484");
    static readonly Brush Plum=Liquid.Paint("#EB564E72","#D5383551","#DD38334E");
    static readonly Brush Fog=Liquid.Paint("#E64B525C","#D8303541","#DF303740");
    public Action LayoutChanged;
    public double X,Y;
    public bool Hidden {get{return settings.Hidden;}}
    public bool HasCards {get{return !compact&&tiles.Count>0;}}
    public bool Dragging {get{return drag!=null;}}
    public bool Intersects(Rect r){if(HasCards)foreach(Rect b in bounds.Values)if(b.IntersectsWith(r))return true;return false;}
    public void Toggle(){settings.Hidden=!settings.Hidden;Rebuild();}
    public WidgetBoard(string root,bool testMode){
        this.root=root;test=testMode;
        config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinDis","widgets.json");
        if(!test)try{
            if(File.Exists(config)&&new FileInfo(config).Length<1048576){
                settings=json.Deserialize<Options>(File.ReadAllText(config))??new Options();settings.Validate();
                if(settings.End<DateTime.UtcNow.AddMinutes(-1))settings.End=DateTime.MinValue;
            }
        }catch{settings=new Options();}
        StartDiscovery();
        mixerPulse.Tick+=delegate{RefreshMixer(false);};
        positionPulse.Tick+=PositionTick;
        pulse.Tick+=delegate{Tick(DateTime.UtcNow);};
        FontOptions();
        Loaded+=delegate{if(!test)SyncSources();};
        Build();
    }
    void FontOptions(){
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
        UseLayoutRounding=true;
    }
    void Save(){
        if(test)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            string temp=config+".tmp";
            File.WriteAllText(temp,json.Serialize(settings));
            if(File.Exists(config))File.Replace(temp,config,null);else File.Move(temp,config);
        }catch(Exception e){MessageBox.Show("Не удалось сохранить виджеты.\n"+e.Message,"WinDis");}
    }
    void Rebuild(){
        Save();Build();
        if(LayoutChanged!=null)LayoutChanged();
        SyncSources();
        if(!test&&HasCards)foreach(Border tile in tiles.Values)Reveal(tile);
    }
    readonly Canvas thisSurface=new Canvas();
    void Build(){
        if(!Children.Contains(thisSurface))Children.Add(thisSurface);
        CancelGesture();positionPulse.Stop();timelines.Clear();thisSurface.Children.Clear();tiles.Clear();bounds.Clear();hosts.Clear();grips.Clear();
        clockText=clockDay=timerText=worldText=worldDay=null;timerAction=null;
        minuteHand=hourHand=null; progress=null;progressBase=null;
        if(!settings.Hidden)foreach(string key in settings.Order){
            var card=new Border{Width=key=="music"||key=="note"?Step+Unit:Unit,Height=Unit,
                BorderBrush=Rim,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(26),
                Background=Material(key),Tag="WinDisTile",SnapsToDevicePixels=true};
            System.Windows.Automation.AutomationProperties.SetName(card,Names[key]);
            tiles[key]=card;thisSurface.Children.Add(card);Wire(card,key);
        }
        if(viewW>0)ArrangeCards(viewW,viewH);
        Tick(DateTime.UtcNow);
    }
    static readonly string[] TintNames={"По оформлению","Графит","Океан","Мята","Индиго","Сирень","Клюква","Янтарь"};
    static readonly Brush[] TintBrushes={null,Fog,Sky,Liquid.Paint("#EA397E70","#DE224842","#E3183331"),
        Liquid.Paint("#E948518B","#DA323765","#E4222442"),Plum,Liquid.Paint("#EA8A475E","#DB542D3A","#E139242F"),
        Liquid.Paint("#E79F693E","#DF543C27","#E4372822")};
    Brush Material(string key){
        if(!Liquid.Enabled)return Solid("#FF23242B");
        int tint;if(settings.Tints.TryGetValue(key,out tint)&&tint>0&&tint<TintBrushes.Length)return TintBrushes[tint];
        if(AppKey(key)&&settings.Style!="Графит"&&settings.Style!="Слива")return AppMaterial(key);
        if(settings.Style=="Графит")return Fog;
        if(settings.Style=="Слива")return Plum;
        if(settings.Style=="Цветные")return key=="sky"?Sky:key=="music"||key=="world"?Plum:Night;
        return key=="sky"?Twilight:key=="note"?Paper:Night;
    }
    public void SuspendLayout(){compact=true;Opacity=0;IsHitTestVisible=false;SyncSources();}
    static Brush Solid(string color){
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));b.Freeze();return b;
    }
    static T At<T>(Canvas c,T element,double x,double y) where T:FrameworkElement{
        SetLeft(element,x);SetTop(element,y);c.Children.Add(element);return element;
    }
    static TextBlock Text(string text,double size,Brush ink,double width,bool centered=false,bool bold=false){
        return new TextBlock{Text=text,Foreground=ink,FontSize=size,FontFamily=new FontFamily("Segoe UI"),
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Width=width,TextTrimming=TextTrimming.CharacterEllipsis,
            TextAlignment=centered?TextAlignment.Center:TextAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
    }
    static readonly Dictionary<double,ControlTemplate> buttonTemplates=new Dictionary<double,ControlTemplate>();
    static ControlTemplate FaceTemplate(double height){
        double radius=Math.Min(height*.5,16);
        ControlTemplate template;
        if(buttonTemplates.TryGetValue(radius,out template))return template;
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty,new CornerRadius(Math.Min(height*.5,16)));
        border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
        presenter.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
        border.AppendChild(presenter);
        template=new ControlTemplate(typeof(Button)){VisualTree=border};
        if(buttonTemplates.Count<32)buttonTemplates[radius]=template;
        return template;
    }
    static Button ActionButton(string title,string hint,Action run,double width=28,double height=28,Brush bg=null,double font=15){
        var label=Text(title,font,Ink,width,true,true);
        var b=new Button{Content=label,Width=width,Height=height,Cursor=Cursors.Hand,
            Background=bg==Blue?ActionBlue:bg??Brushes.Transparent,Template=FaceTemplate(height),ToolTip=hint};
        System.Windows.Automation.AutomationProperties.SetName(b,hint);
        b.Click+=delegate{run();};
        b.MouseEnter+=delegate{label.Opacity=.92;};
        b.MouseLeave+=delegate{label.Opacity=1;};
        Liquid.Hover(b,1+Math.Min(.05,3/width));return b;
    }
    int monthOffset;
    static int Monday(DayOfWeek day){return ((int)day+6)%7;}
    TextBlock clockText,clockDay,worldText,worldDay,timerText;
    System.Windows.Shapes.Path timerAction;
    TimeZoneInfo zone;
    static string ZoneName(TimeZoneInfo z){
        int i=z.DisplayName.IndexOf(") ");
        return (i<0?z.DisplayName:z.DisplayName.Substring(i+2)).Split(',')[0];
    }
    int Seconds(DateTime utc){
        return Running?Math.Max(0,(int)Math.Ceiling((settings.End-utc).TotalSeconds)):
            settings.Paused>0?settings.Paused:settings.Minutes*60+settings.ExtraSeconds;
    }
    bool Running{get{return settings.End!=DateTime.MinValue;}}
    bool finished;
    void ResetTimer(){
        finished=false;settings.End=DateTime.MinValue;settings.Paused=0;Save();Tick(DateTime.UtcNow);
    }
    void Adjust(int by){
        if(Running)return;
        settings.Minutes=Math.Max(settings.ExtraSeconds>0?0:1,Math.Min(99,settings.Minutes+by));ResetTimer();
    }
    void ToggleTimer(){
        var now=DateTime.UtcNow;
        if(Running){settings.Paused=Seconds(now);settings.End=DateTime.MinValue;}
        else{finished=false;settings.End=now.AddSeconds(Seconds(now));settings.Paused=0;}
        Save();Tick(now);
    }
    DateTime lastMinute=DateTime.MinValue;
    void Tick(DateTime utc){
        pulse.Stop();
        if(disposed)return;
        var now=utc.ToLocalTime();
        bool newMinute=now.Ticks/TimeSpan.TicksPerMinute!=lastMinute.Ticks/TimeSpan.TicksPerMinute;
        if(newMinute&&lastMinute!=DateTime.MinValue){
            if(now.Date!=lastMinute.Date){Paint("month");Paint("clock");}
            if(worldText!=null&&TimeZoneInfo.ConvertTimeFromUtc(utc,zone).Date!=
                TimeZoneInfo.ConvertTimeFromUtc(lastMinute.ToUniversalTime(),zone).Date)Paint("world");
        }
        if(newMinute)UpdateClocks(now);
        if(Running&&Seconds(utc)==0){
            settings.End=DateTime.MinValue;finished=true;Save();NotifyTimer();
        }
        UpdateTimer(utc);
        if(!test&&HasCards&&newMinute){
            if(now.Minute%5==0)Paint("disk");
            Paint("battery");
            if(utc>=nextWeather)RefreshWeather(false);
        }
        if((!test||photoTest)&&Slides&&photoDue!=DateTime.MinValue&&utc>=photoDue){
            if(Dragging)photoDue=utc.AddSeconds(3);
            else StepPhoto(1);
        }
        bool pending=(IsLoaded||test)&&PollTasks(utc);
        lastMinute=now;
        if(test)return;
        double due=60020-now.Second*1000-now.Millisecond;
        if(Slides&&photoDue>utc)due=Math.Min(due,(photoDue-utc).TotalMilliseconds+15);
        if(pending)foreach(var alarm in settings.Tasks){
            if(alarm.Pending()&&alarm.DueTicks>utc.Ticks)due=Math.Min(due,(alarm.DueTicks-utc.Ticks)/10000d+25);
        }
        if(Running)due=Math.Min(due,HasCards&&timerText!=null?Math.Max(50,(settings.End-utc).TotalMilliseconds%1000+15):(settings.End-utc).TotalMilliseconds+15);
        else if(!pending&&!Slides&&(!HasCards||!tiles.Keys.Any(k=>k=="clock"||k=="month"||k=="world"||k=="sky"||k=="disk"||k=="battery"||k=="system")))return;
        pulse.Interval=TimeSpan.FromMilliseconds(Math.Max(30,due));pulse.Start();
    }
    static readonly string[] AlertFiles={"reminder.wav","connect.wav","message.wav","touch.wav"};
    string AlertSound(){return AlertFiles[settings.Tone];}
    void NotifyTimer(){
        if(test)return;
        if(!settings.Quiet)Play(AlertSound());
        var area=SystemParameters.WorkArea;
        var toast=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,ShowInTaskbar=false,ShowActivated=false,
            Background=Brushes.Transparent,Topmost=true,ResizeMode=ResizeMode.NoResize,Width=306,Height=74,
            Left=area.Right-324,Top=area.Top+14};
        var panel=new Canvas();
        At(panel,Text("Таймер",13,Warm,212,false,true),20,12);
        At(panel,Text("Время вышло",18,Ink,230,false,true),20,31);
        At(panel,ActionButton("×","Закрыть",toast.Close,30,30,Fog),254,21);
        var surface=new Border{Child=panel,CornerRadius=new CornerRadius(21),BorderBrush=Rim,BorderThickness=new Thickness(1),Background=Liquid.Panel};
        toast.Content=surface;toast.Show();Liquid.Pop(surface);
        var delay=new DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};
        delay.Tick+=delegate{toast.Close();};toast.Closed+=delegate{delay.Stop();};delay.Start();
    }
    void Play(string file){
        if(test||settings.Quiet)return;
        try{new System.Media.SoundPlayer(Path.Combine(root,"assets","sounds",file)).Play();}catch{}
    }
    static string SystemDrive {get{return Path.GetPathRoot(Environment.SystemDirectory);}}
    void OpenDrive(){
        try{System.Diagnostics.Process.Start(Path.Combine(root,"Finder","WinDisFinder.exe"),SystemDrive);}catch{}
    }
    static void OpenLink(string link){
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link){UseShellExecute=true});}catch{}
    }
    public void Dispose(){
        disposed=true;CancelGesture();StopDiscovery();ClearPhoto();mixerPulse.Stop();pulse.Stop();positionPulse.Stop();timelines.Clear();DetachMedia();CancelWeather();
        if(taskToast!=null)taskToast.Close();if(gallery!=null)gallery.Close();if(editor!=null)editor.Close();StopStats();
    }
}
