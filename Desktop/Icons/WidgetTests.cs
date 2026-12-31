using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Diagnostics;

internal sealed partial class WidgetBoard {
    static T Owner<T>(DependencyObject source)where T:DependencyObject{
        while(source!=null&&!(source is T))source=VisualTreeHelper.GetParent(source);
        return (T)source;
    }
    internal void CheckInputs(Action<Point,bool,bool> report){
        if(!HasCards)return;
        foreach(var pair in tiles){
            var card=pair.Value;
            var center=card.TranslatePoint(new Point(card.Width*.5,card.Height*.5),this);
            var hit=InputHitTest(center) as DependencyObject;
            bool found=false;
            while(hit!=null&&hit!=this){if(hit==card){found=true;break;}hit=VisualTreeHelper.GetParent(hit);}
            report(center,false,found);
            foreach(var button in ((Canvas)hosts[pair.Key].Children[0]).Children.OfType<Button>()){
                if(!button.IsEnabled||!button.IsVisible)continue;
                Point p=button.TranslatePoint(new Point(button.ActualWidth*.5,button.ActualHeight*.5),this);
                report(p,true,button==Owner<Button>(InputHitTest(p) as DependencyObject));
            }
        }
    }
    static void CheckLayout(WidgetBoard b){
        foreach(var pair in b.bounds){
            Check(pair.Value.Left>=0&&pair.Value.Top>=0&&pair.Value.Right<=b.viewW+1&&pair.Value.Bottom<=b.viewH+1,"off display "+pair.Key);
            Check(!b.bounds.Any(p=>p.Key!=pair.Key&&p.Value.IntersectsWith(pair.Value)),"overlap "+pair.Key);
        }
    }
    static Button ClickAt(WidgetBoard b,Point point,string expected){
        b.UpdateLayout();
        var hit=b.InputHitTest(point) as DependencyObject;
        var deep=VisualTreeHelper.HitTest(b,point);
        var button=Owner<Button>(hit);
        if(button==null)throw new InvalidOperationException("Hit was "+(hit==null?"null":hit.GetType().Name)+", visual="+(deep==null?"null":deep.VisualHit.ToString())+", visible="+b.IsVisible+" size="+b.RenderSize);
        Check(button!=null&&button.IsEnabled&&AutomationProperties.GetName(button)==expected,"hit on "+expected+" at "+point);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return button;
    }
    static void ClickByName(WidgetBoard b,string key,string title){
        b.UpdateLayout();
        Canvas surface=(Canvas)b.hosts[key].Children[0];
        var button=surface.Children.OfType<Button>().First(t=>AutomationProperties.GetName(t)==title);
        var center=button.TranslatePoint(new Point(button.ActualWidth*.5,button.ActualHeight*.5),b);
        ClickAt(b,center,title);
    }
    bool motionProfile,photoTest;
    void WaitForTestPhoto(){
        if(!photoBusy)return;
        var pump=new System.Windows.Threading.DispatcherFrame();
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(15)};
        var timeout=Stopwatch.StartNew();
        timer.Tick+=delegate{if(!photoBusy||timeout.ElapsedMilliseconds>5000)pump.Continue=false;};
        timer.Start();System.Windows.Threading.Dispatcher.PushFrame(pump);timer.Stop();
        Check(!photoBusy,"photo test timeout");
    }
    internal static int MotionProfile(string root){
        string dir=Path.Combine(root,"QA","v52");Directory.CreateDirectory(dir);
        var app=new Application();
        using(var board=new WidgetBoard(root,true)){
            board.motionProfile=true;
            board.settings.Order=new List<string>{"month","clock","sky","timer","music","telegram","spotify","youtube"};
            board.Build();board.ArrangeCards(1200,710);
            var view=new Window{Content=board,Background=Night,Width=1200,Height=710,Left=-30000,Top=-30000,WindowStyle=WindowStyle.None,
                ShowInTaskbar=false,ShowActivated=false,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true};
            bool ok=false;
            var log=new List<string>{"WPF CompositionTarget.Rendering, off-screen window, 8 widgets. Intervals measured on UI thread, not scan-out."};
            var watchdog=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(10)};
            var frames=new List<double>(360);var timings=new List<double>(360);
            int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
            var spikes=new List<string>();
            int stage=0;double previous=0;TimeSpan stamp=TimeSpan.MinValue;
            var watch=new Stopwatch();
            bool stationary=false;
            EventHandler next=null;
            Action end=()=>{
                CompositionTarget.Rendering-=next;watchdog.Stop();board.CancelGesture();view.Close();
            };
            watchdog.Tick+=delegate{log.Add("Watchdog expired");end();};
            next=(o,e)=>{
                var time=((RenderingEventArgs)e).RenderingTime;
                if(time==stamp)return;
                stamp=time;
                double now=watch.Elapsed.TotalMilliseconds;
                if(now>=220&&previous>0){
                    frames.Add(now-previous);
                    if(now-previous>14)spikes.Add(String.Format("{0} t={1:F0} gap={2:F1} previous={3:F2} gc={4}/{5}/{6} same={7}",
                        stage,now,now-previous,timings.Count==0?0:timings.Last(),GC.CollectionCount(0)-g0,GC.CollectionCount(1)-g1,GC.CollectionCount(2)-g2,stationary));
                }
                g0=GC.CollectionCount(0);g1=GC.CollectionCount(1);g2=GC.CollectionCount(2);
                previous=now;
                long step=Stopwatch.GetTimestamp();
                double t=Math.PI*now/1750;
                var p=stage==0?new Point(405+267*Math.Sin(2*t),180+152*Math.Cos(4*t)):new Point(110-105*Math.Cos(4*t),103-96*Math.Cos(2*t));
                var old=board.preview;
                board.UpdateGesture(p,true);stationary=old==board.preview;
                if(now>=220)timings.Add((Stopwatch.GetTimestamp()-step)*1000d/Stopwatch.Frequency);
                if(now<1750)return;
                frames.Sort();timings.Sort();
                if(frames.Count<2){log.Add("No frame samples");end();return;}
                log.Add((stage==0?"Move":"Resize")+" samples="+frames.Count+" medianMs="+frames[frames.Count/2].ToString("F2")+
                    " p95Ms="+frames[(int)(frames.Count*.95)].ToString("F2")+" worstMs="+frames.Last().ToString("F2")+
                    " handlerP95Ms="+timings[(int)(timings.Count*.95)].ToString("F3")+" over14ms="+frames.Count(ms=>ms>14)+" handlerMaxMs="+timings.Last().ToString("F3"));
                board.CancelGesture();
                if(stage==1){log.Insert(1,"Gaps over 14 ms: "+String.Join(" | ",spikes));ok=true;end();return;}
                stage++;frames.Clear();timings.Clear();previous=0;
                board.BeginGesture("timer",new Point(),Edge.R|Edge.B);
                watch.Restart();
            };
            Action startProfile=()=>{
                if(watch.IsRunning)return;
                board.BeginGesture("timer",new Point(),Edge.None);
                watch.Start();CompositionTarget.Rendering+=next;
            };
            view.ContentRendered+=delegate{startProfile();};
            watchdog.Start();
            app.Run(view);
            File.WriteAllLines(Path.Combine(dir,"gestures.txt"),log);
            return ok?0:3;
        }
    }
    void ExerciseCards(string dir){
        var log=new List<string>();
        foreach(string file in AlertFiles){
            using(var sound=new System.Media.SoundPlayer(Path.Combine(root,"assets","sounds",file))){
                sound.Load();Check(sound.IsLoadCompleted,"Failed to load "+file);
            }
        }
        log.Add("PASS all alert files load without playback");
        using(var b=new WidgetBoard(root,true)){
            var surface=new Canvas{Width=1180,Height=690,Background=Night};
            At(surface,b,15,15);b.ArrangeCards(1150,660);
            var testHost=new Window{Content=surface,Width=1180,Height=690,Left=-30000,Top=-30000,WindowStyle=WindowStyle.None,
                ShowInTaskbar=false,ShowActivated=false,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true};testHost.Show();
            surface.Measure(new Size(1180,690));surface.Arrange(new Rect(0,0,1180,690));surface.UpdateLayout();
            ClickByName(b,"timer","Плюс минута");Check(b.settings.Minutes==6,"+ button");
            ClickByName(b,"timer","Пуск или пауза");Check(b.Running,"play button");
            ClickByName(b,"timer","Пуск или пауза");Check(!b.Running&&b.settings.Paused>0,"pause button");b.ResetTimer();
            ClickByName(b,"month","Следующий месяц");Check(b.monthOffset==1,"calendar next");
            ClickByName(b,"month","Предыдущий месяц");Check(b.monthOffset==0,"calendar previous");
            log.Add("PASS routed controls including timer and month");
            ClickByName(b,"music","Показать работающие приложения");
            Check(b.InMusicActivity&&!b.timelines.ContainsKey("music"),"switch music to app list");
            ClickByName(b,"music","Вернуться к плееру");
            Check(!b.InMusicActivity&&b.timelines.ContainsKey("music"),"return to player");
            var timerOrigin=b.bounds["timer"];var control=b.minus;
            b.BeginGesture("timer",timerOrigin.BottomRight,Edge.R|Edge.B);
            for(int index=0;index<1000;index++)b.QueuePointer(timerOrigin.BottomRight+new Vector(index/10d,75),false);
            Check(!b.moved&&b.pendingPointer&&b.trackingFrames,"pending input burst");
            b.PointerFrame(null,null);
            Check(b.moved&&b.preview.Width==timerOrigin.Width+100&&b.preview.Height==timerOrigin.Height+75&&b.minus==control,"last pointer wins and same timer controls");
            b.PointerFrame(null,null);Check(!b.trackingFrames,"no idle frames");
            b.QueuePointer(timerOrigin.BottomRight+new Vector(200,20),false);
            b.CancelGesture();
            Check(!b.pendingPointer&&!b.trackingFrames&&b.bounds["timer"]==timerOrigin,"no pending input after cancellation");
            log.Add("PASS in-place player and task switch, 1000 inputs coalesced, timer reuse, subscription cleanup and cancel");
            var clockRect=b.bounds["clock"];
            b.BeginGesture("clock",clockRect.BottomRight,Edge.R|Edge.B);
            b.UpdateGesture(clockRect.BottomRight+new Vector(165,161),true);
            Check(b.preview.Width==322&&b.preview.Height==322&&b.vertical.Visibility==Visibility.Visible&&b.sizeHint.IsVisible,"resize guide");
            Check(!b.planned["timer"].IntersectsWith(b.preview),"preview clears neighbour");
            Snapshot(surface,Path.Combine(dir,"snapping.png"));
            b.UpdateGesture(clockRect.BottomRight+new Vector(165,161),false);
            Check(b.preview.Width==321&&b.preview.Height==317&&b.vertical.Visibility==Visibility.Hidden,"bypass guides");
            b.CancelGesture();
            Check(b.thisSurface.Children.Count==b.tiles.Count,"guides disposed");
            var guide=new Border{Visibility=Visibility.Visible};
            Check(Follow(50,50,100,guide)==50&&Math.Abs(Follow(56.999,50,100,guide)-57)<.005,"continuous snap boundary");
            Check(Follow(-100,0,100,guide)>-4&&Follow(450,100,100,guide)<104,"bounded edge resistance");
            var glide=new Glide();glide.Set(new Vector(146,-11));glide.Advance(.02,Math.Exp(-.78));
            var speed=glide.Speed;double startX=glide.Shift.X;
            glide.Set(new Vector(-40,11));
            Check(startX>0&&startX<146&&glide.Shift.X==startX&&speed==glide.Speed,"retarget without jump");
            for(int i=0;i<60&&glide.Active;i++)glide.Advance(.01,Math.Exp(-.39));
            Check(!glide.Active&&glide.Shift.X==-40&&glide.Shift.Y==11,"finite spring motion");
            Check(b.tiles.Values.All(t=>t.CacheMode==null)&&!b.trackingFrames&&b.glides.Count==0,"cache and frame cleanup");
            log.Add("PASS smooth magnet boundary, edge limit, continuous retarget, exact stop, transient cache disposal");
            var savedTimer=b.bounds["timer"];
            b.Place("timer",new Rect(0,0,b.viewW,b.viewH));
            Check(savedTimer==b.bounds["timer"]&&b.HasCards,"cannot fill display with other widgets present");
            b.RoomForIcons=()=>false;
            b.Place("timer",new Rect(600,180,302,159));
            Check(savedTimer==b.bounds["timer"]&&!b.settings.Positions.ContainsKey("timer"),"blocked desktop cells roll back");
            b.RoomForIcons=null;
            log.Add("PASS guides, live neighbour placement, snap bypass, rollback on full desktop");
            Rect origin=b.bounds["timer"];var start=origin.Location+new Vector(25,34);
            b.BeginGesture("timer",start,Edge.None);
            var sw=Stopwatch.StartNew();
            for(int i=0;i<1000;i++)b.UpdateGesture(start+new Vector(333+(i%90),42),true);
            sw.Stop();
            b.UpdateGesture(start+new Vector(442,67),false);b.FinishGesture();
            var moved=b.bounds["timer"];Check(moved.X==origin.X+442&&moved.Y==origin.Y+67,"drop in free space");
            log.Add("PASS 1000 move computations including snapping in "+sw.Elapsed.TotalMilliseconds.ToString("0.00")+" ms (excludes rendering)");
            foreach(var edge in new[]{Edge.R,Edge.L,Edge.B,Edge.T,Edge.L|Edge.T,Edge.L|Edge.B,Edge.R|Edge.T,Edge.R|Edge.B}){
                Rect from=b.bounds["timer"];
                b.BeginGesture("timer",from.Location,edge);
                b.UpdateGesture(from.Location+new Vector((edge&Edge.L)!=0?-9:9,(edge&Edge.T)!=0?-11:11),false);
                var target=b.preview;b.FinishGesture();Rect end=b.bounds["timer"];
                Check(target==end&&(end.Width>from.Width||end.Height>from.Height),"resize "+edge);
                CheckLayout(b);
            }
            ClickByName(b,"timer","Плюс минута");Check(b.settings.Minutes==7,"resized timer");
            var keep=b.bounds["timer"];b.BeginGesture("timer",keep.Location,Edge.None);
            b.UpdateGesture(new Point(-30,-30),true);b.CancelGesture();
            Check(b.bounds["timer"]==keep&&!b.Dragging,"cancel restores bounds");
            b.settings=b.json.Deserialize<Options>(b.json.Serialize(b.settings));b.settings.Validate();b.Build();
            Check(b.bounds["timer"]==keep,"restore from serialized geometry");
            b.ArrangeCards(821,527);CheckLayout(b);b.ArrangeCards(1150,660);
            Check(b.bounds["timer"]==keep,"resolution round trip");
            b.Toggle();Check(!b.HasCards,"hide after drag");b.Toggle();Check(b.bounds["timer"]==keep,"show after drag");
            log.Add("PASS 8 edges/corners, cancellation, restored position, display change, hide/show, resized control");
            b.ToggleAnalog();Check(b.minuteHand!=null,"analog dial");
            b.settings.ExtraSeconds=5;b.settings.Minutes=0;b.ResetTimer();b.ToggleTimer();
            Check(b.Running&&b.Seconds(DateTime.UtcNow)==5,"seconds");
            b.Tick(b.settings.End.AddSeconds(1));Check(b.finished,"seconds elapsed");b.ResetTimer();
            b.settings.Order=new List<string>{"tasks","note","month","clock","sky","timer","disk","music"};
            b.settings.Tasks.Add(new Reminder{Title="Закончить эскиз"});b.settings.Tasks.Add(new Reminder{Title="Выбрать обои"});
            b.settings.Note="Подготовить варианты оформления для рабочего стола.";
            b.settings.City="Тест";b.ApplyReading("Тестовый город",new Reading{temperature_2m=14,wind_speed_10m=7,weather_code=1});
            b.forecast=new Forecast{time=Enumerable.Range(0,5).Select(i=>DayKey(DateTime.Today.AddDays(i))).ToArray(),
                weather_code=new[]{1,3,61,1,0},temperature_2m_min=new double[]{7,6,6,7,9},temperature_2m_max=new double[]{16,13,12,15,17}};
            b.settings.Positions.Clear();b.Build();
            b.Place("sky",new Rect(426,14,322,156));b.Place("month",new Rect(426,184,322,156));
            b.Place("timer",new Rect(426,354,322,156));b.Place("clock",new Rect(762,14,224,224));
            CheckLayout(b);ClickByName(b,"tasks","Отметить");Check(b.settings.Tasks[0].Done,"toggle task");
            var local=new DateTime(2026,1,7,10,37,0,DateTimeKind.Local);
            long ticks;
            Check(ParseDue("09:00",local,out ticks)&&new DateTime(ticks,DateTimeKind.Utc).ToLocalTime().Date==local.Date.AddDays(1),"tomorrow");
            Check(!ParseDue("31.02.2026 10:00",local,out ticks)&&!ParseDue("10.03.2025 09:00",local,out ticks),"invalid or past");
            Check(ParseDue("08.01.2026 15:05",local,out ticks)&&new DateTime(ticks,DateTimeKind.Utc).ToLocalTime()==local.Date.AddDays(1).AddHours(15).AddMinutes(5),"explicit date");
            ClickByName(b,"tasks","Добавить дело");
            var editorCanvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            var inputs=editorCanvas.Children.OfType<TextBox>().ToList();
            inputs[0].Text="Созвон с командой";inputs[1].Text=DateTime.Now.AddHours(1).ToString("dd.MM.yyyy HH:mm");
            editorCanvas.Children.OfType<Button>().First(t=>AutomationProperties.GetName(t)=="Сохранить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var alarm=b.settings.Tasks.Last();
            Check(alarm.Pending()&&b.HasDeadline(alarm.Due().Date),"scheduled task marker");
            Snapshot(surface,Path.Combine(dir,"flex.png"));
            var scheduled=new DateTime(alarm.DueTicks,DateTimeKind.Utc);
            b.Tick(scheduled.AddSeconds(-1));Check(alarm.Pending(),"no early alert");
            b.Tick(scheduled);Check(alarm.Notified&&!alarm.Pending(),"alert became due");
            var restored=b.json.Deserialize<Options>(b.json.Serialize(b.settings));restored.Validate();
            Check(restored.Tasks.Last().Notified&&!restored.Tasks.Last().Pending(),"no duplicate alert after restart");
            b.ChangeTask(alarm,false,scheduled.AddMinutes(5).Ticks);Check(alarm.Pending(),"snooze");
            b.Tick(scheduled.AddMinutes(5));Check(alarm.Notified,"deferred alert");
            b.ChangeTask(alarm,true,alarm.DueTicks);Check(!alarm.Pending()&&!b.HasDeadline(alarm.Due().Date),"complete");
            Check(AlertFiles.All(n=>File.Exists(Path.Combine(root,"assets","sounds",n))),"all alert samples");
            log.Add("PASS reminder date entry, calendar dot, scheduling, persistence, no duplicate, snooze, complete, 4 sound files");
            b.OpenWidget("note");Check(b.editor!=null,"editor");
            var canvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            var input=canvas.Children.OfType<TextBox>().First();
            input.Text="Проверка";canvas.Children.OfType<Button>().First(t=>AutomationProperties.GetName(t)=="Сохранить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(b.editor==null&&b.settings.Note=="Проверка","editor submit");
            log.Add("PASS analog clock, 5-second timer state, daily forecast layout, reminders, note editor");
            Check(ChatAddress("@sample_name",true)=="tg://resolve?domain=sample_name"&&ChatAddress("a&text=v",false)==null,"username handling");
            Check(SearchLink("youtube","a & b").EndsWith("a%20%26%20b"),"youtube query");
            Check(MatchesPlayer("spotify","SpotifyAB.SpotifyMusic_demo!Spotify")&&!MatchesPlayer("spotify","chrome.exe")&&
                !MatchesPlayer("youtube","chrome.exe")&&!MatchesPlayer("youtube","Spotify.exe"),"cross player isolation");
            b.settings.Order=new List<string>{"spotify","youtube","telegram","chatgpt","favorites"};
            b.settings.Positions.Clear();b.settings.Front="";b.Build();
            b.Place("spotify",new Rect(14,14,330,162));b.Place("youtube",new Rect(356,14,330,162));
            b.Place("chatgpt",new Rect(14,188,330,162));b.Place("telegram",new Rect(356,188,330,162));
            b.Place("favorites",new Rect(14,362,672,156));CheckLayout(b);
            var appSurface=new Canvas{Width=730,Height=562,Background=Night};
            surface.Children.Remove(b);At(appSurface,b,14,14);
            testHost.Content=appSurface;testHost.Width=730;testHost.Height=562;
            appSurface.Measure(new Size(730,562));appSurface.Arrange(new Rect(0,0,730,562));
            Snapshot(appSurface,Path.Combine(dir,"apps.png"));
            ClickByName(b,"chatgpt","Подготовить текст");Check(b.editor!=null,"GPT dialog");b.editor.Close();
            ClickByName(b,"telegram","Открыть чат");Check(b.editor!=null,"Telegram dialog");b.editor.Close();
            ClickByName(b,"youtube","Поиск");Check(b.editor!=null,"YouTube dialog");b.editor.Close();
            ClickByName(b,"spotify","Выбрать медиасессию");Check(b.editor!=null,"Spotify picker");b.editor.Close();
            ClickByName(b,"favorites","Настроить избранное");Check(b.editor!=null,"App picker");b.editor.Close();
            foreach(string k in new[]{"chatgpt","telegram","spotify","youtube"}){
                ClickByName(b,k,CollectionName(k));
                var pane=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
                pane.Children.OfType<Button>().First(t=>AutomationProperties.GetName(t)=="Добавить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                pane=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
                var fields=pane.Children.OfType<TextBox>().ToList();
                fields[0].Text=k=="chatgpt"?"Перевод":k=="telegram"?"Проект":k=="spotify"?"Джаз":"Уроки";
                fields[1].Text=k=="telegram"?"@test_name":k=="chatgpt"?"Переведи на русский язык следующий текст.":fields[0].Text;
                pane.Children.OfType<Button>().First(t=>AutomationProperties.GetName(t)=="Сохранить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(b.editor==null&&b.settings.Bookmarks.Any(x=>x.App==k),"saved "+k);
            }
            b.settings.Bookmarks.Add(new Bookmark{App="telegram",Label="Неправильная ссылка",Value="test?a"});
            b.settings=b.json.Deserialize<Options>(b.json.Serialize(b.settings));b.settings.Validate();
            Check(b.settings.Bookmarks.Count==4,"rejected invalid value");
            b.settings.Bookmarks.Add(new Bookmark{App="telegram",Label="Канал",Value="@project_news"});
            b.settings.Bookmarks.Add(new Bookmark{App="chatgpt",Label="Проверка кода",Value="Проверь код."});
            b.settings.FavoriteIds=b.catalog.Where(x=>new[]{"Google Chrome","Telegram","Spotify","ChatGPT","Проводник","Калькулятор","Steam","Параметры","Paint","Terminal","Терминал"}.Contains(x.Name)).Take(8).Select(x=>x.Id).ToList();
            b.Build();
            ClickByName(b,"chatgpt","Перевод");
            canvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            Check(canvas.Children.OfType<TextBox>().First().Text=="Переведи на русский язык следующий текст.","template text");
            b.editor.Close();
            Snapshot(appSurface,Path.Combine(dir,"shortcuts.png"));
            b.BookmarkEditor("telegram",b.settings.Bookmarks.First(x=>x.App=="telegram"));
            canvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            var remove=canvas.Children.OfType<Button>().First(t=>AutomationProperties.GetName(t)=="Удалить");
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(b.settings.Bookmarks.Count==6,"require confirmation");
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(b.settings.Bookmarks.Count==5,"removed");
            log.Add("PASS bookmarks for 4 services, validation, local prompt editor and confirmed removal");
            log.Add("PASS 5 application cards, URL escaping, application matching and dialogs, no external launches");
            b.settings.Order=new List<string>{"favorites"};b.settings.Positions.Clear();b.settings.Front="";
            var demo=Enumerable.Range(1,13).Select(i=>new InstalledApps.Target{Name="Test App "+i,Path="WinDisDemo"+i}).ToList();
            b.MergeInstalled(demo);b.settings.FavoriteIds=demo.Take(12).Select(a=>a.Path).ToList();
            b.Build();b.Place("favorites",new Rect(20,20,225,124));
            for(int page=0;page<3;page++){
                Check(b.favoritePage==page,"favorites next page");
                for(int idx=1;idx<=4;idx++)ClickByName(b,"favorites","Test App "+(page*4+idx));
                ClickByName(b,"favorites","Следующие приложения");
            }
            Check(b.favoritePage==0,"favorites wrapping");ClickByName(b,"favorites","Предыдущие приложения");
            Check(b.favoritePage==2,"favorites back");ClickByName(b,"favorites","Настроить избранное");
            canvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            var search=canvas.Children.OfType<TextBox>().First();
            var items=canvas.Children.OfType<Canvas>().First();
            Check(items.Children.OfType<Button>().Count()==6,"picker viewport");
            search.Text="Test App 13";
            Action pick=()=>items.Children.OfType<Button>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pick();search.Text="Test App 12";pick();search.Text="Test App 13";pick();
            canvas.Children.OfType<Button>().First(t=>AutomationProperties.GetName(t)=="Сохранить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(b.settings.FavoriteIds.Count==12&&b.settings.FavoriteIds.Last()=="WinDisDemo13"&&b.favoritePage==0,"picker limit, filter and replace");
            log.Add("PASS all 12 favorite launch targets at minimum dimensions, wrap, six visible picker rows, search and replacement");
            b.settings.Order=new List<string>{"mixer"};b.settings.Positions.Clear();b.settings.Front="";
            b.audioApps=new List<WinDis.Controls.AppAudio.Session>{
                new WinDis.Controls.AppAudio.Session{Name="Spotify",Active=true,Level=67,Key="app:demo"},
                new WinDis.Controls.AppAudio.Session{Name="chrome",Active=true,Level=51,Key="app:browser"},
                new WinDis.Controls.AppAudio.Session{Name="Telegram",Level=20,Key="app:tg"},
                new WinDis.Controls.AppAudio.Session{Name="ChatGPT",Level=45,Key="app:assistant"}
            };
            b.Build();Check(!b.mixerPulse.IsEnabled,"no polling in tests");
            ClickByName(b,"mixer","Следующие приложения");Check(b.mixerStart>0,"audio pagination");
            b.Place("mixer",new Rect(0,0,350,253));
            ClickByName(b,"mixer","Выключить звук Telegram");
            Check(b.audioApps[2].Muted&&!b.audioApps[0].Muted,"mute one simulated session only");
            b.ApplyLevel(b.audioApps[0],76,null);
            Check(b.audioApps[0].Level==76&&b.audioApps[1].Level==51,"independent level");
            testHost.Width=appSurface.Width=384;testHost.Height=appSurface.Height=284;
            Snapshot(appSurface,Path.Combine(dir,"audio.png"));
            b.Toggle();Check(!b.mixerPulse.IsEnabled,"mixer dormant");b.Toggle();
            log.Add("PASS app volume card, independent simulated levels, mute, paging, disabled polling");
            string qa54=Path.Combine(root,"QA","v54");Directory.CreateDirectory(qa54);
            var browser=new ApplicationWindows.Entry{Browser="chrome",Exe="chrome",Path=@"C:\Test\chrome.exe",Pid=100};
            var secondTab=new ApplicationWindows.Entry{Browser="chrome"};
            Check(SeekPoint(-10,300)==0&&SeekPoint(224,0)==0&&SeekPoint(371,320)==1&&SeekPoint(167,334)==.5,"scrub clamp");
            Check(ChatOrigin("https://chatgpt.com/")&&ChatOrigin("https://chatgpt.com/c/abc")&&!ChatOrigin("http://chatgpt.com/")&&
                !ChatOrigin("https://chatgpt.com.example.org/")&&!ChatOrigin("https://chatgpt.com@foo.org/")&&
                !ChatOrigin("https://test@chatgpt.com/")&&!ChatOrigin("https://chatgpt.com:8443/"),"trusted chat origin only");
            Check(EmbedOrigin("https://www.youtube-nocookie.com/embed/abc")&&EmbedOrigin("https://www.youtube.com/embed/abc?start=12")&&
                !EmbedOrigin("https://www.youtube.com.example.org/embed/abc")&&!EmbedOrigin("http://youtube.com/embed/abc")&&
                !EmbedOrigin("https://youtube.com/")&&!EmbedOrigin("https://youtube.com/embed/"),"embedded host and video path only");
            ApplicationWindows.IdentifyMedia(secondTab,"ChatGPT: Chat, Work, Create & Code with AI - Google Chrome");
            Check(secondTab.Site=="chatgpt"&&secondTab.Media==""&&ChromePage(secondTab),"chat hint discards caption");
            Check(UniqueSite(new List<ApplicationWindows.Entry>{secondTab,secondTab},"chatgpt")==null,"reject ambiguous chat windows");
            ApplicationWindows.IdentifyMedia(secondTab,"Learn about ChatGPT - Google Chrome");
            Check(secondTab.Site=="","non-chat browser cleared");
            log.Add("PASS scrub clamp, ChatGPT HTTPS host, iframe origin, browser hint, ambiguous target rejection and tab change");
            ApplicationWindows.IdentifyMedia(browser,"(4) Видео • 2026 - YouTube - Google Chrome");
            Check(FindSite("chrome","Видео • 2026","",new[]{browser})=="youtube","YouTube exact title");
            Check(FindSite("msedge","Видео • 2026","",new[]{browser})==""&&FindSite("chrome","Видео","",new[]{browser})=="","wrong app and partial title rejected");
            ApplicationWindows.IdentifyMedia(secondTab,"Видео • 2026 | Spotify - Google Chrome");
            Check(FindSite("chrome","Видео • 2026","",new[]{browser,secondTab})=="ambiguous","ambiguous web player rejected");
            ApplicationWindows.IdentifyMedia(secondTab,"Artist • Track | Spotify — Chromium");
            Check(FindSite("chrome","Track","Artist",new[]{secondTab})=="spotify","web player artist and track");
            Check(ApplicationWindows.BrowserOf(@"C:\Test\Chrome.exe")=="chrome"&&ApplicationWindows.BrowserOf("msedge.exe")=="msedge","browser ID");
            Check(DraftAddress("@project_news","Привет & фото").EndsWith(Uri.EscapeDataString("Привет & фото"))&&
                  DraftAddress("@project_news","@abc").EndsWith("%20%40abc")&&DraftAddress("bad?user","hello")==null,"draft encoding");
            log.Add("PASS exact browser media, artist, source mismatch, conflicting sites and Telegram draft escaping");
            b.openApps=new List<ApplicationWindows.Entry>{
                new ApplicationWindows.Entry{Exe="chatgpt",Service="chatgpt",Pid=33,Path="ChatGPT.exe",Id="OpenAI.Codex_2p2nqsd0c76g0!App"},
                new ApplicationWindows.Entry{Exe="telegram",Service="telegram",Pid=34,Path="telegram.exe",Minimized=true,Unread=3},
                new ApplicationWindows.Entry{Exe="spotify",Service="spotify",Pid=35,Path="Spotify.exe"},
                browser};
            b.audioApps=new List<WinDis.Controls.AppAudio.Session>{
                new WinDis.Controls.AppAudio.Session{Name="Spotify",Active=true,Level=67,Key="app:demo",Pid=35},
                new WinDis.Controls.AppAudio.Session{Name="chrome",Active=true,Level=51,Key="app:browser",Pid=101,Path=browser.Path}};
            Check(b.LiveAudio(browser).Level==51&&b.LiveAudio(b.openApps[0])==null,"associate audio process with its app");
            b.settings.FavoriteIds.Clear();
            b.MergeInstalled(new[]{new InstalledApps.Target{Name="Google Chrome",Path="Chrome"},new InstalledApps.Target{Name="ChatGPT",Path="OpenAI.Codex_2p2nqsd0c76g0!App"}});
            Check(b.QuickApps().Length==2&&b.QuickApps()[0].Name=="ChatGPT"&&b.settings.FavoriteIds.Count==0,"automatic selection without storing");
            Check(b.RunningApp(new LocalApp{Id="Chrome"})==browser&&b.RunningApp(new LocalApp{Id="ChromeExtra"})==null,"installed app running");
            b.settings.Order=new List<string>{"activity","telegram","chatgpt"};b.settings.Front="";b.settings.Positions.Clear();
            b.settings.Bookmarks.Clear();
            testHost.Width=appSurface.Width=802;testHost.Height=appSurface.Height=365;
            b.Build();b.Place("activity",new Rect(0,0,391,320));b.Place("chatgpt",new Rect(404,0,355,155));b.Place("telegram",new Rect(404,165,355,155));
            CheckLayout(b);
            Snapshot(appSurface,Path.Combine(qa54,"live.png"));
            ClickByName(b,"activity","Выключить звук Spotify");
            Check(b.audioApps[0].Muted&&!b.audioApps[1].Muted,"mute mapped app");
            ClickByName(b,"chatgpt","Подготовить текст");
            canvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            Check(canvas.Children.OfType<Button>().Any(t=>AutomationProperties.GetName(t)=="Вставить без отправки"),"explicit composer action");
            b.editor.Close();
            var chromeChat=new ApplicationWindows.Entry{Browser="chrome",Exe="chrome",Site="chatgpt"};
            b.openApps.Add(chromeChat);
            b.Compose("chatgpt","Помоги составить план на день");
            canvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            Check(canvas.Children.OfType<Button>().Count(t=>AutomationProperties.GetName(t).Contains("без отправки"))==2,"web and native targets");
            Snapshot((FrameworkElement)b.editor.Content,Path.Combine(qa54,"composer.png"));
            b.editor.Close();b.openApps.Remove(chromeChat);
            ClickByName(b,"telegram","Открыть чат");
            canvas=(Canvas)((Viewbox)((Border)b.editor.Content).Child).Child;
            Check(canvas.Children.OfType<TextBox>().Count()==2,"telegram draft and username fields");b.editor.Close();
            b.Place("activity",new Rect(0,0,225,124));ClickByName(b,"activity","Следующие окна");Check(b.activityPage>0,"small activity page");
            b.Edit("activity");Snapshot((FrameworkElement)b.gallery.Content,Path.Combine(qa54,"gallery.png"));b.gallery.Close();
            log.Add("PASS active application routing, matching audio, native compose button, draft UI and compact activity pages");
            b.openApps.Clear();b.audioApps.Clear();
            testHost.Width=appSurface.Width=384;testHost.Height=appSurface.Height=284;
            var previousContext=System.Threading.SynchronizationContext.Current;
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
            try{
                b.photoTest=true;
                b.settings.Order=new List<string>{"photos"};b.settings.Front="";b.settings.Positions.Clear();b.Build();
                string first=Path.Combine(root,"Desktop","WinDis-Night.png"),second=Path.Combine(dir,"audio.png");
                var album=CleanAlbum(new[]{first,second,first,"file.jpg",@"\\example\test.png","https://example.com/abc.jpg",Path.Combine(root,"WinDis.exe")});
                Check(album.Count==2,"local images only");
                Check(CleanAlbum(Enumerable.Range(1,30).Select(i=>Path.Combine(root,"Desktop",i+".jpg"))).Count==24,"bounded album");
                b.Place("photos",new Rect(0,0,350,253));b.settings.Album=album;b.SyncPhoto();
                b.WaitForTestPhoto();
                Check(b.currentPhoto!=null&&b.currentPhoto.IsFrozen&&b.photoPath==first&&b.currentPhoto.PixelWidth==1024,"scaled frozen image");
                Snapshot(appSurface,Path.Combine(dir,"photos.png"));
                ClickByName(b,"photos","Следующее фото");b.WaitForTestPhoto();
                Check(b.photoPath==second&&b.photoIndex==1&&b.currentPhoto!=null,"next image");
                ClickByName(b,"photos","Предыдущее фото");b.StepPhoto(1);b.WaitForTestPhoto();
                Check(b.photoPath==second&&b.photoIndex==1,"latest image wins");
                b.TogglePhotoFit();Check(b.settings.FitPhoto,"fit photo");
                b.ToggleSlides();Check(b.Slides&&b.photoDue>DateTime.UtcNow.AddMinutes(4),"slide interval");
                b.Tick(b.photoDue.AddSeconds(1));b.WaitForTestPhoto();Check(b.photoPath==first,"slide advanced");
                b.Edit("photos");Snapshot((FrameworkElement)b.gallery.Content,Path.Combine(dir,"gallery-photos.png"));
                b.gallery.Close();
                b.Toggle();b.SyncPhoto();Check(b.currentPhoto==null&&!b.Slides,"no hidden frame or slideshow");
                b.settings.Album.Clear();b.Toggle();b.photoTest=false;
                log.Add("PASS local photo validation, limit, scaled background decode, rapid navigation, fit, slideshow and release when hidden");
            }finally{System.Threading.SynchronizationContext.SetSynchronizationContext(previousContext);}
            b.settings.Order=Names.Keys.ToList();b.settings.Positions.Clear();b.Build();
            foreach(var size in new[]{new Size(1340,640),new Size(1892,952),new Size(2532,1312)}){
                b.ArrangeCards(size.Width,size.Height);
                Check(b.HasCards&&b.bounds.Count==Names.Count,"missing card at "+size);CheckLayout(b);
            }
            b.MergeInstalled(new[]{new InstalledApps.Target{Name="Музыка",Path="SpotifyAB.SpotifyMusic_test!Spotify"},
                new InstalledApps.Target{Name="Telegram Desktop",Path="Telegram"},
                new InstalledApps.Target{Name="Telegram",Path="Telegram"}});
            Check(b.Installed("spotify")!=null&&b.Installed("telegram")!=null&&b.catalog.Count==2,"installed services and duplicate");
            log.Add("PASS installed application refresh, localized Spotify name and duplicates");
            testHost.Close();
            log.Add("PASS all "+Names.Count+" cards at 3 work area sizes, no overlaps");
        }
        File.WriteAllLines(Path.Combine(dir,"widget-coverage.txt"),log);
    }
}
