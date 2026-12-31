using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Resolving a shortcut must never execute it or pass its arguments to a program.
internal sealed class RemovalTarget
{
    internal string Source="",Exe="",Name="",Family="",Steam="",Reason="";
    internal bool IsLink,IsApplication;
    internal const string Apps=@"shell:AppsFolder\";
    internal static readonly Regex FamilyId=new Regex(@"^[a-zA-Z0-9.-]+_[a-zA-Z0-9]{13}$");
    internal static bool IsFamily(string id){return !String.IsNullOrEmpty(id)&&FamilyId.IsMatch(id);}
    static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
    internal static string ReadLink(string path,out string arguments){
        arguments="";object shell=null,lnk=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            lnk=((dynamic)shell).CreateShortcut(path);
            arguments=Convert.ToString(((dynamic)lnk).Arguments)??"";
            return Convert.ToString(((dynamic)lnk).TargetPath)??"";
        }catch{return "";}finally{Release(lnk);Release(shell);}
    }
    static string ShellItem(string path,bool virtualItem,out string title,out string appId,out string args){
        object shell=null,folder=null,item=null;
        title=appId=args="";
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            folder=((dynamic)shell).NameSpace(virtualItem?"shell:AppsFolder":Path.GetDirectoryName(path));
            item=((dynamic)folder).ParseName(virtualItem?path.Substring(Apps.Length):Path.GetFileName(path));
            if(item==null)return "";
            title=Convert.ToString(((dynamic)item).Name)??"";
            appId=Convert.ToString(((dynamic)item).ExtendedProperty("System.AppUserModel.ID"))??"";
            args=Convert.ToString(((dynamic)item).ExtendedProperty("System.Link.Arguments"))??"";
            return Convert.ToString(((dynamic)item).ExtendedProperty("System.Link.TargetParsingPath"))??"";
        }catch{return "";}finally{Release(item);Release(folder);Release(shell);}
    }
    static string SteamId(string args){
        var m=Regex.Match(args.Trim().Trim('"'),@"^(?:steam://(?:rungameid|run)/|-applaunch\s+)([0-9]{1,10})/?$",RegexOptions.IgnoreCase);
        return m.Success?m.Groups[1].Value:"";
    }
    internal static RemovalTarget Read(string input,bool full){
        bool shell=input.StartsWith(Apps,StringComparison.OrdinalIgnoreCase);
        string source=shell?input:InstalledProduct.Local(input);
        if(!shell&&!InstalledProduct.Same.Equals(source,input))throw new IOException("Путь к файлу неоднозначен.");
        if(String.IsNullOrEmpty(source)||(!shell&&!File.Exists(source)&&!Directory.Exists(source)))
            throw new IOException("Объект не найден или расположен вне локального диска. Обновите список.");
        bool link=!shell&&File.Exists(source)&&RemovalMenu.IsLink(source);
        var r=new RemovalTarget{Source=source,Name=shell?input.Substring(Apps.Length):link?Path.GetFileNameWithoutExtension(source):Path.GetFileName(source),IsLink=link};
        if(!full)return r;
        string raw=source,arguments="",id="",label="",extra="";
        if(shell){
            raw=ShellItem(input,true,out label,out id,out arguments);
            if(!String.IsNullOrEmpty(label))r.Name=label;
            if(id=="")id=input.Substring(Apps.Length);
            if(RemovalMenu.IsLink(raw)&&File.Exists(InstalledProduct.Local(raw))){
                string caption=r.Name;r=Read(raw,true);r.Name=caption;return r;
            }
        }else if(link){
            if(source.EndsWith(".url",StringComparison.OrdinalIgnoreCase)){
                if(new FileInfo(source).Length<=65536){
                    string url=File.ReadLines(source).FirstOrDefault(x=>x.StartsWith("URL=",StringComparison.OrdinalIgnoreCase));
                    if(url!=null)r.Steam=SteamId(url.Substring(4));
                }
                raw="";
            }else{
                raw=ReadLink(source,out arguments);
                if(String.IsNullOrEmpty(raw)||Path.GetFileName(raw).Equals("explorer.exe",StringComparison.OrdinalIgnoreCase)){
                    string parsed=ShellItem(source,false,out label,out id,out extra);
                    if(raw.Length==0)raw=parsed;
                    if(arguments.Trim('"').StartsWith(Apps,StringComparison.OrdinalIgnoreCase))id=arguments.Trim('"').Substring(Apps.Length);
                }
            }
        }
        if(raw.StartsWith(Apps,StringComparison.OrdinalIgnoreCase))id=raw.Substring(Apps.Length);
        if(id.Contains("!")&&IsFamily(id.Split('!')[0]))r.Family=id.Split('!')[0];
        string exe=InstalledProduct.Local(raw);
        if(r.Family==""&&exe.Length>0){
            string baseDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
            if(InstalledProduct.Inside(exe,baseDir)){
                string[] parts=exe.Substring(baseDir.Length+1).Split('\\')[0].Split('_');
                if(parts.Length==5&&IsFamily(parts[0]+"_"+parts[4]))r.Family=parts[0]+"_"+parts[4];
            }
        }
        string stem=Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
        if(stem=="steam"&&arguments.Length!=0)r.Steam=SteamId(arguments);
        if(r.Family!=""||r.Steam!=""){r.IsApplication=true;return r;}
        if(!exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||InstalledProduct.Inside(exe,RemovalMenu.Root)||
           InstalledProduct.Inside(exe,Environment.GetFolderPath(Environment.SpecialFolder.Windows)))
            r.Reason="Ярлык не указывает на отдельную программу, которую можно удалить через WinDis.";
        else if((arguments.Length!=0&&new[]{"steam","epicgameslauncher","galaxyclient","battle.net","java","javaw","python","pythonw","node","electron","dotnet","rundll32","cmd","powershell","wscript","cscript"}.Contains(stem))||
            Regex.IsMatch(arguments,@"(?:--app(?:-id)?=|(?:https?|steam|com\.epicgames\.launcher)://|--load-extension)",RegexOptions.IgnoreCase)||
            stem=="chrome_proxy"||stem=="msedge_proxy")
            r.Reason="Этот ярлык открывает содержимое через другую программу. Общий браузер или лаунчер останется на месте.";
        else{r.Exe=exe;r.IsApplication=true;}
        return r;
    }
    internal bool SameAs(RemovalTarget other){
        return other.IsApplication&&InstalledProduct.Same.Equals(Exe,other.Exe)&&InstalledProduct.Same.Equals(Family,other.Family)&&Steam==other.Steam;
    }
    internal string[] Package(string remove=null){
        if(!IsFamily(Family))throw new IOException("Неверное имя пакета.");
        var manager=new Windows.Management.Deployment.PackageManager();
        var items=manager.FindPackagesForUser("",Family).Where(p=>!p.IsFramework&&!p.IsResourcePackage&&!p.IsBundle).ToList();
        if(items.Count==0)return new[]{"missing"};
        if(items.Count!=1||items[0].SignatureKind==Windows.ApplicationModel.PackageSignatureKind.System||
            InstalledProduct.Same.Equals(items[0].Id.Name,"Microsoft.WindowsStore")||items[0].IsOptional)
            return new[]{"protected"};
        var id=items[0].Id;
        if(!InstalledProduct.Same.Equals(id.FamilyName,Family))throw new IOException("Пакет изменился.");
        if(remove==null)return new[]{"package",id.FullName,id.Name};
        if(remove!=id.FullName)throw new IOException("Пакет обновился. Откройте меню заново.");
        var operation=manager.RemovePackageAsync(id.FullName);
        while(operation.Status==Windows.Foundation.AsyncStatus.Started)System.Threading.Thread.Sleep(120);
        var result=operation.GetResults();
        if(result.ExtendedErrorCode!=null)throw new IOException(result.ErrorText);
        return new[]{"removed"};
    }
    internal ImageSource Image(){
        try{
            string path=Exe!=""&&File.Exists(Exe)?Exe:Path.Combine(RemovalMenu.Root,"WinDis.exe");
            using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(path)){
                var image=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();return image;
            }
        }catch{return null;}
    }
}

