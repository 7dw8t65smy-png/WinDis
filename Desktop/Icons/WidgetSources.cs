using System;
using System.IO;
using System.Linq;
using Windows.Storage.Streams;
using System.Globalization;
using System.Threading;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

internal sealed partial class WidgetBoard {
    bool probing;
    DateTime nextWeather;
    CancellationTokenSource request;
    string skyMessage="",place="",temperature="",description="",wind="";
    Reading currentConditions;
    string requestCity="";
    public sealed class Places { public CityInfo[] results {get;set;} }
    public sealed class CityInfo {
        public string name {get;set;}
        public double latitude {get;set;}
        public double longitude {get;set;}
    }
    public sealed class Response {public Reading current {get;set;}public Forecast daily {get;set;}}
    public sealed class Forecast {
        public string[] time {get;set;}
        public double[] temperature_2m_max {get;set;}
        public double[] temperature_2m_min {get;set;}
        public int[] weather_code {get;set;}
    }
    Forecast forecast;
    public sealed class Reading {
        public double temperature_2m {get;set;}
        public int weather_code {get;set;}
        public double wind_speed_10m {get;set;}
        public int is_day {get;set;}
    }
    static string Condition(int code){
        return code==0?"Ясно":code<=2?"Малооблачно":code==3?"Пасмурно":
            code<50?"Туман":code<60?"Морось":code<70?"Дождь":code<80?"Снег":
            code<85?"Ливни":code<90?"Снегопад":"Гроза";
    }
    // A small original vector set avoids missing weather glyphs on older Windows builds.
    static void WeatherIcon(Canvas c,int code,bool daytime,double x,double y,double size){
        var icon=new DrawingGroup();
        using(var dc=icon.Open()){
            var fade=Solid("#FFE4F0FF");
            bool moon=!daytime&&code<3;
            if(code<=2){
                double px=code==0?16:21,py=code==0?16:11,r=code==0?8:6;
                if(moon){
                    dc.DrawGeometry(fade,null,Geometry.Parse("M 21,3 C 10,2 4,9 5,18 C 6,30 23,32 28,21 C 17,26 10,9 21,3 Z"));
                }else{
                    dc.DrawEllipse(Gold,null,new Point(px,py),r,r);
                    for(int i=0;i<8;i++){
                        Vector v=new Vector(Math.Cos(i*Math.PI/4),Math.Sin(i*Math.PI/4));
                        dc.DrawLine(new Pen(Gold,1.8){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},new Point(px,py)+v*(r+2.6),new Point(px,py)+v*(r+5.4));
                    }
                }
            }
            if(code!=0){
                dc.DrawGeometry(fade,null,Geometry.Parse("M 8,23 C 0,23 0,13 7,12 C 10,3 22,4 24,13 C 32,12 33,23 25,23 Z"));
                if(code>=95)dc.DrawGeometry(Gold,null,Geometry.Parse("M 17,17 L 11,26 L 16,26 L 14,32 L 22,22 L 17,22 L 21,17 Z"));
                else if(code>=70&&code<80||code>=85)for(int i=0;i<3;i++)dc.DrawEllipse(fade,null,new Point(9+i*7,27+i%2*2),1.65,1.65);
                else if(code>=50)for(int i=0;i<3;i++)dc.DrawLine(new Pen(Blue,2.1),new Point(10+i*7,25),new Point(8+i*7,30));
                else if(code>=40)dc.DrawLine(new Pen(fade,1.8),new Point(8,27),new Point(25,27));
            }
        }
        icon.Freeze();
        At(c,new Image{Width=size,Height=size,Source=new DrawingImage(icon),Stretch=Stretch.Uniform},x,y);
    }
    void CancelWeather(){
        if(request!=null){request.Cancel();request=null;}
    }
    void ApplyReading(string name,Reading read){
        place=name;temperature=Math.Round(read.temperature_2m)+"°";description=Condition(read.weather_code);
        wind="Ветер "+Math.Round(read.wind_speed_10m)+" км/ч";
        currentConditions=read;
        skyMessage="";
    }
    async void RefreshWeather(bool manual){
        if((!probing&&(test||!IsLoaded))||disposed||!HasCards||!tiles.ContainsKey("sky")||settings.City=="")return;
        if(!manual&&DateTime.UtcNow<nextWeather||request!=null)return;
        string city=settings.City;
        var active=request=new CancellationTokenSource();
        nextWeather=DateTime.UtcNow.AddMinutes(30);
        if(temperature==""){skyMessage="Загрузка…";Paint("sky");}
        try{
            // The inbox .NET Framework compiler otherwise defaults to legacy TLS on some machines.
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            using(var http=new HttpClient{Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=64000}){
                http.DefaultRequestHeaders.UserAgent.ParseAdd("WinDis/5.1");
                Uri lookup=new Uri("https://geocoding-api.open-meteo.com/v1/search?count=1&language=ru&name="+Uri.EscapeDataString(city));
                CityInfo found;
                using(var reply=await http.GetAsync(lookup,active.Token)){
                    reply.EnsureSuccessStatusCode();
                    var result=json.Deserialize<Places>(await reply.Content.ReadAsStringAsync());
                    if(request!=active)return;
                    if(result==null||result.results==null||result.results.Length<1){
                        skyMessage="Город не найден";wind="Изменить город";Paint("sky");return;
                    }
                    found=result.results[0];
                }
                string url=String.Format(CultureInfo.InvariantCulture,
                    "https://api.open-meteo.com/v1/forecast?latitude={0:F3}&longitude={1:F3}&current=temperature_2m,weather_code,wind_speed_10m,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=5&timezone=auto",found.latitude,found.longitude);
                using(var reply=await http.GetAsync(url,active.Token)){
                    reply.EnsureSuccessStatusCode();
                    var value=json.Deserialize<Response>(await reply.Content.ReadAsStringAsync());
                    if(request!=active)return;
                    if(value==null||value.current==null)throw new InvalidDataException();
                    forecast=value.daily;ApplyReading(found.name,value.current);
                }
            }
        }catch(Exception problem){
            if(probing)File.WriteAllText(Path.Combine(root,"QA","v52","weather-error.txt"),problem.ToString());
            if(request!=active)return;
            skyMessage=temperature==""?"Нет данных":"Нет обновления";
            wind=temperature==""?"Повтор через 15 мин":"Старый прогноз";
            nextWeather=DateTime.UtcNow.AddMinutes(15);
        }finally{
            if(request==active)request=null;
            active.Dispose();
        }
        if(!disposed)Paint("sky");
    }
    void SyncSources(){
        if(test||disposed||!IsLoaded)return;
        if(settings.City!=requestCity){
            CancelWeather();requestCity=settings.City;
            nextWeather=DateTime.MinValue;
            forecast=null;currentConditions=null;place=temperature=description=wind=skyMessage="";
            Paint("sky");
        }
        if(!HasCards||!tiles.ContainsKey("sky")){if(request!=null)nextWeather=DateTime.MinValue;CancelWeather();}else RefreshWeather(false);
        if(NeedsMedia){AttachMedia();SyncChannels();}else DetachMedia();
        SyncDiscovery();SyncPhoto();SyncMixer();SyncStats();Tick(DateTime.UtcNow);
    }
    bool NeedsMedia{get{return HasCards&&(tiles.ContainsKey("music")||tiles.ContainsKey("youtube")||tiles.ContainsKey("spotify"));}}
    Manager manager;
    Session session;
    bool connecting,playing,pinnedPlayer;
    int mediaRevision;
    string track="",artist="",playerError="";
    BitmapSource cover;
    static System.Threading.Tasks.Task<T> Observe<T>(Windows.Foundation.IAsyncOperation<T> operation){
        return SessionMedia.Observe<T>(operation);
    }
    async void AttachMedia(){
        if(manager!=null){if(!tiles.ContainsKey("music")&&session!=null)DisconnectSession();else if(tiles.ContainsKey("music")&&session==null)ReadSession();return;}
        if(connecting)return;
        connecting=true;
        try{
            var result=await Observe<Manager>(Manager.RequestAsync());
            if(disposed||!NeedsMedia)return;
            manager=result;
            manager.CurrentSessionChanged+=CurrentChanged;
            manager.SessionsChanged+=SessionsChanged;
            ReadSession();SyncChannels();
        }catch{playerError="Медиа недоступны";Paint("music");}
        finally{connecting=false;}
    }
    void DisconnectSession(){
        mediaRevision++;
        if(session!=null)try{
            session.MediaPropertiesChanged-=TrackChanged;
            session.PlaybackInfoChanged-=PlaybackChanged;
            session.TimelinePropertiesChanged-=TimelineChanged;
        }catch{}
        pinnedPlayer=false;session=null;track=artist=playerError="";playing=false;artwork=null;RemovePosition("music");
    }
    void DetachMedia(){
        if(manager!=null)try{manager.CurrentSessionChanged-=CurrentChanged;manager.SessionsChanged-=SessionsChanged;}catch{}
        ClearBrowserSessions();ClearChannels();
        manager=null;DisconnectSession();
    }
    void CurrentChanged(Manager sender,CurrentSessionChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!disposed&&manager==sender){ReadSession();SyncChannels();}}));
    }
    void TrackChanged(Session sender,MediaPropertiesChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!disposed&&session==sender)ReadTrack();}));
    }
    void PlaybackChanged(Session sender,PlaybackInfoChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!disposed&&session==sender)ReadState();}));
    }
    void ReadSession(){
        if(pinnedPlayer&&tiles.ContainsKey("music")&&StillPresent(session,ActiveSessions()))return;
        SelectPlayer(null);
    }
    void SelectPlayer(Session preferred){
        DisconnectSession();
        if(!tiles.ContainsKey("music"))return;
        try{
            session=preferred??manager.GetCurrentSession();pinnedPlayer=preferred!=null;
            if(session!=null){
                session.MediaPropertiesChanged+=TrackChanged;
                session.PlaybackInfoChanged+=PlaybackChanged;
                session.TimelinePropertiesChanged+=TimelineChanged;
                ReadTrack();
            }
        }catch{DisconnectSession();}
        ReadState();
    }
    void ReadState(){
        bool was=playing;
        try{
            playing=session!=null&&session.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        }catch{playing=false;}
        if(!was&&playing&&InMusicActivity){MusicView(false);return;}
        if(was!=playing||session==null||track==""||!timelines.ContainsKey("music"))Paint("music");else UpdatePosition();
    }
    async void ReadTrack(){
        int revision=++mediaRevision;
        try{
            var item=await Observe<GlobalSystemMediaTransportControlsSessionMediaProperties>(session.TryGetMediaPropertiesAsync());
            if(disposed||revision!=mediaRevision)return;
            track=item.Title??"";artist=item.Artist??"";playerError="";artwork=null;
            Paint("music");
            var image=await SessionMedia.LoadArtwork(item,()=>disposed||revision!=mediaRevision);
            if(disposed||revision!=mediaRevision||image==null)return;
            artwork=image;
        }catch{if(disposed||revision!=mediaRevision)return;track=artist="";artwork=null;}
        Paint("music");
    }
    async void Transport(int direction){
        if(test)return;
        if(session==null){ChoosePlayer();return;}
        var current=session;bool ok=await SessionMedia.Send(current,direction);
        if(disposed||session!=current)return;
        playerError=ok?"":"Недоступно в плеере";Paint("music");
    }

    BitmapSource artwork;
    void TimelineChanged(Session sender,TimelinePropertiesChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!disposed&&session==sender)UpdatePosition();}));
    }
    void UpdatePosition(){SyncPosition("music");}
    void ChoosePlayer(){
        if(test)return;
        var dialog=new Microsoft.Win32.OpenFileDialog{Title="Открыть в медиаплеере",Filter="Аудио и видео|*.mp3;*.m4a;*.wav;*.flac;*.ogg;*.mp4;*.mkv;*.webm",CheckFileExists=true};
        if(dialog.ShowDialog()==true){
            var ext=Path.GetExtension(dialog.FileName).ToLowerInvariant();
            if(new[]{".mp3",".m4a",".wav",".flac",".ogg",".mp4",".mkv",".webm"}.Contains(ext))OpenLink(dialog.FileName);
        }
    }
    void Player(Canvas c,double w,double h){
        if(InMusicActivity){ActivityCard(c,w,h,true);return;}
        if(cover==null)try{
            var source=new BitmapImage();source.BeginInit();source.DecodePixelWidth=160;
            source.CacheOption=BitmapCacheOption.OnLoad;
            source.UriSource=new Uri(Path.Combine(root,"assets","icons-v3","music.png"));source.EndInit();source.Freeze();cover=source;
        }catch{}
        double size=Math.Min(w*.305,Math.Min(167,h-62));
        double gap=14,center=(w+size+gap)/2,cy=(h-25)*.5;
        var art=new ImageBrush(artwork??cover){Stretch=Stretch.UniformToFill};
        At(c,new Border{Background=art,Width=size,Height=size,CornerRadius=new CornerRadius(14)},gap,cy-size/2+2);
        double textWidth=w-size-34,tx=center-textWidth/2;
        At(c,Text(playerError!=""?playerError:track!=""?track:session!=null?"Воспроизведение":"Сейчас играет",
            15,Ink,textWidth,true,true),tx,cy-48);
        string key=PlayerSite();
        string from=session==null?"":key!=""?Names[key]:PlayerLabel(SourceId(session));
        if(key!="")AppBadge(c,key,gap+6,cy-size/2+8,22);
        if(session!=null)IconControl(c,"\uE8A7","Показать работающие приложения",()=>MusicView(true),gap+4,cy+size/2-24,24,Solid("#BA202127"),12);
        if(from.Length>26)from="";
        string sub=String.IsNullOrEmpty(artist)?(session==null?"Открыть аудио или видео":from):
            (from!=""?from+"  ·  ":"")+artist;
        At(c,Text(sub,12,Sub,textWidth,true),tx,cy-24);
        GlobalSystemMediaTransportControlsSessionPlaybackControls caps=null;
        if(session!=null)try{caps=session.GetPlaybackInfo().Controls;}catch{}
        if(session==null){
            At(c,ActionButton("В работе","Показать работающие приложения",()=>MusicView(true),Math.Min(111,textWidth-55),32,GrayGlass,13),tx+7,cy+9);
            PlayerButton(c,0,false,"Выбрать файл",ChoosePlayer,tx+textWidth-42,cy+8,34,GrayGlass,15);
        }else for(int i=-1;i<=1;i++){
            int action=i;
            var button=PlayerButton(c,i,playing,
                i<0?"Предыдущая":i>0?"Следующая":"Воспроизведение или пауза",
                ()=>Transport(action),center+i*49-21,cy+4,42,null,i==0?22:21);
            if(caps!=null)try{
                button.IsEnabled=i<0?caps.IsPreviousEnabled:i>0?caps.IsNextEnabled:caps.IsPlayPauseToggleEnabled||(playing?caps.IsPauseEnabled:caps.IsPlayEnabled);
                if(!button.IsEnabled)button.Opacity=.32;
            }catch{}
        }
        IconControl(c,"\uE8B7",pinnedPlayer?"Сменить выбранный плеер":"Выбрать плеер",()=>PickChannel("music"),
            gap+size-26,cy+size/2-24,24,Solid("#BA202127"),12,pinnedPlayer?Accent:Ink);
        AddPosition(c,"music",session,16,h-37,w-32,Ink,true);
    }
    void Weather(Canvas c,double w,double h){
        bool empty=String.IsNullOrEmpty(settings.City),wide=w>=279;
        double width=wide?w*.49:w;
        At(c,Text(empty?"Погода":place==""?settings.City:place,14,Ink,width-25,false,true),14,11);
        WeatherIcon(c,currentConditions==null?0:currentConditions.weather_code,currentConditions==null||currentConditions.is_day==1,width-51,39,32);
        Figure(c,temperature==""?"—°":temperature,13,28,width-58,36,Ink);
        At(c,Text(empty?"Выбрать город":skyMessage!=""?skyMessage:description,13,Ink,width-22,false,true),14,80);
        At(c,Text(empty?"Нажмите здесь":wind,11,Sub,width-23),14,101);
        var link=At(c,ActionButton("Open-Meteo ↗","Источник прогноза",()=>{if(!test)OpenLink("https://open-meteo.com/");},96,21,null,10),7,h-28);
        ((TextBlock)link.Content).Foreground=Sub;
        if(!wide&&h<206)return;
        double sx=wide?width:13,sy=wide?14:126,dx=w-sx-13;
        if(forecast==null||forecast.time==null||forecast.temperature_2m_max==null||forecast.temperature_2m_min==null||forecast.weather_code==null){
            var info=At(c,Text(empty?"Укажите город для прогноза на пять дней.":skyMessage,13,Sub,dx),sx,sy+6);
            info.TextWrapping=TextWrapping.Wrap;return;
        }
        int count=new[]{forecast.time.Length,forecast.temperature_2m_min.Length,forecast.temperature_2m_max.Length,forecast.weather_code.Length,
            (int)((h-sy-(wide?8:28))/23)}.Min();
        for(int i=0;i<count;i++){
            double y=sy+i*24;
            DateTime stamp;
            if(!DateTime.TryParseExact(forecast.time[i],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp))continue;
            At(c,Text(i==0?"Сег.":stamp.ToString("ddd",Russian),12,Ink,35,false,true),sx,y);
            WeatherIcon(c,forecast.weather_code[i],true,sx+dx*.27,y+1,16);
            At(c,Text(Math.Round(forecast.temperature_2m_min[i])+"°",12,Sub,34,true),sx+dx*.48,y);
            At(c,Text(Math.Round(forecast.temperature_2m_max[i])+"°",12,Ink,32,true,true),sx+dx-31,y);
        }
    }
}
