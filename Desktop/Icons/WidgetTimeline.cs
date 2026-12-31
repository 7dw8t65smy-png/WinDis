using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Media.Control;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

internal sealed partial class WidgetBoard {
    // All players share one clock. Reading Windows is event driven. Between
    // notifications a pulse only updates the text and fill of running players.
    sealed class Timeline {
        internal Session Source;
        internal Button Hit;
        internal Border Fill,Knob,Hint;
        internal TextBlock HoverTime;
        internal bool Scrubbing;
        internal double Fraction;
        internal TextBlock Elapsed,Total,Readout;
        internal double Start,Length,Current,Rate;
        internal DateTimeOffset Stamp;
        internal bool Running;
    }
    readonly Dictionary<string,Timeline> timelines=new Dictionary<string,Timeline>();
    readonly DispatcherTimer positionPulse=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
    static string DurationLabel(double seconds){
        var t=TimeSpan.FromSeconds(Math.Max(0,Math.Min(864000,seconds)));
        return t.TotalHours>=1?(int)t.TotalHours+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00"):t.Minutes+":"+t.Seconds.ToString("00");
    }
    void AddPosition(Canvas c,string key,Session source,double x,double y,double width,Brush ink,bool labels){
        var bar=new Timeline{Source=source,Fill=Bar(c,x,y,width,4,ink,0)};
        // A fixed hit area keeps pointer coordinates stable. Dragging previews
        // locally; only releasing the thumb sends one seek to the bound session.
        bar.Hit=At(c,new Button{Width=width,Height=16,Background=Brushes.Transparent,Template=FaceTemplate(16),
            Cursor=Cursors.Hand,IsEnabled=false},x,y-6);
        System.Windows.Automation.AutomationProperties.SetName(bar.Hit,"Перемотка");
        System.Windows.Automation.AutomationProperties.SetHelpText(bar.Hit,"Перетащите ползунок. Стрелки сдвигают на 5 секунд, Shift и стрелки — на 10.");
        if(source!=null)WireSeek(c,key,bar,x,y,width);
        if(labels){
            bar.Elapsed=At(c,Text("0:00",10,Sub,68),x,y+8);
            bar.Total=At(c,Text("0:00",10,Sub,68),x+width-68,y+8);bar.Total.TextAlignment=TextAlignment.Right;
        }
        timelines[key]=bar;
        SyncPosition(key);
    }
    static double SeekPoint(double local,double width){return width>0?Limit(local/width,0,1):0;}
    void WireSeek(Canvas c,string key,Timeline bar,double x,double y,double width){
        var knob=new TranslateTransform();var hint=new TranslateTransform();
        bar.Knob=At(c,new Border{Width=10,Height=10,Background=Ink,CornerRadius=new CornerRadius(5),
            RenderTransform=knob,IsHitTestVisible=false,Visibility=Visibility.Hidden},x-5,y-3);
        bar.HoverTime=Text("",11,Ink,66,true,true);
        bar.Hint=At(c,new Border{Width=66,Height=23,CornerRadius=new CornerRadius(11),Background=Solid("#F5202026"),
            Child=bar.HoverTime,IsHitTestVisible=false,Visibility=Visibility.Hidden,RenderTransform=hint},x,y-28);
        bar.HoverTime.VerticalAlignment=VerticalAlignment.Center;
        var hit=bar.Hit;
        Action hide=()=>{bar.Knob.Visibility=bar.Hint.Visibility=Visibility.Hidden;};
        Action<double> previewAt=local=>{
            if(!hit.IsEnabled||bar.Length<=0){hide();return;}
            bar.Fraction=SeekPoint(local,width);
            double offset=bar.Fraction*width;
            knob.X=offset;hint.X=Limit(offset-33,0,width-66);
            string label=DurationLabel(bar.Fraction*bar.Length);
            if(bar.HoverTime.Text!=label)bar.HoverTime.Text=label;
            bar.Knob.Visibility=bar.Hint.Visibility=Visibility.Visible;
            if(bar.Scrubbing)bar.Fill.Width=offset;
        };
        hit.MouseLeave+=delegate{if(!bar.Scrubbing)hide();};
        hit.MouseMove+=(s,e)=>previewAt(e.GetPosition(hit).X);
        hit.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(hit.IsEnabled&&hit.CaptureMouse()){bar.Scrubbing=true;previewAt(e.GetPosition(hit).X);e.Handled=true;}
        };
        hit.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!bar.Scrubbing)return;
            e.Handled=true;
            double fraction=SeekPoint(e.GetPosition(hit).X,width);
            bar.Scrubbing=false;
            hit.ReleaseMouseCapture();hide();Seek(key,bar,fraction);
        };
        hit.LostMouseCapture+=delegate{
            if(!bar.Scrubbing)return;
            bar.Scrubbing=false;hide();PositionTick(null,null);
        };
        hit.IsEnabledChanged+=delegate{if(!hit.IsEnabled)hide();};
        hit.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape&&bar.Scrubbing){hit.ReleaseMouseCapture();e.Handled=true;return;}
            if(bar.Scrubbing||!hit.IsEnabled)return;
            int seconds=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?10:5;
            if(e.Key==Key.Left||e.Key==Key.Right){SkipBy(key,e.Key==Key.Left?-seconds:seconds);e.Handled=true;}
            else if(e.Key==Key.Home||e.Key==Key.End){Seek(key,bar,e.Key==Key.Home?0:1);e.Handled=true;}
        };
    }
    void RemovePosition(string key){
        if(timelines.Remove(key))PositionTick(null,null);
    }
    void SyncPosition(string key){
        Timeline bar;
        if(!timelines.TryGetValue(key,out bar))return;
        bar.Running=false;bar.Length=0;bool enabled=false;
        if(bar.Source!=null)try{
            var info=bar.Source.GetTimelineProperties();
            var state=bar.Source.GetPlaybackInfo();
            double len=(info.EndTime-info.StartTime).TotalSeconds;
            if(len>0&&len<=864000){
                bar.Length=len;bar.Start=info.StartTime.TotalSeconds;
                bar.Stamp=info.LastUpdatedTime;
                bar.Rate=state.PlaybackRate??1;
                bar.Current=info.Position.TotalSeconds-bar.Start;
                bar.Running=state.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                enabled=state.Controls.IsPlaybackPositionEnabled;
            }
        }catch{bar.Length=0;}
        bar.Hit.IsEnabled=enabled&&bar.Length>0;
        if(bar.Length==0){
            bar.Fill.Width=0;
            if(bar.Elapsed!=null)bar.Elapsed.Text=bar.Total.Text=bar.Source==null?"0:00":"";
        }
        PositionTick(null,null);
    }
    void PositionTick(object sender,EventArgs e){
        bool running=false;
        if(!disposed&&HasCards){
            var now=DateTimeOffset.UtcNow;
            foreach(var pair in timelines){
                var bar=pair.Value;
                if(bar.Length<=0||!tiles.ContainsKey(pair.Key))continue;
                double n=bar.Current;
                if(bar.Running&&bar.Stamp.Year>1970)n+=Math.Max(0,(now-bar.Stamp).TotalSeconds)*bar.Rate;
                n=Limit(n,0,bar.Length);
                if(bar.Elapsed!=null){bar.Elapsed.Text=DurationLabel(n);bar.Total.Text=DurationLabel(bar.Length);}
                if(bar.Readout!=null)bar.Readout.Text=DurationLabel(n)+"  /  "+DurationLabel(bar.Length);
                if(!bar.Scrubbing)bar.Fill.Width=n/bar.Length*bar.Hit.Width;
                running|=bar.Running&&n<bar.Length&&bar.Rate>0;
            }
        }
        if(!test&&running){if(!positionPulse.IsEnabled)positionPulse.Start();}
        else positionPulse.Stop();
    }
    async void Seek(string key,Timeline bar,double fraction){
        Timeline current;
        if(test||disposed||!bar.Hit.IsEnabled||bar.Source==null||bar.Length<=0||
            !timelines.TryGetValue(key,out current)||bar!=current)return;
        try{
            var pos=TimeSpan.FromSeconds(bar.Start+bar.Length*Limit(fraction,0,1));
            await Observe<bool>(bar.Source.TryChangePlaybackPositionAsync(pos.Ticks));
            if(!disposed&&timelines.TryGetValue(key,out current)&&bar==current)SyncPosition(key);
        }catch{if(!disposed)PositionTick(null,null);}
    }
}
