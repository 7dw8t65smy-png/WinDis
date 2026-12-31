using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using Win=ApplicationWindows;
using Entry=ApplicationWindows.Entry;
using Command=ApplicationWindows.Action;
using Audio=WinDis.Controls.AppAudio;

internal sealed partial class WidgetBoard {
    List<Entry> openApps=new List<Entry>();
    Win.Watch observer;
    Windows.ApplicationModel.PackageCatalog packages;
    bool packagesTried;
    readonly List<FileSystemWatcher> menus=new List<FileSystemWatcher>();
    readonly DispatcherTimer appDelay=new DispatcherTimer(DispatcherPriority.Background);
    readonly DispatcherTimer installDelay=new DispatcherTimer(DispatcherPriority.Background);
    bool checkingWindows,recheckWindows,catalogDirty;
    DateTime retryCatalog;
    int activityPage;
    string activityNotice="";
    Action galleryStatus;
    bool showingWindows;
    bool InMusicActivity{get{return showingWindows&&AppInUse("music");}}
    bool HasAppTiles{get{return InMusicActivity||HasCards&&tiles.Keys.Any(k=>AppKey(k)&&k!="mixer");}}
    void MusicView(bool windows){
        showingWindows=windows;activityPage=0;
        if(windows)RemovePosition("music");
        if(!test){SyncDiscovery();SyncMixer();}
        Paint("music");
    }
    void PaintActivity(){
        Paint("activity");if(InMusicActivity)Paint("music");
    }
    bool NeedCatalog{get{return !disposed&&(HasAppTiles||gallery!=null);}}
    bool WatchSites{get{return watchBrowser||gallery!=null||HasCards&&(tiles.ContainsKey("chatgpt")||tiles.ContainsKey("youtube")||tiles.ContainsKey("spotify"));}}
    bool readingSites;
    bool WatchWindows{get{return !disposed&&(HasAppTiles||gallery!=null||watchBrowser);}}
    bool AppInUse(string key){return !disposed&&HasCards&&tiles.ContainsKey(key);}
    void StartDiscovery(){
        appDelay.Interval=TimeSpan.FromMilliseconds(280);
        appDelay.Tick+=delegate{appDelay.Stop();ScanWindows();};
        installDelay.Interval=TimeSpan.FromSeconds(2);
        installDelay.Tick+=delegate{
            installDelay.Stop();
            if(!NeedCatalog)return;
            catalogDirty=true;UpdateCatalog();
        };
    }
    void StopDiscovery(){
        appDelay.Stop();installDelay.Stop();
        if(observer!=null){observer.Dispose();observer=null;}
        ClearInstallWatch();openApps.Clear();ClearBrowserSessions();
    }
    void ClearInstallWatch(){
        foreach(var watcher in menus)watcher.Dispose();
        menus.Clear();
        if(packages!=null){
            try{packages.PackageInstalling-=PackageAdded;packages.PackageUninstalling-=PackageRemoved;packages.PackageUpdating-=PackageChanged;}catch{}
            packages=null;
        }
        packagesTried=false;
    }
    void PackageAdded(Windows.ApplicationModel.PackageCatalog catalog,Windows.ApplicationModel.PackageInstallingEventArgs info){
        if(info.IsComplete)InstallChanged();
    }
    void PackageRemoved(Windows.ApplicationModel.PackageCatalog catalog,Windows.ApplicationModel.PackageUninstallingEventArgs info){
        if(info.IsComplete)InstallChanged();
    }
    void PackageChanged(Windows.ApplicationModel.PackageCatalog catalog,Windows.ApplicationModel.PackageUpdatingEventArgs info){
        if(info.IsComplete)InstallChanged();
    }
    void ScheduleInstall(object sender,FileSystemEventArgs args){InstallChanged();}
    void InstallChanged(){
        if(!disposed)Dispatcher.BeginInvoke(new Action(()=>{
            if(!NeedCatalog||disposed)return;
            installDelay.Stop();installDelay.Start();
        }),DispatcherPriority.Background);
    }
    void WatchInstall(){
        if(packagesTried)return;
        packagesTried=true;
        try{
            packages=Windows.ApplicationModel.PackageCatalog.OpenForCurrentUser();
            packages.PackageInstalling+=PackageAdded;packages.PackageUninstalling+=PackageRemoved;packages.PackageUpdating+=PackageChanged;
        }catch{} // The shell catalog and Start menu watchers work without package access.
        if(menus.Count!=0)return;
        foreach(var dir in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}){
            try{
                string path=Environment.GetFolderPath(dir);
                if(String.IsNullOrEmpty(path)||path.StartsWith(@"\\")||!Directory.Exists(path))continue;
                var w=new FileSystemWatcher(path,"*"){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName};
                w.Created+=ScheduleInstall;w.Deleted+=ScheduleInstall;w.Renamed+=ScheduleInstall;
                menus.Add(w);w.EnableRaisingEvents=true;
            }catch{}
        }
    }
    async void UpdateCatalog(){
        if(!NeedCatalog||test||pendingCatalog!=null)return;
        if(catalogDirty){catalogDirty=false;windowsStamp=DateTime.MinValue;retryCatalog=DateTime.MinValue;}
        if(DateTime.UtcNow<retryCatalog)return;
        if((DateTime.UtcNow-windowsStamp).TotalMinutes<8)return;
        bool ok=await ReadApps();
        if(!ok)retryCatalog=DateTime.UtcNow.AddSeconds(30);
        if(ok&&NeedCatalog&&galleryStatus!=null)galleryStatus();
    }
    void SyncDiscovery(){
        if(test||disposed)return;
        if(NeedCatalog){WatchInstall();UpdateCatalog();}
        else{installDelay.Stop();ClearInstallWatch();}
        if(!WatchWindows){
            if(observer!=null){observer.Dispose();observer=null;}
            appDelay.Stop();openApps.Clear();readingSites=false;return;
        }
        if(observer==null){
            observer=new Win.Watch(WindowSignal);
            ScanWindows();
        }else if(readingSites!=WatchSites)ScheduleWindows();
    }
    void WindowSignal(uint id,IntPtr h){
        if(!WatchWindows||appDelay.IsEnabled)return;
        if(id==0x800C){
            if(!openApps.Any(w=>w.Handle==h&&(w.Service=="telegram"||WatchSites&&w.Browser!="")))return;
        }else if(id==0x8001||id==0x8003){
            if(!openApps.Any(w=>w.Handle==h))return;
        }else if(id==3&&openApps.Any(w=>w.Handle==h&&!w.Minimized&&
                !(w.Browser!=""&&watchBrowser&&settings.EmbeddedVideo&&AppInUse("youtube"))))return;
        appDelay.Start();
    }
    void ScheduleWindows(){
        if(!test&&WatchWindows&&!appDelay.IsEnabled)appDelay.Start();
    }
    async void ScanWindows(){
        if(!WatchWindows||test)return;
        if(checkingWindows){recheckWindows=true;return;}
        if(Dragging||slidingVolume){ScheduleWindows();return;}
        checkingWindows=true;
        try{
            bool media=WatchSites;
            var found=await Task.Run(()=>Win.Read(media,IntPtr.Zero));
            if(!WatchWindows)return;
            if(Dragging||slidingVolume||media!=WatchSites){recheckWindows=true;return;}
            readingSites=media;
            // Keep list positions stable when activating a window changes the Z order.
            var ranks=new Dictionary<IntPtr,int>();
            for(int i=0;i<openApps.Count;i++)ranks[openApps[i].Handle]=i;
            var ordered=found.OrderBy(w=>ranks.ContainsKey(w.Handle)?ranks[w.Handle]:int.MaxValue).ToList();
            bool changed=ordered.Count!=openApps.Count;
            for(int i=0;!changed&&i<ordered.Count;i++)changed=!ordered[i].Same(openApps[i]);
            if(changed||activityNotice!=""){
                bool chat=ServiceChanged(ordered,"chatgpt"),telegram=ServiceChanged(ordered,"telegram");
                bool youtube=SiteChanged(ordered,"youtube"),spotify=SiteChanged(ordered,"spotify");
                chat|=SiteChanged(ordered,"chatgpt");
                openApps=ordered;activityNotice="";
                if(watchBrowser)MatchBrowsers();
                PaintActivity();Paint("favorites");
                if(youtube)Paint("youtube");if(spotify)Paint("spotify");
                if(chat)Paint("chatgpt");if(telegram)Paint("telegram");
                if(HasAudioCards)RefreshMixer(true);
                if(galleryStatus!=null)galleryStatus();
            }
            if(watchBrowser&&settings.EmbeddedVideo&&AppInUse("youtube"))
                foreach(var item in browserPlayers)item.TryEmbed();
            if(NeedCatalog)UpdateCatalog();
        }catch{}finally{
            checkingWindows=false;
            if(recheckWindows){recheckWindows=false;ScheduleWindows();}
        }
    }
    bool ServiceChanged(List<Entry> found,string key){
        Entry before=LiveService(key),after=found.FirstOrDefault(e=>e.Service==key);
        return before==null?after!=null:!before.Same(after);
    }
    static Entry UniqueSite(List<Entry> apps,string key){
        Entry found=null;
        foreach(var app in apps){
            if(app.Site!=key||app.Browser=="")continue;
            if(found!=null)return null;
            found=app;
        }
        return found;
    }
    bool SiteChanged(List<Entry> apps,string key){
        var a=BrowserPage(key);var b=UniqueSite(apps,key);
        return a==null?b!=null:!a.Same(b);
    }
    Entry BrowserPage(string key){return UniqueSite(openApps,key);}
    Entry LiveService(string key){return openApps.FirstOrDefault(e=>e.Service==key);}
    static bool EqualsId(string s,string t){return !String.IsNullOrEmpty(s)&&String.Equals(s,t,StringComparison.OrdinalIgnoreCase);}
    static bool IsTarget(Entry e,LocalApp app){
        if(app==null)return false;
        if(EqualsId(app.Id,e.Id)||EqualsId(app.Id,e.Path))return true;
        if(e.Browser!=""&&(EqualsId(app.Id,e.Browser)||EqualsId(app.Id,e.Browser+".exe")))return true;
        if(e.Exe=="explorer"&&EqualsId(app.Id,"Microsoft.Windows.Explorer"))return true;
        if(e.Service=="telegram"&&EqualsId(app.Name,"Telegram Desktop"))return true;
        if(e.Service!=""&&EqualsId(app.Name,Names[e.Service]))return true;
        return false;
    }
    Entry RunningApp(LocalApp app){return openApps.FirstOrDefault(e=>IsTarget(e,app));}
    Audio.Session LiveAudio(Entry entry){
        return audioApps.FirstOrDefault(a=>a.Pid==entry.Pid||EqualsId(a.Path,entry.Path)||entry.Id!=""&&EqualsId(a.Key,"app:"+entry.Id));
    }
    void DoWindow(Entry entry,Command command){
        if(test||disposed||entry==null)return;
        try{
            if(!Win.Apply(entry,command)){activityNotice="Окно недоступно";PaintActivity();}
        }catch{}
        ScheduleWindows();
    }
    void RefreshActivity(){activityNotice="";ScanWindows();lastMixer=DateTime.MinValue;RefreshMixer(true);}
    string WindowLabel(Entry entry,LocalApp app){
        if(entry.Service!="")return Names[entry.Service];
        if(app!=null)return app.Name;
        switch(entry.Exe){
            case "windisfinder":return "Finder";
            case "explorer":return "Проводник";
            case "chrome":return "Google Chrome";
            case "msedge":return "Microsoft Edge";
            case "notepad":return "Блокнот";
            case "applicationframehost":return "Приложение Windows";
            default:return entry.Exe.Length>0?Char.ToUpperInvariant(entry.Exe[0])+entry.Exe.Substring(1):"Окно";
        }
    }
    void WindowBadge(Canvas c,Entry entry,LocalApp app,string title,double x,double y){
        if(entry.Service!=""){AppBadge(c,entry.Service,x,y,32);return;}
        if(app!=null&&app.Image==null&&app.Path!=null)app.Image=DecodeIcon(app.Path);
        if(app!=null&&app.Image!=null)At(c,new Image{Source=app.Image,Width=32,Height=32,IsHitTestVisible=false},x,y);
        else At(c,new Border{CornerRadius=new CornerRadius(10),Width=32,Height=32,Background=Twilight,Child=Text(title.Substring(0,1),16,Ink,32,true,true)},x,y);
    }
    void WindowActions(Canvas c,Entry entry,string label,double x,double y,bool audio){
        var sound=audio?LiveAudio(entry):null;
        IconControl(c,entry.Minimized?"\uE8A7":"\uE921",(entry.Minimized?"Развернуть ":"Свернуть ")+label,
            ()=>DoWindow(entry,entry.Minimized?Command.Show:Command.Minimize),x,y,29,GrayGlass,12);
        if(sound!=null)IconControl(c,sound.Muted?"\uE74F":"\uE767",(sound.Muted?"Включить звук ":"Выключить звук ")+label,
            ()=>ApplyLevel(sound,null,!sound.Muted),x+34,y,29,sound.Muted?Blue:GrayGlass,14);
        else IconControl(c,"\uE89F","Сбоку справа · "+label,()=>DoWindow(entry,Command.Side),x+34,y,29,GrayGlass,14);
    }
    LocalApp[] QuickApps(){
        if(settings.FavoriteIds.Count>0)
            return settings.FavoriteIds.Select(id=>catalog.FirstOrDefault(a=>EqualsId(a.Id,id))).Where(a=>a!=null).ToArray();
        // Empty favorites means automatic. Do not write recommendations into user settings.
        var auto=new List<LocalApp>();
        foreach(var window in openApps){
            var app=catalog.FirstOrDefault(x=>IsTarget(window,x));
            if(app!=null&&!auto.Contains(app))auto.Add(app);
            if(auto.Count==12)return auto.ToArray();
        }
        foreach(string name in new[]{"Spotify","Telegram","Telegram Desktop","ChatGPT","YouTube","Google Chrome","Firefox","Microsoft Edge","Яндекс","Медиаплеер","Media Player","VLC media player","Discord","Steam","Калькулятор","Calculator","Блокнот","Notepad","Терминал","Terminal","Paint","Проводник","File Explorer"}){
            var app=catalog.FirstOrDefault(x=>EqualsId(x.Name,name));
            if(app!=null&&!auto.Contains(app))auto.Add(app);
            if(auto.Count==12)break;
        }
        return auto.ToArray();
    }
    void WindowTools(string key,Entry entry,string name){
        Canvas c;var win=Popup(key,name,243,out c);
        Action<Command> send=a=>{win.Close();DoWindow(entry,a);};
        At(c,Text("Разместить окно",13,Sub,330),20,56);
        At(c,ActionButton("Слева","Левая половина",()=>send(Command.Left),109,35,GrayGlass,13),20,82);
        At(c,ActionButton("Справа","Правая половина",()=>send(Command.Right),109,35,GrayGlass,13),141,82);
        At(c,ActionButton("Сбоку","Сбоку справа",()=>send(Command.Side),109,35,GrayGlass,13),262,82);
        At(c,ActionButton(entry.Maximized?"Восстановить":"Развернуть","Изменить размер",()=>send(Command.Zoom),170,35,GrayGlass,13),20,128);
        At(c,ActionButton(entry.Minimized?"Показать":"Свернуть","Сменить видимость",()=>send(entry.Minimized?Command.Show:Command.Minimize),170,35,GrayGlass,13),201,128);
        var focus=At(c,ActionButton("Перейти к окну","Показать приложение",()=>send(Command.Show),351,35,Blue,14),20,184);
        ShowEditor(win,focus);
    }
    void ActivityCard(Canvas c,double w,double h,bool onPlayer=false){
        int count=Math.Max(1,(int)((h-50)/49));
        int pages=Math.Max(1,(openApps.Count+count-1)/count);
        activityPage=Math.Min(activityPage,pages-1);
        double right=w-(onPlayer?35:0);
        At(c,Text(activityNotice!=""?activityNotice:"В работе",16,Ink,right-(pages>1?169:68),false,true),16,12);
        if(onPlayer)IconControl(c,"\uE8D6","Вернуться к плееру",()=>MusicView(false),w-46,9,29,Blue,14);
        IconControl(c,"\uE72C","Обновить окна",RefreshActivity,right-46,9,29,GrayGlass,13);
        if(openApps.Count==0){
            var empty=At(c,Text("Здесь появятся запущенные приложения.",14,Sub,w-45,true),22,h*.5-6);
            empty.TextWrapping=TextWrapping.Wrap;return;
        }
        if(pages>1){
            Action<int> step=d=>{activityPage=(activityPage+pages+d)%pages;Paint(onPlayer?"music":"activity");};
            IconControl(c,"\uE76B","Предыдущие окна",()=>step(-1),right-153,10,27,GrayGlass,11);
            At(c,Text((activityPage+1)+" / "+pages,11,Sub,43,true),right-125,16);
            IconControl(c,"\uE76C","Следующие окна",()=>step(1),right-81,10,27,GrayGlass,11);
            c.MouseWheel+=(o,e)=>{step(-Math.Sign(e.Delta));e.Handled=true;};
        }
        int row=0;
        foreach(var entry in openApps.Skip(activityPage*count).Take(count)){
            var app=catalog.FirstOrDefault(a=>IsTarget(entry,a));
            string label=WindowLabel(entry,app);
            int i=openApps.TakeWhile(e=>e!=entry).Count(e=>e.Path==entry.Path);
            if(i>0)label+=" · "+(i+1);
            double y=45+row++*49;
            var audio=LiveAudio(entry);
            bool more=w>=351;
            double icons=more?120:82;
            WindowBadge(c,entry,app,label,16,y+4);
            At(c,Text(label,14,Ink,w-icons-66,false,true),57,y);
            string hint=entry.Minimized?"Свёрнуто":entry.Maximized?"Развёрнуто":"Открыто";
            if(audio!=null)hint+="   ·   "+(audio.Muted?"Без звука":audio.Level+"%");
            At(c,Text(hint,11,Sub,w-icons-64),57,y+21);
            var focus=At(c,ActionButton("","Перейти к "+label,()=>DoWindow(entry,Command.Show),w-icons-16,40),12,y);
            focus.ToolTip=label+" · Правая кнопка — размещение окна";
            focus.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;WindowTools(onPlayer?"music":"activity",entry,label);};
            if(more)IconControl(c,entry.Maximized?"\uE923":"\uE922","Изменить размер · "+label,()=>DoWindow(entry,Command.Zoom),w-115,y+5,29,GrayGlass,12);
            WindowActions(c,entry,label,w-81,y+5,true);
        }
    }
}
