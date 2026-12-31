using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinDis {
partial class DockWindow {
    Border glassPlate,splitter;
    readonly TranslateTransform plusOffset=new TranslateTransform(),splitterOffset=new TranslateTransform();
    readonly ScaleTransform glassSize=new ScaleTransform();
    bool magnify=true,rendering,adjusting,centersReady;
    int sizePercent=100,initialSize;
    double initialY,amount,targetAmount,pointerX,lensX,splitCenter;
    long frameStamp;
    TimeSpan drawnAt=TimeSpan.MinValue;
    bool LensEnabled{get{return magnify&&!reduceMotion&&SystemParameters.ClientAreaAnimation;}}
    Border MakeSplitter(){
        var line=new Border{Width=1,Height=35,Background=ColorBrush("#81FFFFFF"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var hit=splitter=new Border{Width=9,Height=62,Background=Brushes.Transparent,Child=line,Cursor=Cursors.SizeNS,
            RenderTransform=splitterOffset,ToolTip="Тяните вверх или вниз для изменения размера. Двойной щелчок — обычный размер."};
        hit.MouseEnter+=delegate{line.Background=Marker;line.Width=2;};
        hit.MouseLeave+=delegate{line.Background=ColorBrush("#81FFFFFF");line.Width=1;};
        hit.PreviewMouseLeftButtonDown+=(s,e)=>{
            e.Handled=true;
            if(e.ClickCount==2){sizePercent=100;compactDock=false;SaveOptions();Place();return;}
            initialSize=compactDock?81:sizePercent;initialY=e.GetPosition(this).Y;
            adjusting=hit.CaptureMouse();if(adjusting)ResetLens();
        };
        hit.PreviewMouseMove+=(s,e)=>{
            if(!adjusting||e.LeftButton!=MouseButtonState.Pressed)return;
            int value=(int)Math.Round(Math.Min(118,Math.Max(65,initialSize+(initialY-e.GetPosition(this).Y)*.68)));
            if(value!=sizePercent||compactDock){sizePercent=value;compactDock=false;Place();}
            e.Handled=true;
        };
        hit.PreviewMouseLeftButtonUp+=(s,e)=>{if(adjusting){e.Handled=true;hit.ReleaseMouseCapture();}};
        hit.LostMouseCapture+=delegate{if(adjusting){adjusting=false;SaveOptions();}};
        return hit;
    }
    void WireLens(){
        PreviewMouseMove+=(s,e)=>{
            if(smoke||!dockShown||!LensEnabled||menuOpen||dialogOpen||adjusting||internalDragging||externalDragging||e.LeftButton==MouseButtonState.Pressed)return;
            var point=e.GetPosition(tray);
            FocusLens(point.X,point.Y>=-32&&point.Y<=tray.ActualHeight+3);
        };
        MouseLeave+=delegate{if(!smoke&&(rendering||amount>0))FocusLens(pointerX,false);};
        PreviewDragEnter+=delegate{ResetLens();};
        ContextMenuOpening+=delegate{ResetLens();};
        IsVisibleChanged+=delegate{if(!IsVisible)ResetLens();};
    }
    void FindCenters(){
        if(centersReady||tray.ActualWidth<=1)return;
        foreach(var d in items){
            d.Center=d.Btn.TranslatePoint(new Point(d.Btn.ActualWidth*.5,0),tray).X-d.Offset.X;
        }
        splitCenter=splitter.TranslatePoint(new Point(splitter.ActualWidth*.5,0),tray).X-splitterOffset.X;
        centersReady=true;
    }
    void FocusLens(double x,bool active){
        if(!active&&amount==0){targetAmount=0;StopLens();return;}
        FindCenters();
        if(!centersReady)return;
        pointerX=x;targetAmount=active?1:0;
        if(amount<.001)lensX=pointerX;
        if(rendering||(!active&&amount==0))return;
        if(Math.Abs(amount-targetAmount)<.001&&Math.Abs(pointerX-lensX)<.3)return;
        frameStamp=Stopwatch.GetTimestamp();drawnAt=TimeSpan.MinValue;rendering=true;
        CompositionTarget.Rendering+=LensFrame;
    }
    void StopLens(){
        if(rendering){CompositionTarget.Rendering-=LensFrame;rendering=false;}
    }
    void LensFrame(object sender,EventArgs args){
        if(!LensEnabled||!IsVisible||!dockShown||internalDragging||externalDragging||menuOpen){ResetLens();return;}
        var renderingArgs=args as RenderingEventArgs;
        if(renderingArgs!=null){
            if(renderingArgs.RenderingTime==drawnAt)return;
            drawnAt=renderingArgs.RenderingTime;
        }
        long now=Stopwatch.GetTimestamp();
        double dt=Math.Max(.001,Math.Min(.05,(now-frameStamp)/(double)Stopwatch.Frequency));frameStamp=now;
        amount+=(targetAmount-amount)*(1-Math.Exp(-dt*(targetAmount>0?32:26)));
        lensX+=(pointerX-lensX)*(1-Math.Exp(-dt*48));
        if(Math.Abs(targetAmount-amount)<.004)amount=targetAmount;
        if(Math.Abs(pointerX-lensX)<.2)lensX=pointerX;
        ApplyLens(lensX,amount);
        // No composition callback remains while the pointer holds still.
        if(amount==targetAmount&&(amount==0||lensX==pointerX))StopLens();
    }
    void ResetLens(){
        StopLens();centersReady=false;
        if(amount>0)ApplyLens(0,0);
        targetAmount=amount=0;
    }
    static double Spread(double difference){
        double x=Math.Min(1,Math.Max(-1,difference/151));
        return 40*x*(1.5-.5*x*x);
    }
    void ApplyLens(double x,double strength){
        foreach(var item in items){
            double dx=item.Center-x,d=Math.Min(1,Math.Abs(dx)/152);
            double weight=(1-d*d)*(1-d*d)*strength;
            double size=1+.38*weight;
            // Icons outside the lens keep their exact transform. Leave WPF's
            // property graph untouched while only the centre of the lens is moving.
            double shift=Spread(dx)*strength;
            if(item.Magnifier.ScaleX!=size){
                item.Magnifier.ScaleX=size;item.Magnifier.ScaleY=size;
            }
            if(item.Offset.Y!=-7*weight)item.Offset.Y=-7*weight;
            if(item.Offset.X!=shift)item.Offset.X=shift;
        }
        double width=tray.ActualWidth;
        double split=Spread(splitCenter-x)*strength,plus=Spread(width-20-x)*strength;
        if(splitterOffset.X!=split)splitterOffset.X=split;
        if(plusOffset.X!=plus)plusOffset.X=plus;
        double sx=1+80*strength/Math.Max(250,width),sy=1+.026*strength;
        if(glassSize.ScaleX!=sx)glassSize.ScaleX=sx;
        if(glassSize.ScaleY!=sy)glassSize.ScaleY=sy;
    }
    string LensQA(){
        FindCenters();
        FocusLens(15,true);FocusLens(15,false);
        if(rendering||targetAmount!=0)throw new InvalidOperationException("Dock lens did not stop after quick leave");
        var chosen=items[Math.Min(items.Count-1,4)];double center=chosen.Center;
        ApplyLens(center,1);
        bool raised=chosen.Magnifier.ScaleX>1.3&&chosen.Offset.Y<0;
        bool clear=true;
        foreach(var a in items)foreach(var b in items){
            if(b.Center<=a.Center)continue;
            double distance=(b.Center+b.Offset.X)-(a.Center+a.Offset.X);
            if(distance<28*(a.Magnifier.ScaleX+b.Magnifier.ScaleX))clear=false;
        }
        var pixel=new RenderTargetBitmap((int)Math.Ceiling(ActualWidth),(int)Math.Ceiling(ActualHeight),96,96,PixelFormats.Pbgra32);
        pixel.Render(this);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(pixel));
        using(var file=File.Create(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Dock-magnified-QA.png")))enc.Save(file);
        ApplyLens(0,0);
        bool rest=!rendering&&chosen.Offset.X==0&&chosen.Offset.Y==0&&chosen.Magnifier.ScaleX==1;
        return " magnified="+raised+" lensSpacing="+clear+" lensRest="+rest;
    }
}
}
