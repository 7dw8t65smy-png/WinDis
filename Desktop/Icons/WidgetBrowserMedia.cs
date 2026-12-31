using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Threading.Tasks;
using Windows.Media.Control;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Win=ApplicationWindows;

internal sealed partial class WidgetBoard {
    // Prefer a caption match. An official iframe can also identify the session
    // when an unrelated page title hides the site. No page content or tab list.
    static bool EmbedOrigin(string address){
        Uri u;
        if(!Uri.TryCreate(address,UriKind.Absolute,out u)||u.Scheme!=Uri.UriSchemeHttps||!u.IsDefaultPort||u.UserInfo!="")return false;
        string host=u.Host.ToLowerInvariant();
        if(host!="www.youtube-nocookie.com"&&host!="youtube-nocookie.com"&&host!="www.youtube.com"&&host!="youtube.com")return false;
        var path=u.AbsolutePath;
        return path.StartsWith("/embed/",StringComparison.Ordinal)&&path.Length>7;
    }
    static bool EmbeddedPlayer(Win.Entry window,string title){
        if(!Win.Valid(window)||Win.GetForegroundWindow()!=window.Handle)return false;
        try{
            var browser=AutomationElement.FromHandle(window.Handle);
            var match=browser.FindAll(TreeScope.Descendants,new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document),
                new PropertyCondition(AutomationElement.AutomationIdProperty,"RootWebArea"),
                new PropertyCondition(AutomationElement.NameProperty,title+" - YouTube"),
                new PropertyCondition(AutomationElement.IsOffscreenProperty,false)));
            object pattern;
            return match.Count==1&&match[0].TryGetCurrentPattern(ValuePattern.Pattern,out pattern)&&
                EmbedOrigin(((ValuePattern)pattern).Current.Value)&&Win.Valid(window);
        }catch{return false;}
    }
    sealed class BrowserMedia:IDisposable {
        internal readonly Session Source;
        internal readonly string Family;
        internal string Title="",Artist="",Site="";
        readonly WidgetBoard owner;
        bool stopped;
        int revision,embedVersion;
        bool attempted,embedded;
        internal void ResetEmbed(){
            ++embedVersion;
            if(embedded)Site="";
            embedded=attempted=false;
        }
        internal async void TryEmbed(){
            if(stopped||attempted||Site!=""||owner.test||owner.disposed||!owner.settings.EmbeddedVideo||
               !owner.AppInUse("youtube")||owner.Dragging||Title.Length<1||Title.Length>360||
               (Family!="chrome"&&Family!="msedge"&&Family!="brave"))return;
            var foreground=Win.GetForegroundWindow();
            var page=owner.openApps.FirstOrDefault(e=>e.Handle==foreground&&e.Browser==Family&&e.Site=="");
            if(page==null||owner.browserPlayers.Count(p=>p.Family==Family&&p.Title==Title)!=1)return;
            Channel channel;
            if(!owner.channels.TryGetValue("youtube",out channel)||channel.Manual||channel.Source!=null)return;
            // Each distinct title gets at most one lookup, limited to the browser
            // that is in front. Never walk hidden tabs or retry on a timer.
            string target=Title;int ticket=embedVersion;attempted=true;
            try{
                if(!await Task.Run(()=>EmbeddedPlayer(page,target)))return;
                if(stopped||owner.disposed||ticket!=embedVersion||Site!=""||!owner.settings.EmbeddedVideo||
                   !owner.AppInUse("youtube")||!owner.browserPlayers.Contains(this))return;
                embedded=true;Site="youtube";owner.MatchBrowsers();
            }catch{}
        }
        internal BrowserMedia(WidgetBoard b,Session source,string family){
            Source=source;owner=b;Family=family;
        }
        internal void Start(){
            try{Source.MediaPropertiesChanged+=Changed;Refresh();}catch{}
        }
        void Changed(Session s,MediaPropertiesChangedEventArgs e){
            owner.Dispatcher.BeginInvoke(new Action(()=>{if(!stopped)Refresh();}));
        }
        async void Refresh(){
            int ticket=++revision;
            try{
                var meta=await Observe<GlobalSystemMediaTransportControlsSessionMediaProperties>(Source.TryGetMediaPropertiesAsync());
                if(stopped||ticket!=revision||owner.disposed)return;
                string t=meta.Title??"",a=meta.Artist??"";
                if(t!=Title||a!=Artist){ResetEmbed();Site="";}
                Title=t;Artist=a;
            }catch{if(stopped||ticket!=revision||owner.disposed)return;ResetEmbed();Title=Artist=Site="";}
            owner.MatchBrowsers();owner.ScheduleWindows();
        }
        internal void Resolve(List<Win.Entry> windows){
            string found=FindSite(Family,Title,Artist,windows);
            if(found!=""){embedded=false;Site=found=="ambiguous"?"":found;attempted=true;}
        }
        public void Dispose(){
            stopped=true;++revision;
            try{Source.MediaPropertiesChanged-=Changed;}catch{}
        }
    }
    readonly List<BrowserMedia> browserPlayers=new List<BrowserMedia>();
    bool watchBrowser{get{return browserPlayers.Count!=0;}}
    static string FindSite(string family,string title,string by,IEnumerable<Win.Entry> windows){
        string match="";
        if(family==""||String.IsNullOrWhiteSpace(title))return match;
        foreach(var window in windows){
            if(family!=window.Browser||!Win.MatchMedia(window,title,by))continue;
            if(match!=""&&match!=window.Site)return "ambiguous";
            match=window.Site;
        }
        return match;
    }
    void ClearBrowserSessions(){
        foreach(var item in browserPlayers)item.Dispose();
        browserPlayers.Clear();
        if(!WatchSites)foreach(var app in openApps)app.Media=app.Site="";
    }
    void SyncBrowserSessions(Session[] available){
        if(test||disposed)return;
        // GetSessions can return a new managed wrapper each time. Reuse an existing
        // subscription only for a unique source which still reports a live session.
        var next=new List<BrowserMedia>();
        var fresh=new List<BrowserMedia>();
        foreach(var source in available.Take(16)){
            string id=SourceId(source),family=Win.BrowserOf(id);
            if(family=="")continue;
            BrowserMedia existing=browserPlayers.FirstOrDefault(b=>Object.ReferenceEquals(source,b.Source));
            if(existing==null&&available.Count(x=>SourceId(x)==id)==1&&browserPlayers.Count(x=>SourceId(x.Source)==id)==1)
                existing=browserPlayers.FirstOrDefault(b=>SourceId(b.Source)==id&&StillPresent(b.Source,available));
            if(existing!=null&&!next.Contains(existing)){next.Add(existing);continue;}
            var item=new BrowserMedia(this,source,family);next.Add(item);fresh.Add(item);
        }
        bool prior=watchBrowser;
        foreach(var old in browserPlayers)if(!next.Contains(old))old.Dispose();
        browserPlayers.Clear();browserPlayers.AddRange(next);
        if(prior!=watchBrowser){
            if(!WatchSites)foreach(var app in openApps)app.Media=app.Site="";
            SyncDiscovery();ScheduleWindows();
        }
        foreach(var item in fresh)item.Start();
        MatchBrowsers();
    }
    void MatchBrowsers(){
        if(disposed)return;
        foreach(var item in browserPlayers)item.Resolve(openApps);
        foreach(var pair in channels){
            var channel=pair.Value;
            if(channel.Manual||MatchesPlayer(pair.Key,SourceId(channel.Source)))continue;
            var choices=browserPlayers.Where(b=>b.Site==pair.Key).ToList();
            var active=choices.Count==1?choices[0]:null;
            channel.Bind(active==null?null:active.Source,false);
        }
        string service=PlayerSite();
        if(service!=lastSite){lastSite=service;Paint("music");}
    }
    string lastSite="";
    string PlayerSite(){
        if(session==null)return "";
        string id=SourceId(session);
        if(MatchesPlayer("spotify",id))return "spotify";
        if(MatchesPlayer("youtube",id))return "youtube";
        var known=browserPlayers.Where(b=>b.Family==Win.BrowserOf(id)&&b.Title==track&&b.Site!="").ToArray();
        return known.Length==1?known[0].Site:"";
    }
    static string PlayerLabel(string id){
        string browser=Win.BrowserOf(id);
        switch(browser){
            case "chrome":return "Google Chrome";
            case "msedge":return "Microsoft Edge";
            case "firefox":return "Firefox";
            case "brave":return "Brave";
            case "browser":return "Яндекс Браузер";
            case "opera":return "Opera";
            case "vivaldi":return "Vivaldi";
        }
        if(id.StartsWith("Microsoft.ZuneMusic_",StringComparison.OrdinalIgnoreCase))return "Медиаплеер";
        string value=id.Split('\\').Last().Split('_')[0].Split('!')[0];
        return value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?value.Substring(0,value.Length-4):value;
    }
    static double Elapsed(Timeline bar){
        double n=bar.Current;
        if(bar.Running&&bar.Stamp.Year>1970)n+=(DateTimeOffset.UtcNow-bar.Stamp).TotalSeconds*bar.Rate;
        return Limit(n,0,bar.Length);
    }
    void SkipBy(string key,int seconds){
        Timeline bar;
        if(!timelines.TryGetValue(key,out bar)||!bar.Hit.IsEnabled||bar.Length<=0)return;
        Seek(key,bar,(Elapsed(bar)+seconds)/bar.Length);
    }
    void ExtraPlayer(Canvas c,string key,Session source,double x,double y,double width){
        Timeline bar;
        if(source==null||!timelines.TryGetValue(key,out bar))return;
        if(bar.Hit.IsEnabled&&bar.Length>0){
            At(c,ActionButton("−10 с","Назад на 10 секунд",()=>SkipBy(key,-10),58,27,GrayGlass,12),x,y);
            At(c,ActionButton("+10 с","Вперёд на 10 секунд",()=>SkipBy(key,10),58,27,GrayGlass,12),x+65,y);
            var position=At(c,Text("",12,Sub,width-132,true),x+132,y+5);
            bar.Readout=position;position.Text=DurationLabel(Elapsed(bar))+"  /  "+DurationLabel(bar.Length);
        }else At(c,Text("Источник  ·  "+PlayerLabel(SourceId(source)),12,Sub,width,true),x,y+5);
    }
}
