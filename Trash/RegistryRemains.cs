using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// A candidate is a reviewed branch or one value in a shared key, never a search-and-replace
// over the registry. Read both physical software paths from this 64-bit process.
internal static class RegistryRemains
{
    internal sealed class Item
    {
        internal RegistryHive Hive;
        internal string Path,Value,Reason,Snapshot;
        internal bool Machine{get{return Hive==RegistryHive.LocalMachine;}}
        internal string ShortPath{get{return (Machine?@"HKLM\":@"HKCU\")+Path;}}
        internal string Label{get{return ShortPath+(Value==null?"":"  →  "+Value);}}
        internal string Identity{get{return ShortPath+"\n"+(Value??"");}}
    }
    internal sealed class Scan
    {
        internal readonly List<Item> Items=new List<Item>();
        internal int Skipped;
    }
    static readonly StringComparer Same=StringComparer.OrdinalIgnoreCase;
    static readonly string[] Shared={"Classes","Policies","Clients","RegisteredApplications","WOW6432Node","Microsoft",
        "Windows","Windows NT","CurrentVersion","Uninstall","Run","RunOnce","App Paths","Shell","System","Explorer","Public",
        "CLSID","TypeLib","Interface","Software","Installer","Windows Installer","AppDataLow","Environment","Capabilities",
        "Google","Adobe","Valve","Mozilla","NVIDIA Corporation","Intel","AMD","Apple","Apple Computer","Autodesk","Oracle",
        "Epic Games","JetBrains","OpenAI","WinDis","JavaSoft","Java","Python","Node","Client","Launcher","Office","Chrome",
        "Browser","Update","Services","Accounts","Crypto","Certificates","Desktop","Telemetry","Drivers","Drivers32"};
    static bool Name(string s){
        return InstalledProduct.SafeName(s)&&!Shared.Contains(s,Same)&&!s.StartsWith(".")&&
            s.IndexOfAny(new[]{'[',']','\r','\n','\0'})<0;
    }
    static bool SafePart(string name){
        return !String.IsNullOrWhiteSpace(name)&&name.Length<=255&&!name.Any(Char.IsControl)&&
            name.IndexOfAny(new[]{'\\','/','"','[',']'})<0&&name!="."&&name!="..";
    }
    internal static bool Bound(string command,string exe){
        if(String.IsNullOrWhiteSpace(command)||String.IsNullOrEmpty(exe))return false;
        string raw=Environment.ExpandEnvironmentVariables(command).TrimStart();
        foreach(string prefix in new[]{"\""+exe+"\"",exe})
            if(raw.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&(raw.Length==prefix.Length||Char.IsWhiteSpace(raw[prefix.Length])))return true;
        return false;
    }
    internal static Scan Find(InstalledProduct product,string target,bool portable,IEnumerable<InstalledProduct> installed){
        var scan=new Scan();
        if(product==null&&!portable)return scan;
        var names=new HashSet<string>(Same);
        var vendors=new HashSet<string>(Same);
        var scoped=new HashSet<string>(Same);
        var others=installed.ToArray();
        string vendor=product==null?"":(product.Vendor??"").Trim(' ','.');
        if(vendor.Length>0){
            vendors.Add(vendor);
            vendors.Add(Regex.Replace(vendor,@",?\s+(Inc|LLC|Ltd|Corp|Corporation|Limited|GmbH)$","",RegexOptions.IgnoreCase).TrimEnd());
        }
        // Never use a shortcut caption as evidence of ownership.
        if(product!=null&&!portable){
            names.Add(product.Name);names.Add(InstalledProduct.CleanName(product.Name));
            foreach(string alias in product.Aliases)
                if(InstalledProduct.Same.Equals(alias,InstalledProduct.CleanName(product.Name))||
                   InstalledProduct.Same.Equals(alias,Path.GetFileName(product.Home??"")))names.Add(alias);
            // e.g. "Google Chrome" registers its settings as "Google\Chrome".
            var stem=Path.GetFileNameWithoutExtension(target??"");
            if(InstalledProduct.SafeName(stem)&&SafePart(stem)&&!vendors.Contains(stem)&&
               vendors.Any(v=>Same.Equals(v+" "+stem,InstalledProduct.CleanName(product.Name)))&&
               !others.Any(o=>Same.Equals(Path.GetFileNameWithoutExtension(o.Icon??""),stem)||Same.Equals(InstalledProduct.CleanName(o.Name),stem)))
                scoped.Add(stem);
            names.RemoveWhere(n=>!Name(n)||vendors.Contains(n)||others.Any(o=>
                Same.Equals(InstalledProduct.CleanName(o.Name),n)||Same.Equals(o.Vendor,n)||
                Same.Equals(Path.GetFileNameWithoutExtension(o.Icon??""),n)||
                Same.Equals(Path.GetFileName(o.Home??""),n)));
        }
        string exe=InstalledProduct.Local(target);
        bool hasExe=Same.Equals(Path.GetExtension(exe),".exe")&&
            !others.Any(o=>Same.Equals(o.Icon,exe)||InstalledProduct.Inside(exe,o.Home));
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine}){
            using(var root=RegistryKey.OpenBaseKey(hive,RegistryView.Registry64)){
                foreach(string sw in new[]{@"Software\",@"Software\WOW6432Node\"}){
                    foreach(string name in names){
                        Collect(scan,root,hive,sw+name,null,"Настройки приложения",null);
                    }
                    foreach(var v in vendors.Where(x=>SafePart(x)&&!Same.Equals(x,"Classes")&&!Same.Equals(x,"Policies")&&!Same.Equals(x,"WOW6432Node"))){
                        foreach(var n in names.Union(scoped,Same)){
                            if(!Name(n)&&(!scoped.Contains(n)||!Same.Equals(v+" "+n,InstalledProduct.CleanName(product.Name))))continue;
                            if(Same.Equals(v,"Microsoft")&&(n.StartsWith("Windows",StringComparison.OrdinalIgnoreCase)||!Name(n)))continue;
                            Collect(scan,root,hive,sw+v+"\\"+n,null,"Настройки издателя",null);
                        }
                    }
                    string registered=sw+"RegisteredApplications";
                    var owned=scan.Items.Where(i=>i.Hive==hive&&i.Value==null&&i.Path.StartsWith(sw,StringComparison.OrdinalIgnoreCase)).ToArray();
                    if(owned.Length!=0)try{
                        using(var key=root.OpenSubKey(registered)){
                            if(key!=null)foreach(string value in key.GetValueNames()){
                                if(!SafePart(value))continue;
                                string path=key.GetValue(value) as string;
                                if(!owned.Any(i=>Same.Equals(path,i.Path+@"\Capabilities")))continue;
                                Collect(scan,root,hive,registered,value,"Регистрация возможностей",k=>Same.Equals(k.GetValue(value) as string,path));
                            }
                        }
                    }catch{scan.Skipped++;}
                    if(!hasExe)continue;
                    string file=Path.GetFileName(exe);
                    if(!SafePart(file))continue;
                    string win=sw+@"Microsoft\Windows\CurrentVersion\";
                    Collect(scan,root,hive,win+@"App Paths\"+file,null,"Путь запуска",k=>Bound(k.GetValue("") as string,exe));
                    Collect(scan,root,hive,sw+@"Classes\Applications\"+file,null,"Регистрация приложения",k=>{
                        using(var cmd=k.OpenSubKey(@"shell\open\command"))return cmd!=null&&Bound(cmd.GetValue("") as string,exe);
                    });
                    foreach(string run in new[]{win+"Run",win+"RunOnce"}){
                        try{
                            using(var key=root.OpenSubKey(run)){
                                if(key==null)continue;
                                foreach(string v in key.GetValueNames()){
                                    var value=v;
                                    if(!SafePart(value)||!Bound(key.GetValue(value) as string,exe))continue;
                                    Collect(scan,root,hive,run,value,"Автозагрузка",k=>Bound(k.GetValue(value) as string,exe));
                                }
                            }
                        }catch{scan.Skipped++;}
                    }
                }
            }
        }
        return scan;
    }
    static void Collect(Scan scan,RegistryKey root,RegistryHive hive,string path,string value,string reason,Func<RegistryKey,bool> owned){
        var entry=new Item{Hive=hive,Path=path,Value=value,Reason=reason};
        if(scan.Items.Any(x=>Same.Equals(x.Identity,entry.Identity)))return;
        try{
            using(var k=root.OpenSubKey(path)){
                if(k==null||owned!=null&&!owned(k))return;
            }
            entry.Snapshot=Read(entry);
            if(entry.Snapshot!=null)scan.Items.Add(entry);
        }catch{scan.Skipped++;}
    }

    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]
    static extern int RegOpenKeyEx(SafeRegistryHandle parent,string name,int options,int rights,out SafeRegistryHandle result);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]
    static extern int RegQueryValueEx(SafeRegistryHandle key,string name,IntPtr reserved,out uint kind,byte[] buffer,ref int length);
    static void NoLink(RegistryKey parent,string segment){
        SafeRegistryHandle h;
        if(!SafePart(segment)||RegOpenKeyEx(parent.Handle,segment,8,0x20119,out h)!=0)throw new IOException("Недоступный раздел реестра.");
        using(h){
            int size=0;uint type;
            int rc=RegQueryValueEx(h,"SymbolicLinkValue",IntPtr.Zero,out type,null,ref size);
            if(rc!=2)throw new IOException("Ссылка в реестре. Раздел пропущен.");
        }
    }
    static string Read(Item item){
        using(var root=RegistryKey.OpenBaseKey(item.Hive,RegistryView.Registry64)){
            RegistryKey parent=root;
            try{
                foreach(var segment in item.Path.Split('\\')){
                    NoLink(parent,segment);
                    var next=parent.OpenSubKey(segment);
                    if(next==null)throw new IOException("Раздел изменился.");
                    if(parent!=root)parent.Dispose();
                    parent=next;
                }
                var text=new StringBuilder();int count=0;
                WriteSection(text,parent,item.Value,0,ref count);
                return text.ToString();
            }finally{if(parent!=root)parent.Dispose();}
        }
    }
    static void WriteSection(StringBuilder output,RegistryKey key,string only,int depth,ref int count){
        if(depth>32||++count>4096||output.Length>12*1024*1024)throw new IOException("Слишком большой раздел реестра.");
        output.Append("[").Append(key.Name).Append("]\r\n");
        var names=only==null?key.GetValueNames():new[]{only};
        foreach(string name in names.OrderBy(n=>n,Same)){
            if(name.Any(Char.IsControl)||name.Length>2048)throw new IOException("Неподдерживаемое имя параметра.");
            int size=0;uint kind;
            if(RegQueryValueEx(key.Handle,name,IntPtr.Zero,out kind,null,ref size)!=0||size<0||size>4*1024*1024||
               kind==6||output.Length+size*3L>12*1024*1024)throw new IOException("Параметр нельзя сохранить.");
            var bytes=new byte[size];
            if(RegQueryValueEx(key.Handle,name,IntPtr.Zero,out kind,bytes,ref size)!=0||size!=bytes.Length||kind==6)throw new IOException("Параметр изменился.");
            string label=name==""?"@":"\""+name.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
            output.Append(label).Append("=hex(").Append(kind.ToString("x")).Append("):");
            for(int i=0;i<bytes.Length;i++){
                if(i!=0)output.Append(i%24==0?",\\\r\n  ":",");
                output.Append(bytes[i].ToString("x2"));
            }
            output.Append("\r\n");
        }
        output.Append("\r\n");
        if(only!=null)return;
        foreach(string sub in key.GetSubKeyNames().OrderBy(s=>s,Same)){
            NoLink(key,sub);
            using(var child=key.OpenSubKey(sub)){
                if(child==null)throw new IOException("Раздел изменился.");
                WriteSection(output,child,null,depth+1,ref count);
            }
        }
    }
    internal static string Backup(Item[] choices,Scan latest){
        if(choices.Length==0)return null;
        var data=new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n");
        foreach(var item in choices){
            var live=latest.Items.SingleOrDefault(x=>Same.Equals(x.Identity,item.Identity));
            if(live==null||item.Snapshot!=live.Snapshot||Read(item)!=item.Snapshot)
                throw new IOException("Реестр изменился. Повторите проверку.");
            data.Append(item.Snapshot);
        }
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinDis","RegistryBackups");
        Directory.CreateDirectory(dir);
        if(!InstalledProduct.Ordinary(dir))throw new IOException("Папка резервных копий недоступна.");
        string file=Path.Combine(dir,DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss_")+Guid.NewGuid().ToString("N").Substring(0,8)+".reg");
        using(var fs=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(fs,Encoding.Unicode)){writer.Write(data.ToString());writer.Flush();fs.Flush(true);}
        if(File.ReadAllText(file,Encoding.Unicode)!=data.ToString())throw new IOException("Не удалось проверить резервную копию.");
        return file;
    }
    static void Remove(Item item){
        if(Read(item)!=item.Snapshot)throw new IOException("Запись изменилась. Выполните проверку ещё раз.");
        using(var root=RegistryKey.OpenBaseKey(item.Hive,RegistryView.Registry64)){
            if(item.Value!=null){
                using(var k=root.OpenSubKey(item.Path,true)){
                    if(k==null)throw new IOException("Раздел отсутствует.");
                    k.DeleteValue(item.Value,true);
                }
            }else{
                int last=item.Path.LastIndexOf('\\');
                using(var k=root.OpenSubKey(item.Path.Substring(0,last),true)){
                    if(k==null)throw new IOException("Родительский раздел отсутствует.");
                    k.DeleteSubKeyTree(item.Path.Substring(last+1),true);
                }
            }
        }
    }
    internal static void Delete(Item item,string backup){
        if(!File.Exists(backup)||!File.ReadAllText(backup,Encoding.Unicode).Contains(item.Snapshot))throw new IOException("Нет подтверждённой копии.");
        try{Remove(item);}
        catch(Exception ex){
            if(!(ex is UnauthorizedAccessException||ex is System.Security.SecurityException)||!item.Machine||Read(item)!=item.Snapshot)throw;
            // Windows prompts only for this exact, reviewed HKLM path. No scripts or elevated WinDis process.
            string args="delete \""+item.ShortPath+"\""+(item.Value==null?"":" /v \""+item.Value+"\"")+" /f /reg:64";
            var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"reg.exe"),args){
                UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden};
            using(var p=Process.Start(psi)){p.WaitForExit();if(p.ExitCode!=0)throw new IOException("Windows не удалила запись.");}
        }
        using(var root=RegistryKey.OpenBaseKey(item.Hive,RegistryView.Registry64))
        using(var retained=root.OpenSubKey(item.Path))
            if(retained!=null&&(item.Value==null||retained.GetValueNames().Contains(item.Value,Same)))throw new IOException("Запись осталась в реестре.");
    }
}
