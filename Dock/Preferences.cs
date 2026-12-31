using System;
using System.Windows.Controls;

namespace WinDis {
partial class DockWindow {
    void Palette(bool light){
        lightDock=light;
        glassPlate.Background=light?Liquid.LightRail:Liquid.Rail;
        foreach(var item in items)item.Dot.Fill=Marker;
        foreach(Border bar in plusCross.Children)bar.Background=Marker;
    }
    int Status(){
        return (sizePercent<<8)|(alwaysVisible?1:0)|(lightDock?2:0)|(magnify?4:0)|(reduceMotion?8:0)|(compactDock?16:0);
    }
    IntPtr PreferenceMessage(IntPtr win,int message,IntPtr action,IntPtr payload,ref bool handled){
        if(DockPreferences.Message==0||message!=DockPreferences.Message)return IntPtr.Zero;
        handled=true;
        long op=action.ToInt64(),n=payload.ToInt64();
        if(op==DockPreferences.Read)return (IntPtr)Status();
        if(dialogOpen||internalDragging||adjusting||menuOpen||externalDragging)return IntPtr.Zero;
        if(op==DockPreferences.Corners){
            if(!smoke)Dispatcher.BeginInvoke(new Action(ChangeCorners));
            return (IntPtr)Status();
        }
        if(op==DockPreferences.Size){
            if(n<65||n>118)return IntPtr.Zero;
            sizePercent=(int)n;compactDock=false;Place();
        }else{
            if(n!=0&&n!=1)return IntPtr.Zero;
            switch(op){
                case DockPreferences.Always:
                    alwaysVisible=n==1;lastPointer=DateTime.UtcNow;
                    if(alwaysVisible&&!suppressed)Motion(true);break;
                case DockPreferences.Light:Palette(n==1);break;
                case DockPreferences.Magnify:magnify=n==1;Place();break;
                case DockPreferences.Still:reduceMotion=n==1;Place();break;
                default:return IntPtr.Zero;
            }
        }
        return SaveOptions()?(IntPtr)Status():IntPtr.Zero;
    }
    bool PreferenceTest(){
        if(!smoke)return false;
        int original=Status();bool handled=false;
        var bad=PreferenceMessage(hwnd,(int)DockPreferences.Message,(IntPtr)DockPreferences.Size,(IntPtr)120,ref handled);
        var flat=PreferenceMessage(hwnd,(int)DockPreferences.Message,(IntPtr)DockPreferences.Magnify,IntPtr.Zero,ref handled);
        bool changed=flat!=IntPtr.Zero&&!magnify;
        var reset=PreferenceMessage(hwnd,(int)DockPreferences.Message,(IntPtr)DockPreferences.Magnify,(IntPtr)1,ref handled);
        return bad==IntPtr.Zero&&handled&&changed&&(int)reset==original;
    }
}
}