internal static class RemovalHost
{
    [STAThread] static int Main(string[] args){
        if(args.Length!=2||(args[0]!="--only"&&args[0]!="--full"))return 2;
        try{
            var app=new Application();
            bool full=args[0]=="--full";
            var target=RemovalTarget.Read(args[1],full);
            if(!full&&target.Source.StartsWith(RemovalTarget.Apps,StringComparison.OrdinalIgnoreCase))return 2;
            var w=new RemovalWindow(target.Source,target.Exe,target.Name,target.Image(),target.IsLink,target.IsApplication);
            if(full)w.Loaded+=delegate{w.BeginFull(target);};
            return app.Run(w);
        }catch(Exception e){MessageBox.Show(e.Message,"Удаление · WinDis",MessageBoxButton.OK,MessageBoxImage.Warning);return 1;}
    }
}

internal sealed partial class InstalledProduct
{
    internal readonly HashSet<string> Aliases=new HashSet<string>(Same);
    internal static string CleanName(string name){
        return Regex.Replace(name??"", @"(?:\s+(?:\((?:x64|x86|64[- ]bit|32[- ]bit|user|arm64|machine|system)\)|(?:version\s+|версия\s+|v)?\d+\.\d+(?:\.\d+)*))+$","",RegexOptions.IgnoreCase).Trim();
    }
    internal void Remember(string exe){
        if(!File.Exists(exe)||!Ordinary(exe))return;
        string stem=Path.GetFileNameWithoutExtension(exe);
        if(SafeName(stem)&&!new[]{"java","javaw","node","electron","python","pythonw","dotnet","updater","client","service"}.Contains(stem,Same))Aliases.Add(stem);
        try{
            string product=CleanName(FileVersionInfo.GetVersionInfo(exe).ProductName);
            if(SafeName(product)&&(Same.Equals(product,CleanName(Name))||Same.Equals(product,stem)||Same.Equals(product,Path.GetFileName(Home))))Aliases.Add(product);
        }catch{}
    }
    internal static string PortableFolder(string target,IEnumerable<InstalledProduct> catalog){
        if(!PortableCandidate(target,catalog))return null;
        string folder=Path.GetDirectoryName(target),stem=Path.GetFileNameWithoutExtension(target);
        if(!SafeName(stem)||!Ordinary(folder)||Locations().Contains(folder,Same)||
            Same.Equals(folder,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))||
            Same.Equals(folder,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))||
            Same.Equals(folder,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"))||
            Same.Equals(folder,RemovalMenu.Root)||Inside(RemovalMenu.Root,folder)||Inside(folder,RemovalMenu.Root))return null;
        if(!Regex.IsMatch(Path.GetFileName(folder),"^"+Regex.Escape(stem)+@"(?:[-_ ](?:win32|win64|windows|x64|x86|arm64|portable|v?[0-9]+(?:\.[0-9]+)*))*$",RegexOptions.IgnoreCase))return null;
        if(!File.Exists(Path.Combine(folder,@"resources\app.asar"))&&!File.Exists(Path.Combine(folder,"chrome_elf.dll"))&&
            !File.Exists(Path.Combine(folder,stem+".runtimeconfig.json")))return null;
        if(catalog.Any(p=>Inside(p.Icon,folder)||Same.Equals(p.Home,folder)||Inside(p.Home,folder)))return null;
        return folder;
    }
    internal static IEnumerable<string> LinkRoots(){
        return new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms,Environment.SpecialFolder.Startup,
            Environment.SpecialFolder.CommonStartup}.Select(s=>Local(Environment.GetFolderPath(s))).Where(d=>d!="").Distinct(Same);
    }
    // Never recurse into linked folders. Desktop is scanned at its top level only.
    static IEnumerable<string> FilesIn(string dir,string filter,int depth){
        if(!Ordinary(dir))yield break;
        string[] links,children;
        try{links=Directory.GetFiles(dir,filter);children=depth==0?new string[0]:Directory.GetDirectories(dir);}
        catch{yield break;}
        foreach(string file in links)if(Ordinary(file))yield return file;
        foreach(string child in children)foreach(var file in FilesIn(child,filter,depth-1))yield return file;
    }
    internal static IEnumerable<string> MatchingLinks(string target,IEnumerable<string> roots){
        if(String.IsNullOrEmpty(target))yield break;
        foreach(string dir in roots){
            int depth=Same.Equals(dir,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))||
                      Same.Equals(dir,Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory))?0:5;
            foreach(string shortcut in FilesIn(dir,"*.lnk",depth)){
                string args;
                string exe=RemovalTarget.ReadLink(shortcut,out args);
                if(Same.Equals(exe,target)&&String.IsNullOrEmpty(args))yield return shortcut;
            }
        }
    }
    internal static IEnumerable<string> CrashFiles(string target,string folder){
        if(!SafeName(Path.GetFileNameWithoutExtension(target)))yield break;
        string mask="^"+Regex.Escape(Path.GetFileName(target))+@"\.[0-9]+\.dmp$";
        foreach(string path in FilesIn(folder,"*.dmp",0))
            if(Regex.IsMatch(Path.GetFileName(path),mask,RegexOptions.IgnoreCase))yield return path;
    }
    internal static bool StillInstalled(InstalledProduct product,string target,IEnumerable<InstalledProduct> installed){
        return (!String.IsNullOrEmpty(target)&&File.Exists(target))||
            (product!=null&&installed.Any(p=>p.Key==product.Key||
                (Same.Equals(p.Name,product.Name)&&Same.Equals(p.Vendor,product.Vendor))))||
            Match(target,installed)!=null;
    }
    internal static string[] Outermost(IEnumerable<string> paths){
        var result=new List<string>();
        foreach(string path in paths.Distinct(Same).OrderBy(p=>p.Length)){
            if(!result.Any(p=>Inside(path,p)))result.Add(path);
        }
        return result.ToArray();
    }
}
