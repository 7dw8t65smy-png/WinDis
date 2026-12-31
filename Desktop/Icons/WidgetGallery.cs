using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;

internal sealed partial class WidgetBoard {
    Window gallery;
    Action<string> selectCard;
    static ControlTemplate fieldTemplate;
    static ControlTemplate EditorTemplate(){
        if(fieldTemplate!=null)return fieldTemplate;
        var edge=new FrameworkElementFactory(typeof(Border));
        edge.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));
        edge.SetValue(Border.BorderThicknessProperty,new Thickness(1));
        foreach(var property in new[]{Border.BackgroundProperty,Border.BorderBrushProperty}){
            edge.SetBinding(property,new System.Windows.Data.Binding(property.Name){
                RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        }
        var editor=new FrameworkElementFactory(typeof(ScrollViewer),"PART_ContentHost");
        editor.SetValue(FocusableProperty,false);
        edge.AppendChild(editor);
        var focus=new Trigger{Property=IsKeyboardFocusWithinProperty,Value=true};
        focus.Setters.Add(new Setter(Border.BorderBrushProperty,Solid("#FF65A9FF")));
        fieldTemplate=new ControlTemplate(typeof(TextBox)){VisualTree=edge};
        fieldTemplate.Triggers.Add(focus);
        return fieldTemplate;
    }
    static TextBox Field(string text,int limit,double width){
        return new TextBox{Text=text,MaxLength=limit,Padding=new Thickness(10,6,9,6),Height=34,Width=width,
            Foreground=Ink,Background=Solid("#993E3E48"),CaretBrush=Ink,Template=EditorTemplate(),
            FontFamily=new FontFamily("Segoe UI"),FontSize=14,VerticalContentAlignment=VerticalAlignment.Center};
    }
    static readonly string[] GalleryTips={
        "Выберите день для записи. Колёсико мыши листает месяцы.",
        "Введите город. В широком виде появится прогноз на пять дней.",
        "Щелчок по циферблату переключает цифровой и аналоговый вид.",
        "Нажмите на время, чтобы задать минуты и секунды.",
        "Кнопка на обложке закрепляет любой плеер из списка Windows. Щелчок по фону открывает файл.",
        "Щелчок открывает системный диск в Finder.",
        "Нажмите на заметку для быстрого редактирования на столе.",
        "Выберите часовой пояс для второго циферблата.",
        "Задайте дату и время. Без даты дело останется в списке без уведомления.",
        "Загрузка процессора и памяти. Нажмите для открытия диспетчера задач.",
        "Заряд и питание компьютера. Нажмите для открытия настроек питания.",
        "Колёсико листает фото. Щелчок по одному снимку переключает масштаб.",
        "Плеер Spotify выбирается автоматически. Веб-плеер можно привязать вручную.",
        "Запустите видео в браузере. Потяните ползунок для перемотки. Увеличьте виджет, чтобы перейти на 10 секунд вперёд или назад.",
        "Подготовьте черновик по @имени. Сообщение отправляется вручную в Telegram.",
        "Нажмите «Написать» или выберите шаблон. Вставьте черновик в пустое поле приложения или во вкладку chatgpt.com.",
        "Выберите до 12 программ. Листайте страницы стрелками или колёсиком.",
        "Звук отдельно для каждой программы. Нажмите динамик, чтобы выключить звук, или потяните ползунок.",
        "Открытые окна появляются автоматически. Нажмите имя для перехода, значок справа для управления окном или звуком."
    };
    public void Edit(string key){
        if(gallery!=null){if(!test)gallery.Activate();if(selectCard!=null&&key!=null&&Names.ContainsKey(key))selectCard(key);return;}
        var work=SystemParameters.WorkArea;
        double scale=Math.Min(1,Math.Min((work.Width-24)/784,(work.Height-36)/622));
        var win=gallery=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=true,Title="Виджеты WinDis",
            Width=784*scale,Height=622*scale,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,FontFamily=new FontFamily("Segoe UI")};
        var c=new Canvas{Width=782,Height=620};
        var panel=new Border{BorderBrush=Rim,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(27),
            Background=Liquid.Panel,Child=new Viewbox{Child=c}};
        win.Content=panel;
        var preview=new WidgetBoard(root,true);
        win.Closed+=delegate{selectCard=null;preview.Dispose();gallery=null;galleryStatus=null;SyncDiscovery();};
        win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)win.Close();};
        var header=At(c,new Border{Width=748,Height=57,Background=Brushes.Transparent},8,1);
        header.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)win.DragMove();};
        var title=At(c,Text("Виджеты",22,Ink,330,false,true),24,14);title.IsHitTestVisible=false;
        IconControl(c,"\uE711","Закрыть без сохранения",win.Close,730,15,29,GrayGlass,12);
        At(c,new Border{Width=230,Height=487,Background=Solid("#55080913"),CornerRadius=new CornerRadius(20)},15,59);
        var filter=At(c,Field("",40,201),29,72);filter.ToolTip="Поиск виджетов";
        var hint=At(c,Text("Поиск виджетов",13,Sub,170),41,80);hint.IsHitTestVisible=false;
        var list=new StackPanel{Width=197};
        var scroller=At(c,new ScrollViewer{Width=215,Height=380,Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled},22,154);
        var thumb=At(c,new Border{Width=4,Height=98,CornerRadius=new CornerRadius(2),Background=Solid("#66FFFFFF"),IsHitTestVisible=false},233,154);
        scroller.ScrollChanged+=delegate{thumb.Visibility=scroller.ScrollableHeight>0?Visibility.Visible:Visibility.Hidden;
            thumb.Height=Math.Max(30,380*scroller.ViewportHeight/Math.Max(1,scroller.ExtentHeight));
            SetTop(thumb,154+(380-thumb.Height)*scroller.VerticalOffset/Math.Max(1,scroller.ScrollableHeight));};
        var enabled=settings.Order.ToList();
        var tints=new System.Collections.Generic.Dictionary<string,int>(settings.Tints);
        string selected=key!=null&&Names.ContainsKey(key)?key:"month",chosen=settings.Style;
        bool right=settings.Right,reset=false,align=settings.Snap;
        int size=settings.Size;
        string[] glyphs={"\uE787","\uE706","\uE823","\uE916","\uE8D6","\uEDA2","\uE70B","\uE909","\uE9D5","\uE9D9","\uEBA4","\uEB9F","\uE8D6","\uE768","\uE724","\uE8BD","\uECAA","\uE767","\uE8A7"};
        var brushes=new[]{Red,Blue,Ink,Warm,Red,Blue,Gold,Blue,Blue,Green,Green,Red,Green,Red,Blue,Ink,Gold,Blue,Accent};
        var rows=new System.Collections.Generic.Dictionary<string,Border>();
        var marks=new System.Collections.Generic.Dictionary<string,Button>();
        var picture=At(c,new Border{Width=487,Height=204,CornerRadius=new CornerRadius(19),Background=Night},265,103);
        try{
            var wp=new BitmapImage();wp.BeginInit();wp.DecodePixelWidth=584;wp.CacheOption=BitmapCacheOption.OnLoad;
            wp.UriSource=new Uri(Path.Combine(root,"Desktop","WinDis-Night.png"));wp.EndInit();wp.Freeze();
            picture.Background=new ImageBrush(wp){Stretch=Stretch.UniformToFill};
        }catch{}
        var content=At(c,new Canvas{Width=487,Height=204,IsHitTestVisible=false},265,103);
        var heading=At(c,Text("",20,Ink,259,false,true),269,62);
        var tip=At(c,Text("",13,Sub,483),268,317);tip.TextWrapping=TextWrapping.Wrap;
        var contextual=At(c,new Canvas{Width=488,Height=72},265,354);
        var city=Field(settings.City,80,252);city.ToolTip="Город для погоды";
        var note=Field(settings.Note,500,473);note.Height=59;note.AcceptsReturn=true;
        note.TextWrapping=TextWrapping.Wrap;note.VerticalContentAlignment=VerticalAlignment.Top;
        note.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var sound=new CheckBox{Content="Со звуком",IsChecked=!settings.Quiet,Foreground=Ink,FontSize=14};
        var tones=new ComboBox{Width=186,Height=31,ItemsSource=new[]{"Напоминание","Подключение","Сообщение","Касание"},SelectedIndex=settings.Tone};
        var zones=TimeZoneInfo.GetSystemTimeZones().ToList();
        TimeZoneInfo chosenZone=zones.FirstOrDefault(z=>z.Id==settings.Zone)??TimeZoneInfo.Utc;
        var zonePicker=new ComboBox{ItemsSource=zones,DisplayMemberPath="DisplayName",SelectedItem=chosenZone,
            Width=471,Height=33,FontSize=13,MaxDropDownHeight=280};
        zonePicker.SelectionChanged+=delegate{chosenZone=zonePicker.SelectedItem as TimeZoneInfo??TimeZoneInfo.Utc;};
        bool analog=settings.Analog;
        bool fit=settings.FitPhoto,slides=settings.Slides;
        var album=settings.Album.ToList();
        BitmapSource sample=currentPhoto;
        string photoStatus="";
        int revision=0;
        win.Closed+=delegate{revision++;};
        bool loadingPhoto=false;
        string shownKey="";
        Action draw=null,show=null;
        Action<string> change=id=>{
            if(enabled.Contains(id))enabled.Remove(id);else enabled.Add(id);
            selected=id;show();
        };
        var toggle=At(c,ActionButton("","Добавить или убрать",()=>change(selected),169,31,Blue,13),582,61);
        var badges=new System.Collections.Generic.Dictionary<string,TextBlock>();
        int index=0;
        foreach(var pair in Names){
            string id=pair.Key;
            var row=new Canvas{Width=195,Height=38,Background=Brushes.Transparent};
            var outer=rows[id]=new Border{CornerRadius=new CornerRadius(11),Child=row,Width=195,Height=38};
            if(AppKey(id)&&id!="activity"&&id!="favorites"&&id!="mixer")AppBadge(row,id,6,8,22);else Symbol(row,glyphs[index],7,10,17,brushes[index]);index++;
            bool tag=AppKey(id)&&id!="favorites"&&id!="mixer";
            At(row,Text(id=="favorites"?"Избранное":pair.Value,13,Ink,tag?84:128),36,9);
            if(tag)badges[id]=At(row,Text("",10,Sub,45,true),117,12);
            var mark=marks[id]=At(row,ActionButton("",pair.Value,()=>change(id),25,25,GrayGlass),164,6);
            ((TextBlock)mark.Content).FontFamily=Symbols;
            row.Cursor=Cursors.Hand;row.MouseLeftButtonUp+=(s,e)=>{if(!e.Handled){selected=id;show();}};
            row.MouseEnter+=delegate{if(id!=selected)outer.Background=GrayGlass;};
            row.MouseLeave+=delegate{if(id!=selected)outer.Background=Brushes.Transparent;};
            outer.Tag=pair.Value;list.Children.Add(outer);
        }
        bool applications=AppKey(selected);
        Button basic=null,apps=null;
        Action applyFilter=()=>{
            hint.Visibility=filter.Text==""?Visibility.Visible:Visibility.Hidden;
            basic.Background=applications?GrayGlass:Solid("#FF505461");apps.Background=applications?Solid("#FF505461"):GrayGlass;
            foreach(var pair in rows){
                bool match=filter.Text.Trim()==""?AppKey(pair.Key)==applications:Names[pair.Key].IndexOf(filter.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0;
                pair.Value.Visibility=match?Visibility.Visible:Visibility.Collapsed;
            }
            scroller.ScrollToHome();
        };
        Action<bool> switchPanel=app=>{
            applications=app;filter.Text="";selected=app?"spotify":"month";applyFilter();show();if(app)RefreshApps(win,show);
        };
        basic=At(c,ActionButton("Система","Системные виджеты",()=>switchPanel(false),89,30,GrayGlass,12),29,115);
        apps=At(c,ActionButton("Приложения","Виджеты приложений",()=>switchPanel(true),109,30,GrayGlass,12),121,115);
        var empty=At(c,Text("Нет совпадений",13,Sub,192,true),31,212);empty.Visibility=Visibility.Hidden;
        var chips=new Border[TintNames.Length];
        filter.TextChanged+=delegate{
            applyFilter();var first=rows.FirstOrDefault(x=>x.Value.Visibility==Visibility.Visible).Key;
            empty.Visibility=first==null?Visibility.Visible:Visibility.Hidden;
            if(first!=null&&rows[selected].Visibility!=Visibility.Visible&&show!=null){selected=first;show();}
        };
        draw=()=>{
            int tint;tints.TryGetValue(selected,out tint);
            for(int i=0;i<chips.Length;i++)chips[i].BorderBrush=i==tint?Ink:Rim;
            preview.settings.Tints=tints;
            preview.settings.Style=chosen;preview.settings.Order=new System.Collections.Generic.List<string>{selected};
            preview.settings.Minutes=settings.Minutes;preview.settings.ExtraSeconds=settings.ExtraSeconds;
            preview.settings.Analog=analog;preview.settings.Zone=chosenZone.Id;preview.settings.Note=note.Text;
            preview.settings.Bookmarks=settings.Bookmarks;preview.settings.FavoriteIds=settings.FavoriteIds;preview.settings.Tasks=settings.Tasks;preview.settings.DayNotes=settings.DayNotes;
            preview.settings.Album=album;preview.settings.FitPhoto=fit;
            preview.photoIndex=album.SequenceEqual(settings.Album)?photoIndex:0;
            preview.photoPath=photoStatus;preview.currentPhoto=sample;
            preview.settings.City=settings.City;preview.place=place;preview.currentConditions=currentConditions;preview.temperature=temperature;
            preview.wind=wind;preview.description=description;preview.forecast=forecast;
            preview.track=track;preview.artist=artist;preview.artwork=artwork;
            preview.openApps=openApps;preview.catalog.Clear();preview.catalog.AddRange(catalog);
            preview.catalogStamp=catalogStamp;preview.recheckCache=DateTime.UtcNow.AddMinutes(1);
            preview.audioApps=audioApps;preview.usage=usage;preview.ram=ram;
            preview.settings.Size=100;preview.Build();preview.ArrangeCards(440,180);
            content.Children.Clear();
            double width=Wide(selected)?322:156;
            At(content,preview,(487-width)/2,24);
            if(!test&&shownKey!=selected)Reveal(preview.tiles[selected]);
            shownKey=selected;
        };
        show=()=>{
            if(applications||AppKey(selected))foreach(var badge in badges){
                string id=badge.Key;
                Channel channel;bool live=LiveService(id)!=null||(channels.TryGetValue(id,out channel)&&channel.Source!=null);
                bool page=BrowserPage(id)!=null;
                badge.Value.Foreground=live?Green:page?Accent:Sub;
                badge.Value.Text=id=="activity"?openApps.Count.ToString():live?"Активно":page?"Вкладка":Installed(id)!=null?"На ПК":"Веб";
            }
            foreach(string k in rows.Keys){
                bool on=enabled.Contains(k);
                ((TextBlock)marks[k].Content).Text=on?"\uE73E":"\uE710";
                marks[k].Background=on?Solid("#FF1479EC"):GrayGlass;
                rows[k].Background=k==selected?Solid("#393A8FFF"):Brushes.Transparent;
            }
            heading.Text=Names[selected];tip.Text=GalleryTips[Names.Keys.ToList().IndexOf(selected)];
            bool active=enabled.Contains(selected);
            ((TextBlock)toggle.Content).Text=active?"Убрать со стола":"Добавить на стол";
            toggle.Background=active?Fog:Solid("#FF197EED");
            contextual.Children.Clear();
            if(selected=="sky"){
                At(contextual,Text("Город для погоды",14,Ink,208,false,true),4,6);
                At(contextual,city,225,0);
                At(contextual,Text("Open-Meteo получает выбранный город и его координаты.",12,Sub,473),4,41);
            }else if(selected=="note")At(contextual,note,5,0);
            else if(selected=="world")At(contextual,zonePicker,6,6);
            else if(selected=="timer"||selected=="tasks"){
                At(contextual,sound,5,12);At(contextual,tones,133,4);
                At(contextual,Text("Общий сигнал для таймера и напоминаний.",12,Sub,454),5,43);
                At(contextual,ActionButton("Прослушать","Послушать сигнал",()=>{
                    if(test)return;
                    try{new System.Media.SoundPlayer(Path.Combine(root,"assets","sounds",AlertFiles[tones.SelectedIndex])).Play();}catch{}
                },130,32,Fog,13),345,4);
            }else if(selected=="clock"){
                var check=At(contextual,new CheckBox{Content="Аналоговые часы",Foreground=Ink,IsChecked=analog,FontSize=14},5,9);
                check.Click+=delegate{analog=check.IsChecked==true;draw();};
            }else if(selected=="photos"){
                At(contextual,ActionButton("Выбрать фото…","Выбрать фотографии",async ()=>{
                    if(test||loadingPhoto)return;
                    var dlg=new Microsoft.Win32.OpenFileDialog{Title="До 24 фотографий",Filter="Изображения|*.jpg;*.jpeg;*.png;*.bmp",
                        CheckFileExists=true,Multiselect=true,RestoreDirectory=true};
                    try{
                        if(dlg.ShowDialog(win)!=true)return;
                        var paths=CleanAlbum(dlg.FileNames);
                        if(paths.Count==0||dlg.FileNames.Length>AlbumLimit){
                            photoStatus="Выберите до 24 локальных изображений.";show();return;
                        }
                        int stamp=++revision;
                        loadingPhoto=true;photoStatus="Проверяем первое фото…";show();
                        var bitmap=await System.Threading.Tasks.Task.Run(()=>DecodePhoto(paths[0],512));
                        if(stamp!=revision)return;
                        if(bitmap==null){photoStatus="Файл недоступен. Выберите локальный снимок до 32 МБ.";return;}
                        sample=bitmap;album=paths;photoStatus="";
                        if(!enabled.Contains("photos"))enabled.Add("photos");
                    }catch{photoStatus="Не удалось открыть фото.";}
                    finally{loadingPhoto=false;if(gallery==win)show();}
                },143,30,GrayGlass,13),5,0);
                var fitButton=At(contextual,new CheckBox{Content="Вписать",IsChecked=fit,Foreground=Ink,FontSize=13},162,7);
                fitButton.Click+=delegate{fit=fitButton.IsChecked==true;draw();};
                var cycle=At(contextual,new CheckBox{Content="Каждые 5 мин",IsChecked=slides,Foreground=Ink,FontSize=13,IsEnabled=album.Count>1},251,7);
                cycle.Click+=delegate{slides=cycle.IsChecked==true;};
                if(album.Count>0)At(contextual,ActionButton("Очистить","Забыть выбор без удаления файлов",()=>{
                    revision++;sample=null;album.Clear();slides=false;photoStatus="";show();
                },91,29,GrayGlass,12),384,0);
                At(contextual,Text(photoStatus!=""?photoStatus:album.Count==0?"До 24 локальных файлов PNG, JPEG или BMP, до 32 МБ каждый.":"Выбрано фото "+album.Count+". Оригиналы остаются на диске.",12,Sub,478),5,40);
            }else if(selected=="activity"){
                At(contextual,Text("Открытых окон  "+openApps.Count,14,Ink,470,false,true),5,7);
                At(contextual,Text("Порядок окон сохраняется при переключении приложений.",13,Sub,478),5,32);
            }else if(selected=="mixer"){
                At(contextual,Text("Аудиосеансы Windows",14,Ink,458,false,true),5,7);
                At(contextual,Text("Вкладки одного браузера могут использовать общий звук.",13,Sub,467),5,32);
            }else if(AppKey(selected)){
                string context=selected=="favorites"?"Приложения Windows   ·   "+catalog.Count:LiveService(selected)!=null?"Приложение запущено":Installed(selected)==null?"Доступна веб-версия":"Установлено   ·   "+Installed(selected).Name;
                var page=BrowserPage(selected);
                Channel player;
                if(page!=null)context=(LiveService(selected)==null?"Открыта вкладка  ·  ":"Приложение и вкладка  ·  ")+PlayerLabel(page.Exe);
                if(channels.TryGetValue(selected,out player)&&player.Source!=null)
                    context=(player.Playing?"Сейчас играет":"Подключён плеер")+"  ·  "+PlayerLabel(SourceId(player.Source));
                At(contextual,Text(context,14,Ink,458,false,true),5,7);
                string help=selected=="favorites"?"Без закреплений список подбирается автоматически.":selected=="chatgpt"?"★ Закрепите до шести своих шаблонов запросов.":selected=="telegram"?"★ Закрепите чаты по @имени без доступа к переписке.":"★ Сохраните запросы для быстрого поиска.";
                At(contextual,Text(help,13,Sub,458),5,32);
            }else{
                var action=At(contextual,Text("Тяните за середину, чтобы переместить. Потяните за край или угол, чтобы изменить размер.",14,Ink,450),5,7);
                action.TextWrapping=TextWrapping.Wrap;
            }
            draw();
        };
        Action<string[],double,double,double,string,Action<string>> choices=(labels,x,y,w,active,select)=>{
            var strip=At(c,new StackPanel{Orientation=Orientation.Horizontal},x,y);
            foreach(string item in labels){
                string name=item;Button option=null;
                option=ActionButton(name,name,()=>{
                    foreach(Button other in strip.Children)other.Background=other==option?Solid("#FF505461"):GrayGlass;
                    select(name);
                },w,31,name==active?Solid("#FF505461"):GrayGlass,12);
                option.Margin=new Thickness(0,0,4,0);strip.Children.Add(option);
            }
        };
        SeparatorLine(c,267,424,484);
        At(c,Text("Оформление",14,Ink,118,false,true),269,441);
        choices(new[]{"Сумерки","Цветные","Графит","Слива"},389,435,87,chosen,v=>{chosen=v;draw();});
        At(c,Text("Сетка",14,Ink,100,false,true),269,482);
        choices(new[]{"85%","100%","115%"},389,476,57,size+"%",v=>{size=Int32.Parse(v.TrimEnd('%'));});
        choices(new[]{"Слева","Справа"},578,476,85,right?"Справа":"Слева",v=>{right=v=="Справа";});
        var snap=At(c,new CheckBox{Content="Привязка виджетов к краям",IsChecked=align,Foreground=Sub,FontSize=13},270,521);
        var resetButton=At(c,ActionButton("Вернуть на сетку","Сбросить позиции и размеры",()=>{},153,28,GrayGlass,12),594,514);
        resetButton.Click+=delegate{reset=!reset;((TextBlock)resetButton.Content).Text=reset?"Отменить сброс":"Вернуть на сетку";};
        At(c,Text("Тяните за край, чтобы изменить размер.",11,Sub,225),20,561);
        At(c,Text("Alt временно отключает привязку.",11,Sub,230),20,580);
        At(c,Text("Оттенок",14,Ink,111,false,true),269,572);
        for(int i=0;i<chips.Length;i++){
            int indexTint=i;
            var chip=chips[i]=new Border{BorderThickness=new Thickness(1.7),CornerRadius=new CornerRadius(14),
                Background=TintBrushes[i]??Night,Height=26,Width=26,Cursor=Cursors.Hand,ToolTip=TintNames[i]};
            if(i==0)chip.Child=Text("×",16,Sub,21,true);
            chip.MouseLeftButtonUp+=(o,e)=>{
                if(indexTint==0)tints.Remove(selected);else tints[selected]=indexTint;
                draw();e.Handled=true;
            };
            At(c,chip,352+i*34,566);
        }
        At(c,ActionButton("Готово","Сохранить",()=>{
            if(loadingPhoto)return;
            if(!settings.Album.SequenceEqual(album)){
                ClearPhoto();photoIndex=0;
            }
            settings.Album=album;settings.FitPhoto=fit;settings.Slides=slides;
            if(!enabled.Contains("photos"))ClearPhoto();
            settings.Hidden=false;settings.Order=enabled;settings.City=city.Text.Trim();settings.Note=note.Text.Trim();
            settings.Tints=tints;settings.Style=chosen;settings.Right=right;settings.Size=size;settings.Quiet=sound.IsChecked!=true;settings.Tone=Math.Max(0,tones.SelectedIndex);
            settings.Analog=analog;settings.Zone=chosenZone.Id;settings.Snap=snap.IsChecked==true;
            if(reset){settings.Positions.Clear();settings.Front="";}
            win.Close();Rebuild();
        },117,35,Solid("#FF1578E9"),14),635,562);
        zonePicker.SelectionChanged+=delegate{if(selected=="world")draw();};
        selectCard=id=>{
            applications=AppKey(id);filter.Text="";selected=id;applyFilter();show();rows[id].BringIntoView();if(applications)RefreshApps(win,show);
        };
        applyFilter();show();
        if(test){win.WindowStartupLocation=WindowStartupLocation.Manual;win.Left=win.Top=-30000;win.ShowInTaskbar=false;win.ShowActivated=false;}
        galleryStatus=()=>{if(gallery==win&&AppKey(selected))show();};
        win.Show();if(!test){win.Activate();SyncDiscovery();}if(applications)RefreshApps(win,show);
        rows[selected].BringIntoView();
        if(key=="sky"){city.Focus();city.SelectAll();}
        else if(key=="note")note.Focus();
        else if(key=="world")zonePicker.Focus();
        else filter.Focus();
        if(!test)Liquid.Pop(panel);
    }
    internal static int ProbeSources(string root,bool network){
        var app=new Application();
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        string folder=Path.Combine(root,"QA","v52");
        Directory.CreateDirectory(folder);
        string log=Path.Combine(folder,network?"open-meteo.txt":"media.txt");
        int code=2;
        using(var b=new WidgetBoard(root,true)){
            app.Startup+=async delegate{
                try{
                    if(network){
                        b.settings.City="Paris";b.probing=true;
                        b.ArrangeCards(1366,800);b.RefreshWeather(true);
                        for(int i=0;i<220&&b.request!=null;i++)await System.Threading.Tasks.Task.Delay(100);
                        File.WriteAllText(log,b.place+" "+b.temperature+" "+b.skyMessage);
                        if(b.temperature!="")code=0;
                    }else{
                        var media=await Observe<Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager>(
                            Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                        b.manager=media;media.CurrentSessionChanged+=b.CurrentChanged;b.ReadSession();
                        await System.Threading.Tasks.Task.Delay(400);
                        var count=await System.Threading.Tasks.Task.Run(()=>WinDis.Controls.AppAudio.Read(true).Apps.Count);
                        var apps=await InstalledApps.ReadAsync();if(apps.Count==0)throw new InvalidOperationException("Empty AppsFolder");
                        File.WriteAllText(log,"Connected="+(b.manager!=null)+" sessionPresent="+(b.session!=null)+" mixerRead=True apps="+count+" catalog="+apps.Count);
                        b.DetachMedia();code=0;
                    }
                }catch(Exception e){File.WriteAllText(log,e.ToString());}
                finally{app.Shutdown();}
            };
            app.Run();
        }
        return code;
    }
    static void Check(bool value,string label){if(!value)throw new InvalidOperationException(label);}
    static void Snapshot(FrameworkElement element,string name){
        element.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(element);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=File.Create(name))enc.Save(stream);
    }
    internal static void Test(string dir){
        string root=Path.GetFullPath(Path.Combine(dir,"..",".."));
        using(var b=new WidgetBoard(root,true)){
            var surface=new Canvas{Width=350,Height=520,Background=Solid("#FF171A30")};
            At(surface,b,14,14);
            b.ArrangeCards(1320,640);
            Check(b.HasCards&&b.tiles.Count==5&&b.Intersects(new Rect(0,0,91,92))&&!b.Intersects(new Rect(360,0,115,126)),"widget grid");
            Check(!b.pulse.IsEnabled&&b.request==null&&b.manager==null,"fixture isolation");
            b.settings.City="Тестовый город";b.ApplyReading("Тестовый город",new Reading{temperature_2m=-3,wind_speed_10m=12,weather_code=3});
            b.Paint("sky");
            surface.Measure(new Size(350,520));surface.Arrange(new Rect(0,0,350,520));Snapshot(surface,Path.Combine(dir,"board.png"));
            b.Adjust(94);Check(b.timerText.Text=="99:00","long timer");b.Adjust(-94);
            b.ToggleTimer();Check(b.Running,"start");
            var copy=b.json.Deserialize<Options>(b.json.Serialize(b.settings));copy.Validate();
            Check(Math.Abs((copy.End-b.settings.End).TotalSeconds)<1,"persist timer");
            b.ToggleTimer();Check(b.settings.Paused>0&&!b.Running,"pause");
            b.ToggleTimer();b.Tick(b.settings.End.AddSeconds(1));Check(b.finished&&!b.Running,"expire");
            b.ResetTimer();Check(b.Seconds(DateTime.UtcNow)==300,"reset");
            var normal=b.json.Deserialize<Options>(b.json.Serialize(b.settings));normal.Validate();
            Check(normal.End==DateTime.MinValue,"inactive time");
            b.Toggle();Check(!b.HasCards,"hide");
            b.settings.Order=Names.Keys.ToList();b.Toggle();b.settings.Right=true;
            b.ArrangeCards(1620,920);Check(b.bounds.Values.Min(r=>r.X)>600&&b.bounds.Count==Names.Count,"wide layout");
            foreach(var pair in b.bounds)Check(!b.bounds.Any(p=>p.Key!=pair.Key&&p.Value.IntersectsWith(pair.Value)),"overlap");
            b.ArrangeCards(500,210);Check(!b.HasCards,"crowded screen");
            b.Edit(null);Snapshot((FrameworkElement)b.gallery.Content,Path.Combine(dir,"gallery.png"));
            var existing=b.gallery;b.Edit("spotify");Check(b.gallery==existing,"preserved gallery");Snapshot((FrameworkElement)b.gallery.Content,Path.Combine(dir,"gallery-apps.png"));b.gallery.Close();
            b.ExerciseCards(dir);
        }
    }
}
