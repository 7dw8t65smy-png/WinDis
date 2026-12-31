using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

internal sealed partial class WidgetBoard {
    // Relative offsets use the available travel rather than the monitor's pixel size.
    // Saved DIP dimensions are never overwritten by a temporary low-resolution layout.
    public sealed class Placement{
        public double X,Y,W,H;
        [System.Web.Script.Serialization.ScriptIgnore]
        public bool Valid{get{return X>=0&&X<=1&&Y>=0&&Y<=1&&W>=96&&H>=96&&W<=4096&&H<=4096;}}
        public Placement(){}
        public Placement(Rect rect,double width,double height){
            X=Limit(rect.X/Math.Max(1,width-rect.Width),0,1);
            Y=Limit(rect.Y/Math.Max(1,height-rect.Height),0,1);
            W=rect.Width;H=rect.Height;
        }
    }
    const double MinW=126,MinH=124;
    static double Limit(double n,double a,double b){return Math.Max(a,Math.Min(n,b));}
    static bool Wide(string key){return key=="music"||key=="note"||key=="tasks"||AppKey(key);}
    static double MinimumWidth(string key){return Wide(key)?225:MinW;}
    static bool Motion{get{return SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;}}
    public Func<bool> RoomForIcons;
    double viewW,viewH;
    readonly Dictionary<string,Canvas> hosts=new Dictionary<string,Canvas>();
    readonly Dictionary<string,FrameworkElement> grips=new Dictionary<string,FrameworkElement>();
    bool FitsBoard(Dictionary<string,Rect> used,Rect r,double gap){
        if(r.X<-.01||r.Y<-.01||r.Right>viewW+.01||r.Bottom>viewH+.01)return false;
        r.Inflate(gap-.05,gap-.05);
        foreach(Rect other in used.Values)if(other.IntersectsWith(r))return false;
        return true;
    }
    // Reuse the two scratch lists throughout a gesture. This method never recurses.
    readonly List<double> xs=new List<double>(64),ys=new List<double>(64);
    Rect? FreeSpot(Dictionary<string,Rect> used,Rect r,double gap){
        if(FitsBoard(used,r,gap))return r;
        // A nearest free position can touch either a desktop edge or a card.
        xs.Clear();ys.Clear();xs.Add(r.X);xs.Add(0);xs.Add(viewW-r.Width);
        ys.Add(r.Y);ys.Add(0);ys.Add(viewH-r.Height);
        foreach(Rect b in used.Values){
            xs.Add(b.Right+gap);xs.Add(b.X-r.Width-gap);xs.Add(b.X);
            ys.Add(b.Bottom+gap);ys.Add(b.Y-r.Height-gap);ys.Add(b.Y);
        }
        Rect? result=null;double best=Double.MaxValue;
        foreach(double x in xs)foreach(double y in ys){
            double score=(x-r.X)*(x-r.X)+(y-r.Y)*(y-r.Y);
            if(score>=best)continue;
            var candidate=new Rect(x,y,r.Width,r.Height);
            if(FitsBoard(used,candidate,gap)){best=score;result=candidate;}
        }
        return result;
    }
    Dictionary<string,Rect> Defaults(double scale,int columns){
        var slots=new Dictionary<string,Rect>();var used=new HashSet<int>();
        foreach(string key in settings.Order){
            if(!tiles.ContainsKey(key))continue;
            int span=Wide(key)?2:1,at=0;
            while(at%columns+span>columns||used.Contains(at)||(span==2&&used.Contains(at+1)))at++;
            used.Add(at);if(span==2)used.Add(at+1);
            double off=settings.Right?viewW-(columns*Step-Gap)*scale:0;
            slots[key]=new Rect(Math.Round(off+at%columns*Step*scale),Math.Round(at/columns*Step*scale),
                Math.Round((span*Step-Gap)*scale),Math.Round(Unit*scale));
        }
        return slots;
    }
    Dictionary<string,Rect> BestGrid(){
        double chosen=0;int count=2;
        for(int cols=2;cols<=Math.Max(2,Math.Min(6,tiles.Count+1));cols++){
            var layout=Defaults(1,cols);
            double scale=Math.Min(settings.Size/100d,Math.Min(viewW/(cols*Step-Gap),
                viewH/Math.Max(1,layout.Values.Select(r=>r.Bottom).DefaultIfEmpty(1).Max())));
            if(scale>chosen+.001){chosen=scale;count=cols;}
            if(scale>=settings.Size/100d-.001)break;
        }
        return chosen<.62?null:Defaults(chosen,count);
    }
    Rect ClampRect(string key,Rect r){
        double w=Limit(r.Width,Math.Min(MinimumWidth(key),viewW),viewW);
        double h=Limit(r.Height,Math.Min(MinH,viewH),viewH);
        return new Rect(Limit(r.X,0,viewW-w),Limit(r.Y,0,viewH-h),w,h);
    }
    void ResolveLayout(Dictionary<string,Rect> grid,Dictionary<string,Rect> layout,string front,Rect? reserved=null){
        layout.Clear();
        // Stable priority without sorting on every collision.
        for(int priority=2;priority>=0;priority--)foreach(string k in settings.Order){
            if(!tiles.ContainsKey(k)||(k==front?2:settings.Positions.ContainsKey(k)?1:0)!=priority)continue;
            if(k==front&&reserved.HasValue){layout[k]=reserved.Value;continue;}
            Placement stored;Rect r=grid[k];
            if(settings.Positions.TryGetValue(k,out stored)&&stored.Valid){
                double w=Math.Min(stored.W,viewW),h=Math.Min(stored.H,viewH);
                r=ClampRect(k,new Rect(Math.Round(stored.X*(viewW-w)),Math.Round(stored.Y*(viewH-h)),w,h));
            }
            Rect? available=FreeSpot(layout,r,Math.Min(8,Math.Max(4,r.Height/20)));
            if(!available.HasValue)available=FreeSpot(layout,grid[k],4);
            if(!available.HasValue){
                layout.Clear();foreach(var pair in grid)layout[pair.Key]=pair.Value;return;
            }
            layout[k]=available.Value;
        }
    }
    public void ArrangeCards(double width,double height){
        if(Dragging)CancelGesture();
        viewW=Width=thisSurface.Width=Math.Max(0,Math.Floor(width));
        viewH=Height=thisSurface.Height=Math.Max(0,Math.Floor(height));
        X=Y=0;compact=false;Opacity=1;IsHitTestVisible=true;
        var grid=BestGrid();
        if(grid==null){SuspendLayout();return;}
        ResolveLayout(grid,bounds,settings.Front);
        foreach(var pair in bounds){
            var b=tiles[pair.Key];var r=pair.Value;
            bool resized=b.Width!=r.Width||b.Height!=r.Height;
            SetLeft(b,r.X);SetTop(b,r.Y);b.Width=r.Width;b.Height=r.Height;
            if(resized||hosts[pair.Key].Children.Count==0)Paint(pair.Key);
        }
        if(IsLoaded)SyncSources();
    }
    public void ResetLayout(){
        settings.Positions.Clear();settings.Front="";Rebuild();
    }
    void Place(string key,Rect target,Dictionary<string,Rect> visible=null){
        var old=visible??new Dictionary<string,Rect>(bounds);
        string last=settings.Front;Placement original;settings.Positions.TryGetValue(key,out original);
        settings.Front=key;
        target=ClampRect(key,target);
        settings.Positions[key]=new Placement(target,viewW,viewH);
        ArrangeCards(viewW,viewH);
        if(compact||!bounds.ContainsKey(key)||Math.Abs(bounds[key].Width-target.Width)>1||
           Math.Abs(bounds[key].Height-target.Height)>1||(bounds[key].Location-target.Location).Length>2||
           (RoomForIcons!=null&&!RoomForIcons())){
            settings.Front=last;
            if(original!=null)settings.Positions[key]=original;else settings.Positions.Remove(key);
            ArrangeCards(viewW,viewH);
            if(!test)NoSpace(tiles[key]);
            return;
        }
        if(!compact){
            // Only deliberate geometry persists. Neighbours may flow back later.
            if(Motion&&!test)foreach(var pair in bounds){
                Rect from;if(!old.TryGetValue(pair.Key,out from))continue;
                if(pair.Key==key&&visible==null)from=target;
                var delta=from.Location-pair.Value.Location;
                if(delta.LengthSquared<.16)continue;
                var shift=new TranslateTransform();tiles[pair.Key].RenderTransform=shift;
                Tween(shift,TranslateTransform.XProperty,delta.X,0,205);
                Tween(shift,TranslateTransform.YProperty,delta.Y,0,205);
            }
        }
        Save();if(LayoutChanged!=null)LayoutChanged();
    }
    static void NoSpace(Border tile){
        var info=new ToolTip{Content="Здесь недостаточно места. Уменьшите виджет или переместите его.",PlacementTarget=tile,
            Placement=PlacementMode.Center,IsOpen=true};
        var hide=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        hide.Tick+=delegate{hide.Stop();info.IsOpen=false;};hide.Start();
    }
    static void Tween(Animatable target,DependencyProperty property,double from,double to,int duration){
        target.BeginAnimation(property,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(duration)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    static void Reveal(Border card){
        if(!Motion)return;
        card.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(165)){FillBehavior=FillBehavior.Stop});
        var t=new TranslateTransform();card.RenderTransform=t;Tween(t,TranslateTransform.YProperty,7,0,200);
    }
    [Flags]enum Edge {None=0,L=1,R=2,T=4,B=8}
    static Edge Edges(Point p,double w,double h){
        bool left=p.X<20,right=w-p.X<22,top=p.Y<17,bottom=h-p.Y<22;
        bool corner=(left||right)&&(top||bottom);
        return (p.X<=6||left&&corner?Edge.L:w-p.X<=7||right&&corner?Edge.R:Edge.None)|
            (p.Y<=6||top&&corner?Edge.T:h-p.Y<=7||bottom&&corner?Edge.B:Edge.None);
    }
    static Cursor Shape(Edge edge){
        if(edge==Edge.None)return Cursors.SizeAll;
        if(edge==Edge.L||edge==Edge.R)return Cursors.SizeWE;
        if(edge==Edge.B||edge==Edge.T)return Cursors.SizeNS;
        return edge==(Edge.L|Edge.T)||edge==(Edge.R|Edge.B)?Cursors.SizeNWSE:Cursors.SizeNESW;
    }
    static bool OnButton(DependencyObject source,Border stop){
        for(var element=source;element!=null&&element!=stop;){
            if(element is ButtonBase||element is TextBoxBase||element is RangeBase)return true;
            if(!(element is Visual))break;
            element=VisualTreeHelper.GetParent(element);
        }
        return false;
    }
    Border drag;
    string movingKey;
    Point start,clickPoint;
    Rect initial,preview;
    Edge edges;
    bool moved;
    MatrixTransform live;
    long nextReflow,nextLabel;
    readonly TranslateTransform sizeOffset=new TranslateTransform();
    readonly TranslateTransform xOffset=new TranslateTransform(),yOffset=new TranslateTransform();
    Point latestPointer;
    bool pendingPointer,trackingFrames,latestSnap;
    void QueuePointer(Point point,bool snap){
        latestPointer=point;latestSnap=snap;pendingPointer=true;
        RequestFrame();
    }
    void RequestFrame(){
        if(trackingFrames)return;
        trackingFrames=true;CompositionTarget.Rendering+=PointerFrame;
    }
    void StopPointer(){
        if(trackingFrames)CompositionTarget.Rendering-=PointerFrame;
        trackingFrames=pendingPointer=false;
    }
    void PointerFrame(object sender,EventArgs args){
        if(drag==null){StopPointer();return;}
        if(pendingPointer){
            pendingPointer=false;
            UpdateGesture(latestPointer,latestSnap);
        }
        if(planDue&&System.Diagnostics.Stopwatch.GetTimestamp()>=nextPlan)PreviewNeighbours(preview);
        if(labelDue&&System.Diagnostics.Stopwatch.GetTimestamp()>=nextLabel)UpdateLabel(preview);
        if(!AdvanceNeighbours(System.Diagnostics.Stopwatch.GetTimestamp())&&!planDue&&!pendingPointer&&!labelDue)StopPointer();
    }
    double paintedWidth,paintedHeight;
    // A guide stores both the coordinate that attracts the edge and the line
    // drawn through its neighbour. Build once per gesture, not on every move.
    struct Guide {
        public double Edge,Line;
        public Guide(double edge,double line){Edge=Math.Round(edge);Line=Math.Round(line);}
    }
    readonly List<Guide> gx=new List<Guide>(),gy=new List<Guide>();
    Border vertical,horizontal,sizeHint;
    TextBlock sizeLabel;
    MatrixTransform liveFace;
    readonly Dictionary<string,Rect> planned=new Dictionary<string,Rect>();
    Dictionary<string,Rect> guideGrid;
    long nextPlan;
    bool planDue,labelDue;
    // Keep velocity when the free spot changes. One clock for all displaced cards,
    // with an exact time-based solution so no frame rate assumption is required.
    sealed class Glide {
        public readonly TranslateTransform Shift=new TranslateTransform();
        public Vector Target,Speed;
        public bool Active;
        public void Set(Vector offset){
            if(offset==Target)return;
            Target=offset;Active=true;
        }
        public bool Advance(double dt,double decay){
            if(!Active)return false;
            Vector rest=new Vector(Shift.X,Shift.Y)-Target;
            Vector slope=Speed+rest*39;
            rest=(rest+slope*dt)*decay;
            Speed=(Speed-slope*(39*dt))*decay;
            if(rest.LengthSquared<.04&&Speed.LengthSquared<36){
                rest=Speed=new Vector();Active=false;
            }
            double x=Target.X+rest.X,y=Target.Y+rest.Y;
            if(Shift.X!=x)Shift.X=x;
            if(Shift.Y!=y)Shift.Y=y;
            return Active;
        }
    }
    readonly Dictionary<string,Glide> glides=new Dictionary<string,Glide>();
    long glideStamp;
    bool AdvanceNeighbours(long now){
        if(glideStamp==0)return false;
        double dt=Math.Max(0,(now-glideStamp)/(double)System.Diagnostics.Stopwatch.Frequency);
        double decay=Math.Exp(-39*dt);
        bool changing=false;
        foreach(var g in glides.Values)changing|=g.Advance(dt,decay);
        glideStamp=changing?now:0;return changing;
    }
    void UpdateLabel(Rect dest){
        sizeLabel.Text=dest.Width.ToString("0")+" × "+dest.Height.ToString("0");
        labelDue=false;nextLabel=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/40;
    }
    Brush savedFace;
    void PreviewNeighbours(Rect dest){
        bool conflict=false;
        foreach(var pair in bounds)if(pair.Key!=movingKey&&dest.IntersectsWith(pair.Value)){conflict=true;break;}
        planDue=false;
        if(!conflict&&planned.Count==0)return;
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        if(conflict&&planned.Count>0&&now<nextPlan){
            if(!test||motionProfile){planDue=true;RequestFrame();}
            return;
        }
        nextPlan=now+System.Diagnostics.Stopwatch.Frequency/24;
        if(conflict)ResolveLayout(guideGrid,planned,movingKey,dest);
        else planned.Clear();
        bool valid=!conflict||planned[movingKey]==dest;
        drag.BorderBrush=valid?Ink:Red;
        foreach(var pair in bounds){
            if(pair.Key==movingKey)continue;
            var target=valid&&conflict?planned[pair.Key].Location:pair.Value.Location;
            var offset=target-pair.Value.Location;
            Glide g;
            if(!glides.TryGetValue(pair.Key,out g)){
                if(offset.LengthSquared<.01)continue;
                glides[pair.Key]=g=new Glide();
                var old=tiles[pair.Key].RenderTransform as TranslateTransform;
                if(old!=null){g.Shift.X=old.X;g.Shift.Y=old.Y;}
                tiles[pair.Key].RenderTransform=g.Shift;
                if(Motion)CacheMoving(tiles[pair.Key]);
            }
            if(g.Target==offset)continue;
            if(Motion&&(!test||motionProfile)){
                g.Set(offset);
                if(glideStamp==0)glideStamp=now;
                RequestFrame();
            }else{
                g.Target=offset;g.Shift.X=offset.X;g.Shift.Y=offset.Y;
            }
        }
    }
    // Only cache static faces that actually move. Large cards, software
    // rendering and live resize use their full-resolution vector tree.
    static void CacheMoving(Border card){
        if((RenderCapability.Tier>>16)<2||card.Width*card.Height>160000||card.CacheMode!=null)return;
        card.CacheMode=new BitmapCache{SnapsToDevicePixels=true,EnableClearType=false};
    }
    void BeginGuides(){
        savedFace=drag.Background;
        // A solid underlay keeps the moving card readable over another card.
        var composite=new DrawingGroup();
        using(var dc=composite.Open()){
            var area=new Rect(0,0,1,1);
            dc.DrawRectangle(Solid("#FF20212C"),null,area);
            dc.DrawRectangle(savedFace,null,area);
        }
        drag.Background=new DrawingBrush(composite);
        if(edges==Edge.None)CacheMoving(drag);
        guideGrid=BestGrid();nextPlan=0;planned.Clear();
        gx.Clear();gy.Clear();
        bool move=edges==Edge.None;
        Action<List<Guide>,double,double,double,bool,bool> axis=(marks,lo,hi,size,first,last)=>{
            if(move||first){
                marks.Add(new Guide(lo,lo));
                marks.Add(new Guide(hi+Gap,hi+Gap));
            }
            if(move||last){
                double shift=move?size:0;
                marks.Add(new Guide(hi-shift,hi));
                marks.Add(new Guide(lo-Gap-shift,lo-Gap));
            }
            if(move)marks.Add(new Guide((lo+hi-size)/2,(lo+hi)/2));
        };
        bool left=(edges&Edge.L)!=0,right=(edges&Edge.R)!=0,top=(edges&Edge.T)!=0,bottom=(edges&Edge.B)!=0;
        axis(gx,0,viewW,initial.Width,left,right);
        axis(gy,0,viewH,initial.Height,top,bottom);
        foreach(var pair in bounds){
            if(pair.Key==movingKey)continue;
            var r=pair.Value;
            axis(gx,r.Left,r.Right,initial.Width,left,right);
            axis(gy,r.Top,r.Bottom,initial.Height,top,bottom);
        }
        if(!move){
            foreach(double size in new[]{156d,322d,488d}){
                if(left)gx.Add(new Guide(initial.Right-size,initial.Right-size));
                if(right)gx.Add(new Guide(initial.Left+size,initial.Left+size));
                if(top)gy.Add(new Guide(initial.Bottom-size,initial.Bottom-size));
                if(bottom)gy.Add(new Guide(initial.Top+size,initial.Top+size));
            }
        }
        if(vertical==null){
            var tint=Solid("#B277C6FF");
            vertical=new Border{RenderTransform=xOffset,Background=tint,Width=1};
            horizontal=new Border{RenderTransform=yOffset,Background=tint,Height=1};
            sizeLabel=Text("",12,Ink,100,true,true);
            sizeLabel.VerticalAlignment=VerticalAlignment.Center;
            sizeHint=new Border{RenderTransform=sizeOffset,Child=sizeLabel,Background=Solid("#EE181925"),Height=25,CornerRadius=new CornerRadius(12),
                BorderBrush=Rim,BorderThickness=new Thickness(1)};
        }
        vertical.Height=viewH;horizontal.Width=viewW;
        foreach(var element in new[]{vertical,horizontal,sizeHint}){
            element.IsHitTestVisible=false;SetZIndex(element,element==sizeHint?105:90);
            element.Visibility=Visibility.Hidden;thisSurface.Children.Add(element);
        }
    }
    static double Magnet(double n,List<Guide> choices,Border indicator,bool enabled,bool x){
        double d=7,value=n,line=Double.NaN;
        if(enabled)foreach(var guide in choices){
            double distance=Math.Abs(guide.Edge-n);
            if(distance<d){d=distance;value=guide.Edge;line=guide.Line;}
        }
        if(Double.IsNaN(line))indicator.Visibility=Visibility.Hidden;
        else{
            var t=(TranslateTransform)indicator.RenderTransform;
            if(x)t.X=line;else t.Y=line;
            indicator.Visibility=Visibility.Visible;
        }
        return value;
    }
    Rect Destination(Vector delta,bool snap){
        double x=initial.Left,y=initial.Top,right=initial.Right,bottom=initial.Bottom;
        if(edges==Edge.None){
            x=Magnet(x+delta.X,gx,vertical,snap,true);
            y=Magnet(y+delta.Y,gy,horizontal,snap,false);
            return ClampRect(movingKey,new Rect(Math.Round(x),Math.Round(y),initial.Width,initial.Height));
        }
        double minW=Math.Min(MinimumWidth(movingKey),initial.Width),minH=Math.Min(MinH,initial.Height);
        if((edges&Edge.L)!=0)x=Limit(Math.Round(Magnet(x+delta.X,gx,vertical,snap,true)),0,right-minW);
        if((edges&Edge.T)!=0)y=Limit(Math.Round(Magnet(y+delta.Y,gy,horizontal,snap,false)),0,bottom-minH);
        if((edges&Edge.R)!=0)right=Limit(Math.Round(Magnet(right+delta.X,gx,vertical,snap,true)),x+minW,viewW);
        if((edges&Edge.B)!=0)bottom=Limit(Math.Round(Magnet(bottom+delta.Y,gy,horizontal,snap,false)),y+minH,viewH);
        return new Rect(x,y,right-x,bottom-y);
    }
    void BeginGesture(string key,Point origin,Edge handle){
        movingKey=key;drag=tiles[key];start=origin;initial=preview=bounds[key];edges=handle;moved=false;
        nextLabel=nextReflow=0;paintedWidth=initial.Width;paintedHeight=initial.Height;
        live=new MatrixTransform();drag.RenderTransform=live;drag.Cursor=Shape(edges);
        SetZIndex(drag,100);drag.BorderBrush=Ink;
    }
    // Logical bounds stay snapped. A continuous pull within the magnet zone
    // avoids a seven-pixel step when a pointer crosses its edge. Outside the
    // desktop only the preview can give a few pixels, never the saved bounds.
    static double Follow(double raw,double target,double limit,Border guide){
        double bounded=Limit(raw,0,limit);
        double extra=raw-bounded;
        double d=bounded-target;
        if(guide.Visibility==Visibility.Visible){
            double t=Math.Min(1,Math.Abs(d)/7);
            d*=t*t*(3-2*t);
        }
        return target+d+extra/(2+Math.Abs(extra)/4);
    }
    void UpdateGesture(Point point,bool snap){
        if(drag==null)return;
        Vector delta=point-start;
        if(!moved&&Math.Abs(delta.X)<4&&Math.Abs(delta.Y)<4)return;
        if(!moved){BeginGuides();liveFace=new MatrixTransform();moved=true;}
        Rect dest=Destination(delta,snap);
        if(edges==Edge.None&&Motion){
            double x=Follow(initial.X+delta.X,dest.X,viewW-dest.Width,vertical);
            double y=Follow(initial.Y+delta.Y,dest.Y,viewH-dest.Height,horizontal);
            live.Matrix=new Matrix(1,0,0,1,x-initial.X,y-initial.Y);
        }else live.Matrix=new Matrix(1,0,0,1,dest.X-initial.X,dest.Y-initial.Y);
        if(dest==preview)return;
        preview=dest;
        PreviewNeighbours(dest);
        // Only translate during movement. Resizing updates a single frame and uniformly fits
        // the existing face between bounded reflows. Text and circular dials never stretch.
        if(edges!=Edge.None){
            drag.Width=dest.Width;drag.Height=dest.Height;
            var host=hosts[movingKey];long now=System.Diagnostics.Stopwatch.GetTimestamp();
            if(now>=nextLabel||test&&!motionProfile)UpdateLabel(dest);
            else{labelDue=true;RequestFrame();}
            sizeOffset.X=Math.Round(dest.Left+(dest.Width-102)*.5);
            sizeOffset.Y=dest.Bottom+32<viewH?dest.Bottom+6:dest.Top>32?dest.Top-31:dest.Bottom-32;
            sizeHint.Visibility=Visibility.Visible;
            if(now>=nextReflow&&(Math.Abs(dest.Width-paintedWidth)>18||Math.Abs(dest.Height-paintedHeight)>18)){
                nextReflow=now+System.Diagnostics.Stopwatch.Frequency/12;
                paintedWidth=dest.Width;paintedHeight=dest.Height;host.RenderTransform=Transform.Identity;
                Paint(movingKey);
            }else{
                double s=Math.Min(dest.Width/paintedWidth,dest.Height/paintedHeight);
                host.RenderTransform=liveFace;liveFace.Matrix=new Matrix(s,0,0,s,(dest.Width-paintedWidth*s)*.5,(dest.Height-paintedHeight*s)*.5);
            }
        }
    }
    public void CancelGesture(){ReleaseGesture(false);}
    void ReleaseGesture(bool committing){
        StopPointer();labelDue=planDue=false;glideStamp=0;glides.Clear();
        if(drag==null)return;
        Border b=drag;
        if(edges!=Edge.None&&moved){
            // Place compares these dimensions with the final layout. Retain the
            // already rendered controls if they are the right size.
            b.Width=committing?paintedWidth:initial.Width;
            b.Height=committing?paintedHeight:initial.Height;
            hosts[movingKey].RenderTransform=Transform.Identity;
            if(!committing&&(paintedWidth!=initial.Width||paintedHeight!=initial.Height))Paint(movingKey);
        }
        if(moved){
            thisSurface.Children.Remove(vertical);thisSurface.Children.Remove(horizontal);thisSurface.Children.Remove(sizeHint);
            liveFace=null;drag.Background=savedFace;savedFace=null;guideGrid=null;planned.Clear();
            foreach(var tile in tiles.Values){
                if(tile.RenderTransform is TranslateTransform)tile.RenderTransform=Transform.Identity;
                if(tile.CacheMode is BitmapCache)tile.CacheMode=null;
            }
        }
        drag=null;live=null;movingKey=null;moved=false;
        SetZIndex(b,0);b.RenderTransform=Transform.Identity;b.BorderBrush=Rim;b.Cursor=null;
        if(b.IsMouseCaptured)b.ReleaseMouseCapture();
    }
    public void FinishPointer(){
        if(pendingPointer)UpdateGesture(latestPointer,latestSnap);
        if(moved)FinishGesture();else CancelGesture();
    }
    void FinishGesture(){
        if(drag==null)return;
        string key=movingKey;bool commit=moved,click=edges==Edge.None&&!moved;
        var target=preview;
        Dictionary<string,Rect> onScreen=null;
        if(commit&&(glides.Count>0||edges==Edge.None&&Motion)){
            onScreen=new Dictionary<string,Rect>(bounds);
            var held=initial;held.Offset(live.Matrix.OffsetX,live.Matrix.OffsetY);
            onScreen[key]=held;
            foreach(var pair in tiles){
                var t=pair.Value.RenderTransform as TranslateTransform;
                if(t==null)continue;
                Rect r=bounds[pair.Key];r.Offset(t.X,t.Y);onScreen[pair.Key]=r;
            }
        }
        ReleaseGesture(commit);
        if(commit)Place(key,target,onScreen);
        else if(click){if(key=="month"&&dayHit!=null)dayHit(clickPoint);else OpenWidget(key);}
    }
    void Wire(Border b,string key){
        var frame=new Grid{ClipToBounds=true};
        var host=hosts[key]=new Canvas();frame.Children.Add(host);
        var grip=grips[key]=new System.Windows.Shapes.Path{
            Data=Geometry.Parse("M 0,10 Q 8,8 10,0"),Stroke=Ink,StrokeThickness=2.2,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Margin=new Thickness(0,0,10,10),
            VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Right,Opacity=.0,IsHitTestVisible=false};
        frame.Children.Add(grip);b.Child=frame;
        b.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(drag!=null||OnButton(e.OriginalSource as DependencyObject,b)||!bounds.ContainsKey(key))return;
            Point p=e.GetPosition(b);
            clickPoint=new Point(p.X-1,p.Y-1);
            BeginGesture(key,e.GetPosition(this),Edges(p,b.Width,b.Height));
            if(!b.CaptureMouse()){CancelGesture();return;}
            e.Handled=true;
        };
        b.PreviewMouseMove+=(s,e)=>{
            if(drag==b){
                if(e.LeftButton!=MouseButtonState.Pressed){CancelGesture();return;}
                QueuePointer(e.GetPosition(this),settings.Snap&&(Keyboard.Modifiers&ModifierKeys.Alt)==0);e.Handled=true;
            }else if(drag==null){
                Edge where=Edges(e.GetPosition(b),b.Width,b.Height);
                b.Cursor=where==Edge.None?Cursors.Hand:Shape(where);
            }
        };
        b.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(drag!=b)return;
            UpdateGesture(e.GetPosition(this),settings.Snap&&(Keyboard.Modifiers&ModifierKeys.Alt)==0);
            e.Handled=true;FinishGesture();
        };
        b.LostMouseCapture+=delegate{if(drag==b&&!b.IsMouseCaptured)CancelGesture();};
        b.MouseEnter+=delegate{if(key=="mixer"||key=="activity")RefreshMixer(true);if(AppKey(key)&&key!="mixer"){ScheduleWindows();UpdateCatalog();}b.BorderBrush=Sub;grip.Opacity=.8;};
        b.MouseLeave+=delegate{if(drag!=b)b.BorderBrush=Rim;grip.Opacity=0;};
        b.ContextMenuOpening+=delegate{b.ContextMenu=CardMenu(b,key);};
        b.ContextMenu=new ContextMenu();
    }
    ContextMenu CardMenu(Border b,string key){
        var menu=new ContextMenu{PlacementTarget=b};
        Action<string,Action> add=(title,fn)=>{
            var item=new MenuItem{Header=title};item.Click+=delegate{menu.IsOpen=false;fn();};menu.Items.Add(item);
        };
        if(key=="photos"){
            add("Выбрать фотографии…",()=>Edit("photos"));
            if(settings.Album.Count>0)add(settings.FitPhoto?"Заполнить карточку":"Вписать целиком",TogglePhotoFit);
            if(settings.Album.Count>1){
                add("Предыдущее фото",()=>StepPhoto(-1));add("Следующее фото",()=>StepPhoto(1));
                add(settings.Slides?"Остановить показ":"Смена каждые 5 минут",ToggleSlides);
            }
        }else add(Names[key],()=>OpenWidget(key));
        if(key=="youtube"){
            var embedded=new MenuItem{Header="Распознавать встроенные видео",IsCheckable=true,IsChecked=settings.EmbeddedVideo,
                ToolTip="Сверять заголовок плеера с документом YouTube в активном окне браузера"};
            embedded.Click+=delegate{
                settings.EmbeddedVideo=embedded.IsChecked;Save();
                foreach(var player in browserPlayers)player.ResetEmbed();
                MatchBrowsers();ScheduleWindows();
            };
            menu.Items.Add(embedded);
        }
        if(key=="sky"&&settings.City!="")add("Обновить погоду",()=>RefreshWeather(true));
        if(key=="timer")add("Сбросить таймер",ResetTimer);
        if(key=="spotify"||key=="youtube"||key=="music")add("Выбрать медиасессию…",()=>PickChannel(key));
        if(key=="mixer")add("Обновить список",()=>RefreshMixer(true));
        if(key=="activity")add("Обновить окна",RefreshActivity);
        if(key=="music")add(InMusicActivity?"Показать плеер":"В работе",()=>MusicView(!InMusicActivity));
        if(AppKey(key)&&key!="activity"&&key!="favorites"&&key!="mixer")add(CollectionName(key)+"…",()=>Bookmarks(key));
        if(key=="clock")add(settings.Analog?"Цифровые часы":"Аналоговые часы",ToggleAnalog);
        menu.Items.Add(new Separator());
        Action<double,double> resize=(w,h)=>Place(key,new Rect(bounds[key].Location,new Size(w,h)));
        add("Маленький",()=>resize(Wide(key)?275:Unit,Unit));
        add("Средний",()=>resize(322,Unit));
        add("Большой",()=>resize(322,322));
        add(settings.Snap?"✓ Привязка виджетов":"Привязка виджетов",()=>{settings.Snap=!settings.Snap;Save();});
        add("Вернуть на сетку",()=>{settings.Positions.Remove(key);settings.Front="";Rebuild();});
        menu.Items.Add(new Separator());
        add("Изменить виджеты…",()=>Edit(key));
        add("Удалить виджет",()=>{settings.Order.Remove(key);Rebuild();});
        WinDisMenuTheme.Apply(menu,true);return menu;
    }
}
