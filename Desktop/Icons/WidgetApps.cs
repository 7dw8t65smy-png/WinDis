using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

internal sealed partial class WidgetBoard {
    sealed class LocalApp {
        internal string Name,Id,Path;
        internal BitmapSource Image;
    }
    readonly List<LocalApp> catalog=new List<LocalApp>();
    DateTime catalogStamp,recheckCache,windowsStamp;
    System.Threading.Tasks.Task<List<InstalledApps.Target>> pendingCatalog;
    void MergeInstalled(IEnumerable<InstalledApps.Target> targets){
        var byId=catalog.GroupBy(a=>a.Id,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        var live=new List<LocalApp>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var target in targets){
            if(String.IsNullOrWhiteSpace(target.Path)||target.Path.Length>768||target.Path.Any(Char.IsControl)||!seen.Add(target.Path))continue;
            LocalApp app;
            if(!byId.TryGetValue(target.Path,out app))app=new LocalApp{Id=target.Path};
            app.Name=target.Name;live.Add(app);
        }
        if(live.Count==0)return;
        catalog.Clear();catalog.AddRange(live.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase));
    }
    async System.Threading.Tasks.Task<bool> ReadApps(){
        if(test||disposed)return false;
        if((DateTime.UtcNow-windowsStamp).TotalSeconds<30)return true;
        var pending=pendingCatalog??(pendingCatalog=InstalledApps.ReadAsync());
        try{
            var targets=await pending;
            if(disposed||targets.Count==0)return false;
            if(pendingCatalog==pending){
                LoadCatalog();MergeInstalled(targets);windowsStamp=DateTime.UtcNow;
                if(!Dragging){
                    Paint("favorites");PaintActivity();
                    foreach(var key in new[]{"spotify","youtube","telegram","chatgpt"})Paint(key);
                }
            }
            return true;
        }catch{return false;}
        finally{if(pendingCatalog==pending){pendingCatalog=null;if(catalogDirty)UpdateCatalog();}}
    }
    async void RefreshApps(Window caller,Action updated){
        if(test||disposed||(DateTime.UtcNow-windowsStamp).TotalSeconds<30)return;
        bool valid=await ReadApps();
        if(disposed||caller!=gallery&&caller!=editor)return;
        if(valid||catalog.Count>0)updated();
    }
    static string DecodeApp(string value){return Encoding.UTF8.GetString(Convert.FromBase64String(value));}
    static bool AppKey(string key){return key=="spotify"||key=="youtube"||key=="telegram"||key=="chatgpt"||key=="favorites"||key=="mixer"||key=="activity";}
    static readonly Brush Spotify=Liquid.Paint("#EE254C3D","#EB152922","#EC14191B");
    static readonly Brush Youtube=Liquid.Paint("#E6512F3A","#DA2A1C26","#E71B1B26");
    static readonly Brush Telegram=Liquid.Paint("#E5436794","#E6223A5A","#EA1B283B");
    static readonly Brush Assistant=Liquid.Paint("#E93A4249","#E02A3034","#E31E2227");
    static readonly Brush SpotifyGreen=Solid("#FF1ED760"),YouRed=Solid("#FFFF1736"),TelegramBlue=Solid("#FF269FE3");
    static Brush AppMaterial(string key){return key=="spotify"?Spotify:key=="youtube"?Youtube:key=="telegram"?Telegram:key=="chatgpt"?Assistant:Night;}
    static BitmapSource DecodeIcon(string path){
        try{
            if(!File.Exists(path))return null;
            var image=new BitmapImage();image.BeginInit();image.DecodePixelWidth=96;image.CacheOption=BitmapCacheOption.OnLoad;
            image.UriSource=new Uri(path);image.EndInit();image.Freeze();return image;
        }catch{return null;}
    }
    string AppFolder{get{return Path.Combine(root,"Launchpad","CatalogCache-v3");}}
    void LoadCatalog(){
        if(Dragging||DateTime.UtcNow<recheckCache)return;
        recheckCache=DateTime.UtcNow.AddSeconds(3);
        var path=Path.Combine(AppFolder,"catalog.tsv");
        try{
            if(!File.Exists(path))return;
            DateTime stamp=File.GetLastWriteTimeUtc(path);
            if(stamp==catalogStamp)return;
            catalog.Clear();catalogStamp=stamp;windowsStamp=DateTime.MinValue;
            foreach(string line in File.ReadLines(path).Skip(1).Take(2048)){
                var fields=line.Split('\t');
                if(fields.Length!=3||fields[2].Length!=64||!fields[2].All(Uri.IsHexDigit))continue;
                try{
                    string name=DecodeApp(fields[0]),id=DecodeApp(fields[1]);
                    if(String.IsNullOrWhiteSpace(name)||String.IsNullOrWhiteSpace(id)||id.Length>768||id.Contains("\"")||id.Any(Char.IsControl))continue;
                    catalog.Add(new LocalApp{Name=name,Id=id,Path=Path.Combine(AppFolder,fields[2]+".png")});
                }catch{}
            }
        }catch{}
    }
    LocalApp Installed(string key){
        LoadCatalog();
        return catalog.FirstOrDefault(e=>String.Equals(e.Name,Names[key],StringComparison.OrdinalIgnoreCase)||
            key=="spotify"&&e.Id.StartsWith("SpotifyAB.SpotifyMusic_",StringComparison.OrdinalIgnoreCase)||
            key=="telegram"&&e.Id.StartsWith("TelegramMessengerLLP.TelegramDesktop_",StringComparison.OrdinalIgnoreCase)||
            key=="telegram"&&String.Equals(e.Name,"Telegram Desktop",StringComparison.OrdinalIgnoreCase));
    }
    static bool HasHandler(string scheme){
        try{using(var key=Registry.ClassesRoot.OpenSubKey(scheme)){return key!=null&&key.GetValue("URL Protocol")!=null;}}catch{return false;}
    }
    bool StartApp(LocalApp app){
        if(test||app==null)return false;
        try{
            if(Path.IsPathRooted(app.Id)){
                if(!File.Exists(app.Id)||!new[]{".exe",".lnk",".appref-ms"}.Contains(Path.GetExtension(app.Id),StringComparer.OrdinalIgnoreCase)||app.Id.StartsWith(@"\\"))return false;
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(app.Id){UseShellExecute=true});return true;
            }
            if(app.Id.IndexOfAny(new[]{':','/','\\',',','"'})>=0)return false;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                "\"shell:AppsFolder\\"+app.Id+"\""){UseShellExecute=false});return true;
        }catch{return false;}
    }
    async void RunFavorite(LocalApp item){
        if(test||disposed)return;
        var active=RunningApp(item);
        if(active!=null&&ApplicationWindows.Valid(active)){DoWindow(active,ApplicationWindows.Action.Show);return;}
        bool ready=await ReadApps();
        if(disposed)return;
        if(!ready||!StartApp(catalog.FirstOrDefault(e=>String.Equals(e.Id,item.Id,StringComparison.OrdinalIgnoreCase))))FavoriteEditor();
    }
    async void OpenService(string key){
        if(test||disposed)return;
        var active=LiveService(key);
        if(active!=null&&ApplicationWindows.Valid(active)){DoWindow(active,ApplicationWindows.Action.Show);return;}
        var page=BrowserPage(key);
        if(page!=null&&ApplicationWindows.StillOnSite(page)){DoWindow(page,ApplicationWindows.Action.Show);return;}
        bool ready=await ReadApps();
        if(disposed)return;
        if(ready&&StartApp(Installed(key)))return;
        if(key=="spotify")OpenLink(HasHandler("spotify")?"spotify:":"https://open.spotify.com/");
        else if(key=="telegram")OpenLink(HasHandler("tg")?"tg://":"https://web.telegram.org/");
        else if(key=="youtube")OpenLink("https://www.youtube.com/");
        else if(key=="chatgpt")OpenLink("https://chatgpt.com/");
    }
    static string SearchLink(string key,string query){
        return key=="youtube"?"https://www.youtube.com/results?search_query="+Uri.EscapeDataString(query):
             "https://open.spotify.com/search/"+Uri.EscapeDataString(query);
    }
    static string ChatAddress(string username,bool native){
        string id=username.Trim().TrimStart('@');
        if(id.Length<1||id.Length>32||!id.All(ch=>(ch>='a'&&ch<='z')||(ch>='A'&&ch<='Z')||Char.IsDigit(ch)||ch=='_'))return null;
        return native?"tg://resolve?domain="+id:"https://t.me/"+id;
    }
    void QueryService(string key,string template=""){
        if(key=="chatgpt"||key=="telegram"){Compose(key,template);return;}
        Canvas c;var win=Popup(key,"Поиск в "+Names[key],223,out c);
        var field=At(c,Field(template,LimitFor(key),351),20,56);
        At(c,Text("Поиск откроется на сайте "+Names[key]+".",13,Sub,350),21,103);
        Action submit=()=>{
            string q=field.Text.Trim();
            if(q==""){field.Focus();return;}
            win.Close();if(!test)OpenLink(SearchLink(key,q));
        };
        At(c,ActionButton("Отменить","Отменить",win.Close,100,34,Fog,13),75,167);
        At(c,ActionButton("Найти","Продолжить",submit,187,34,Blue,13),184,167);
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;submit();}};
        ShowEditor(win,field);
    }
    void AppBadge(Canvas c,string key,double x,double y,double size){
        var b=At(c,new Canvas{Width=44,Height=44,IsHitTestVisible=false,RenderTransform=new ScaleTransform(size/44,size/44)},x,y);
        if(key=="chatgpt"){
            Symbol(b,"\uE8BD",3,6,29,Ink);
            return;
        }
        if(key=="youtube"){
            At(b,new Border{Background=YouRed,CornerRadius=new CornerRadius(10),Width=44,Height=32},0,6);
            b.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M18,15 L30,22 L18,29 Z"),Fill=Ink});return;
        }
        At(b,new Border{Background=key=="telegram"?TelegramBlue:SpotifyGreen,CornerRadius=new CornerRadius(22),Width=44,Height=44},0,0);
        if(key=="telegram"){
            b.Children.Add(new System.Windows.Shapes.Path{Fill=Ink,Data=Geometry.Parse("M8,21 L34,11 Q36,10 35,14 L30,34 Q30,36 27,34 L20,28 Q19,27 21,25 L30,16 L16,25 L9,23 Q6,22 8,21 Z")});return;
        }
        for(int i=0;i<3;i++){
            int top=15+i*7;
            var data=new StreamGeometry();using(var dc=data.Open()){
                dc.BeginFigure(new Point(9+i,top),false,false);dc.QuadraticBezierTo(new Point(21,top-5),new Point(35-i*2,top+2),true,false);
            }
            b.Children.Add(new System.Windows.Shapes.Path{Data=data,Stroke=Brushes.Black,StrokeThickness=3.6-i*.65,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        }
    }
    void AppCard(Canvas c,double w,double h,string key){
        if(key=="activity"){ActivityCard(c,w,h);return;}
        if(key=="mixer"){MixerCard(c,w,h);return;}
        if(key=="favorites"){FavoriteCard(c,w,h);return;}
        bool media=key=="spotify"||key=="youtube";
        var installed=Installed(key)!=null;
        AppBadge(c,key,16,15,37);
        At(c,Text(Names[key],17,Ink,w-(media?182:147),false,true),64,20);
        IconControl(c,"\uE8A7","Открыть "+Names[key],()=>OpenService(key),w-45,16,28,GrayGlass,13);
        IconControl(c,"\uE734",CollectionName(key),()=>Bookmarks(key),w-(media?117:81),16,28,GrayGlass,14);
        if(media){
            IconControl(c,"\uE721","Поиск",()=>QueryService(key),w-81,16,28,GrayGlass,13);
            Channel source;channels.TryGetValue(key,out source);
            bool ready=source!=null&&source.Source!=null;
            string title=ready?(source.Title==""?"Воспроизведение":source.Title):"Выберите плеер";
            string subtitle=ready?(source.Problem!=""?source.Problem:source.Artist!=""?source.Artist:source.Manual?"Привязанная сессия":"Медиа Windows"):
                key=="youtube"?"Включите видео на YouTube":installed?"Включите трек в Spotify":"Приложение или вкладка браузера";
            var tab=ready?null:BrowserPage(key);
            if(tab!=null){
                title=tab.Media;
                subtitle=PlayerLabel(tab.Exe)+"  ·  "+(key=="youtube"?"Запустите видео во вкладке":"Запустите трек во вкладке");
            }
            if(ready){
                bool expanded=h>=208;
                bool modes=source.More&&h>=245;
                double header=51,barY=h-57-(expanded?36:0)-(modes?34:0);
                double available=barY-header-3;
                double art=source.Cover!=null?Math.Min(Math.Min(available,w*.29),150):0;
                double tx=art>0?art+27:16;
                double center=header+available*.5;
                if(art>0){
                    var brush=new ImageBrush(source.Cover){Stretch=Stretch.UniformToFill};
                    At(c,new Border{Width=art,Height=art,CornerRadius=new CornerRadius(Math.Min(15,art*.2)),Background=brush},16,center-art*.5);
                }
                var caption=At(c,Text(title,available>75?17:15,Ink,w-tx-16,false,true),tx,center-(available>75?25:20));caption.ToolTip=title;
                At(c,Text(subtitle,available>75?14:12,Sub,w-tx-16),tx,center+2);
                AddPosition(c,key,source.Source,16,barY,w-32,key=="spotify"?SpotifyGreen:YouRed,false);
                for(int i=-1;i<=1;i++){
                    int command=i;
                    var button=PlayerButton(c,i,source.Playing,
                        i<0?"Предыдущая":i>0?"Следующая":"Пуск или пауза",()=>source.Command(command),16+(i+1)*45,h-49,34,i==0?GrayGlass:null,i==0?16:18);
                    button.IsEnabled=i<0?source.CanPrev:i>0?source.CanNext:source.CanPause;
                    if(!button.IsEnabled)button.Opacity=.32;
                }
                if(expanded)ExtraPlayer(c,key,source.Source,16,barY+7,w-32);
                if(modes)PlayerModes(c,source,w,h-87);
                At(c,ActionButton("Плеер  ▾","Сменить источник",()=>PickChannel(key),99,29,GrayGlass,12),w-116,h-46);
            }else{
                if(tab!=null||!ShowBookmarks(c,key,w,h)){
                    var headline=At(c,Text(title,15,Ink,w-33,false,true),17,h*.49-20);
                    if(tab!=null)headline.ToolTip=title;
                    At(c,Text(subtitle,12,Sub,w-32),17,h*.49+2);
                }
                At(c,ActionButton("Выбрать плеер","Выбрать медиасессию",()=>PickChannel(key),133,31,GrayGlass,12),16,h-47);
                At(c,ActionButton(tab!=null?"К вкладке":"Открыть",tab!=null?"Показать вкладку "+Names[key]:"Открыть "+Names[key],()=>{
                    if(tab==null)OpenService(key);
                    else if(ApplicationWindows.StillOnSite(tab))DoWindow(tab,ApplicationWindows.Action.Show);
                    else ScheduleWindows();
                },100,31,key=="youtube"?Solid("#FFCD202E"):Solid("#FF157B47"),13),w-117,h-47);
            }
            return;
        }
        ChatActions(c,w,h,key,installed);
    }
    void PlayerModes(Canvas c,Channel channel,double w,double y){
        int options=(channel.CanShuffle?1:0)+(channel.CanRepeat?1:0)+(channel.CanSpeed?1:0);
        if(options==0)return;
        double cell=(w-32-(options-1)*6)/options,x=16;
        if(channel.CanShuffle){
            At(c,ActionButton("Вперемешку","Случайный порядок",()=>channel.Change("shuffle"),cell,26,channel.Shuffled?Blue:GrayGlass,12),x,y);
            x+=cell+6;
        }
        if(channel.CanRepeat){
            string label=channel.Repeat==Windows.Media.MediaPlaybackAutoRepeatMode.Track?"Повтор 1":channel.Repeat==Windows.Media.MediaPlaybackAutoRepeatMode.List?"Повтор всех":"Повтор";
            At(c,ActionButton(label,"Сменить режим повтора",()=>channel.Change("repeat"),cell,26,channel.Repeat!=Windows.Media.MediaPlaybackAutoRepeatMode.None?Blue:GrayGlass,12),x,y);
            x+=cell+6;
        }
        if(channel.CanSpeed)At(c,ActionButton(channel.Speed.ToString("0.##",Russian)+"×","Скорость воспроизведения",()=>channel.Change("speed"),cell,26,GrayGlass,12),x,y);
    }
    int favoritePage;
    void FavoriteCard(Canvas c,double w,double h){
        LoadCatalog();
        var entries=QuickApps();
        int cols=Math.Max(1,(int)((w-18)/64)),count=cols*Math.Max(1,(int)((h-50)/79));
        int pages=Math.Max(1,(entries.Length+count-1)/count);
        favoritePage=Math.Min(favoritePage,pages-1);
        At(c,Text("Приложения",16,Ink,w-(pages>1?164:78),false,true),16,13);
        IconControl(c,"\uE70F","Настроить избранное",FavoriteEditor,w-46,11,30,GrayGlass,13);
        if(entries.Length==0){
            At(c,ActionButton("Выбрать приложения","Выбрать из Launchpad",FavoriteEditor,186,34,GrayGlass,13),w*.5-93,h*.55-12);return;
        }
        if(pages>1){
            Action<int> step=delta=>{
                if(Dragging)return;
                favoritePage=(favoritePage+delta+pages)%pages;
                Paint("favorites");
            };
            IconControl(c,"\uE76B","Предыдущие приложения",()=>step(-1),w-145,12,28,GrayGlass,12);
            At(c,Text((favoritePage+1)+" / "+pages,11,Sub,32,true),w-116,18);
            IconControl(c,"\uE76C","Следующие приложения",()=>step(1),w-83,12,28,GrayGlass,12);
            c.MouseWheel+=(s,e)=>{if(e.Delta!=0){step(-Math.Sign(e.Delta));e.Handled=true;}};
        }
        double cell=(w-18)/cols;
        int offset=favoritePage*count;
        for(int i=0;i<Math.Min(count,entries.Length-offset);i++){
            LocalApp app=entries[i+offset];if(app.Image==null)app.Image=DecodeIcon(app.Path);
            double x=9+i%cols*cell,y=47+i/cols*79;
            Button icon=At(c,ActionButton(app.Name.Substring(0,Math.Min(2,app.Name.Length)).ToUpperInvariant(),app.Name,()=>RunFavorite(app),56,56,GrayGlass,18),x+(cell-56)*.5,y);
            if(app.Image!=null)icon.Content=new Image{Source=app.Image,Width=48,Height=48};
            var running=RunningApp(app);
            if(running!=null){
                At(c,new Border{CornerRadius=new CornerRadius(5),Width=10,Height=10,Background=running.Minimized?Sub:Green,
                    BorderBrush=Night,BorderThickness=new Thickness(1.5),IsHitTestVisible=false},x+cell*.5+17,y+44);
                icon.ToolTip=app.Name+" · Правая кнопка — размещение окна";
                icon.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;WindowTools("favorites",running,app.Name);};
            }
            At(c,Text(app.Name,11,Sub,cell-3,true),x+1,y+57);
        }
    }
    void FavoriteEditor(){
        LoadCatalog();Canvas c;var win=Popup("favorites","Избранные приложения",488,out c);
        var chosen=new List<string>(settings.FavoriteIds);
        var prior=new List<string>(chosen);
        var field=At(c,Field("",80,350),20,54);field.ToolTip="Поиск по названию";
        var hint=At(c,Text("Поиск по названию",13,Sub,260),32,61);hint.IsHitTestVisible=false;
        var list=At(c,new Canvas{Width=350,Height=271,Background=Brushes.Transparent},20,99);
        var count=At(c,Text("",12,Sub,198),21,385);
        var position=At(c,Text("",12,Sub,68,true),257,385);
        const int rows=6;
        var icons=new Dictionary<string,BitmapSource>();
        int page=0,pages=1;
        Action draw=null;
        Action<int> step=delta=>{
            int next=Math.Min(pages-1,Math.Max(0,page+delta));
            if(page!=next){page=next;draw();}
        };
        var prev=IconControl(c,"\uE76B","Предыдущая страница",()=>step(-1),222,379,30,GrayGlass,12);
        var nextButton=IconControl(c,"\uE76C","Следующая страница",()=>step(1),333,379,30,GrayGlass,12);
        var done=At(c,ActionButton("Готово","Сохранить",()=>{
            settings.FavoriteIds=chosen;favoritePage=0;Save();win.Close();Paint("favorites");
        },114,34,Solid("#FF197EED"),13),257,430);
        At(c,ActionButton("Отменить","Отменить",win.Close,107,34,GrayGlass,13),140,430);
        draw=()=>{
            hint.Visibility=field.Text==""?Visibility.Visible:Visibility.Hidden;
            var filter=field.Text.Trim();
            // The on-screen list is bounded. Looking up an app never decodes the whole icon cache.
            var installed=new HashSet<string>(catalog.Select(a=>a.Id),StringComparer.OrdinalIgnoreCase);
            if(test||windowsStamp!=DateTime.MinValue)chosen.RemoveAll(id=>!installed.Contains(id));
            count.Text=chosen.Count==0?"Автоподбор приложений":"Выбрано "+chosen.Count+" из 12";
            var matches=catalog.Where(a=>a.Name.IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0)
                .OrderBy(a=>prior.Contains(a.Id)?prior.IndexOf(a.Id):int.MaxValue).ToArray();
            pages=Math.Max(1,(matches.Length+rows-1)/rows);page=Math.Min(page,pages-1);
            position.Text=(page+1)+" / "+pages;
            prev.IsEnabled=page>0;nextButton.IsEnabled=page+1<pages;
            prev.Opacity=prev.IsEnabled?1:.35;nextButton.Opacity=nextButton.IsEnabled?1:.35;
            list.Children.Clear();done.IsEnabled=catalog.Count>0;
            if(matches.Length==0){
                At(list,Text(catalog.Count==0?"Обновляем приложения…":"Нет совпадений",14,Sub,350,true),0,100);
            }
            int i=0;
            foreach(var app in matches.Skip(page*rows).Take(rows)){
                bool active=chosen.Contains(app.Id);
                var button=At(list,ActionButton("",app.Name,()=>{
                    if(!chosen.Remove(app.Id)){
                        if(chosen.Count==12){count.Text="Уберите одно из 12 приложений";return;}
                        chosen.Add(app.Id);
                    }
                    draw();
                },350,42,active?Solid("#8A166CD9"):Solid("#243F4658")),0,i++*45);
                var row=new Canvas{Width=350,Height=42,IsHitTestVisible=false};
                button.Content=row;
                BitmapSource icon;
                if(!icons.TryGetValue(app.Id,out icon)){
                    if(icons.Count>=rows*3)icons.Clear();
                    icons[app.Id]=icon=app.Image??DecodeIcon(app.Path);
                }
                if(icon!=null)At(row,new Image{Source=icon,Width=30,Height=30},10,6);
                else Symbol(row,"\uECAA",14,10,17,Sub);
                At(row,Text(app.Name,14,Ink,248),50,11);
                Symbol(row,active?"\uE73E":"\uE710",314,12,15,active?Ink:Sub);
            }
        };
        field.TextChanged+=delegate{page=0;draw();};
        list.MouseWheel+=(s,e)=>{step(-Math.Sign(e.Delta));e.Handled=true;};
        win.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.PageUp||e.Key==Key.PageDown){step(e.Key==Key.PageUp?-1:1);e.Handled=true;}
        };
        draw();ShowEditor(win,field);RefreshApps(win,draw);
    }
}
