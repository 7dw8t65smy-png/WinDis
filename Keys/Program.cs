using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Forms;

namespace WinDis.Keys {
    // All non-Windows keys are reduced to a one-bit "another key" signal.
    enum Kind { Other, Left, Right }
    sealed class Gesture {
        bool left, right, chord;
        public bool Active { get { return left || right; } }
        public bool Handle(Kind key, bool down, bool injected, bool own, bool modifiersHeld) {
            if(own)return false;
            if(injected) { if(Active)chord=true; return false; }
            if(key==Kind.Other) { if(Active)chord=true; return false; }
            bool already=key==Kind.Left?left:right;
            if(down) {
                if(already)return false; // physical auto-repeat does not reset a chord
                if(Active) chord=true; else chord=modifiersHeld;
                if(key==Kind.Left)left=true;else right=true;
                return false; // always let Win-down reach Windows
            }
            if(!already)return false; // never intercept a release received without its matching down
            if(key==Kind.Left)left=false;else right=false;
            bool tap=!Active&&!chord&&!modifiersHeld;
            if(!Active)chord=false;
            return tap;
        }
        public void Invalidate() { if(Active)chord=true; }
    }

    static class Program {
        const int WH_KEYBOARD_LL=13, WM_KEYDOWN=0x100, WM_KEYUP=0x101, WM_SYSKEYDOWN=0x104, WM_SYSKEYUP=0x105;
        const int VK_LWIN=0x5B,VK_RWIN=0x5C,VK_MASK=0xE8;
        const uint KEYUP=2, EXTENDED=1, INJECTED=0x10, LOWER_INTEGRITY_INJECTED=2;
        static readonly UIntPtr marker=new UIntPtr(0x57494E44u);
        static IntPtr hook;
        static Process dock;
        static readonly Gesture gesture=new Gesture();
        static LowLevelKeyboardProc callback=HookProc;
        static Control pump;
        static string launchPath;
        [STAThread] static int Main(string[] args) {
            if(Array.IndexOf(args,"--selftest")>=0)return SelfTest();
            var pos=Array.IndexOf(args,"--dock-pid"); int pid;
            if(pos<0 || pos+1>=args.Length || !Int32.TryParse(args[pos+1],out pid))return 2;
            launchPath=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Launchpad","WinDis.Launchpad.exe"));
            if(!File.Exists(launchPath))return 3;
            try {
                dock=Process.GetProcessById(pid);
                if(!dock.ProcessName.StartsWith("WinDis.Dock", StringComparison.OrdinalIgnoreCase))return 4;
                string dir=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Dock"))+Path.DirectorySeparatorChar;
                string image=Path.GetFullPath(dock.MainModule.FileName);
                if(!image.StartsWith(dir,StringComparison.OrdinalIgnoreCase))return 4;
                if(dock.HasExited)return 4;
            }catch{return 4;}
            bool created;
            using(var mutex=new Mutex(true,"Local\\WinDis.Keys",out created)) {
                if(!created)return 0;
                try {
                    // A dedicated message pump is essential for WH_KEYBOARD_LL.
                    hook=SetWindowsHookEx(WH_KEYBOARD_LL,callback,GetModuleHandle(null),0);
                    if(hook==IntPtr.Zero)return 5;
                    // Queue work on the message loop, outside the low-level hook. No idle timer.
                    using(pump=new Control()) {
                        var handle=pump.Handle;
                        dock.Exited+=delegate{
                            try{pump.BeginInvoke(new Action(Application.ExitThread));}
                            catch(InvalidOperationException){}
                        };
                        dock.EnableRaisingEvents=true;
                        if(DockAlive())Application.Run();
                    }
                }finally{

                    if(hook!=IntPtr.Zero){UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
                    if(dock!=null)dock.Dispose();
                    mutex.ReleaseMutex();
                }
            }
            return 0;
        }
        static bool DockAlive(){try{return dock!=null&&!dock.HasExited;}catch{return false;}}
        static void TryLaunch() {
            if(!DockAlive()||!File.Exists(launchPath))return;
            try {string signal="Local\\WinDis.Launchpad."+WindowsIdentity.GetCurrent().User.Value+".Toggle";try{using(var h=EventWaitHandle.OpenExisting(signal,EventWaitHandleRights.Modify)){if(h.Set())return;}}catch{}Process.Start(new ProcessStartInfo(launchPath,"--toggle"){WorkingDirectory=Path.GetDirectoryName(launchPath),UseShellExecute=true});}
            catch { /* never obstruct Windows keys because a separate app failed */ }
        }
        static bool Held(int vk){return (GetAsyncKeyState(vk)&0x8000)!=0;}
        static IntPtr HookProc(int nCode, IntPtr msg, IntPtr ptr) {
            if(nCode<0)return CallNextHookEx(hook,nCode,msg,ptr);
            try {
                int m=msg.ToInt32();bool down=m==WM_KEYDOWN||m==WM_SYSKEYDOWN;bool up=m==WM_KEYUP||m==WM_SYSKEYUP;
                if(!down&&!up)return CallNextHookEx(hook,nCode,msg,ptr);
                var e=(KBDLLHOOKSTRUCT)Marshal.PtrToStructure(ptr,typeof(KBDLLHOOKSTRUCT));
                Kind key=e.vkCode==VK_LWIN?Kind.Left:e.vkCode==VK_RWIN?Kind.Right:Kind.Other;
                bool injected=(e.flags&(INJECTED|LOWER_INTEGRITY_INJECTED))!=0;
                bool own=injected&&e.dwExtraInfo==marker;
                bool mod=false;
                if(key!=Kind.Other&&!injected) {
                    mod=Held(0x10)||Held(0x11)||Held(0x12)||Held(key==Kind.Left?VK_RWIN:VK_LWIN);
                }
                bool tap=gesture.Handle(key,down,injected,own,mod);
                if(tap&&up&&DockAlive()&&File.Exists(launchPath)) {
                    // Windows already saw the physical Win down. Do not replay any user keys.
                    // An unassigned key masks shell Start for this standalone tap only.
                    // Replace its physical key-up only if the entire synthetic sequence was accepted.
                    INPUT[] events={Key(VK_MASK,0),Key(VK_MASK,KEYUP),Key((int)e.vkCode,KEYUP|EXTENDED)};
                    uint accepted=SendInput((uint)events.Length,events,Marshal.SizeOf(typeof(INPUT)));
                    if(accepted==(uint)events.Length) {pump.BeginInvoke(new Action(TryLaunch));return new IntPtr(1);}
                    // If UIPI or another error blocks SendInput, preserve the actual Win-up.
                    if(accepted==1)SendInput(1,new INPUT[]{Key(VK_MASK,KEYUP)},Marshal.SizeOf(typeof(INPUT)));
                }
            }catch{gesture.Invalidate();}
            return CallNextHookEx(hook,nCode,msg,ptr);
        }
        static INPUT Key(int vk,uint flags) {
            var item=new INPUT();item.type=1;item.data.keyboard=new KEYBDINPUT{wVk=(ushort)vk,dwFlags=flags,dwExtraInfo=marker};return item;
        }
        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT {public uint vkCode,scanCode,flags,time;public UIntPtr dwExtraInfo;}
        [StructLayout(LayoutKind.Sequential)] struct INPUT {public uint type;public INPUTUNION data;}
        [StructLayout(LayoutKind.Explicit)] struct INPUTUNION {
            [FieldOffset(0)]public KEYBDINPUT keyboard;
            [FieldOffset(0)]public MOUSEINPUT mouse;
        }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT{public ushort wVk,wScan;public uint dwFlags,time;public UIntPtr dwExtraInfo;}
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT{public int dx,dy;public uint mouseData,dwFlags,time;public UIntPtr dwExtraInfo;}
        delegate IntPtr LowLevelKeyboardProc(int nCode,IntPtr wParam,IntPtr lParam);
        [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWindowsHookEx(int idHook,LowLevelKeyboardProc proc,IntPtr hMod,uint thread);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr w,IntPtr l);
        [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,INPUT[] input,int size);
        static int SelfTest(){
            var lines=new System.Collections.Generic.List<string>();int failures=0;
            Action<string,bool> check=delegate(string label,bool success){lines.Add((success?"PASS ":"FAIL ")+label);if(!success)failures++;};
            var s=new Gesture();
            check("left down forwarded",!s.Handle(Kind.Left,true,false,false,false));
            check("left lone up intercept",s.Handle(Kind.Left,false,false,false,false));
            check("right down forwarded",!s.Handle(Kind.Right,true,false,false,false));
            check("right lone up intercept",s.Handle(Kind.Right,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,false);
            check("chord key forwarded",!s.Handle(Kind.Other,true,false,false,false));
            check("chord release forwarded",!s.Handle(Kind.Left,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,false);s.Handle(Kind.Left,true,false,false,false);
            check("repeat alone yields single tap",s.Handle(Kind.Left,false,false,false,false));
            check("duplicate release forwarded",!s.Handle(Kind.Left,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,false);s.Handle(Kind.Other,true,false,false,false);s.Handle(Kind.Left,true,false,false,false);
            check("repeat never clears chord",!s.Handle(Kind.Left,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,true,false,false);
            check("injected tap never intercepts",!s.Handle(Kind.Left,false,true,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,false);s.Handle(Kind.Other,true,true,false,false);
            check("external injected input invalidates tap",!s.Handle(Kind.Left,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,false);s.Handle(Kind.Other,true,true,true,false);
            check("own synthetic event ignored",s.Handle(Kind.Left,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,false);s.Handle(Kind.Right,true,false,false,true);
            check("two Win keys release left",!s.Handle(Kind.Left,false,false,false,true));
            check("two Win keys release right",!s.Handle(Kind.Right,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,true);
            check("modifier held before Win suppresses tap",!s.Handle(Kind.Left,false,false,false,false));
            s=new Gesture();s.Handle(Kind.Left,true,false,false,false);
            check("modifier held at release suppresses tap",!s.Handle(Kind.Left,false,false,false,true));
            check("orphan release forwarded",!new Gesture().Handle(Kind.Right,false,false,false,false));
            check("native INPUT union size correct for architecture",Marshal.SizeOf(typeof(INPUT))==(IntPtr.Size==8?40:28));
            File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"selftest.txt"),lines.ToArray());
            return failures==0?0:1;
        }
    }
}
