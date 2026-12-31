using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinDis {
    // Fixed numeric commands. No file names, URLs or process arguments over the wire.
    internal static class DockPreferences {
        public const int Read=0,Always=1,Light=2,Magnify=3,Still=4,Size=5,Corners=6;
        public static readonly uint Message=RegisterWindowMessage("WinDis.Dock.Preferences.1");
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out int process);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w,uint message,IntPtr code,IntPtr value,uint flags,uint timeout,out IntPtr reply);

        public static int Request(int operation,int value=0){
            if(Message==0)return 0;
            try{
                IntPtr window=FindWindow(null,"WinDis Dock");
                int pid;IntPtr result;
                if(window==IntPtr.Zero||GetWindowThreadProcessId(window,out pid)==0)return 0;
                string path=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Dock","WinDis.Dock.exe"));
                using(var p=Process.GetProcessById(pid))
                    if(!String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return 0;
                return SendMessageTimeout(window,Message,(IntPtr)operation,(IntPtr)value,2,650,out result)==IntPtr.Zero?0:result.ToInt32();
            }catch{return 0;}
        }
    }
}
