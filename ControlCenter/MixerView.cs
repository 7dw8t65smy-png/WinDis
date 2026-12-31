using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;
using System.IO;

namespace WinDis.Controls
{
    internal sealed class MixerWindow:Window
    {
        public MixerWindow(bool sample,bool picker){
            Ui.Basic(this);
            Title="WinDis — Микшер";
            Width=Math.Min(388,SystemParameters.WorkArea.Width-30);
            ShowInTaskbar=false;Topmost=true;SizeToContent=SizeToContent.Height;
            WindowStartupLocation=WindowStartupLocation.Manual;
            Top=SystemParameters.WorkArea.Top+14;Left=SystemParameters.WorkArea.Right-Width-14;
            var content=new MixerPane(ReturnToControl,sample,picker);
            Content=Ui.Module(content,new Thickness(12,13,12,10),26);
        }
        void ReturnToControl(){
            Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,"--control"){UseShellExecute=true});
            Close();
        }
    }

    internal sealed class MixerPane:StackPanel
    {
        readonly Action back;
        readonly bool demo;
        readonly TextBlock notice=Ui.Text("",12,Ui.Muted);
        readonly StackPanel rows=new StackPanel();
        readonly StackPanel header=new StackPanel();
        readonly ScrollViewer scroll;
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
        AppAudio.State state;
        string selected,stamp;
        bool loading,writing;
        int edits,revision;
        readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
        public static bool Snapshot;
        public MixerPane(Action returnToControl=null,bool sample=false,bool picker=false){
            back=returnToControl;demo=sample||Snapshot||SettingsAudit.Enabled;
            Children.Add(header);
            scroll=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};
            if(back!=null){
                scroll.MaxHeight=Math.Max(98,Math.Min(460,SystemParameters.WorkArea.Height-220));
                try{scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=(Style)System.Windows.Markup.XamlReader.Parse(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TrayScrollbar.xaml")));}catch{}
                Children.Add(scroll);
            }else{
                scroll.Content=null;Children.Add(rows);
            }
            notice.Margin=new Thickness(9,4,9,5);notice.Visibility=Visibility.Collapsed;
            Children.Add(notice);
            var windows=Ui.TextButton("Микшер Windows  ↗",delegate{Ui.NativeSettings("ms-settings:apps-volume",notice);},Brushes.Transparent);
            windows.Padding=new Thickness(10,7,10,7);windows.HorizontalAlignment=HorizontalAlignment.Center;Children.Add(windows);
            if(demo){
                state=Sample();selected=picker?state.Apps[0].Key:null;Draw();return;
            }
            rows.Children.Add(Ui.Text("Ищем приложения со звуком…",13,Ui.Muted));
            Loaded+=delegate{timer.Start();Refresh(true);};
            Unloaded+=delegate{timer.Stop();revision++;};
            timer.Tick+=delegate{if(!IsMouseCaptureWithin)Refresh(false);};
        }
        static AppAudio.State Sample(){
            var s=new AppAudio.State{DefaultId="speakers"};
            s.Devices.Add(new AppAudio.Output{Id="speakers",Name="Динамики (Realtek Audio)"});
            s.Devices.Add(new AppAudio.Output{Id="phones",Name="Наушники (Bluetooth)"});
            s.Devices.Add(new AppAudio.Output{Id="screen",Name="Монитор (HDMI)"});
            s.Apps.Add(new AppAudio.Session{Key="browser",Name="Браузер",Level=65,Preferred="phones",PlayingOn="phones",CanRoute=true,Active=true});
            s.Apps.Add(new AppAudio.Session{Key="music",Name="Медиаплеер",Level=42,Preferred="",PlayingOn="speakers",CanRoute=true,Active=true});
            s.Apps.Add(new AppAudio.Session{Key="mail",Name="Почта",Level=25,Muted=true,Preferred="screen",PlayingOn="screen",CanRoute=true});
            return s;
        }
        static TextBlock Line(string value,double size,Brush ink,bool bold=false){
            var t=Ui.Text(value,size,ink,bold);t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;return t;
        }
        static Button Symbol(int code,string tip,Action click,Brush ink=null){
            var b=Ui.Btn(Ui.Fluent(code,16,ink??Ui.Fore),click,Ui.B("#17FFFFFF"),15,6);
            b.Width=b.Height=30;b.ToolTip=tip;AutomationProperties.SetName(b,tip);return b;
        }
        void Note(string message,bool error=false){
            notice.Text=message??"";notice.Foreground=error?Ui.B("#FFB6A8"):Ui.Muted;
            notice.Visibility=String.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
        }
        static string Signature(AppAudio.State data){
            return data.DefaultId+"|"+String.Join("|",data.Devices.Select(x=>x.Id+x.Name))+"|"+
                String.Join("|",data.Apps.Select(x=>x.Key+":"+x.Pid+":"+x.Started+":"+x.Preferred+":"+x.PlayingOn+":"+x.Level+":"+x.Muted+":"+x.CanRoute));
        }
        async void Refresh(bool force){
            if(demo||loading||writing||edits!=0)return;
            loading=true;int version=revision;
            try{
                var next=await Task.Run(()=>AppAudio.Read());
                if(!IsLoaded||version!=revision||edits!=0||writing||IsMouseCaptureWithin)return;
                string hash=Signature(next);if(!force&&hash==stamp)return;
                state=next;stamp=hash;Draw();
            }catch{
                if(state==null){state=new AppAudio.State();Draw();}
                Note("Не удалось получить аудиосеансы. Откройте микшер Windows.",true);
            }finally{loading=false;}
        }
        void SelectApp(string key){
            if(writing)return;
            selected=key;Note("");Draw();if(back!=null)scroll.ScrollToTop();
        }
        void Draw(){
            header.Children.Clear();rows.Children.Clear();
            var app=state.Apps.FirstOrDefault(x=>x.Key==selected);
            if(app==null)selected=null;
            var heading=new DockPanel{Margin=new Thickness(4,0,4,12)};
            if(app!=null||back!=null){
                var prev=Symbol(0xE76B,"Назад",delegate{if(selected!=null)SelectApp(null);else if(back!=null)back();});
                prev.Margin=new Thickness(0,0,10,0);heading.Children.Add(prev);
            }
            var update=Symbol(0xE72C,"Обновить список",delegate{Note("");Refresh(true);});
            DockPanel.SetDock(update,Dock.Right);heading.Children.Add(update);
            var text=new StackPanel{Margin=new Thickness(0,0,6,0)};
            text.Children.Add(Line(app!=null?app.Name:back!=null?"Микшер":"Звук приложений",back!=null?18:16,Ui.Fore,true));
            var subtitle=Line(app!=null?"Устройство вывода":"По умолчанию · "+state.Label(state.DefaultId),12,Ui.Muted);
            subtitle.ToolTip=subtitle.Text;text.Children.Add(subtitle);heading.Children.Add(text);header.Children.Add(heading);
            if(state.Devices.Count==0){Hint("Нет доступных выходов","Подключите наушники или колонки.");return;}
            if(state.Apps.Count==0){Hint("Нет приложений со звуком","Включите воспроизведение в нужной программе. Она появится здесь автоматически.");return;}
            if(app!=null){
                if(!app.CanRoute){Hint("Выход недоступен","Используйте микшер Windows.");return;}
                Option(app,"","По умолчанию",state.Label(state.DefaultId),0xE770);
                foreach(var d in state.Devices)Option(app,d.Id,d.Name,null,0xE767);
                if(!String.IsNullOrEmpty(app.Preferred)&&!state.Devices.Any(d=>AppAudio.Equal(d.Id,app.Preferred)))
                    Note("Сохранённое устройство отключено. Выберите доступный выход.");
            }else{
                foreach(var item in state.Apps)rows.Children.Add(AppRow(item));
            }
        }
        void Hint(string title,string body){
            var content=new StackPanel();content.Children.Add(Ui.Text(title,14,Ui.Fore,true));
            var sub=Ui.Text(body,13,Ui.Muted);sub.Margin=new Thickness(0,4,0,0);content.Children.Add(sub);
            rows.Children.Add(Ui.Card(content));
        }
        void Option(AppAudio.Session app,string id,string name,string detail,int glyph){
            bool current=AppAudio.Equal(id,app.Preferred??"");
            var row=new DockPanel();
            var icon=Ui.Fluent(glyph,19,current?Ui.Accent:Ui.Muted);icon.Margin=new Thickness(0,0,12,0);row.Children.Add(icon);
            if(current){var check=Ui.Fluent(0xE73E,16,Ui.Accent);DockPanel.SetDock(check,Dock.Right);check.Margin=new Thickness(7,0,0,0);row.Children.Add(check);}
            var text=new StackPanel();text.Children.Add(Ui.Text(name,14,current?Ui.Accent:Ui.Fore,true));
            if(detail!=null)text.Children.Add(Ui.Text(detail,12,Ui.Muted));
            row.Children.Add(text);
            var option=Ui.Btn(row,delegate{if(current)SelectApp(null);else Choose(app,id);},current?Ui.B("#353E8AFF"):Ui.B("#16FFFFFF"),15,13);
            AutomationProperties.SetName(option,name+(current?" · выбрано":""));option.Margin=new Thickness(0,0,0,6);
            rows.Children.Add(option);
        }
        async void Choose(AppAudio.Session app,string id){
            if(writing)return;
            if(demo){app.Preferred=id;SelectApp(null);return;}
            revision++;writing=true;IsEnabled=false;Note("Переключаем выход…");
            try{
                await Task.Run(()=>AppAudio.Route(app,id));
                app.Preferred=id;selected=null;stamp=null;Draw();
                string dest=String.IsNullOrEmpty(id)?state.DefaultId:id;
                Note(!AppAudio.Equal(dest,app.PlayingOn)?"Выход сохранён. Если звук не переключился, перезапустите воспроизведение в приложении.":"Выход сохранён.");
            }catch(InvalidOperationException e){Note(e.Message,true);}
            catch{Note("Windows не приняла настройку. Попробуйте микшер Windows.",true);}
            finally{writing=false;IsEnabled=true;if(IsLoaded)Refresh(true);}
        }
        Image Artwork(AppAudio.Session app){
            ImageSource source;
            if(!icons.TryGetValue(app.Key,out source)){
                var image=TrayApps.Icon(new TrayApps.App{Id=app.Key,Name=app.Name,Path=app.Path,IconName=demo?app.Key:null},36);
                source=image.Source;
                if(source!=null)icons[app.Key]=source;
            }
            var img=new Image{Source=source,Width=36,Height=36,Margin=new Thickness(0,0,10,0)};
            RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);return img;
        }
        UIElement AppRow(AppAudio.Session app){
            var panel=new StackPanel();
            var line=new DockPanel();
            line.Children.Add(Artwork(app));
            var value=Line(app.Level<0?"":app.Level+"%",12,Ui.Muted);
            value.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
            var meta=new StackPanel();
            var label=Line(app.Name,14,Ui.Fore,true);label.ToolTip=app.Name;meta.Children.Add(label);
            var device=new DockPanel();
            var arrow=Ui.Fluent(0xE76C,11,Ui.Accent);arrow.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(arrow,Dock.Right);device.Children.Add(arrow);
            string current=!app.CanRoute?"Выбрать в Windows":String.IsNullOrEmpty(app.Preferred)?"По умолчанию":state.Label(app.Preferred);
            device.Children.Add(Line(current,12.5,Ui.Accent));meta.Children.Add(device);line.Children.Add(meta);
            var route=Ui.Btn(line,delegate{
                if(!app.CanRoute){Ui.NativeSettings("ms-settings:apps-volume",notice);return;}
                SelectApp(app.Key);
            },Brushes.Transparent,10,4);
            AutomationProperties.SetName(route,app.Name+" · устройство вывода · "+current);
            route.ToolTip="Выбрать выход · Сейчас: "+state.Label(app.PlayingOn);
            panel.Children.Add(route);
            if(app.Level>=0){
                var rail=new DockPanel{Margin=new Thickness(0,3,5,0)};
                Button mute=null;
                mute=Symbol(app.Muted?0xE74F:0xE995,app.Muted?"Включить звук":"Выключить звук",delegate{
                    if(writing)return;
                    bool next=!app.Muted;
                    mute.IsEnabled=false;
                    SetVolume(app,null,next,delegate{
                        app.Muted=next;mute.Content=Ui.Fluent(next?0xE74F:0xE995,16,next?Ui.Accent:Ui.Fore);
                        mute.ToolTip=next?"Включить звук":"Выключить звук";AutomationProperties.SetName(mute,(string)mute.ToolTip);
                    },delegate{mute.IsEnabled=true;});
                },app.Muted?Ui.Accent:Ui.Fore);
                mute.Background=Brushes.Transparent;rail.Children.Add(mute);
                var slider=Ui.MakeSlider(app.Level);slider.Margin=new Thickness(8,0,0,0);
                AutomationProperties.SetName(slider,"Громкость · "+app.Name);
                slider.VerticalAlignment=VerticalAlignment.Center;
                bool pending=false;
                int latest=app.Level;
                slider.ValueChanged+=async delegate{
                    latest=(int)slider.Value;value.Text=latest+"%";revision++;
                    if(pending)return;
                    pending=true;edits++;
                    try{
                        int sent;
                        do{
                            await Task.Delay(40);
                            sent=latest;
                            if(!demo)await Task.Run(()=>AppAudio.Volume(app,sent,null));
                            app.Level=sent;
                        }while(latest!=sent);
                    }catch{stamp=null;Note("Сеанс изменился. Обновите список приложений.",true);}
                    finally{edits--;pending=false;}
                };
                rail.Children.Add(slider);panel.Children.Add(rail);
            }
            var frame=Ui.Card(panel,18,new Thickness(9,7,9,6));
            frame.Background=Ui.B("#16FFFFFF");frame.Margin=new Thickness(0,0,0,7);return frame;
        }
        async void SetVolume(AppAudio.Session app,int? level,bool? muted,Action apply,Action finish){
            edits++;revision++;
            try{
                if(!demo)await Task.Run(()=>AppAudio.Volume(app,level,muted));
                apply();
            }catch{stamp=null;Note("Сеанс изменился. Обновите список приложений.",true);}
            finally{edits--;if(finish!=null)finish();}
        }
    }
}
