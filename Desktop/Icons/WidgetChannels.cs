using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Media.Control;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

internal sealed partial class WidgetBoard {
    // An app widget never follows the global foreground player. Bind either to an app ID
    // or to the exact session explicitly chosen for the lifetime of a browser tab.
    sealed class Channel : IDisposable {
        public readonly string Key;
        public Session Source;
        public System.Windows.Media.Imaging.BitmapSource Cover;
        public bool Manual,Playing,CanPause,CanPrev,CanNext,CanShuffle,CanRepeat,CanSpeed,Shuffled;
        public Windows.Media.MediaPlaybackAutoRepeatMode Repeat;
        public double Speed=1;
        public bool More{get{return CanShuffle||CanRepeat||CanSpeed;}}
        public string Title="",Artist="",Problem="";
        readonly WidgetBoard owner;
        int revision;
        public Channel(WidgetBoard board,string key){owner=board;Key=key;}
        public void Bind(Session source,bool manual){
            if(Source==source){Manual=manual;return;}
            revision++;
            if(Source!=null)try{
                Source.MediaPropertiesChanged-=Changed;
                Source.PlaybackInfoChanged-=Playback;Source.TimelinePropertiesChanged-=TimelineChanged;
            }catch{}
            Cover=null;owner.RemovePosition(Key);
            Source=source;Manual=manual;Playing=CanPause=CanPrev=CanNext=false;
            Title=Artist=Problem="";
            if(Source!=null){
                try{
                    Source.MediaPropertiesChanged+=Changed;
                    Source.PlaybackInfoChanged+=Playback;Source.TimelinePropertiesChanged+=TimelineChanged;
                    ReadInfo();ReadTitle();
                }catch{Problem="Сеанс недоступен";}
            }
            if(!owner.disposed)owner.Paint(Key);
        }
        void Changed(Session s,MediaPropertiesChangedEventArgs args){
            owner.Dispatcher.BeginInvoke(new Action(()=>{if(Source==s&&!owner.disposed)ReadTitle();}));
        }
        void TimelineChanged(Session s,TimelinePropertiesChangedEventArgs args){
            owner.Dispatcher.BeginInvoke(new Action(()=>{if(Source==s&&!owner.disposed)owner.SyncPosition(Key);}));
        }
        void Playback(Session s,PlaybackInfoChangedEventArgs args){
            owner.Dispatcher.BeginInvoke(new Action(()=>{if(Source==s&&!owner.disposed){ReadInfo();if(!StillPresent(s,owner.ActiveSessions()))Bind(null,false);else owner.Paint(Key);}}));
        }
        void ReadInfo(){
            try{
                var info=Source.GetPlaybackInfo();var controls=info.Controls;
                Playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                CanPause=controls.IsPlayPauseToggleEnabled||(Playing?controls.IsPauseEnabled:controls.IsPlayEnabled);
                CanPrev=controls.IsPreviousEnabled;CanNext=controls.IsNextEnabled;
                CanShuffle=controls.IsShuffleEnabled;CanRepeat=controls.IsRepeatEnabled;CanSpeed=controls.IsPlaybackRateEnabled;
                Shuffled=info.IsShuffleActive??false;Speed=info.PlaybackRate??1;Repeat=info.AutoRepeatMode??Windows.Media.MediaPlaybackAutoRepeatMode.None;
                Problem="";
            }catch{Playing=CanPause=CanPrev=CanNext=false;}
        }
        async void ReadTitle(){
            int ticket=++revision;
            try{
                var item=await Observe<GlobalSystemMediaTransportControlsSessionMediaProperties>(Source.TryGetMediaPropertiesAsync());
                if(ticket!=revision||owner.disposed)return;
                Title=item.Title??"";Artist=item.Artist??"";Cover=null;
                owner.Paint(Key);
                var art=await SessionMedia.LoadArtwork(item,()=>ticket!=revision||owner.disposed);
                if(ticket!=revision||owner.disposed||art==null)return;
                Cover=art;
            }catch{if(ticket!=revision||owner.disposed)return;Title=Artist="";Cover=null;}
            owner.Paint(Key);
        }
        public async void Command(int direction){
            var s=Source;if(s==null||owner.test)return;
            bool ok=await SessionMedia.Send(s,direction);
            if(owner.disposed||s!=Source)return;
            ReadInfo();if(!ok)Problem="Команда недоступна";owner.Paint(Key);
        }
        public async void Change(string setting){
            var s=Source;if(s==null||owner.test)return;
            bool ok=false;
            try{
                if(setting=="shuffle"&&CanShuffle)ok=await Observe<bool>(s.TryChangeShuffleActiveAsync(!Shuffled));
                if(setting=="speed"&&CanSpeed){
                    double next=Speed<.99?1:Speed<1.24?1.25:Speed<1.49?1.5:Speed<1.99?2:.75;
                    ok=await Observe<bool>(s.TryChangePlaybackRateAsync(next));
                }
                if(setting=="repeat"&&CanRepeat){
                    var next=Repeat==Windows.Media.MediaPlaybackAutoRepeatMode.None?Windows.Media.MediaPlaybackAutoRepeatMode.List:
                        Repeat==Windows.Media.MediaPlaybackAutoRepeatMode.List?Windows.Media.MediaPlaybackAutoRepeatMode.Track:
                        Windows.Media.MediaPlaybackAutoRepeatMode.None;
                    ok=await Observe<bool>(s.TryChangeAutoRepeatModeAsync(next));
                }
            }catch{}
            if(owner.disposed||Source!=s)return;
            ReadInfo();if(!ok)Problem="Плеер отклонил команду";owner.Paint(Key);
        }
        public void Dispose(){
            revision++;
            if(Source!=null)try{Source.MediaPropertiesChanged-=Changed;Source.PlaybackInfoChanged-=Playback;Source.TimelinePropertiesChanged-=TimelineChanged;}catch{}
            owner.RemovePosition(Key);Source=null;Cover=null;
        }
    }
    readonly Dictionary<string,Channel> channels=new Dictionary<string,Channel>();
    static bool MatchesPlayer(string key,string id){
        if(String.IsNullOrEmpty(id))return false;
        id=id.ToLowerInvariant();
        if(key=="spotify")return id=="spotify"||id.StartsWith("spotifyab.spotifymusic_")||
            id.EndsWith(@"\spotify.exe")||id=="spotify.exe"||id.StartsWith("spotify.");
        if(key=="youtube")return id=="youtube"||id.StartsWith("youtube.")||id.StartsWith("google.youtube")||id.EndsWith(@"\youtube.exe");
        return false;
    }
    Session[] ActiveSessions(){
        try{return manager==null?new Session[0]:manager.GetSessions().ToArray();}catch{return new Session[0];}
    }
    static string SourceId(Session s){if(s==null)return "";try{return s.SourceAppUserModelId??"";}catch{return "";}}
    // GetSessions can return a fresh COM wrapper even for the same running source.
    // Keep using the exact object the user selected. Never switch to a different
    // browser tab just because its application ID happens to be the same.
    static bool StillPresent(Session bound,Session[] active){
        if(bound==null)return false;
        try{
            string id=SourceId(bound);
            return active.Any(s=>Object.ReferenceEquals(s,bound)||(id.Length>0&&SourceId(s)==id))
                &&bound.GetPlaybackInfo().PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed;
        }catch{return false;}
    }
    void SyncChannels(){
        if(disposed||manager==null)return;
        if(pinnedPlayer&&!StillPresent(session,ActiveSessions()))ReadSession();
        var sessions=ActiveSessions();
        if(!tiles.ContainsKey("spotify")&&!tiles.ContainsKey("youtube")){
            ClearChannels();SyncBrowserSessions(sessions);return;
        }
        foreach(string key in new[]{"spotify","youtube"}){
            Channel channel;channels.TryGetValue(key,out channel);
            if(!tiles.ContainsKey(key)){
                if(channel!=null){channel.Dispose();channels.Remove(key);}continue;
            }
            if(channel==null)channel=channels[key]=new Channel(this,key);
            if((channel.Manual||MatchesPlayer(key,SourceId(channel.Source)))&&StillPresent(channel.Source,sessions))continue;
            var native=sessions.FirstOrDefault(s=>MatchesPlayer(key,SourceId(s)));
            if(native!=null||channel.Manual||!StillPresent(channel.Source,sessions))channel.Bind(native,false);
        }
        SyncBrowserSessions(sessions);
    }
    void ClearChannels(){foreach(var channel in channels.Values)channel.Dispose();channels.Clear();}
    void SessionsChanged(Manager sender,SessionsChangedEventArgs args){
        Dispatcher.BeginInvoke(new Action(()=>{if(!disposed&&sender==manager)SyncChannels();}));
    }
    async void PickChannel(string key){
        if(editor!=null){editor.Activate();return;}
        if(!test&&manager==null)AttachMedia();
        Canvas c;var win=Popup(key,Names[key]+" · Плеер",367,out c);
        var text=At(c,Text("Выберите источник звука по названию. Привязка действует до закрытия медиасессии.",13,Sub,350),20,56);
        text.TextWrapping=TextWrapping.Wrap;
        var list=new StackPanel{Width=332};
        At(c,new ScrollViewer{Content=list,Width=353,Height=181,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},20,111);
        var reset=At(c,ActionButton("Автовыбор приложения","Автовыбор",()=>{
            if(key=="music"){
                pinnedPlayer=false;ReadSession();win.Close();return;
            }
            Channel channel;if(channels.TryGetValue(key,out channel))channel.Bind(null,false);
            SyncChannels();win.Close();Paint(key);
        },205,32,Fog,13),20,311);
        At(c,ActionButton(key=="music"?"Выбрать файл":"Открыть","Открыть "+Names[key],()=>{win.Close();if(key=="music")ChoosePlayer();else OpenService(key);},127,32,Solid("#FF197EED"),13),244,311);
        ShowEditor(win,reset);
        for(int i=0;i<20&&connecting&&editor==win;i++)await System.Threading.Tasks.Task.Delay(60);
        if(editor!=win)return;
        var sessions=ActiveSessions();
        if(sessions.Length==0){
            var hint=Text("Плееров пока нет. Включите музыку или видео и снова откройте список.",14,Ink,312);
            hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(9,24,9,0);list.Children.Add(hint);return;
        }
        foreach(var s in sessions.Take(20)){
            string app=SourceId(s);if(app.Contains("\\"))app=app.Split('\\').Last();
            var label=ActionButton(app,"Выбрать "+app,()=>{
                Channel channel;
                if(key=="music"&&StillPresent(s,ActiveSessions())){SelectPlayer(s);win.Close();return;}
                if(!channels.TryGetValue(key,out channel)||!StillPresent(s,ActiveSessions())){text.Text="Сеанс завершён. Откройте список ещё раз.";return;}
                channel.Bind(s,true);win.Close();Paint(key);
            },322,40,GrayGlass,13);
            label.Margin=new Thickness(0,0,0,5);list.Children.Add(label);
            DescribeSession(win,s,label,app);
        }
    }
    async void DescribeSession(Window win,Session source,Button button,string id){
        try{
            var info=await Observe<GlobalSystemMediaTransportControlsSessionMediaProperties>(source.TryGetMediaPropertiesAsync());
            if(editor!=win||disposed)return;
            var t=(TextBlock)button.Content;
            t.Text=(String.IsNullOrWhiteSpace(info.Title)?"Без названия":info.Title)+"  ·  "+id;
            button.ToolTip=t.Text;t.Width=295;
        }catch{}
    }
}
