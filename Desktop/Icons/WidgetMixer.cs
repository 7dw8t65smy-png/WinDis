using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Audio=WinDis.Controls.AppAudio;

internal sealed partial class WidgetBoard {
    // Match the system mixer's application grouping. No endpoint routing queries
    // or audio processing in this card. COM objects stay on the worker thread.
    readonly DispatcherTimer mixerPulse=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(15)};
    List<Audio.Session> audioApps=new List<Audio.Session>();
    bool readingAudio,savingAudio,slidingVolume;
    DateTime lastMixer;
    string audioMessage="";
    int mixerStart;
    bool HasAudioCards{get{return InMusicActivity||AppInUse("mixer")||AppInUse("activity");}}
    void PaintAudio(){
        Paint("mixer");PaintActivity();
    }
    void SyncMixer(){
        if(test||!HasAudioCards){mixerPulse.Stop();audioApps.Clear();return;}
        if(!mixerPulse.IsEnabled){mixerPulse.Start();RefreshMixer(true);}
    }
    void OpenMixer(){
        if(test)return;
        try{
            var file=Path.Combine(root,"ControlCenter","WinDis.ControlCenter.exe");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file,"--mixer"){UseShellExecute=false});
        }catch{audioMessage="Микшер недоступен";Paint("mixer");}
    }
    static string AppTitle(Audio.Session app){
        switch(app.Name.ToLowerInvariant()){
            case "chrome":return "Google Chrome";
            case "msedge":return "Microsoft Edge";
            case "firefox":return "Firefox";
            case "music.ui":return "Музыка";
            default:return app.Name;
        }
    }
    static bool SameApps(List<Audio.Session> a,List<Audio.Session> b){
        if(a.Count!=b.Count)return false;
        for(int i=0;i<a.Count;i++){
            var x=a[i];var y=b[i];
            if(x.Key!=y.Key||x.Pid!=y.Pid||x.Started!=y.Started||x.Muted!=y.Muted||x.Level!=y.Level||x.Active!=y.Active)return false;
        }
        return true;
    }
    async void RefreshMixer(bool hover){
        if(!HasAudioCards||test||readingAudio||savingAudio||slidingVolume||Dragging)return;
        if(!IsVisible||(!hover&&AppInUse("mixer")&&tiles["mixer"].IsMouseOver))return;
        if(hover&&(DateTime.UtcNow-lastMixer).TotalSeconds<2)return;
        readingAudio=true;
        try{
            var apps=await Task.Run(()=>Audio.Read(true).Apps.Where(i=>i.Level>=0)
                .OrderByDescending(i=>i.Active).ThenBy(i=>i.Name).ToList());
            if(!HasAudioCards||savingAudio||slidingVolume||Dragging)return;
            lastMixer=DateTime.UtcNow;
            if(audioMessage==""&&SameApps(audioApps,apps))return;
            audioApps=apps;audioMessage="";PaintAudio();
        }catch{
            if(HasAudioCards){audioMessage="Микшер недоступен";Paint("mixer");}
        }finally{readingAudio=false;}
    }
    async void ApplyLevel(Audio.Session app,int? level,bool? mute){
        if(!HasAudioCards||savingAudio)return;
        savingAudio=true;
        try{
            if(!test)await Task.Run(()=>Audio.Volume(app,level,mute));
            if(level.HasValue)app.Level=level.Value;
            if(mute.HasValue)app.Muted=mute.Value;
            audioMessage="";
        }catch{audioMessage="Обновите список";}
        finally{savingAudio=false;}
        if(HasAudioCards&&!slidingVolume)PaintAudio();
    }
    void DrawFader(Canvas c,Audio.Session app,double x,double y,double width){
        var volume=At(c,Text(app.Level+"%",12,Sub,43),x+width+4,y-8);
        volume.TextAlignment=TextAlignment.Right;
        double usable=width-10;
        var fill=Bar(c,x,y,width,6,app.Muted?Sub:Ink,app.Level*.01);
        var knob=At(c,new Border{Background=Ink,CornerRadius=new CornerRadius(8),Width=14,Height=14},
            x-2+usable*app.Level*.01,y-4);
        var button=At(c,ActionButton("","Громкость "+AppTitle(app),()=>{},width,25),x,y-9);
        int next=app.Level;
        Action<double> preview=px=>{
            next=(int)Math.Round(Limit((px-5)/usable,0,1)*100);
            volume.Text=next+"%";SetLeft(knob,x-2+usable*next*.01);fill.Width=width*next*.01;
        };
        button.PreviewMouseLeftButtonDown+=(s,e)=>{
            e.Handled=true;
            if(savingAudio||slidingVolume||!button.CaptureMouse())return;
            slidingVolume=true;preview(e.GetPosition(button).X);
        };
        button.PreviewMouseMove+=(s,e)=>{
            if(slidingVolume&&button.IsMouseCaptured)preview(e.GetPosition(button).X);
        };
        button.LostMouseCapture+=delegate{
            if(slidingVolume){slidingVolume=false;preview(5+usable*app.Level*.01);}
        };
        button.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!slidingVolume||!button.IsMouseCaptured)return;
            e.Handled=true;preview(e.GetPosition(button).X);
            slidingVolume=false;button.ReleaseMouseCapture();
            if(app.Level!=next)ApplyLevel(app,next,null);
        };
    }
    void MixerCard(Canvas c,double w,double h){
        At(c,Text(audioMessage==""?"Звук приложений":audioMessage,15,Ink,w-123,false,true),16,13);
        IconControl(c,"\uE72C","Обновить список",()=>{lastMixer=DateTime.MinValue;RefreshMixer(true);},w-79,9,28,GrayGlass,13);
        IconControl(c,"\uE8A7","Открыть микшер",OpenMixer,w-45,9,28,GrayGlass,13);
        if(audioApps.Count==0){
            var empty=At(c,Text("Включите звук в приложении и нажмите «Обновить список».",13,Sub,w-38),17,h*.48-24);
            empty.TextWrapping=TextWrapping.Wrap;
            At(c,ActionButton("Открыть микшер","Микшер",OpenMixer,147,31,GrayGlass,13),16,h-47);
            return;
        }
        int count=Math.Max(1,(int)((h-54)/45));
        bool overflow=audioApps.Count>count;
        if(overflow)count=Math.Max(1,(int)((h-78)/45));
        else mixerStart=0;
        if(mixerStart>=audioApps.Count)mixerStart=0;
        int idx=0;
        foreach(var app in audioApps.Skip(mixerStart).Take(count)){
            double y=45+idx*45;
            string name=AppTitle(app);
            IconControl(c,app.Muted?"\uE74F":app.Level<=30?"\uE993":"\uE767",
                (app.Muted?"Включить звук ":"Выключить звук ")+name,()=>ApplyLevel(app,null,!app.Muted),
                14,y+3,33,app.Muted?Blue:GrayGlass,16);
            At(c,Text(name,12,app.Active?Ink:Sub,w-76,false,true),57,y);
            DrawFader(c,app,58,y+25,w-123);
            idx++;
        }
        if(overflow){
            int end=mixerStart+idx;
            At(c,Text((mixerStart+1)+"–"+end+" из "+audioApps.Count,12,Sub,117),17,h-33);
            At(c,ActionButton(end>=audioApps.Count?"К началу":"Дальше","Следующие приложения",()=>{
                mixerStart=end<audioApps.Count?end:0;Paint("mixer");
            },97,26,GrayGlass,12),w-115,h-40);
        }
    }
}
