using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using WinDis.Finder;

// Applications are matched by the resolved executable, never by a desktop label alone.
internal sealed partial class InstalledProduct
{
    internal string Key,Name,Vendor,Home,Icon,Command,ProductCode;
    internal static readonly StringComparer Same=StringComparer.OrdinalIgnoreCase;
    static readonly string[] Reserved={
        "windows","system","system32","programs","program files","program files (x86)","common files",
        "common","apps","application","applications","application data","appdata","data","users","default",
        "music","desktop","downloads","documents","pictures","videos","game","games","my games","saved games",
        "microsoft","microsoft corporation","microsoft office","windowsapps","packages","roaming","local","locallow",
        "temp","tmp","cache","public","onedrive","shared","resources","bin","config","settings","start menu",
        "startup","fonts","tools","plugins","user data","winDis","update","uninstall","installer","setup","logs",
        "app","program","programdata","library","libraries","media","source","projects","backup","backups","files","profile","profiles",
        "crashdumps","crashes","recent","chrome_proxy","msedge_proxy","launcher","helper","steamapps","onedrivetemp","packages","local settings"
    };
    static string Read(RegistryKey k,string key){return Convert.ToString(k.GetValue(key,"")).Trim();}
    internal static string Local(string raw){
        if(String.IsNullOrWhiteSpace(raw))return "";
        try{
            raw=Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
            if(raw.Length<3||raw[1]!=':'||raw[2]!='\\'||raw.IndexOf(':',2)>=0)return "";
            string p=Path.GetFullPath(raw).TrimEnd('\\');
            if(p.Length<4||new DriveInfo(Path.GetPathRoot(p)).DriveType!=DriveType.Fixed)return "";
            return p;
        }catch{return "";}
    }
    static string IconPath(string value){
        int n=value.LastIndexOf(',');int index;
        return Local(n>0&&Int32.TryParse(value.Substring(n+1),out index)?value.Substring(0,n):value);
    }
    internal static List<InstalledProduct> Catalog(){
        var list=new List<InstalledProduct>();
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            try{
                using(var root=RegistryKey.OpenBaseKey(hive,view))
                using(var parent=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")){
                    if(parent==null)continue;
                    foreach(var id in parent.GetSubKeyNames())try{
                        using(var k=parent.OpenSubKey(id)){
                            if(k==null||Read(k,"SystemComponent")=="1")continue;
                            var name=Read(k,"DisplayName");
                            if(name.Length==0)continue;
                            Guid code;
                            list.Add(new InstalledProduct{
                                Key=hive+"/"+view+"/"+id,Name=name,Vendor=Read(k,"Publisher"),
                                Home=Local(Read(k,"InstallLocation")),Icon=IconPath(Read(k,"DisplayIcon")),
                                Command=Read(k,"UninstallString"),
                                ProductCode=Read(k,"WindowsInstaller")=="1"&&Guid.TryParse(id,out code)?code.ToString("B"):null
                            });
                        }
                    }catch(Exception){}
                }
            }catch(Exception){}
        }
        foreach(var p in list){
            if(String.IsNullOrEmpty(p.Home)){
                string cmd=Environment.ExpandEnvironmentVariables(p.Command??"").Trim();
                int n=cmd.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
                string helper=n<0?"":Local(cmd.Substring(0,n+4));
                if(helper.Length==0||!File.Exists(helper))continue;
                string dir=Path.GetDirectoryName(helper);
                if(!Specific(dir)||Inside(dir,Environment.GetFolderPath(Environment.SpecialFolder.Windows)))continue;
                string stub=Path.GetFileNameWithoutExtension(helper);
                if(!System.Text.RegularExpressions.Regex.IsMatch(stub,@"^(unins[0-9]+|uninstall.*|update|maintenancetool)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
                if((Inside(p.Icon,dir)||Same.Equals(Path.GetFileName(dir),CleanName(p.Name)))&&!Locations().Contains(dir,Same))p.Home=dir;
            }
        }
        return list;
    }
    internal static bool Inside(string path,string parent){
        return !String.IsNullOrEmpty(parent)&&!String.IsNullOrEmpty(path)&&path.StartsWith(parent+"\\",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool SafeName(string name){
        return !String.IsNullOrWhiteSpace(name)&&name.Length>=3&&name.Length<=110&&name==name.Trim(' ','.')&&
            name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!Reserved.Contains(name,Same)&&name.Any(Char.IsLetter);
    }
    static bool Specific(string dir){
        return !String.IsNullOrEmpty(dir)&&SafeName(Path.GetFileName(dir))&&Path.GetDirectoryName(dir).Length>3&&
            !Same.Equals(dir,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))&&
            !Same.Equals(dir,Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))&&
            !Same.Equals(dir,Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))&&
            !Same.Equals(dir,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))&&
            !Same.Equals(dir,Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
    }
    // Some installers use an uninstaller as DisplayIcon and omit InstallLocation.
    // Require a matching executable stem, the same directory AND a registered uninstall executable.
    bool SiblingInstaller(string target){
        if(!String.IsNullOrEmpty(Home)||String.IsNullOrEmpty(Icon)||String.IsNullOrEmpty(Command)||
            !Same.Equals(CleanName(Name),Path.GetFileNameWithoutExtension(target))||
            !Same.Equals(Path.GetDirectoryName(Icon),Path.GetDirectoryName(target)))return false;
        int n=Command.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
        return n>0&&Same.Equals(Local(Command.Substring(0,n+4)),Icon)&&
            Path.GetFileNameWithoutExtension(Icon).StartsWith("unins",StringComparison.OrdinalIgnoreCase);
    }
    bool VerifiedFolder(string target,string folder){
        if(String.IsNullOrEmpty(folder)||folder.Length<4||!Inside(target,folder))return false;
        if(!Same.Equals(Icon,target)&&!SiblingInstaller(target))return false;
        return !Locations().Contains(folder,Same)&&!Same.Equals(folder,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))&&
            !Same.Equals(folder,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))&&
            !Same.Equals(folder,Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory))&&
            !Inside(folder,Environment.GetFolderPath(Environment.SpecialFolder.Windows));
    }
    internal static InstalledProduct Match(string target,IEnumerable<InstalledProduct> items){
        target=Local(target);
        if(!String.Equals(Path.GetExtension(target),".exe",StringComparison.OrdinalIgnoreCase))return null;
        var hits=items.Where(a=>Same.Equals(a.Icon,target)||Specific(a.Home)&&Inside(target,a.Home)||a.SiblingInstaller(target))
               .GroupBy(a=>a.Name+"\n"+a.Home+"\n"+a.Command+"\n"+a.ProductCode,Same)
               .Select(g=>g.First()).ToList();
        var exact=hits.Where(a=>Same.Equals(a.Icon,target)).ToList();
        if(exact.Count==1)return exact[0];
        return hits.Count==1?hits[0]:null;
    }
    // Never pass a registry value to a command shell. Unknown launchers use Windows Settings.
    internal ProcessStartInfo Uninstaller(string target){
        if(ProductCode!=null)return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),"/x "+ProductCode){UseShellExecute=true};
        string raw=Environment.ExpandEnvironmentVariables(Command??"").Trim();
        if(raw.Length==0||raw.IndexOfAny(new[]{'\r','\n','\0'})>=0)return null;
        bool quoted=raw[0]=='"';
        int end=quoted?raw.IndexOf('"',1):raw.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);
        if(end<1)return null;
        end+=quoted?1:4;
        if(raw.Length>end&&!Char.IsWhiteSpace(raw[end]))return null;
        string exe=Local(raw.Substring(0,end)),args=raw.Substring(end).Trim();
        string dir=(Specific(Home)||VerifiedFolder(target,Home))&&Inside(target,Home)?Home:Path.GetDirectoryName(target);
        if((!Specific(dir)&&!VerifiedFolder(target,dir))||!Inside(exe,dir)||!File.Exists(exe)||!Ordinary(exe)||!Same.Equals(Path.GetExtension(exe),".exe"))return null;
        if(Inside(exe,Environment.GetFolderPath(Environment.SpecialFolder.Windows)))return null;
        string verb=Path.GetFileNameWithoutExtension(exe);
        bool namedSetup=Same.Equals(verb,Path.GetFileNameWithoutExtension(target)+"Setup")&&Same.Equals(Icon,target);
        if(!namedSetup&&!new[]{"unins","uninstall","remove","maintenancetool","installer","setup","update","helper"}
            .Any(s=>verb.StartsWith(s,StringComparison.OrdinalIgnoreCase)))return null;
        if((namedSetup||Same.Equals(target,exe)||Same.Equals(verb,"update")||Same.Equals(verb,"setup")||Same.Equals(verb,"installer")||Same.Equals(verb,"helper"))&&
           !System.Text.RegularExpressions.Regex.IsMatch(args,@"(?:^|\s)[-/]+(?:uninstall|remove|uninst|uninstallapp|u)(?:\s|$|=)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))return null;
        return new ProcessStartInfo(exe,args){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(exe)};
    }
    internal static bool Ordinary(string p){
        try{
            if(!Directory.Exists(p)&&!File.Exists(p))return false;
            if((File.GetAttributes(p)&FileAttributes.System)!=0)return false;
            for(string at=p;!String.IsNullOrEmpty(at);at=Path.GetDirectoryName(at))
                if((File.GetAttributes(at)&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }catch{return false;}
    }
    internal static bool PortableCandidate(string exe,IEnumerable<InstalledProduct> catalog){
        if(Local(exe)==""||!Same.Equals(Path.GetExtension(exe),".exe")||!Ordinary(exe)||!SafeName(Path.GetFileNameWithoutExtension(exe)))return false;
        string folder=Path.GetDirectoryName(exe);
        if(catalog.Any(p=>Inside(exe,p.Home)||Same.Equals(p.Icon,exe)))return false;
        if(!Inside(exe,Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))return false;
        if(Inside(exe,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft")))return false;
        if(Inside(exe,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")))return false;
        return Directory.Exists(folder);
    }
    internal static IEnumerable<string> Locations(){
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return new[]{local,Path.Combine(local,"Programs"),Path.Combine(local,"Temp"),Path.GetTempPath(),Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.Combine(profile,"AppData","LocalLow"),docs,Path.Combine(docs,"My Games"),Path.Combine(profile,"Saved Games"),
            Path.Combine(profile,".config"),Path.Combine(profile,".cache"),Path.Combine(profile,".local","share"),Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}
            .Select(Local).Where(d=>d.Length>0).Distinct(Same);
    }
    internal static string[] FindRemains(InstalledProduct product,string title,string target,
        IEnumerable<string> roots,IEnumerable<InstalledProduct> others,string profile){
        string home=product!=null?product.Home:"";
        var names=new HashSet<string>(Same);
        if(product!=null){
            if(SafeName(product.Name))names.Add(product.Name);
            string clean=CleanName(product.Name);
            if(SafeName(clean))names.Add(clean);
            foreach(string extra in product.Aliases)if(SafeName(extra))names.Add(extra);
            if(Specific(home)&&Inside(target,home)&&
                (Same.Equals(Path.GetFileName(home),title)||Same.Equals(Path.GetFileName(home),Path.GetFileNameWithoutExtension(target))||
                 Same.Equals(Path.GetFileName(home),product.Name)))names.Add(Path.GetFileName(home));
        }
        string stem=Path.GetFileNameWithoutExtension(target);
        if(SafeName(stem)&&(Same.Equals(stem,title)||names.Contains(stem)||product!=null&&Same.Equals(product.Icon,target)))names.Add(stem);

        var candidates=new HashSet<string>(Same);
        var bases=roots.Select(Local).Where(d=>d.Length>0).Distinct(Same).ToArray();
        var vendors=new HashSet<string>(Same);
        if(product!=null&&!String.IsNullOrWhiteSpace(product.Vendor)){
            string publisher=product.Vendor.Trim(' ','.');
            if(SafeName(publisher))vendors.Add(publisher);
            foreach(string suffix in new[]{" Inc"," Ltd"," LLC"," Corporation"," GmbH"," Limited"}){
                if(!publisher.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))continue;
                string shortName=publisher.Substring(0,publisher.Length-suffix.Length).TrimEnd(' ',',');
                if(SafeName(shortName)||Same.Equals(shortName,"Microsoft"))vendors.Add(shortName);
            }
        }
        if(product!=null&&Specific(home)){
            string parent=Path.GetDirectoryName(home);
            if(bases.Contains(Path.GetDirectoryName(parent),Same)&&SafeName(Path.GetFileName(parent)))vendors.Add(Path.GetFileName(parent));
        }
        foreach(string name in names){
            foreach(string parent in bases){
                candidates.Add(Path.Combine(parent,name));
                foreach(var vendor in vendors)if(!Same.Equals(vendor,name))
                    candidates.Add(Path.Combine(parent,vendor,name));
            }
            if(Local(profile)!="")candidates.Add(Path.Combine(profile,"."+name));
        }
        // Only suggest exact app-named settings files. Never crawl whole user directories.
        foreach(string path in candidates.ToArray()){
            foreach(string ext in new[]{".ini",".cfg",".config",".log",".json",".prefs",".toml",".yaml",".xml",".yml",".conf",".properties",".db",".sqlite",".plist",".settings"})
                if(File.Exists(path+ext))candidates.Add(path+ext);
        }
        if(!File.Exists(target)&&product!=null&&(Specific(home)||(SafeName(Path.GetFileName(home))&&product.VerifiedFolder(target,home)))&&Inside(target,home)&&!bases.Contains(home,Same)&&
            (names.Contains(Path.GetFileName(home))||Same.Equals(Path.GetFileName(home),Path.GetFileNameWithoutExtension(target)))&&
            !Inside(home,Environment.GetFolderPath(Environment.SpecialFolder.Windows)))candidates.Add(home);
        return candidates.Where(p=>!bases.Contains(p,Same)&&Ordinary(p)&&!bases.Any(b=>Inside(b,p))
            &&!Same.Equals(p,profile)&&!Inside(RemovalMenu.Root,p)&&!Same.Equals(RemovalMenu.Root,p)
            &&!others.Any(a=>Same.Equals(a.Home,p)||Inside(a.Home,p)||Inside(a.Icon,p)||Inside(p,a.Home)||Same.Equals(a.Icon,p)
                ||Same.Equals(CleanName(a.Name),Path.GetFileName(p))||Same.Equals(Path.GetFileNameWithoutExtension(a.Icon??""),Path.GetFileName(p))))
            .OrderBy(p=>p,Same).ToArray();
    }
}

internal sealed class RemovalWindow:Window
{
    readonly string source,target,title;
    readonly bool shortcut,application;
    readonly StackPanel body=new StackPanel();
    readonly TextBlock heading;
    readonly DateTime stamp,exeStamp;
    bool portable;
    readonly List<CheckBox> choices=new List<CheckBox>();
    InstalledProduct product;
    bool busy;
    static SolidColorBrush Paint(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
    static TextBlock Label(string text,double size,string color,bool strong=false){
        return new TextBlock{Text=text,Foreground=Paint(color),FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    }
    static Button ButtonFor(string text,Action action,bool primary=false,bool danger=false){
        var b=new Button{Content=text,Cursor=Cursors.Hand,Foreground=Brushes.White,Padding=new Thickness(16,9,16,9),
            MinHeight=36,FontSize=14,FontWeight=FontWeights.SemiBold,
            Background=Paint(danger?"#BE3743":primary?"#176BDC":"#3B414E"),BorderThickness=new Thickness(0)};
        var bg=new FrameworkElementFactory(typeof(Border));
        bg.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));
        bg.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
        var child=new FrameworkElementFactory(typeof(ContentPresenter));
        child.SetValue(ContentPresenter.MarginProperty,new TemplateBindingExtension(Control.PaddingProperty));
        child.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        child.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
        bg.AppendChild(child);
        var template=new ControlTemplate(typeof(Button)){VisualTree=bg};
        var over=new Trigger{Property=IsMouseOverProperty,Value=true};over.Setters.Add(new Setter(OpacityProperty,.84));template.Triggers.Add(over);
        var off=new Trigger{Property=IsEnabledProperty,Value=false};off.Setters.Add(new Setter(OpacityProperty,.42));template.Triggers.Add(off);
        b.Template=template;b.Click+=delegate{action();};return b;
    }
    internal RemovalWindow(string path,string exe,string name,ImageSource image,bool link,bool app){
        source=path;target=exe;title=name;shortcut=link;application=app;
        stamp=VirtualItem?DateTime.MinValue:File.GetLastWriteTimeUtc(source);
        exeStamp=File.Exists(target)?File.GetLastWriteTimeUtc(target):DateTime.MinValue;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize;Title="Удаление — "+name;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Width=Math.Min(570,SystemParameters.WorkArea.Width-24);
        SizeToContent=SizeToContent.Height;FontFamily=new FontFamily("Segoe UI");
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        var page=new StackPanel();
        var top=new DockPanel{Margin=new Thickness(0,0,0,20)};
        var close=ButtonFor("×",Close);close.ToolTip="Закрыть";close.Padding=new Thickness(0);close.Width=36;close.FontSize=20;
        DockPanel.SetDock(close,Dock.Right);top.Children.Add(close);
        if(image!=null){var mark=new Image{Source=image,Width=48,Height=48,Margin=new Thickness(0,0,14,0)};
            RenderOptions.SetBitmapScalingMode(mark,BitmapScalingMode.HighQuality);top.Children.Add(mark);}
        var names=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
        var cap=Label(title,13,"#ADC7F5",true);cap.TextWrapping=TextWrapping.NoWrap;cap.TextTrimming=TextTrimming.CharacterEllipsis;
        names.Children.Add(cap);heading=Label("",21,"#FAFBFF",true);names.Children.Add(heading);top.Children.Add(names);
        top.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){if(!close.IsMouseOver&&e.LeftButton==MouseButtonState.Pressed)DragMove();};
        page.Children.Add(top);page.Children.Add(body);
        var scroll=new ScrollViewer{Content=page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(230,SystemParameters.WorkArea.Height-110)};
        Content=new Border{Child=scroll,Padding=new Thickness(24),CornerRadius=new CornerRadius(24),BorderThickness=new Thickness(1),
            BorderBrush=Paint("#596172"),Background=new LinearGradientBrush(Color.FromRgb(39,46,63),Color.FromRgb(26,28,36),80)};
        PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){e.Handled=true;Close();}};
        Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){if(busy)e.Cancel=true;};
        Home();
    }
    void Page(string name,string help){
        body.Children.Clear();choices.Clear();heading.Text=name;
        var text=Label(help,14,"#D7DFEE");text.LineHeight=21;text.Margin=new Thickness(0,0,0,14);body.Children.Add(text);
    }
    void Info(string text){
        var info=Label(text,13,"#B9C9DE");info.Margin=new Thickness(0,0,0,10);body.Children.Add(info);
    }
    void Footer(string label,Action action,bool red=false,Action back=null){
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
        var cancel=ButtonFor(back==null?"Отмена":"Назад",back??Close);cancel.Margin=new Thickness(0,0,9,0);
        buttons.Children.Add(cancel);buttons.Children.Add(ButtonFor(label,action,true,red));body.Children.Add(buttons);
    }
    void Option(string caption,string hint,Action action,bool danger){
        var b=ButtonFor(caption,action);b.Background=Paint("#343D50");b.Margin=new Thickness(0,0,0,10);
        b.Padding=new Thickness(17,14,17,14);
        var content=new StackPanel{Width=Math.Max(180,Width-121)};
        content.Children.Add(Label(caption,16,danger?"#FFA6A8":"#F9FAFE",true));
        var note=Label(hint,13,"#CAD4E4");note.Margin=new Thickness(0,4,0,0);content.Children.Add(note);
        b.Content=content;body.Children.Add(b);
    }
    void Home(){
        if(!application){if(!VirtualItem)ConfirmDesktop();return;}
        Page("Что удалить?",shortcut?"Выберите, что сделать с ярлыком и самой программой.":"Выбран исполняемый файл программы.");
        Option(shortcut?"Убрать только ярлык":"Убрать только файл",
            shortcut?"В корзину попадёт ярлык. Приложение и его данные останутся.":"Переместить этот файл в корзину без поиска других данных.",ConfirmDesktop,false);
        Option(RemovalMenu.Full,"Сначала откроется деинсталлятор. Затем вы сможете проверить папки в AppData, документах и других местах.",Detect,true);
        Info(source);
    }
    void ConfirmDesktop(){
        bool common=!VirtualItem&&InstalledProduct.Same.Equals(Path.GetDirectoryName(source),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        Page(shortcut?"Убрать ярлык?":"Переместить в корзину?",shortcut?"Само приложение и его файлы останутся на компьютере.":"Вы сможете восстановить объект из корзины Windows.");
        Info(source);
        if(common)Info("Это общий рабочий стол. Изменение коснётся всех пользователей.");
        Footer("В корзину",()=>Recycle(new[]{source},false),true,application?(Action)Home:null);
    }
    RemovalTarget request;
    string packageFull;
    bool IsPackage{get{return request!=null&&request.Family!="";}}
    bool IsSteam{get{return request!=null&&request.Steam!="";}}
    bool VirtualItem{get{return source.StartsWith(RemovalTarget.Apps,StringComparison.OrdinalIgnoreCase);}}
    internal void BeginFull(RemovalTarget subject){
        request=subject;
        if(!subject.IsApplication){
            Page("Программа не определена",subject.Reason);
            Info(source);
            if(shortcut)Option("Удалить только ярлык","Программы и данные сохранятся.",ConfirmDesktop,false);
            Footer("Приложения Windows",OpenSettings);return;
        }
        Detect();
    }
    void OpenSettings(){
        try{using(var ps=Process.Start(new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true})){}}
        catch(Exception ex){Problem(ex.Message);}
    }
    bool StillOriginal(){
        return VirtualItem||(File.Exists(source)||Directory.Exists(source))&&File.GetLastWriteTimeUtc(source)==stamp;
    }
    bool Current(){
        return StillOriginal()&&(request==null||request.SameAs(RemovalTarget.Read(source,true)))&&
            (target==""||!File.Exists(target)||File.GetLastWriteTimeUtc(target)==exeStamp);
    }
    static InstalledProduct SteamProduct(IEnumerable<InstalledProduct> catalog,string id){
        return catalog.FirstOrDefault(p=>p.Key.EndsWith("/Steam App "+id,StringComparison.OrdinalIgnoreCase));
    }
    async void Detect(){
        if(busy)return;
        busy=true;Page("Проверяем приложение…","Сопоставляем ярлык с установленными приложениями Windows.");
        try{
            portable=false;product=null;
            if(IsPackage){
                var result=await Task.Run(()=>request.Package());
                if(result.Length!=3||result[0]!="package"){
                    Page("Удаление недоступно",result[0]=="missing"?"Этот пакет уже не установлен.":"Пакет защищён Windows или используется другими приложениями.");
                    Info(request.Family);Footer("Приложения Windows",OpenSettings);return;
                }
                packageFull=result[1];
                product=new InstalledProduct{Name=result[2],Home="",Icon="",Vendor="",Key="Package/"+request.Family};
                Page("Удалить приложение полностью?","Windows удалит пакет из вашей учётной записи вместе с данными приложения. Это действие нельзя отменить. Затем WinDis проверит оставшиеся файлы и реестр.");
                Info(packageFull);Footer("Удалить приложение",RemovePackage,true);return;
            }
            var catalog=await Task.Run(()=>InstalledProduct.Catalog());
            if(IsSteam){
                product=SteamProduct(catalog,request.Steam);
                if(product==null){Page("Игра не найдена","Не удалось подтвердить установку этой игры. Клиент Steam останется на компьютере.");Footer("Приложения Windows",OpenSettings);return;}
                Page("Удалить игру полностью?","Подтвердите удаление игры в Steam. Затем проверьте оставшиеся файлы. Сам Steam удалён не будет.");
                Info(product.Name+"  ·  Steam "+request.Steam);
                Footer("Открыть Steam",()=>Launch(new ProcessStartInfo("steam://uninstall/"+request.Steam){UseShellExecute=true}),true);return;
            }
            product=InstalledProduct.Match(target,catalog);
            if(product!=null)product.Remember(target);
            var start=product==null?null:product.Uninstaller(target);
            if(start==null){
                Page("Удаление через Windows","Не удалось подтвердить отдельную команду удаления. Выберите приложение в параметрах Windows и вернитесь для проверки остатков.");
                Info(product==null?title:product.Name);Info(target);
                if(product==null&&InstalledProduct.PortableCandidate(target,catalog)){
                    Option("Это переносная программа",InstalledProduct.PortableFolder(target,catalog)!=null?"Проверить папку программы вместе с настройками и данными.":"Проверить файл программы и связанные данные. Другие файлы в папке программы останутся.",delegate{portable=true;Review();},false);
                }
                if(product==null&&!File.Exists(target)&&shortcut)
                    Option("Проверить неработающий ярлык","Цель не найдена. Проверим только ссылки на этот файл.",Review,false);
                Footer("Открыть приложения",()=>Launch(null),false,shortcut?(Action)Home:null);
            }else{
                Page("Удалить приложение полностью?","Сначала откроется штатный деинсталлятор. Сохраните работу в программе. Затем WinDis проверит оставшиеся файлы и реестр.");
                Info(product.Name+(!String.IsNullOrEmpty(product.Vendor)?"  ·  "+product.Vendor:""));
                Info("Программа\n"+target);
                Info("Деинсталлятор\n"+start.FileName+" "+start.Arguments);
                Footer("Запустить удаление",()=>Launch(start),true,shortcut?(Action)Home:null);
            }
        }catch(Exception e){Problem(e.Message);}
        finally{busy=false;}
    }
    void Problem(string text){
        Page("Действие не завершено",text);
        Footer("Приложения Windows",OpenSettings,false,request!=null?(Action)Detect:(Action)Home);
    }
    async void RemovePackage(){
        if(busy)return;
        busy=true;
        try{
            if(!Current())throw new IOException("Ярлык изменился. Откройте меню заново.");
            Page("Удаляем приложение…","Дождитесь ответа Windows.");
            string[] reply=await Task.Run(()=>request.Package(packageFull));
            if(reply[0]!="removed")throw new IOException("Windows не подтвердила удаление.");
        }catch(Exception e){Problem(e.Message);return;}
        finally{busy=false;}
        Review();
    }
    int generation;
    async void Launch(ProcessStartInfo start){
        if(busy)return;
        int token=++generation;
        try{
            if(!Current()){Problem("Ярлык или программа изменились. Откройте меню заново.");return;}
            if(start!=null){
                var catalog=InstalledProduct.Catalog();
                var match=IsSteam?SteamProduct(catalog,request.Steam):InstalledProduct.Match(target,catalog);
                var now=match==null||IsSteam?null:match.Uninstaller(target);
                if(match==null||match.Key!=product.Key||(!IsSteam&&(now==null||!InstalledProduct.Same.Equals(now.FileName,start.FileName)||now.Arguments!=start.Arguments))){
                    Problem("Команда удаления изменилась. Выберите приложение заново.");return;
                }
            }
            using(var p=Process.Start(start??new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true})){
                Page("Проверка остатков","Завершите удаление в открывшемся окне. При отмене программа и её данные останутся на месте.");
                Info(product!=null?product.Name:title);
                Footer("Проверить остатки",Review);
                if(start==null||p==null||IsSteam)return;
                await Task.Run(()=>p.WaitForExit());
                if(!IsLoaded||token!=generation||busy)return;
                if(p.ExitCode==1602||p.ExitCode==1223){
                    Page("Удаление отменено","WinDis не удалял оставшиеся файлы.");body.Children.Add(ButtonFor("Закрыть",Close));return;
                }
                await Task.Delay(750);
                if(IsLoaded&&token==generation&&!busy)Review();
            }
        }catch(Exception e){if(IsLoaded&&token==generation)Problem(e.Message);}
    }
    List<string> Cleanable(){
        var installed=InstalledProduct.Catalog();
        var found=new List<string>();
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(IsPackage){
            if(request.Package()[0]!="missing")throw new InvalidOperationException("Пакет приложения ещё установлен.");
            string data=Path.Combine(local,"Packages",request.Family);
            if(InstalledProduct.Ordinary(data))found.Add(data);
        }else if(portable){
            if(!InstalledProduct.PortableCandidate(target,installed)||File.GetLastWriteTimeUtc(target)!=exeStamp||!StillOriginal())
                throw new IOException("Файл программы изменился или связан с установкой Windows.");
            found.Add(InstalledProduct.PortableFolder(target,installed)??target);
        }else if(InstalledProduct.StillInstalled(product,target,installed)){
            throw new InvalidOperationException("Запись приложения или его исполняемый файл ещё на компьютере. Если вы отменили удаление, закройте окно.");
        }
        if(product!=null||portable){
            var scan=product;
            if(portable)scan=new InstalledProduct{Name=Path.GetFileNameWithoutExtension(target),Icon=target,Home="",Vendor=""};
            found.AddRange(InstalledProduct.FindRemains(scan,title,target,InstalledProduct.Locations(),installed,profile)
                .Where(p=>!portable||!InstalledProduct.Inside(target,p)));
            found.AddRange(InstalledProduct.CrashFiles(target,Path.Combine(local,"CrashDumps")));
        }
        if(!String.IsNullOrEmpty(target))found.AddRange(InstalledProduct.MatchingLinks(target,InstalledProduct.LinkRoots()));
        if(shortcut&&StillOriginal())found.Insert(0,source);
        return InstalledProduct.Outermost(found).ToList();
    }
    RegistryRemains.Scan ScanRegistry(){
        var installed=InstalledProduct.Catalog();
        if(!portable&&!IsPackage&&InstalledProduct.StillInstalled(product,target,installed))
            throw new InvalidOperationException("Программа всё ещё установлена. Повторите проверку позже.");
        return RegistryRemains.Find(product,target,portable,installed);
    }
    async void Review(){
        if(busy)return;
        generation++;busy=true;Page("Проверяем остатки…","Ищем файлы, ярлыки, настройки приложения и записи реестра. Проверяем скрытые папки и документы.");
        try{
            var found=await Task.Run(()=>Cleanable());
            var scan=await Task.Run(()=>ScanRegistry());
            ShowResults(found,scan);
        }catch(InvalidOperationException ex){
            Page("Программа ещё найдена",ex.Message);Info(product!=null?product.Name:title);Footer("Проверить снова",Review);
        }catch(Exception e){Problem(e.Message);}
        finally{busy=false;}
    }
    internal void ShowResults(IList<string> found,RegistryRemains.Scan scan=null){
        if(scan==null)scan=new RegistryRemains.Scan();
        bool hasKeys=scan.Items.Count!=0;
        string skipped=scan.Skipped>0?" Разделов реестра, которые не удалось проверить: "+scan.Skipped+".":"";
        if(found.Count==0&&!hasKeys){
            Page("Проверка завершена","Подходящих остатков в проверенных местах не найдено."+skipped);
            body.Children.Add(ButtonFor("Готово",Close,true));return;
        }
        Page("Найдено объектов · "+(found.Count+scan.Items.Count),
            (hasKeys?"Файлы попадут в корзину. Перед удалением выбранных записей реестра WinDis сохранит копию в файле .reg.":"Проверьте пути. Папки могут содержать ваши документы, проекты и сохранения. В корзину попадёт только выбранное.")+skipped);
        var list=new StackPanel();
        string verb=hasKeys?"Очистить":"В корзину";
        var submit=ButtonFor(verb,ConfirmChoices,false,true);submit.IsEnabled=false;
        Button all=null;
        Action update=delegate{
            int n=choices.Count(x=>x.IsChecked==true);
            submit.IsEnabled=n>0;submit.Content=n==0?verb:verb+" ("+n+")";
            all.Content=n==choices.Count?"Снять выбор":"Выбрать всё";
        };
        all=ButtonFor("Выбрать всё",delegate{
            bool select=choices.Any(c=>c.IsChecked!=true);
            foreach(var c in choices)c.IsChecked=select;
            update();
        });
        all.Margin=new Thickness(0,0,8,0);
        if(hasKeys){
            list.Children.Add(Label("Реестр  ·  "+scan.Items.Count,14,"#A5C9FF",true));
            foreach(var item in scan.Items){
                var text=new StackPanel();
                text.Children.Add(Label(item.Reason+(item.Machine?"  ·  Для всех пользователей":""),13,"#CDDBF5",true));
                text.Children.Add(Label(item.Label,13,"#F5F7FF"));
                var cb=new CheckBox{Tag=item,IsChecked=false,VerticalContentAlignment=VerticalAlignment.Center,
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,7,5,7),Content=text};
                cb.Click+=delegate{update();};choices.Add(cb);list.Children.Add(cb);
            }
            if(found.Count>0){
                var files=Label("Файлы и папки  ·  "+found.Count,14,"#A5C9FF",true);
                files.Margin=new Thickness(0,10,0,4);list.Children.Add(files);
            }
        }
        foreach(string value in found){
            string path=value;
            var row=new DockPanel{Margin=new Thickness(0,6,0,6)};
            var reveal=ButtonFor("Показать",()=>Reveal(path));reveal.FontSize=12;reveal.Padding=new Thickness(10,4,10,4);
            DockPanel.SetDock(reveal,Dock.Right);row.Children.Add(reveal);
            var cb=new CheckBox{Tag=path,IsChecked=false,VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
                Margin=new Thickness(0,0,10,0),Content=Label(path,13,"#F5F7FF")};
            cb.Click+=delegate{update();};
            choices.Add(cb);row.Children.Add(cb);list.Children.Add(row);
        }
        body.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=255});
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,18,0,0)};
        var leave=ButtonFor("Оставить всё",Close);leave.Margin=new Thickness(0,0,8,0);
        actions.Children.Add(all);actions.Children.Add(leave);actions.Children.Add(submit);body.Children.Add(actions);
    }
    void Reveal(string path){
        try{Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\""){UseShellExecute=true});}
        catch(Exception e){MessageBox.Show(this,e.Message,Title);}
    }
    void ConfirmChoices(){
        var chosen=choices.Where(c=>c.IsChecked==true).Select(c=>c.Tag).ToList();
        var paths=chosen.OfType<string>().ToArray();
        var records=chosen.OfType<RegistryRemains.Item>().ToArray();
        if(chosen.Count==0)return;
        var labels=records.Select(x=>x.Label).Concat(paths).ToArray();
        string message=(paths.Length>0?"В корзину вместе с содержимым папок: "+paths.Length+".\n":"")+
            (records.Length>0?"Удалить из реестра после сохранения копии: "+records.Length+".\n":"")+
            (records.Any(r=>r.Machine)?"Записи HKLM влияют на всех пользователей. Windows может запросить права администратора.\n":"");
        if(MessageBox.Show(this,message+"\n"+String.Join("\n",labels.Take(7))+
            (labels.Length>7?"\n… и ещё "+(labels.Length-7):"")+"\n\nПродолжить?",
            Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
            ApplyChoices(paths,true,records);
    }
    void Recycle(string[] paths,bool leftovers){ApplyChoices(paths,leftovers,new RegistryRemains.Item[0]);}
    internal void ApplyChoices(string[] paths,bool leftovers,RegistryRemains.Item[] records){
        if(busy||(!leftovers&&records.Length!=0))return;
        var hwnd=new WindowInteropHelper(this).Handle;
        busy=true;Page(records.Length==0?"Перемещение в корзину…":"Очистка приложения…",
            records.Length==0?"Дождитесь окончания операции.":"Повторно проверяем записи реестра и сохраняем резервную копию.");
        var work=new Thread(delegate(){
            int done=0,removed=0;string message=null,backup=null;
            try{
                var allowed=new HashSet<string>(InstalledProduct.Same);
                if(leftovers){
                    allowed.UnionWith(Cleanable());
                }
                if((!leftovers||shortcut)&&StillOriginal())allowed.Add(source);
                if(paths.Any(p=>!allowed.Contains(p)||paths.Any(other=>InstalledProduct.Inside(p,other))))throw new IOException("Проверьте выбор. Нельзя одновременно выбрать папку и вложенный объект. Если список изменился, повторите проверку.");
                if(records.Length!=0)backup=RegistryRemains.Backup(records,ScanRegistry());
                foreach(var group in paths.GroupBy(Path.GetDirectoryName,InstalledProduct.Same)){
                    var result=FileOps.Recycle(group.Key,group.ToArray(),hwnd);
                    done+=result.CompletedCount;
                    if(!result.Succeeded){message=result.Message;break;}
                }
                if(message==null&&records.Length!=0){
                    var current=ScanRegistry();
                    foreach(var item in records){
                        if(!current.Items.Any(x=>x.Identity==item.Identity&&x.Snapshot==item.Snapshot))
                            throw new IOException("Запись изменилась. Повторите проверку.");
                        RegistryRemains.Delete(item,backup);
                        removed++;
                    }
                }
            }catch(Exception e){message=e.Message;}
            Dispatcher.BeginInvoke(new Action(delegate{
                busy=false;
                if(message==null&&!leftovers){Close();return;}
                string summary=(paths.Length>0?"В корзине: "+done+" из "+paths.Length+". ":"")+
                    (records.Length>0?"Удалено записей реестра: "+removed+" из "+records.Length+".":"");
                Page(message==null?"Проверка завершена":"Очистка не завершена",summary+
                    (message==null?"":"\n"+message));
                if(backup!=null){
                    Info("Резервная копия реестра\n"+backup);
                    var show=ButtonFor("Показать копию .reg",()=>Reveal(backup));
                    show.Margin=new Thickness(0,0,0,10);body.Children.Add(show);
                }
                if(message!=null&&leftovers&&!portable){
                    var retry=ButtonFor("Повторить проверку",Review);
                    retry.Margin=new Thickness(0,0,0,10);body.Children.Add(retry);
                }
                body.Children.Add(ButtonFor(message==null?"Готово":"Закрыть",Close,true));
            }));
        });
        work.SetApartmentState(ApartmentState.STA);work.Start();
    }
}
