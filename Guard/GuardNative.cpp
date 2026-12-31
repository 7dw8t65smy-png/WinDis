#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <shellapi.h>
#include <vector>
#include <string>
#include <algorithm>
#include <cstdio>
#include <cwchar>
#include <cstring>
#include <strsafe.h>

#ifndef DESKTOP_GUARD
#define DESKTOP_GUARD 0
#endif
namespace {
 constexpr bool Desktop=DESKTOP_GUARD!=0;
 constexpr DWORD CheckMs=Desktop?500:300;
 const wchar_t* MutexName=Desktop?L"Local\\WinDisDesktopGuard":L"Local\\WinDisTaskbarGuard";
 const wchar_t* StopName=Desktop?L"Local\\WinDisDesktopGuardStop":L"Local\\WinDisTaskbarStop";
 const wchar_t* TrayName=L"Local\\WinDisTaskbarShowOnce";
 std::wstring moduleDir;
 std::wstring base(const std::wstring& name){return moduleDir+L"\\"+name;}
 struct Handle{HANDLE h=nullptr;Handle()=default;explicit Handle(HANDLE value):h(value){}~Handle(){if(h&&h!=INVALID_HANDLE_VALUE)CloseHandle(h);}Handle(const Handle&)=delete;Handle& operator=(const Handle&)=delete;};
 std::wstring Full(const std::wstring& p){wchar_t out[32768];DWORD n=GetFullPathNameW(p.c_str(),32768,out,nullptr);return n&&n<32768?std::wstring(out,n):L"";}
 std::wstring Image(HANDLE h){wchar_t buf[32768];DWORD n=32768;if(!h||!QueryFullProcessImageNameW(h,0,buf,&n))return L"";return std::wstring(buf,n);}
 bool Equal(const std::wstring& a,const std::wstring& b){return !a.empty()&&!b.empty()&&_wcsicmp(a.c_str(),b.c_str())==0;}
 bool ValidOwner(HANDLE h,const std::wstring& expected){return h&&WaitForSingleObject(h,0)==WAIT_TIMEOUT&&Equal(Full(Image(h)),Full(expected));}
 bool Class(HWND h,const wchar_t* name){wchar_t s[128];return h&&GetClassNameW(h,s,128)>0&&wcscmp(s,name)==0;}
 std::wstring ExplorerPath(){wchar_t path[MAX_PATH];UINT n=GetWindowsDirectoryW(path,MAX_PATH);return n&&n<MAX_PATH?std::wstring(path,n)+L"\\explorer.exe":L"";}
 DWORD explorerPid=0; HWND fixtureWindow=nullptr,fixtureSecondary=nullptr; bool fixtureMode=false;
 bool ExplorerWindow(HWND h){DWORD pid=0;GetWindowThreadProcessId(h,&pid);if(!pid)return false;Handle process(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid));return Equal(Image(process.h),ExplorerPath());}
 bool PrimaryDescriptor(bool shellPrimaryClass,bool primaryMonitor,bool explorer){return shellPrimaryClass&&primaryMonitor&&explorer;}
 bool OnPrimaryMonitor(HWND h){HMONITOR monitor=MonitorFromWindow(h,MONITOR_DEFAULTTONEAREST);MONITORINFO info{};info.cbSize=sizeof(info);return monitor&&GetMonitorInfoW(monitor,&info)&&(info.dwFlags&MONITORINFOF_PRIMARY)!=0;}
 bool IsPrimaryTaskbar(HWND h){if(fixtureMode)return PrimaryDescriptor(h==fixtureWindow,h==fixtureWindow,h==fixtureWindow||h==fixtureSecondary);return Class(h,L"Shell_TrayWnd")&&OnPrimaryMonitor(h)&&ExplorerWindow(h);}
 struct EnumData{std::vector<HWND>* out;};
 BOOL CALLBACK EnumBars(HWND h,LPARAM p){auto& v=*reinterpret_cast<EnumData*>(p)->out;
   if(!Desktop){if(IsPrimaryTaskbar(h))v.push_back(h);}
   else if((Class(h,L"Progman")||Class(h,L"WorkerW"))&&ExplorerWindow(h)){HWND view=FindWindowExW(h,nullptr,L"SHELLDLL_DefView",nullptr);HWND list=view?FindWindowExW(view,nullptr,L"SysListView32",nullptr):nullptr;if(list&&ExplorerWindow(list))v.push_back(list);}
   return TRUE;
 }
 std::vector<HWND> Bars(){if(fixtureMode){std::vector<HWND> fixture;if(fixtureWindow&&(Desktop||IsPrimaryTaskbar(fixtureWindow)))fixture.push_back(fixtureWindow);if(!Desktop&&fixtureSecondary&&IsPrimaryTaskbar(fixtureSecondary))fixture.push_back(fixtureSecondary);return fixture;}std::vector<HWND> v;EnumData d{&v};EnumWindows(EnumBars,reinterpret_cast<LPARAM>(&d));return v;}
 bool NativeIconsPreference(){DWORD hidden=0,size=sizeof(hidden);LONG status=RegGetValueW(HKEY_CURRENT_USER,L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced",L"HideIcons",RRF_RT_REG_DWORD,nullptr,&hidden,&size);return status!=ERROR_SUCCESS||hidden==0;}
 HWND hiddenPrimary=nullptr;DWORD hiddenPid=0,hiddenThread=0;
 void RestoreFormerPrimary(){if(Desktop||fixtureMode||!hiddenPrimary)return;if(IsPrimaryTaskbar(hiddenPrimary))return;DWORD pid=0,thread=GetWindowThreadProcessId(hiddenPrimary,&pid);if(IsWindow(hiddenPrimary)&&pid==hiddenPid&&thread==hiddenThread&&Class(hiddenPrimary,L"Shell_TrayWnd")&&ExplorerWindow(hiddenPrimary)&&!IsWindowVisible(hiddenPrimary))ShowWindowAsync(hiddenPrimary,SW_SHOWNA);hiddenPrimary=nullptr;hiddenPid=hiddenThread=0;}
 void ChangeVisible(HWND h,bool show){if(!IsWindow(h)||((IsWindowVisible(h)!=FALSE)==show))return;if(fixtureMode){ShowWindow(h,show?SW_SHOWNA:SW_HIDE);return;}if(!Desktop&&!IsPrimaryTaskbar(h))return;if(!Desktop&&!show){DWORD pid=0,thread=GetWindowThreadProcessId(h,&pid);if(ShowWindowAsync(h,SW_HIDE)){hiddenPrimary=h;hiddenPid=pid;hiddenThread=thread;}}else{ShowWindowAsync(h,show?SW_SHOWNA:SW_HIDE);if(!Desktop&&hiddenPrimary==h){hiddenPrimary=nullptr;hiddenPid=hiddenThread=0;}}}
 // A cache hit can only skip a no-op. Every visibility change still goes
 // through the complete Explorer, class and monitor checks in Bars().
 struct HiddenSurface {
   HWND window=nullptr;
   DWORD process=0,thread=0;
   ULONGLONG audit=0;
   void Remember(HWND h){
     window=h;thread=GetWindowThreadProcessId(h,&process);audit=GetTickCount64()+3500;
   }
   bool Unchanged()const{
     if(!window||GetTickCount64()>=audit||IsWindowVisible(window))return false;
     DWORD pid=0,tid=GetWindowThreadProcessId(window,&pid);
     if(!pid||pid!=process||tid!=thread)return false;
     if(!Desktop)return Class(window,L"Shell_TrayWnd")&&OnPrimaryMonitor(window);
     HWND view=GetParent(window);
     return Class(window,L"SysListView32")&&Class(view,L"SHELLDLL_DefView")&&
            (Class(GetParent(view),L"Progman")||Class(GetParent(view),L"WorkerW"));
   }
 } hidden;
 void SetVisible(bool show,bool preference=true){
   if(show&&Desktop&&!preference)return;
   if(!show&&!fixtureMode&&hidden.Unchanged())return;
   hidden.window=nullptr;
   if(!Desktop)RestoreFormerPrimary();
   auto bars=Bars();
   for(HWND h:bars)ChangeVisible(h,show);
   if(!show&&!fixtureMode&&bars.size()==1)hidden.Remember(bars[0]);
 }
 void Restore(){SetVisible(true,fixtureMode||!Desktop||NativeIconsPreference());}
 void Report(){auto v=Bars();size_t visible=0;for(HWND h:v)if(IsWindowVisible(h))visible++;SYSTEMTIME when;GetLocalTime(&when);FILE* file=nullptr;if(_wfopen_s(&file,base(Desktop?L"desktop-guard-status.txt":L"status.txt").c_str(),L"wb")==0){TIME_ZONE_INFORMATION tz{};DWORD mode=GetTimeZoneInformation(&tz);LONG offset=-(tz.Bias+(mode==TIME_ZONE_ID_DAYLIGHT?tz.DaylightBias:mode==TIME_ZONE_ID_STANDARD?tz.StandardBias:0));char sign=offset<0?'-':'+';int absMinutes=abs(offset);fprintf(file,"Found=%zu Visible=%zu At=%04d-%02d-%02dT%02d:%02d:%02d.%03d0000%c%02d:%02d",v.size(),visible,when.wYear,when.wMonth,when.wDay,when.wHour,when.wMinute,when.wSecond,when.wMilliseconds,sign,absMinutes/60,absMinutes%60);fclose(file);}}
 bool Signal(const wchar_t* name){Handle e(OpenEventW(EVENT_MODIFY_STATE,FALSE,name));return e.h&&SetEvent(e.h);}
 std::string ReadSmall(const std::wstring& path){Handle file(CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr));if(file.h==INVALID_HANDLE_VALUE)return {};char buf[4097];DWORD got=0;if(!ReadFile(file.h,buf,4096,&got,nullptr)||got==4096)return {};return std::string(buf,got);}
 bool WindowsModeText(std::string mode){if(mode.size()>=3&&(unsigned char)mode[0]==0xEF&&(unsigned char)mode[1]==0xBB&&(unsigned char)mode[2]==0xBF)mode.erase(0,3);auto first=mode.find_first_not_of(" \t\r\n");auto last=mode.find_last_not_of(" \t\r\n");return first!=std::string::npos&&mode.substr(first,last-first+1)=="Windows";} bool WindowsDesktopMode(){return WindowsModeText(ReadSmall(base(L"desktop-mode.txt")));}
 ULONGLONG Value(const FILETIME& t){ULARGE_INTEGER a;a.LowPart=t.dwLowDateTime;a.HighPart=t.dwHighDateTime;return a.QuadPart;}
 bool GoodDiagnosticText(const std::string& s){return s.find("mode=zorder;")!=std::string::npos&&s.find("nextIsShell=True")!=std::string::npos&&s.find("ordinaryBelow=0")!=std::string::npos&&s.find("topmost=False")!=std::string::npos&&s.find("visible=True")!=std::string::npos;}
 bool GoodDiagnostic(const std::wstring& p,ULONGLONG started){WIN32_FILE_ATTRIBUTE_DATA a{};if(!GetFileAttributesExW(p.c_str(),GetFileExInfoStandard,&a))return false;if(Value(a.ftLastWriteTime)+10000000ULL<started)return false;return GoodDiagnosticText(ReadSmall(p));}
 struct GuardState {
   HANDLE stop=nullptr;HWINEVENTHOOK hook=nullptr;ULONGLONG showUntil=0;bool live=false;
 } state;
 void CALLBACK Observer(HWINEVENTHOOK,DWORD,HWND win,LONG object,LONG child,DWORD,DWORD){
   if(!state.live||Desktop||fixtureMode||!state.stop||WaitForSingleObject(state.stop,0)==WAIT_OBJECT_0||GetTickCount64()<state.showUntil||object!=OBJID_WINDOW||child!=CHILDID_SELF||!win)return;
   if(IsPrimaryTaskbar(win)&&IsWindowVisible(win))ChangeVisible(win,false);
 }
 void RefreshHook(){
   HWND tray=FindWindowW(L"Shell_TrayWnd",nullptr);DWORD pid=0;
   if(tray)GetWindowThreadProcessId(tray,&pid);
   if(state.hook&&pid==explorerPid)return;
   if(!tray||!IsPrimaryTaskbar(tray))pid=0;
   if(pid==explorerPid&&!pid)return;if(state.hook)UnhookWinEvent(state.hook);state.hook=nullptr;explorerPid=pid;if(pid)state.hook=SetWinEventHook(EVENT_OBJECT_SHOW,EVENT_OBJECT_SHOW,nullptr,Observer,pid,0,WINEVENT_OUTOFCONTEXT);}
 // Same message-pump/periodic semantics without CLR/WinForms. Owner death and stop are immediate waits.
 template<typename Tick> void WaitLoop(HANDLE stop,HANDLE owner,HANDLE tray,DWORD period,Tick tick){
   HANDLE hs[3]{stop,owner,tray};DWORD n=tray?3:2;MSG msg{};PeekMessageW(&msg,nullptr,0,0,PM_NOREMOVE);
   if(WaitForSingleObject(stop,0)==WAIT_OBJECT_0||WaitForSingleObject(owner,0)==WAIT_OBJECT_0)return;
   tick(false);ULONGLONG next=GetTickCount64()+period;
   for(;;){ULONGLONG now=GetTickCount64();DWORD wait=now>=next?0:DWORD(next-now);
     DWORD result=MsgWaitForMultipleObjectsEx(n,hs,wait,QS_ALLINPUT,MWMO_INPUTAVAILABLE);
     if(result==WAIT_OBJECT_0||result==WAIT_OBJECT_0+1||result==WAIT_FAILED)break;
     if(tray&&result==WAIT_OBJECT_0+2){tick(true);}
     if(result==WAIT_OBJECT_0+n){while(PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)){if(msg.message==WM_QUIT)return;TranslateMessage(&msg);DispatchMessageW(&msg);}}
     now=GetTickCount64();if(now>=next){if(WaitForSingleObject(stop,0)==WAIT_OBJECT_0||WaitForSingleObject(owner,0)==WAIT_OBJECT_0)break;tick(false);next=now+period;}
   }
 }
 DWORD WINAPI SignalThread(void* p){Sleep(650);SetEvent(static_cast<HANDLE>(p));return 0;}
 LRESULT CALLBACK FixtureProc(HWND h,UINT m,WPARAM w,LPARAM l){return DefWindowProcW(h,m,w,l);}
 bool FixtureCreate(){
   fixtureMode=true;WNDCLASSW c{};c.lpfnWndProc=FixtureProc;c.hInstance=GetModuleHandleW(nullptr);c.lpszClassName=L"WinDis.NativeGuard.IsolatedFixture";if(!RegisterClassW(&c)&&GetLastError()!=ERROR_CLASS_ALREADY_EXISTS)return false;
   fixtureWindow=CreateWindowExW(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE,c.lpszClassName,L"WinDis primary test",WS_POPUP,-32000,-32000,10,10,nullptr,nullptr,c.hInstance,nullptr);if(!Desktop)fixtureSecondary=CreateWindowExW(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE,c.lpszClassName,L"WinDis secondary test",WS_POPUP,-32000,-32000,10,10,nullptr,nullptr,c.hInstance,nullptr);return fixtureWindow!=nullptr&&(Desktop||fixtureSecondary!=nullptr);
 }
 void DestroyFixture(){if(fixtureWindow){DestroyWindow(fixtureWindow);fixtureWindow=nullptr;}if(fixtureSecondary){DestroyWindow(fixtureSecondary);fixtureSecondary=nullptr;}}
 LONG fixtureShows=0;void CALLBACK FixtureWinEvent(HWINEVENTHOOK,DWORD,HWND win,LONG object,LONG child,DWORD,DWORD){if(win==fixtureWindow&&object==OBJID_WINDOW&&child==CHILDID_SELF)InterlockedIncrement(&fixtureShows);}
 bool SelfTest(){
   if(!FixtureCreate())return false;
   bool ok=true;auto check=[&](bool v){if(!v)ok=false;};
   if(!Desktop){ShowWindow(fixtureSecondary,SW_SHOWNA);check(PrimaryDescriptor(true,true,true)&&!PrimaryDescriptor(false,true,true)&&!PrimaryDescriptor(true,false,true)&&!PrimaryDescriptor(true,true,false));check(Bars().size()==1&&Bars()[0]==fixtureWindow&&!IsPrimaryTaskbar(fixtureSecondary));}SetVisible(true);check(IsWindowVisible(fixtureWindow)!=0);SetVisible(false);check(IsWindowVisible(fixtureWindow)==0);if(!Desktop)check(IsWindowVisible(fixtureSecondary)!=0);
   // Preference-hidden desktop remains hidden during attempted fail-open restore.
   if(Desktop){SetVisible(true,false);check(IsWindowVisible(fixtureWindow)==0);}
   Restore();check(IsWindowVisible(fixtureWindow)!=0);if(!Desktop){check(IsWindowVisible(fixtureSecondary)!=0);ShowWindow(fixtureSecondary,SW_HIDE);Restore();check(IsWindowVisible(fixtureSecondary)==0);}
   Handle stop(CreateEventW(nullptr,TRUE,FALSE,nullptr)),owner(CreateEventW(nullptr,TRUE,FALSE,nullptr)),tray(CreateEventW(nullptr,FALSE,FALSE,nullptr));
   int ticks=0;Handle worker(CreateThread(nullptr,0,SignalThread,owner.h,0,nullptr));
   WaitLoop(stop.h,owner.h,Desktop?nullptr:tray.h,CheckMs,[&](bool){++ticks;SetVisible(false);});
   Restore();check(ticks>=2&&IsWindowVisible(fixtureWindow)!=0);if(!Desktop)check(IsWindowVisible(fixtureSecondary)==0);WaitForSingleObject(worker.h,1000);
   HiddenSurface cached;
   cached.Remember(fixtureWindow);
   check(!cached.Unchanged()); // visible target can never be skipped
   cached.audit=0;check(!cached.Unchanged());
   // Separate stop path and immediate tray signal.
   ResetEvent(owner.h);SetEvent(stop.h);ticks=0;WaitLoop(stop.h,owner.h,nullptr,CheckMs,[&](bool){++ticks;});check(ticks==0);ResetEvent(stop.h);
   if(!Desktop){SetEvent(tray.h);int trayTicks=0;Handle waiter(CreateThread(nullptr,0,SignalThread,stop.h,0,nullptr));WaitLoop(stop.h,owner.h,tray.h,CheckMs,[&](bool once){if(once){++trayTicks;SetVisible(true);}});check(trayTicks==1&&IsWindowVisible(fixtureWindow)!=0);WaitForSingleObject(waiter.h,1000);}
   HWND actual=FindWindowW(L"Shell_TrayWnd",nullptr);check(fixtureWindow!=actual);check(ValidOwner(GetCurrentProcess(),Image(GetCurrentProcess()))&&!ValidOwner(GetCurrentProcess(),L"C:\\wrong.exe"));
   check(GoodDiagnosticText("mode=zorder;nextIsShell=True;ordinaryBelow=0;topmost=False;visible=True"));check(!GoodDiagnosticText("mode=zorder;nextIsShell=False;ordinaryBelow=0;topmost=False;visible=True"));check(WindowsModeText("Windows\r\n")&&!WindowsModeText("WinDis")&&!WindowsModeText("NotWindows"));
   std::wstring fixtureDiag=base(L"NativeGuard-QA-"+std::to_wstring(GetCurrentProcessId())+L".txt");FILE* d=nullptr;if(_wfopen_s(&d,fixtureDiag.c_str(),L"wbx")==0){fputs("mode=zorder;nextIsShell=True;ordinaryBelow=0;topmost=False;visible=True",d);fclose(d);FILETIME t;GetSystemTimeAsFileTime(&t);check(GoodDiagnostic(fixtureDiag,Value(t)-20000000ULL));check(!GoodDiagnostic(fixtureDiag,Value(t)+30000000ULL));DeleteFileW(fixtureDiag.c_str());}else check(false);
   std::wstring testEvent=L"Local\\WinDis.NativeGuard.QA."+std::to_wstring(GetCurrentProcessId());Handle named(CreateEventW(nullptr,TRUE,FALSE,testEvent.c_str()));check(named.h&&Signal(testEvent.c_str())&&WaitForSingleObject(named.h,0)==WAIT_OBJECT_0);
   if(!Desktop){SetVisible(false);fixtureShows=0;HWINEVENTHOOK testHook=SetWinEventHook(EVENT_OBJECT_SHOW,EVENT_OBJECT_SHOW,nullptr,FixtureWinEvent,GetCurrentProcessId(),0,WINEVENT_OUTOFCONTEXT);check(testHook!=nullptr);SetVisible(true);ULONGLONG until=GetTickCount64()+600;MSG m;while(fixtureShows==0&&GetTickCount64()<until){MsgWaitForMultipleObjectsEx(0,nullptr,25,QS_ALLINPUT,MWMO_INPUTAVAILABLE);while(PeekMessageW(&m,nullptr,0,0,PM_REMOVE)){TranslateMessage(&m);DispatchMessageW(&m);}}check(fixtureShows>0);if(testHook)UnhookWinEvent(testHook);}
   DestroyFixture();return ok;
 }
 struct DelayData{HANDLE stop;DWORD millis;};
 DWORD WINAPI EndBenchmark(void* p){auto* d=static_cast<DelayData*>(p);Sleep(d->millis);SetEvent(d->stop);return 0;}
 int Benchmark(DWORD millis){if(!FixtureCreate())return 9;Handle stop(CreateEventW(nullptr,TRUE,FALSE,nullptr)),owner(CreateEventW(nullptr,TRUE,FALSE,nullptr));DelayData d{stop.h,millis};Handle thread(CreateThread(nullptr,0,EndBenchmark,&d,0,nullptr));WaitLoop(stop.h,owner.h,nullptr,CheckMs,[&](bool){SetVisible(false);});Restore();WaitForSingleObject(thread.h,1000);DestroyFixture();return 0;}
}
int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR,int){
 wchar_t module[32768];DWORD count=GetModuleFileNameW(nullptr,module,32768);if(!count||count>=32768)return 2;moduleDir=module;size_t slash=moduleDir.find_last_of(L"\\/");moduleDir.resize(slash);
 int argc=0;LPWSTR* argv=CommandLineToArgvW(GetCommandLineW(),&argc);if(!argv)return 2;DWORD pid=0;
 for(int i=1;i<argc;i++){std::wstring arg=argv[i];if(arg==L"--selftest"){LocalFree(argv);return SelfTest()?0:8;}if(arg.rfind(L"--bench-ms=",0)==0){DWORD t=wcstoul(arg.c_str()+11,nullptr,10);LocalFree(argv);return Benchmark(std::max<DWORD>(1000,std::min<DWORD>(30000,t)));}if(arg==L"--probe"){LocalFree(argv);Report();return 0;}if(arg==L"--restore"){LocalFree(argv);Signal(StopName);Restore();return 0;}if(arg==L"--tray"&&!Desktop){LocalFree(argv);Signal(TrayName);SetVisible(true);return 0;}
   const wchar_t* prefix=Desktop?L"--desktop-pid=":L"--dock-pid=";if(arg.rfind(prefix,0)==0)pid=wcstoul(arg.c_str()+wcslen(prefix),nullptr,10);
 }LocalFree(argv);if(!pid)return 2;
 Handle owner(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION|SYNCHRONIZE,FALSE,pid));std::wstring expected=Desktop?base(L"WinDisDesktopIcons.exe"):base(L"..\\Dock\\WinDis.Dock.exe");if(!ValidOwner(owner.h,expected))return 3;
 Handle mutex(CreateMutexW(nullptr,TRUE,MutexName));if(!mutex.h)return 4;if(GetLastError()==ERROR_ALREADY_EXISTS)return 0;
 Handle stop(CreateEventW(nullptr,TRUE,FALSE,StopName));Handle tray(Desktop?nullptr:CreateEventW(nullptr,FALSE,FALSE,TrayName));if(!stop.h||(!Desktop&&!tray.h)){ReleaseMutex(mutex.h);return 4;}
 ResetEvent(stop.h);state.stop=stop.h;state.live=true;
 FILETIME created{},exited{},kernel{},user{};if(!GetProcessTimes(owner.h,&created,&exited,&kernel,&user)){state.live=false;Restore();ReleaseMutex(mutex.h);return 5;}
 ULONGLONG started=Value(created);std::wstring diag=base(L"zorder-diagnostic.txt");
 try{WaitLoop(stop.h,owner.h,tray.h,CheckMs,[&](bool trayOnce){
   if(Desktop){if(WindowsDesktopMode()){SetEvent(stop.h);return;}if(GoodDiagnostic(diag,started))SetVisible(false);else Restore();}
   else{RefreshHook();if(trayOnce){state.showUntil=GetTickCount64()+20000;SetVisible(true);}if(GetTickCount64()>=state.showUntil)SetVisible(false);}
 });}catch(...){}
 state.live=false;if(state.hook)UnhookWinEvent(state.hook);explorerPid=0;Restore();ReleaseMutex(mutex.h);return 0;
}
