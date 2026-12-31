using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WinDis.Controls
{
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator {
        [PreserveSig] int EnumAudioEndpoints(int flow,int state,out IntPtr devs);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IMMDevice dev);
        int GetDevice(string id,out IMMDevice dev);
        int RegisterEndpointNotificationCallback(IntPtr callback);
        int UnregisterEndpointNotificationCallback(IntPtr callback);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice {
        [PreserveSig] int Activate(ref Guid iid,int ctx,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
        [PreserveSig] int OpenPropertyStore(int mode,out IntPtr store);[PreserveSig] int GetId(out IntPtr id);[PreserveSig] int GetState(out int state);
    }
    // All COM objects are scoped to one worker pass. Never keep a session pointer
    // in the UI across a device removal, application exit, or audio service restart.
    internal static class AppAudio
    {
        internal sealed class Output { public string Id,Name; }
        internal sealed class Session
        {
            public int Pid; public long Started;
            public string Key,Name,Path,PlayingOn,Preferred;
            public bool Active,Muted,CanRoute;
            public int Level=-1;
        }
        internal sealed class State
        {
            public string DefaultId;
            public readonly List<Output> Devices=new List<Output>();
            public readonly List<Session> Apps=new List<Session>();
            public string Label(string id){
                var item=Devices.FirstOrDefault(x=>Equal(x.Id,id));
                return item!=null?item.Name:String.IsNullOrEmpty(id)?"Нет устройства":"Устройство отключено";
            }
        }
        internal static bool Equal(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static readonly object gate=new object();
        static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
        static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
        static T ObjectFrom<T>(IntPtr p) where T:class{
            try{return (T)Marshal.GetObjectForIUnknown(p);}finally{Marshal.Release(p);}
        }

        [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpoints { void Count(out uint count); void Item(uint index,out IMMDevice device); }
        [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Format; public uint Id; }
        [StructLayout(LayoutKind.Explicit,Size=24)] struct Value {
            [FieldOffset(0)]public ushort Type;
            [FieldOffset(8)]public IntPtr Text;
        }
        [DllImport("ole32.dll")]static extern int PropVariantClear(ref Value value);
        [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProperties { void Count();void At();void Get(ref Key key,out Value value); }
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IManager { void Control();void Volume();void Sessions(out ISessions sessions); }
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISessions { void Count(out int count);void Item(int index,[MarshalAs(UnmanagedType.IUnknown)]out object session); }
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IControl {
            void State(out int status);void Display();void SetDisplay();void Icon();void SetIcon();
            void Group();void SetGroup();void Register();void Unregister();void Id();void Instance();
            void Pid(out int pid);[PreserveSig]int SystemSound();
        }
        [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILevel {
            void Set(float volume,ref Guid context);void Get(out float volume);
            void Mute([MarshalAs(UnmanagedType.Bool)]bool muted,ref Guid context);
            void Muted([MarshalAs(UnmanagedType.Bool)]out bool muted);
        }
        // Windows 11 AudioPolicyConfig (21H2+). This optional Windows interface is not
        // part of the stable Core Audio SDK. A failed query must never set a global endpoint.
        [ComImport,Guid("AB3D4648-E242-459F-B02F-541C70306324"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy {
            void GetIids();void GetRuntimeClassName();void GetTrustLevel(); // IInspectable
            void Slot01();void Slot02();void Slot03();void Slot04();void Slot05();
            void Slot06();void Slot07();void Slot08();void Slot09();void Slot10();
            void Slot11();void Slot12();void Slot13();void Slot14();void Slot15();
            void Slot16();void Slot17();void Slot18();void Slot19();
            [PreserveSig]int Set(int pid,int flow,int role,IntPtr endpoint);
            [PreserveSig]int Get(int pid,int flow,int role,out IntPtr endpoint);
        }
        [DllImport("combase.dll",ExactSpelling=true)] static extern int RoInitialize(uint kind);
        [DllImport("combase.dll",ExactSpelling=true)] static extern void RoUninitialize();
        [DllImport("combase.dll",ExactSpelling=true)] static extern int RoGetActivationFactory(IntPtr name,ref Guid iid,out IntPtr factory);
        [DllImport("combase.dll",ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int WindowsCreateString(string text,int len,out IntPtr handle);
        [DllImport("combase.dll",ExactSpelling=true)] static extern int WindowsDeleteString(IntPtr handle);
        [DllImport("combase.dll",ExactSpelling=true)] static extern IntPtr WindowsGetStringRawBuffer(IntPtr handle,out int len);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetApplicationUserModelId(IntPtr process,ref uint length,StringBuilder id);
        const string Prefix=@"\\?\SWD#MMDEVAPI#", Suffix="#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
        internal static string Pack(string id){return String.IsNullOrEmpty(id)?"":Prefix+id+Suffix;}
        internal static string Unpack(string id){
            if(String.IsNullOrEmpty(id))return "";
            if(id.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase))id=id.Substring(Prefix.Length);
            if(id.EndsWith(Suffix,StringComparison.OrdinalIgnoreCase))id=id.Substring(0,id.Length-Suffix.Length);
            return id;
        }
        static IntPtr Handle(string text){if(String.IsNullOrEmpty(text))return IntPtr.Zero;IntPtr p;Check(WindowsCreateString(text,text.Length,out p));return p;}
        sealed class Policy:IDisposable {
            readonly bool initialized;
            IPolicy factory;
            public Policy(){
                initialized=RoInitialize(1)>=0;
                IntPtr name=IntPtr.Zero;
                try{
                    name=Handle("Windows.Media.Internal.AudioPolicyConfig");
                    Guid iid=typeof(IPolicy).GUID;IntPtr ptr;
                    Check(RoGetActivationFactory(name,ref iid,out ptr));
                    factory=ObjectFrom<IPolicy>(ptr);
                }catch(COMException){}catch(InvalidCastException){}
                finally{if(name!=IntPtr.Zero)WindowsDeleteString(name);}
            }
            public string Read(int pid,int role){
                if(factory==null)throw new NotSupportedException();
                IntPtr value=IntPtr.Zero;
                try{
                    int hr=factory.Get(pid,0,role,out value);
                    if(hr==unchecked((int)0x80070490))return ""; // no saved preference
                    Check(hr);
                    if(value==IntPtr.Zero)return "";
                    int len;IntPtr str=WindowsGetStringRawBuffer(value,out len);
                    return Marshal.PtrToStringUni(str,len)??"";
                }finally{if(value!=IntPtr.Zero)WindowsDeleteString(value);}
            }
            public void Write(int pid,int role,string text){
                var p=Handle(text);
                try{Check(factory.Set(pid,0,role,p));}finally{if(p!=IntPtr.Zero)WindowsDeleteString(p);}
            }
            public void Dispose(){Release(factory);if(initialized)RoUninitialize();}
        }
        static string DeviceId(IMMDevice device){
            IntPtr id;Check(device.GetId(out id));
            try{return Marshal.PtrToStringUni(id);}finally{Marshal.FreeCoTaskMem(id);}
        }
        static string DeviceName(IMMDevice device){
            var k=new Key{Format=new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),Id=14};
            IntPtr ptr;Check(device.OpenPropertyStore(0,out ptr));
            var props=ObjectFrom<IProperties>(ptr);
            try{
                Value v;props.Get(ref k,out v);
                try{return v.Type==31?Marshal.PtrToStringUni(v.Text):null;}
                finally{PropVariantClear(ref v);}
            }finally{Release(props);}
        }
        static void Visit(IMMDevice device,Action<IControl,int,int,ILevel> visit){
            Guid iid=typeof(IManager).GUID;object raw=null;ISessions list=null;
            try{
                Check(device.Activate(ref iid,23,IntPtr.Zero,out raw));
                ((IManager)raw).Sessions(out list);
                int count;list.Count(out count);
                for(int i=0;i<count;i++){
                    object item=null;
                    try{
                        list.Item(i,out item);var ctl=(IControl)item;
                        int pid,state;ctl.State(out state);if(state==2||ctl.SystemSound()==0)continue;
                        ctl.Pid(out pid);if(pid<=0)continue;
                        visit(ctl,pid,state,item as ILevel);
                    }catch(COMException){}catch(InvalidCastException){}
                    finally{Release(item);}
                }
            }finally{Release(list);Release(raw);}
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder name,ref int length);
        [DllImport("kernel32.dll")]static extern IntPtr OpenProcess(int access,bool inherit,int pid);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
        static Session Describe(int pid,bool full=true){
            using(var p=Process.GetProcessById(pid)){
                var s=new Session{Pid=pid,Name=p.ProcessName,Started=p.StartTime.ToUniversalTime().Ticks};
                string aumid=null;
                var process=OpenProcess(0x1000,false,pid);
                if(process!=IntPtr.Zero)try{
                    int length=1024;var image=new StringBuilder(length);
                    if(QueryFullProcessImageName(process,0,image,ref length))s.Path=image.ToString();
                    uint size=512;var id=new StringBuilder((int)size);
                    if(GetApplicationUserModelId(process,ref size,id)==0)aumid=id.ToString();
                }finally{CloseHandle(process);}
                if(full&&!String.IsNullOrEmpty(s.Path))try{
                    var v=FileVersionInfo.GetVersionInfo(s.Path);
                    if(!String.IsNullOrWhiteSpace(v.FileDescription))s.Name=v.FileDescription.Trim();
                }catch{}
                s.Key=!String.IsNullOrWhiteSpace(aumid)?"app:"+aumid:!String.IsNullOrEmpty(s.Path)?"path:"+s.Path:"pid:"+pid+":"+s.Started;
                return s;
            }
        }
        static bool Current(Session s){
            try{using(var p=Process.GetProcessById(s.Pid))return !p.HasExited&&p.StartTime.ToUniversalTime().Ticks==s.Started;}catch{return false;}
        }
        static void Enumerate(State state,Action<IMMDevice,string> callback){
            var enumerator=(IMMDeviceEnumerator)new MMDeviceEnumerator();IEndpoints list=null;IMMDevice def=null;
            try{
                if(state!=null&&enumerator.GetDefaultAudioEndpoint(0,1,out def)>=0)state.DefaultId=DeviceId(def);
                IntPtr ptr;Check(enumerator.EnumAudioEndpoints(0,1,out ptr));list=ObjectFrom<IEndpoints>(ptr);
                uint count;list.Count(out count);
                for(uint i=0;i<count;i++){
                    IMMDevice device=null;
                    try{
                        list.Item(i,out device);string id=DeviceId(device);
                        if(state!=null){
                            string name=null;try{name=DeviceName(device);}catch(COMException){}
                            if(String.IsNullOrWhiteSpace(name))name="Выход "+(i+1);
                            if(state.Devices.Any(d=>Equal(d.Name,name)))name+=" ("+(i+1)+")";
                            state.Devices.Add(new Output{Id=id,Name=name});
                        }
                        if(callback!=null)callback(device,id);
                    }catch(COMException){}finally{Release(device);}
                }
            }finally{Release(def);Release(list);Release(enumerator);}
        }
        internal static State Read(bool levelsOnly=false){
            lock(gate){
                var state=new State();
                var apps=new Dictionary<string,Session>(StringComparer.OrdinalIgnoreCase);
                using(var policy=levelsOnly?null:new Policy()){
                    Enumerate(levelsOnly?null:state,delegate(IMMDevice d,string id){
                        Visit(d,delegate(IControl ctl,int pid,int status,ILevel level){
                            Session s;
                            try{s=Describe(pid,!levelsOnly);}catch{return;}
                            s.PlayingOn=id;s.Active=status==1;
                            if(!levelsOnly)try{s.Preferred=Unpack(policy.Read(pid,1));s.CanRoute=true;}catch{s.CanRoute=false;}
                            if(level!=null)try{
                                float v;level.Get(out v);s.Level=(int)Math.Round(v*100);level.Muted(out s.Muted);
                            }catch(COMException){}
                            Session old;
                            if(!apps.TryGetValue(s.Key,out old)||(!old.Active&&s.Active)||
                               (old.Active==s.Active&&Equal(id,s.Preferred)&&!Equal(old.PlayingOn,old.Preferred)))apps[s.Key]=s;
                        });
                    });
                }
                state.Apps.AddRange(apps.Values.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase));
                return state;
            }
        }
        internal static void Route(Session app,string id){
            lock(gate){
                if(!app.CanRoute||!Current(app))throw new InvalidOperationException("Сеанс уже завершён. Обновите список.");
                var now=new State();Enumerate(now,null);
                if(!String.IsNullOrEmpty(id)&&!now.Devices.Any(x=>Equal(x.Id,id)))throw new InvalidOperationException("Устройство отключено.");
                using(var policy=new Policy()){
                    int pid=app.Pid;
                    var old=new[]{policy.Read(pid,0),policy.Read(pid,1)};
                    string request=Pack(id);
                    try{
                        for(int role=0;role<2;role++){
                            if(!Current(app))throw new InvalidOperationException("Приложение уже закрыто.");
                            policy.Write(pid,role,request);
                        }
                        for(int role=0;role<2;role++)if(!Equal(Unpack(policy.Read(pid,role)),id??""))
                            throw new InvalidOperationException("Windows не подтвердила выбор выхода.");
                    }catch{
                        if(Current(app))for(int role=0;role<2;role++)try{policy.Write(pid,role,old[role]);}catch{}
                        throw;
                    }
                }
            }
        }
        internal static void Volume(Session app,int? level,bool? muted){
            lock(gate){
                if(!Current(app))throw new InvalidOperationException("Сеанс уже завершён.");
                bool updated=false;
                Enumerate(null,delegate(IMMDevice d,string id){
                    Visit(d,delegate(IControl ctl,int pid,int status,ILevel target){
                        if(target==null)return;
                        if(pid!=app.Pid){
                            Session s;try{s=Describe(pid,false);}catch{return;}
                            if(!Equal(s.Key,app.Key))return;
                        }
                        Guid ctx=Guid.Empty;
                        if(level.HasValue)target.Set(Math.Max(0,Math.Min(100,level.Value))/100f,ref ctx);
                        if(muted.HasValue)target.Mute(muted.Value,ref ctx);
                        updated=true;
                    });
                });
                if(!updated)throw new InvalidOperationException("Windows не нашла аудиосеанс приложения.");
            }
        }
    }
}
