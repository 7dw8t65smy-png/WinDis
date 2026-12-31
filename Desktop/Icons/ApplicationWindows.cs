using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

// Only enumerate switchable top-level windows. No window text is saved. Browser
// captions are reduced to a service hint when a relevant widget is active.
// A caption is never trusted to identify an editor for a write.
internal static class ApplicationWindows {
    internal sealed class Entry {
        public IntPtr Handle;
        public uint Pid;
        public long Birth;
        public string Exe="",Path="",Id="",Service="",Browser="",Media="",Site="";
        public int Unread;
        public bool Minimized,Maximized;
        public bool Same(Entry b){
            return b!=null&&Handle==b.Handle&&Pid==b.Pid&&Birth==b.Birth&&Id==b.Id&&Path==b.Path&&
                Service==b.Service&&Minimized==b.Minimized&&Maximized==b.Maximized&&Unread==b.Unread&&Media==b.Media&&Site==b.Site;
        }
    }
    internal enum Action { Show, Minimize, Zoom, Left, Right, Side }
    internal delegate bool Visit(IntPtr h,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit callback,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,int flag);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr hwnd,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder buffer,int length);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder name,ref int length);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p,ref uint length,StringBuilder id);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process,out long born,out long exit,out long kernel,out long user);
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    internal static readonly uint Self=GetCurrentProcessId();
    internal static bool Top(IntPtr h){return h!=IntPtr.Zero&&(GetLong(h,-16).ToInt64()&0x40000000L)==0;}
    internal static string BrowserOf(string source){
        if(String.IsNullOrEmpty(source))return "";
        string id=source.ToLowerInvariant();
        id=id.Substring(id.LastIndexOf('\\')+1);
        if(id.EndsWith(".exe"))id=id.Substring(0,id.Length-4);
        if(id=="chrome"||id.StartsWith("chrome.")||id=="google chrome")return "chrome";
        if(id=="msedge"||id.StartsWith("msedge.")||id.StartsWith("microsoft.microsoftedge_"))return "msedge";
        if(id=="firefox"||id.StartsWith("mozilla.firefox")||id.StartsWith("firefox."))return "firefox";
        if(id=="brave"||id.StartsWith("brave."))return "brave";
        if(id=="browser"||id.StartsWith("yandex."))return "browser";
        if(id=="opera"||id.StartsWith("opera."))return "opera";
        if(id=="vivaldi"||id.StartsWith("vivaldi."))return "vivaldi";
        return "";
    }
    static string ServiceOf(string name,string appId){
        string id=appId.ToLowerInvariant();
        if(name=="chatgpt"||id.StartsWith("openai.chatgpt_"))return "chatgpt";
        if(name=="telegram"||id.StartsWith("telegrammessengerllp.telegramdesktop_"))return "telegram";
        if(name=="spotify"||id.StartsWith("spotifyab.spotifymusic_"))return "spotify";
        if(name=="youtube"||id.StartsWith("google.youtube"))return "youtube";
        return "";
    }
    internal static string Normalize(string s){
        return String.Join(" ",(s??"").Trim().TrimStart('▶','♫','\u200e','\u200f',' ').Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
    }
    internal static void IdentifyMedia(Entry entry,string caption){
        entry.Site=entry.Media="";
        string s=Normalize(caption);
        if(s.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)||s.StartsWith("ChatGPT - ",StringComparison.OrdinalIgnoreCase)||
           s.StartsWith("ChatGPT — ",StringComparison.OrdinalIgnoreCase)||s.StartsWith("ChatGPT: ",StringComparison.OrdinalIgnoreCase)){
            entry.Site="chatgpt";
        }
        foreach(string mark in new[]{" - YouTube Music"," - YouTube"," – YouTube"," — YouTube"," | Spotify"," - Spotify"," • Spotify"}){
            int end=s.LastIndexOf(mark,StringComparison.OrdinalIgnoreCase);
            if(end<1)continue;
            string tail=s.Substring(end+mark.Length);
            if(tail.Length!=0&&!tail.StartsWith(" - ")&&!tail.StartsWith(" — ")&&!tail.StartsWith(" – ")&&!tail.StartsWith(" | "))continue;
            entry.Site=mark.Contains("Spotify")?"spotify":"youtube";
            entry.Media=Normalize(s.Substring(0,end));
            break;
        }
    }
    internal static bool MatchMedia(Entry item,string title,string artist){
        string text=Normalize(title),by=Normalize(artist);
        if(text.Length==0||(item.Site!="youtube"&&item.Site!="spotify"))return false;
        string caption=item.Media;
        if(caption.StartsWith("(")){
            int n=caption.IndexOf(") ");
            if(n>1&&n<9&&caption.Substring(1,n-1).All(Char.IsDigit))caption=caption.Substring(n+2);
        }
        if(String.Equals(caption,text,StringComparison.OrdinalIgnoreCase))return true;
        if(by.Length==0)return false;
        foreach(string sep in new[]{" - "," • "," · "," – "," — "})
            if(String.Equals(caption,text+sep+by,StringComparison.OrdinalIgnoreCase)||String.Equals(caption,by+sep+text,StringComparison.OrdinalIgnoreCase))return true;
        return false;
    }
    static Entry Info(uint pid){
        IntPtr process=OpenProcess(0x1000,false,pid);
        if(process==IntPtr.Zero)return null;
        try{
            int length=1024;var path=new StringBuilder(length);
            long start,exit,k,u;
            if(!QueryFullProcessImageName(process,0,path,ref length)||!GetProcessTimes(process,out start,out exit,out k,out u))return null;
            string exe=Path.GetFileNameWithoutExtension(path.ToString()).ToLowerInvariant();
            if(exe.StartsWith("windis")&&exe!="windisfinder"||exe=="shellexperiencehost"||exe=="startmenuexperiencehost"||exe=="searchhost"||exe=="textinputhost"||exe=="lockapp")return null;
            uint n=512;var id=new StringBuilder((int)n);
            string aumid=GetApplicationUserModelId(process,ref n,id)==0?id.ToString():"";
            return new Entry{Pid=pid,Birth=start,Exe=exe,Path=path.ToString(),Id=aumid,Service=ServiceOf(exe,aumid),Browser=BrowserOf(exe)};
        }finally{CloseHandle(process);}
    }
    internal static List<Entry> Read(bool media,IntPtr fixture){
        var rows=new List<Entry>();
        var processes=new Dictionary<uint,Entry>();var shell=GetShellWindow();
        EnumWindows(delegate(IntPtr h,IntPtr unused){
            try{
                if(fixture!=IntPtr.Zero&&h!=fixture)return true;
                if(h==shell||!IsWindowVisible(h)||!Top(h))return true;
                long style=GetLong(h,-20).ToInt64();
                if((style&0x08000080L)!=0||((style&0x40000)==0&&GetWindow(h,4)!=IntPtr.Zero))return true;
                uint pid;GetWindowThreadProcessId(h,out pid);
                if(pid==0||pid==Self&&fixture==IntPtr.Zero)return true;
                int cloaked;if(DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked!=0)return true;
                Entry info;if(!processes.TryGetValue(pid,out info))processes[pid]=info=Info(pid);
                if(info==null)return true;
                bool detail=media&&info.Browser!=""||info.Service=="telegram";
                var text=new StringBuilder(detail?768:2);
                if(GetWindowText(h,text,text.Capacity)==0)return true;
                var entry=new Entry{Handle=h,Pid=pid,Birth=info.Birth,Exe=info.Exe,Path=info.Path,Id=info.Id,Service=info.Service,
                    Browser=info.Browser,Minimized=IsIconic(h),Maximized=IsZoomed(h)};
                if(detail&&info.Browser!="")IdentifyMedia(entry,text.ToString());
                if(info.Service=="telegram"){
                    var s=text.ToString();int end=s.IndexOf(')');
                    if(s.StartsWith("(")&&end>1&&end<9)Int32.TryParse(s.Substring(1,end-1),out entry.Unread);
                }
                rows.Add(entry);
            }catch{}
            return rows.Count<128;
        },IntPtr.Zero);
        return rows;
    }
    internal static bool Valid(Entry e){
        uint pid;
        if(e==null||!IsWindowVisible(e.Handle)||GetWindowThreadProcessId(e.Handle,out pid)==0||pid!=e.Pid)return false;
        var info=Info(pid);
        return info!=null&&info.Birth==e.Birth&&info.Path==e.Path;
    }
    internal static bool StillOnSite(Entry entry){
        if(!Valid(entry)||entry.Browser==""||entry.Site=="")return false;
        var caption=new StringBuilder(768);
        if(GetWindowText(entry.Handle,caption,caption.Capacity)==0)return false;
        var current=new Entry();
        IdentifyMedia(current,caption.ToString());
        return current.Site==entry.Site&&current.Media==entry.Media;
    }
    internal static bool Apply(Entry e,Action action){
        if(!Valid(e))return false;
        IntPtr h=e.Handle;
        if(action==Action.Minimize)return ShowWindowAsync(h,6);
        if(action==Action.Zoom)return ShowWindowAsync(h,IsZoomed(h)?9:3);
        if(IsIconic(h)||action!=Action.Show&&IsZoomed(h))ShowWindowAsync(h,9);
        if(action!=Action.Show){
            var area=System.Windows.Forms.Screen.FromHandle(h).WorkingArea;
            int width=action==Action.Side?Math.Min(area.Width,Math.Max(430,area.Width/3)):area.Width/2;
            int x=action==Action.Left?area.Left:area.Right-width;
            int gap=area.Height>=700?42:25;
            if(!SetWindowPos(h,IntPtr.Zero,x+7,area.Top+gap,width-14,area.Height-gap-90,0x4000|4|16))return false;
        }
        return SetForegroundWindow(h)||action!=Action.Show;
    }

    // Out-of-context top-level notifications only. No global keyboard/mouse hook.
    internal sealed class Watch:IDisposable {
        delegate void Callback(IntPtr hook,uint what,IntPtr window,int obj,int child,uint tid,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr dll,Callback cb,uint pid,uint tid,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        readonly List<IntPtr> handles=new List<IntPtr>();
        readonly Callback callback;
        bool closed;
        internal Watch(System.Action<uint,IntPtr> signal){
            callback=(hook,id,h,obj,child,tid,time)=>{
                if(closed||obj!=0||child!=0||h==IntPtr.Zero)return;
                try{
                    if(id==0x8002&&(GetLong(h,-20).ToInt64()&0x08000080L)!=0)return;
                    if(id==0x8001||Top(h))signal(id,h);
                }catch{}
            };
            Register(0x8001,0x8003);Register(0x16,0x17);Register(0x800C,0x800C);Register(3,3);
        }
        void Register(uint first,uint last){
            var h=SetWinEventHook(first,last,IntPtr.Zero,callback,0,0,2);
            if(h!=IntPtr.Zero)handles.Add(h);
        }
        public void Dispose(){closed=true;foreach(var h in handles)UnhookWinEvent(h);handles.Clear();}
    }
}
