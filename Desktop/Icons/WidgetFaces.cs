using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path=System.IO.Path;

internal sealed partial class WidgetBoard {
    static readonly Brush Red=Solid("#FFFF6864"),Green=Solid("#FF4BD884"),GrayGlass=Solid("#20FFFFFF");
    static readonly Brush Gold=Solid("#FFFFCA46"),Blue=Solid("#FF5DB1FF");
    static readonly FontFamily Symbols=new FontFamily("Segoe Fluent Icons");
    static readonly FontFamily Figures=new FontFamily("Segoe UI Variable Display, Segoe UI");
    const double TwoPi=2*Math.PI;
    void Paint(string key){
        Border b;Canvas host;
        if(!tiles.TryGetValue(key,out b)||!hosts.TryGetValue(key,out host))return;
        double w=b.Width-2,h=b.Height-2;
        double scale=Math.Max(.42,Math.Min(1.48,Math.Min(w/(Wide(key)?278:154),h/154)));
        if(key=="tasks"||AppKey(key))scale=Math.Min(scale,1);
        // Reflow to logical bounds. Only small and very tall cards need uniform font scaling.
        double width=w/scale,height=h/scale;
        if(key=="timer"&&host.Children.Count==1){
            var existing=(Canvas)host.Children[0];
            var reflow=existing.Tag as Action<double,double>;
            if(reflow!=null){
                existing.Width=width;existing.Height=height;
                var zoom=existing.RenderTransform as ScaleTransform;
                if(zoom==null)existing.RenderTransform=zoom=new ScaleTransform();
                zoom.ScaleX=zoom.ScaleY=scale;
                reflow(width,height);return;
            }
        }
        Canvas c=new Canvas{Width=width,Height=height,ClipToBounds=true,Background=Brushes.Transparent};
        switch(key){
            case "month":Calendar(c,width,height);break;
            case "clock":Clock(c,width,height,false);break;
            case "world":Clock(c,width,height,true);break;
            case "timer":TimerCard(c,width,height);break;
            case "sky":Weather(c,width,height);break;
            case "music":Player(c,width,height);break;
            case "note":Note(c,width,height);break;
            case "disk":Storage(c,width,height);break;
            case "tasks":Reminders(c,width,height);break;
            case "system":SystemCard(c,width,height);break;
            case "battery":Battery(c,width,height);break;
            case "photos":PhotoFace(c,width,height,scale);break;
            default:if(AppKey(key))AppCard(c,width,height,key);break;
        }
        if(Math.Abs(scale-1)>.0001)c.RenderTransform=new ScaleTransform(scale,scale);
        host.Children.Clear();host.Children.Add(c);
    }
    static TextBlock Figure(Canvas c,string value,double x,double y,double width,double size,Brush ink,bool center=false){
        var label=At(c,Text(value,size,ink,width,center),x,y);
        label.FontFamily=Figures;label.FontWeight=FontWeights.Light;
        System.Windows.Documents.Typography.SetNumeralAlignment(label,FontNumeralAlignment.Tabular);return label;
    }
    static TextBlock Symbol(Canvas c,string glyph,double x,double y,double size,Brush color){
        var block=At(c,Text(glyph,size,color,size*1.35,true),x,y);block.FontFamily=Symbols;return block;
    }
    static Button IconControl(Canvas c,string label,string tip,Action run,double x,double y,double size,Brush back=null,double font=17,Brush ink=null){
        var b=At(c,ActionButton(label,tip,run,size,size,back,font),x,y);
        var t=(TextBlock)b.Content;t.FontFamily=Symbols;t.Foreground=ink??Ink;t.FontWeight=FontWeights.Normal;
        return b;
    }
    static Geometry PlayerShape(string value){
        var shape=Geometry.Parse(value);shape.Freeze();return shape;
    }
    static readonly Geometry PlayShape=PlayerShape("M2,2 Q2,-1 5,0.6 L18,8.2 Q21,10 18,11.8 L5,19.4 Q2,21 2,18 Z");
    static readonly Geometry PauseShape=PlayerShape("M1,1 Q1,0 2,0 H6 Q7,0 7,1 V19 Q7,20 6,20 H2 Q1,20 1,19 Z M12,1 Q12,0 13,0 H17 Q18,0 18,1 V19 Q18,20 17,20 H13 Q12,20 12,19 Z");
    static readonly Geometry SkipShape=PlayerShape("M0,2 Q0,0 2,1 L11,7 L11,2 Q11,0 13,1 L23,8 Q25,9 23,10 L13,17 Q11,18 11,16 V11 L2,17 Q0,18 0,16 Z");
    static Button PlayerButton(Canvas c,int direction,bool playing,string hint,Action run,double x,double y,double size,Brush back,double icon){
        var button=At(c,ActionButton("",hint,run,size,size,back),x,y);
        var mark=new System.Windows.Shapes.Path{
            Data=direction!=0?SkipShape:playing?PauseShape:PlayShape,
            Width=icon,Height=icon,Stretch=Stretch.Uniform,Fill=Ink,IsHitTestVisible=false,
            RenderTransformOrigin=new Point(.5,.5)
        };
        if(direction<0)mark.RenderTransform=new ScaleTransform(-1,1);
        else if(direction==0&&!playing)mark.Margin=new Thickness(2,0,0,0);
        button.Content=mark;return button;
    }
    static void SeparatorLine(Canvas c,double x,double y,double w){
        At(c,new Border{Width=w,Height=1,Background=GrayGlass,IsHitTestVisible=false},x,y);
    }
    static Border Bar(Canvas c,double x,double y,double width,double height,Brush color,double ratio){
        At(c,new Border{CornerRadius=new CornerRadius(height/2),Width=width,Height=height,Background=GrayGlass},x,y);
        return At(c,new Border{CornerRadius=new CornerRadius(height/2),Width=width*Limit(ratio,0,1),Height=height,Background=color},x,y);
    }
    static string DayKey(DateTime day){return day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    string DayNote(DateTime day){string note;return settings.DayNotes.TryGetValue(DayKey(day),out note)?note:"";}
    void StepMonth(int amount){
        monthOffset=Math.Max(-120,Math.Min(120,monthOffset+amount));Paint("month");
    }
    void Calendar(Canvas c,double w,double h){
        var today=DateTime.Today;
        var month=new DateTime(today.Year,today.Month,1).AddMonths(monthOffset);
        bool wide=w>=277;
        double pane=wide?Math.Min(215,w*.45):0,mx=pane,available=w-pane;
        double areaHeight=wide?h:(h>224?h-66:h);
        if(wide){
            At(c,Text(today.ToString("dddd",Russian).ToUpper(Russian),11,Red,pane-20,false,true),15,13);
            Figure(c,today.Day.ToString(),13,21,pane-19,51,Ink);
            At(c,Text(today.ToString("d MMMM",Russian),13,Ink,pane-17,false,true),16,87);
            var line=At(c,Text(DayNote(today)==""?"Добавить запись":DayNote(today),12,Sub,pane-23),16,109);
            line.TextWrapping=TextWrapping.Wrap;line.MaxHeight=h-121;
            At(c,new Border{Width=1,Height=h-29,Background=GrayGlass},pane,14);
        }
        var name=month.ToString(month.Year==today.Year?"MMMM":"MMM yy",Russian).ToUpper(Russian);
        At(c,Text(name,11,wide?Ink:Red,available-66,false,true),mx+13,10);
        IconControl(c,"\uE76B","Предыдущий месяц",()=>StepMonth(-1),w-57,5,23,null,10);
        IconControl(c,"\uE76C","Следующий месяц",()=>StepMonth(1),w-34,5,23,null,10);
        int startDay=Monday(month.DayOfWeek),days=DateTime.DaysInMonth(month.Year,month.Month);
        double dx=(available-20)/7,dy=(areaHeight-51)/Math.Ceiling((days+startDay)/7.0);
        for(int i=0;i<7;i++)At(c,Text("ПВСЧПСВ"[i].ToString(),10,Sub,dx,true,true),mx+10+i*dx,29);
        for(int i=0;i<days;i++){
            int day=startDay+i;DateTime date=month.AddDays(i);
            double x=mx+10+day%7*dx,y=43+day/7*dy+dy*.5;
            bool now=date==today;
            double radius=Math.Min(10,Math.Min(dx,dy)*.51);
            if(now)At(c,new Ellipse{Width=2*radius,Height=2*radius,Fill=Red},x+dx*.5-radius,y-radius);
            var digit=At(c,Text((i+1).ToString(),Math.Min(13,dy*.635),now||day%7<5?Ink:Sub,dx,true,now),x,y-Math.Min(9,dy*.44));
            digit.ToolTip=DayNote(date)==""?date.ToString("d MMMM",Russian)+" · добавить запись":DayNote(date);
            if(DayNote(date)!=""||HasDeadline(date))At(c,new Ellipse{Width=3,Height=3,Fill=now?Gold:Red},x+dx*.5-1.5,y+dy*.5-2);
        }
        if(!wide&&h>224){
            SeparatorLine(c,14,areaHeight+3,w-28);
            At(c,Text("СЕГОДНЯ",11,Red,w-26,false,true),14,areaHeight+13);
            At(c,Text(DayNote(today)==""?"Добавить запись":DayNote(today),13,Ink,w-26),14,areaHeight+31);
        }
        dayHit=(point)=>{
            var p=new Point(point.X*w/(tiles["month"].Width-2),point.Y*h/(tiles["month"].Height-2));
            if(p.X<mx||p.Y>=areaHeight){EditDay(today);return;}
            if(p.Y<43){monthOffset=0;Paint("month");return;}
            int col=(int)Math.Floor((p.X-mx-10)/dx);
            int index=col+7*(int)Math.Floor((p.Y-43)/dy)-startDay;
            if(col>=0&&col<=6&&index>=0&&index<days)EditDay(month.AddDays(index));
        };
        c.MouseWheel+=(s,e)=>{StepMonth(-Math.Sign(e.Delta));e.Handled=true;};
    }
    Action<Point> dayHit;
    RotateTransform minuteHand,hourHand;
    static Line Hand(Canvas c,double x,double y,double length,double weight,Brush ink,RotateTransform angle){
        var line=new Line{X1=x,Y1=y+3,X2=x,Y2=y-length,Stroke=ink,StrokeThickness=weight,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,RenderTransform=angle};
        c.Children.Add(line);return line;
    }
    void Clock(Canvas c,double w,double h,bool international){
        bool circular=settings.Analog&&!international;
        bool wide=w>266;double size=Math.Min(wide?w*.55:w,h);
        double cx=wide?size*.5:w*.5,cy=h*.5;
        if(international){
            try{zone=TimeZoneInfo.FindSystemTimeZoneById(settings.Zone);}catch{zone=TimeZoneInfo.Utc;}
        }
        if(circular){
            double radius=size*.442;
            At(c,new Ellipse{Width=2*radius,Height=2*radius,Fill=Solid("#FFF5F4F1")},cx-radius,cy-radius);
            var dark=Solid("#FF23242B");
            for(int i=1;i<=12;i++){
                double angle=i*Math.PI/6,tx=cx+Math.Sin(angle)*radius*.79,ty=cy-Math.Cos(angle)*radius*.79;
                At(c,Text(i.ToString(),Math.Max(12,radius*.21),dark,28,true,true),tx-14,ty-Math.Max(9,radius*.148));
            }
            hourHand=new RotateTransform(0,cx,cy);minuteHand=new RotateTransform(0,cx,cy);
            Hand(c,cx,cy,radius*.44,4,dark,hourHand);Hand(c,cx,cy,radius*.655,3,dark,minuteHand);
            At(c,new Ellipse{Width=8,Height=8,Fill=Warm},cx-4,cy-4);
        }else{
            if(!international)minuteHand=hourHand=null;
            double rx=(wide?size:w)*.5-10,ry=Math.Min(h*.5-10,rx*1.26);
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open()){
                var pen=new Pen(Sub,1.18);var marker=new Pen(Ink,2.1);
                for(int i=0;i<60;i++){
                    double a=i*Math.PI/30;
                    Vector v=new Vector(Math.Cos(a),Math.Sin(a));
                    v/=Math.Pow(Math.Pow(Math.Abs(v.X),4)+Math.Pow(Math.Abs(v.Y),4),.25);
                    var point=new Point(cx+rx*v.X,cy+ry*v.Y);
                    dc.DrawLine(i%5==0?marker:pen,point-v*(i%5==0?7:3.5),point);
                }
            }
            drawing.Freeze();
            var img=new DrawingImage(drawing);img.Freeze();
            At(c,new Image{Source=img,Width=rx*2,Height=ry*2,Stretch=Stretch.Fill,IsHitTestVisible=false},cx-rx,cy-ry);
        }
        double x=circular&&wide?size:0,dim=circular&&wide?w-size:cx*2;
        var value=Figure(c,"",x,cy-36,Math.Max(1,dim),Math.Min(48,dim*.251),Ink,true);
        value.FontWeight=FontWeights.Medium;
        var day=At(c,Text("",11,Sub,Math.Max(1,dim-34),true,true),x+17,cy+18);
        if(circular&&!wide)value.Visibility=day.Visibility=Visibility.Hidden;
        if(wide&&!circular){
            DateTime stamp=international?TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,zone):DateTime.Now;
            At(c,Text(international?ZoneName(zone):"Сегодня",14,Accent,w-size-16,true,true),size+3,cy-35);
            At(c,Text(stamp.ToString("d MMMM",Russian),18,Ink,w-size-12,true,true),size+1,cy-10);
            At(c,Text(stamp.ToString("dddd",Russian),13,Sub,w-size-12,true),size+1,cy+19);
        }
        if(international){worldText=value;worldDay=day;}else{clockText=value;clockDay=day;}
        UpdateClocks(DateTime.Now);
    }
    void UpdateClocks(DateTime now){
        if(clockText!=null){clockText.Text=now.ToString("HH:mm");clockDay.Text=now.ToString("ddd, d MMM",Russian).ToUpper(Russian);}
        if(minuteHand!=null){minuteHand.Angle=now.Minute*6;hourHand.Angle=30*(now.Hour%12)+now.Minute*.5;}
        if(worldText!=null){worldText.Text=TimeZoneInfo.ConvertTimeFromUtc(now.ToUniversalTime(),zone).ToString("HH:mm");worldDay.Text=ZoneName(zone);}
    }
    void ToggleAnalog(){settings.Analog=!settings.Analog;Save();Paint("clock");}
    Border progress,progressBase;
    Button minus,plus;
    static void MoveControl(UIElement el,double x,double y){SetLeft(el,x);SetTop(el,y);}
    void TimerCard(Canvas c,double width,double height){
        var label=At(c,Text("ТАЙМЕР",11,Warm,120,true,true),0,0);
        timerText=Figure(c,"",0,0,154,38,Ink,true);timerText.FontWeight=FontWeights.Regular;
        progressBase=At(c,new Border{Height=4,CornerRadius=new CornerRadius(2),Background=GrayGlass},0,0);
        progress=At(c,new Border{Height=4,CornerRadius=new CornerRadius(2),Background=Warm},0,0);
        minus=IconControl(c,"\uE738","Минус минута",()=>Adjust(-1),0,0,30,GrayGlass,13);
        plus=IconControl(c,"\uE710","Плюс минута",()=>Adjust(1),0,0,30,GrayGlass,13);
        var toggle=PlayerButton(c,0,Running,"Пуск или пауза",ToggleTimer,0,0,40,Solid("#FF18A954"),15);
        timerAction=(System.Windows.Shapes.Path)toggle.Content;
        var reset=At(c,ActionButton("Сбросить","Сбросить таймер",ResetTimer,98,25,GrayGlass,12),0,0);
        Action<double,double> reflow=(w,h)=>{
            bool wide=w>=267;double center=wide?w*.275:w*.5,controls=wide?w*.775:center;
            double cy=wide?h*.49:h*.44;
            MoveControl(label,center-60,wide?cy-55:14);
            MoveControl(timerText,center-77,cy-30);
            double rw=Math.Min(center*1.6,200);
            progressBase.Width=rw;MoveControl(progressBase,center-rw/2,cy+25);MoveControl(progress,center-rw/2,cy+25);
            double y=wide?cy-6:h-32;
            MoveControl(minus,controls-64,y-15);MoveControl(plus,controls+34,y-15);MoveControl(toggle,controls-20,y-20);
            reset.Visibility=wide||h>233?Visibility.Visible:Visibility.Collapsed;
            MoveControl(reset,controls-49,wide?cy+27:h-83);
            UpdateTimer(DateTime.UtcNow);
        };
        c.Tag=reflow;reflow(width,height);
        c.MouseWheel+=(s,e)=>{Adjust(Math.Sign(e.Delta));e.Handled=true;};
    }
    void UpdateTimer(DateTime utc){
        if(timerText==null)return;
        int n=Seconds(utc);
        timerText.Text=finished?"Готово":(n/60).ToString("00")+":"+(n%60).ToString("00");
        timerText.Foreground=finished?Warm:Ink;timerAction.Data=Running?PauseShape:PlayShape;
        progress.Width=progressBase.Width*Limit(n/(double)Math.Max(1,settings.Minutes*60+settings.ExtraSeconds),0,1);
        progress.Opacity=Running||settings.Paused>0?1:0;progressBase.Opacity=progress.Opacity;
        minus.IsEnabled=plus.IsEnabled=!Running;minus.Opacity=plus.Opacity=Running?.42:1;
    }
    void Note(Canvas c,double w,double h){
        At(c,Text("ЗАМЕТКА",11,Gold,w-67,false,true),17,14);
        Symbol(c,"\uE70F",w-40,13,16,Gold);
        string value=String.IsNullOrEmpty(settings.Note)?"Нажмите, чтобы записать мысль":settings.Note;
        var t=At(c,Text(value,15,settings.Note==""?Sub:Ink,w-34),17,42);
        t.TextWrapping=TextWrapping.Wrap;t.MaxHeight=h-56;
    }
    void Storage(Canvas c,double w,double h){
        double y=h*.5;
        At(c,Text("ХРАНИЛИЩЕ",11,Accent,w-22,false,true),14,14);
        try{
            var d=new DriveInfo(SystemDrive);var free=d.AvailableFreeSpace;var total=d.TotalSize;
            Figure(c,(free/1073741824d).ToString("0.#")+" ГБ",14,y-42,w-25,Math.Min(32,w/6.3),Ink);
            At(c,Text("свободно",12,Sub,w-24),14,y-4);
            Bar(c,14,h-54,w-28,8,Blue,1-free/(double)total);
            At(c,Text(d.Name+"  ·  "+(total/1073741824d).ToString("0")+" ГБ",12,Sub,w-24),14,h-36);
            if(w>245)At(c,Text((100.0*free/total).ToString("0")+"%",23,Accent,69,true,true),w-82,y-36);
        }catch{At(c,Text("Недоступно",15,Ink,w-28),14,58);}
    }
}
