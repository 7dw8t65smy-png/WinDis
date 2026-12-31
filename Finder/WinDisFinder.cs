using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

namespace WinDis.Finder {
 public sealed class FileRow:INotifyPropertyChanged {
   int mask;
   public int TagMask {
     get{return mask;}
     set{
       if(value==mask)return;mask=value;
       var changed=PropertyChanged;if(changed==null)return;
       changed(this,new PropertyChangedEventArgs("TagImage"));changed(this,new PropertyChangedEventArgs("TagCaption"));
     }
   }
   public ImageSource TagImage {get{return FinderWindow.TagImageFor(mask);}}
   public string TagCaption {get{return mask==0?null:FinderWindow.DescribeTags(mask);}}
   public string Name {get;set;} public string Path {get;set;} public bool IsFolder {get;set;} public bool IsDrive {get;set;} public string DriveKind {get;set;}
   public long Bytes {get;set;} public DateTime ModifiedTime {get;set;}
   public string Modified {get {return IsDrive?"—":ModifiedTime.ToString("dd.MM.yyyy HH:mm");}}
   public string Size {get {return IsFolder ? "—": Bytes < 1024 ? Bytes+" B": Bytes<1048576 ? (Bytes/1024.0).ToString("0.#")+" KB": Bytes<1073741824 ? (Bytes/1048576.0).ToString("0.#")+" MB": (Bytes/1073741824.0).ToString("0.#")+" GB";}}
   public bool IsShortcut {get{return !IsFolder&&(Path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)||Path.EndsWith(".url",StringComparison.OrdinalIgnoreCase));}} public string DisplayName {get{return IsShortcut?System.IO.Path.GetFileNameWithoutExtension(Name):Name;}} public string Kind {get{return IsDrive?DriveKind:IsFolder?"Папка":IsShortcut?(Path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)?"Ярлык":"Ссылка"):(System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant()+" файл").Trim();}}
   ImageSource resolved; public bool NativeIconReady {get{return resolved!=null || (IsShortcut&&NativeIcons.Known(DisplayName)!=null);}} public event PropertyChangedEventHandler PropertyChanged; public void SetNativeIcon(ImageSource img){if(img==null)return;resolved=img;var h=PropertyChanged;if(h!=null)h(this,new PropertyChangedEventArgs("Icon"));} public void UpdateFolder(){if(IsFolder&&PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs("Icon"));} public ImageSource Icon {get{return IsDrive?FinderWindow.DriveIcon:IsFolder? FinderWindow.FolderArt(Name):resolved??(IsShortcut?NativeIcons.Known(DisplayName):null)??FinderWindow.FileTypeIcon(Path);}}
 }
 [StructLayout(LayoutKind.Sequential)] public struct IconSize {public int cx,cy;public IconSize(int w,int h){cx=w;cy=h;}}
 [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")] interface IImageFactory{[PreserveSig]int GetImage(IconSize size,uint flags,out IntPtr bitmap);}
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct FileInfoIcon{public IntPtr hIcon;public int iIcon;public uint attributes;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string display;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;}
 [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")] interface JumboList{[PreserveSig]int Add(IntPtr a,IntPtr b,out int i);[PreserveSig]int ReplaceIcon(int i,IntPtr p,out int q);[PreserveSig]int SetOverlayImage(int i,int q);[PreserveSig]int Replace(int i,IntPtr a,IntPtr b);[PreserveSig]int AddMasked(IntPtr a,uint c,out int i);[PreserveSig]int Draw(IntPtr p);[PreserveSig]int Remove(int i);[PreserveSig]int GetIcon(int i,uint flags,out IntPtr icon);}
 public static class NativeIcons {
  static readonly Dictionary<string,ImageSource> KnownImages=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
  static readonly Dictionary<string,ImageSource> Cache=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
  static readonly object gate=new object(); static readonly string Root=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"IconCache-v1");
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IImageFactory item);
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path,uint attr,out FileInfoIcon info,uint size,uint flags);
  [DllImport("shell32.dll",EntryPoint="#727")] static extern int SHGetImageList(int list,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out JumboList value);
  [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
  [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint PrivateExtractIcons(string file,int index,int cx,int cy,IntPtr[] icons,uint[] ids,uint count,uint flags);
  static string Alias(string name){return null;}
  static ImageSource Load(string p){try{if(!File.Exists(p))return null;var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.UriSource=new Uri(System.IO.Path.GetFullPath(p));b.EndInit();b.Freeze();return b;}catch{return null;}}
  public static ImageSource Known(string name){string a=Alias(name??"");if(a==null)return null;lock(gate){ImageSource img;if(KnownImages.TryGetValue(a,out img))return img;img=Load(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-v2",a+"@2x.png"));KnownImages[a]=img;return img;}}
  static bool Local(string p){try{if(!System.IO.Path.IsPathRooted(p)||p.StartsWith("\\\\"))return false;string r=System.IO.Path.GetPathRoot(p);if(String.IsNullOrEmpty(r))return false;return new DriveInfo(r).DriveType==DriveType.Fixed;}catch{return false;}}
  static ImageSource FileIcon(string p){
    IImageFactory fac=null;IntPtr bmp=IntPtr.Zero;try{Guid id=typeof(IImageFactory).GUID;if(SHCreateItemFromParsingName(p,IntPtr.Zero,ref id,out fac)<0||fac==null)return null;if(fac.GetImage(new IconSize(128,128),5,out bmp)!=0||bmp==IntPtr.Zero)return null;var image=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());image.Freeze();return image;}catch{return null;}finally{if(bmp!=IntPtr.Zero)DeleteObject(bmp);if(fac!=null)Marshal.ReleaseComObject(fac);}
  }
  static ImageSource ResourceIcon(string filename,int index){if(!Local(filename)||!File.Exists(filename))return null;IntPtr[] icons=new IntPtr[1];try{if(PrivateExtractIcons(filename,index,128,128,icons,new uint[1],1,0)!=1||icons[0]==IntPtr.Zero)return null;var img=Imaging.CreateBitmapSourceFromHIcon(icons[0],Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());img.Freeze();return img;}catch{return null;}finally{if(icons[0]!=IntPtr.Zero)DestroyIcon(icons[0]);}}
  static ImageSource ByExtension(string ext){JumboList list=null;IntPtr ico=IntPtr.Zero;try{FileInfoIcon f;if(SHGetFileInfo("sample"+ext,0x80,out f,(uint)Marshal.SizeOf(typeof(FileInfoIcon)),0x4000|0x10)==IntPtr.Zero)return null;Guid id=typeof(JumboList).GUID;if(SHGetImageList(4,ref id,out list)<0||list==null||list.GetIcon(f.iIcon,1,out ico)<0||ico==IntPtr.Zero)return null;var img=Imaging.CreateBitmapSourceFromHIcon(ico,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());img.Freeze();return img;}catch{return null;}finally{if(ico!=IntPtr.Zero)DestroyIcon(ico);if(list!=null)Marshal.ReleaseComObject(list);}}
  static ImageSource ReadShortcut(FileRow row){
    if(!Local(row.Path))return null;string ext=System.IO.Path.GetExtension(row.Path).ToLowerInvariant();string target="",iconPath="";int idx=0;object w=null,obj=null;
    try{
      if(ext==".lnk"){w=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));dynamic shell=w;obj=shell.CreateShortcut(row.Path);dynamic link=obj;target=link.TargetPath;iconPath=link.IconLocation;int comma=iconPath.LastIndexOf(',');if(comma>0){Int32.TryParse(iconPath.Substring(comma+1),out idx);iconPath=iconPath.Substring(0,comma);}}
      else if(ext==".url"){if(row.Bytes>65536)return null;using(var r=new StreamReader(row.Path)){for(int i=0;i<60&&!r.EndOfStream;i++){string line=r.ReadLine();if(line.StartsWith("IconFile=",StringComparison.OrdinalIgnoreCase))iconPath=line.Substring(9).Trim();else if(line.StartsWith("IconIndex=",StringComparison.OrdinalIgnoreCase))Int32.TryParse(line.Substring(10),out idx);}}}
      var alias=Known(System.IO.Path.GetFileNameWithoutExtension(target));if(alias!=null)return alias;
      iconPath=Environment.ExpandEnvironmentVariables(iconPath??"").Trim('"');target=Environment.ExpandEnvironmentVariables(target??"").Trim('"');
      if(!String.IsNullOrWhiteSpace(iconPath)&&Local(iconPath)){var icon=ResourceIcon(iconPath,idx);if(icon!=null)return icon;}
      if(!String.IsNullOrWhiteSpace(target)&&Local(target)){if(Directory.Exists(target))return FinderWindow.FolderIcon;if(File.Exists(target))return ResourceIcon(target,0)??FileIcon(target);}
      return null;
    }catch{return null;}finally{if(obj!=null)Marshal.ReleaseComObject(obj);if(w!=null)Marshal.ReleaseComObject(w);}
  }
  public static ImageSource Resolve(FileRow row){
    if(row.IsFolder)return null;string ext=System.IO.Path.GetExtension(row.Path).ToLowerInvariant();if(row.IsShortcut){var known=Known(row.DisplayName);if(known!=null)return known;}
    bool perFile=row.IsShortcut||ext==".exe"||ext==".ico"||ext==".dll";
    if(perFile&&!Local(row.Path))return null;
    string identity=perFile?row.Path+"|"+row.ModifiedTime.Ticks+"|"+row.Bytes:"extension-v1|"+ext;
    lock(gate){ImageSource x;if(Cache.TryGetValue(identity,out x))return x;}
    string file=null;ImageSource image=null;
    if(perFile){try{using(var h=System.Security.Cryptography.SHA256.Create()){string key=BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(identity))).Replace("-","");file=System.IO.Path.Combine(Root,key+".png");}if(File.Exists(file)&&File.GetLastWriteTimeUtc(file)>DateTime.UtcNow.AddDays(-7))image=Load(file);}catch{}}
    if(image==null){
      image=row.IsShortcut?ReadShortcut(row):perFile?(ResourceIcon(row.Path,0)??FileIcon(row.Path)):ByExtension(ext);
      if(image is BitmapSource&&file!=null){try{Directory.CreateDirectory(Root);if(Directory.GetFiles(Root,"*.png").Length<1500&&(!File.Exists(file)||File.GetLastWriteTimeUtc(file)<DateTime.UtcNow.AddDays(-7))){string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";try{var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create((BitmapSource)image));using(var fs=File.Create(temp))enc.Save(fs);if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}finally{if(File.Exists(temp))File.Delete(temp);}}}catch{}}
    }
    lock(gate){if(Cache.Count>=4096)Cache.Clear();Cache[identity]=image;}
    return image;
  }
 }
 public static class Files {
   public const string Computer="::WinDisComputer";public const int Limit=20000;
   public static List<FileRow> Drives(CancellationToken cancel){var list=new List<FileRow>();foreach(DriveInfo d in DriveInfo.GetDrives()){cancel.ThrowIfCancellationRequested();string kind;switch(d.DriveType){case DriveType.Fixed:kind="Локальный диск";break;case DriveType.Removable:kind="Съёмный диск";break;case DriveType.Network:kind="Сетевой диск";break;case DriveType.CDRom:kind="Оптический диск";break;case DriveType.Ram:kind="RAM-диск";break;default:kind="Диск";break;}list.Add(new FileRow{Name=kind+" ("+d.Name.TrimEnd('\\')+")",Path=d.Name,IsFolder=true,IsDrive=true,DriveKind=kind});}return list;}
   public static List<FileRow> Read(string path,CancellationToken cancel) {
     if(path==Computer)return Drives(cancel);List<FileRow> list=new List<FileRow>();
     foreach(string p in Directory.EnumerateFileSystemEntries(path)) {
       cancel.ThrowIfCancellationRequested();
       if(list.Count>=Limit)break;
       try {
         FileAttributes a=File.GetAttributes(p);
         bool folder=(a & FileAttributes.Directory)!=0;
         if((a & (FileAttributes.Hidden | FileAttributes.System))!=0)continue;
         list.Add(new FileRow{Name=System.IO.Path.GetFileName(p),Path=p,IsFolder=folder,Bytes=folder?0:new FileInfo(p).Length,ModifiedTime=File.GetLastWriteTime(p)});
       } catch(IOException){} catch(UnauthorizedAccessException){}
     }
     return list;
   }
 }
 public sealed class FavoriteStore {
   public string PathName {get;private set;}
   public FavoriteStore(string path=null){PathName=path??System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinDis","Finder","favorites.v1.txt");}
   public static string Normalize(string p){try{if(String.IsNullOrWhiteSpace(p)||!System.IO.Path.IsPathRooted(p))return null;string full=System.IO.Path.GetFullPath(p);string root=System.IO.Path.GetPathRoot(full);return String.Equals(full.TrimEnd('\\'),root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)?root:full.TrimEnd('\\');}catch{return null;}}
   public static bool LocalFolder(string p){try{if(p==null||p.StartsWith("\\\\"))return false;string root=System.IO.Path.GetPathRoot(p);if(String.IsNullOrEmpty(root)||new DriveInfo(root).DriveType!=DriveType.Fixed)return false;return Directory.Exists(p);}catch{return false;}}
   public List<string> Load(){try{var lines=File.ReadAllLines(PathName);if(lines.Length==0||lines[0]!="WinDis-Favorites-v1")return new List<string>();var output=new List<string>();foreach(var line in lines.Skip(1).Take(256)){try{string p=Normalize(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(line)));if(p!=null&&!output.Contains(p,StringComparer.OrdinalIgnoreCase))output.Add(p);}catch{}}return output;}catch{return new List<string>();}}
   void Save(List<string> paths){string directory=System.IO.Path.GetDirectoryName(PathName);Directory.CreateDirectory(directory);string temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllLines(temp,new[]{"WinDis-Favorites-v1"}.Concat(paths.Select(x=>Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(x)))));if(File.Exists(PathName))File.Replace(temp,PathName,null);else File.Move(temp,PathName);}finally{if(File.Exists(temp))File.Delete(temp);}}
   List<string> Edit(Action<List<string>> action){using(var mutex=new Mutex(false,"Local\\WinDis.Finder.FavoriteStore.v1")){bool acquired=false;try{try{acquired=mutex.WaitOne(1200);}catch(AbandonedMutexException){acquired=true;}if(!acquired)throw new IOException("Избранное занято другим окном");var paths=Load();var before=paths.ToArray();action(paths);if(!before.SequenceEqual(paths,StringComparer.OrdinalIgnoreCase))Save(paths);return paths;}finally{if(acquired)mutex.ReleaseMutex();}}}
   public List<string> Add(IEnumerable<string> paths,IEnumerable<string> defaults){var allowed=new HashSet<string>(defaults.Select(Normalize).Where(p=>p!=null),StringComparer.OrdinalIgnoreCase);return Edit(list=>{foreach(var raw in paths){var p=Normalize(raw);if(p==null||!LocalFolder(p)||allowed.Contains(p)||list.Contains(p,StringComparer.OrdinalIgnoreCase)||list.Count>=256)continue;list.Add(p);}});}
   public List<string> Remove(string path){path=Normalize(path);return Edit(list=>list.RemoveAll(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase)));}
   public List<string> Move(string path,int delta){path=Normalize(path);return Edit(list=>{int i=list.FindIndex(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase));int next=i+delta;if(i>=0&&next>=0&&next<list.Count){string p=list[i];list.RemoveAt(i);list.Insert(next,p);}});}
 }
 public sealed partial class FinderWindow:Window {
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
  static SolidColorBrush B(string v){return (SolidColorBrush)new BrushConverter().ConvertFromString(v);}
  static readonly Brush Ink=B("#EEF0F4"), Sub=B("#A7AEBB"), Sidebar=B("#242936"), Paper=B("#1E1E21"), Accent=B("#1686F8");
  static readonly ImageSource StandardFolder=ReadIcon("folder") ?? MakeIcon(true);
  public static ImageSource FolderIcon=StandardFolder;
  public static readonly ImageSource DocumentIcon=ReadIcon("file") ?? MakeIcon(false),DriveIcon=ReadIcon("drive")??MakeIcon(true);
  static readonly ImageSource PhotoType=ReadIcon("photos")??DocumentIcon,AudioType=ReadIcon("music")??DocumentIcon,VideoType=ReadIcon("videos")??DocumentIcon,AppType=ReadIcon("applications")??DocumentIcon;
  public static ImageSource FileTypeIcon(string path){string ext=Path.GetExtension(path).ToLowerInvariant();switch(ext){case ".png":case ".jpg":case ".jpeg":case ".webp":case ".gif":case ".heic":case ".bmp":case ".svg":return PhotoType;case ".mp3":case ".wav":case ".flac":case ".ogg":case ".m4a":return AudioType;case ".mp4":case ".avi":case ".mkv":case ".mov":case ".webm":return VideoType;case ".exe":case ".msi":return AppType;default:return DocumentIcon;}}
  static ImageSource ReadIcon(string name){try{string p=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-macos27",name+".png"));if(!File.Exists(p))p=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-v2",name+"@2x.png"));if(!File.Exists(p))p=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-v2",name+".png"));if(!File.Exists(p))return null;BitmapImage b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.UriSource=new Uri(p);b.DecodePixelWidth=180;b.EndInit();b.Freeze();return b;}catch{return null;}}
  static readonly Dictionary<string,ImageSource> sidebarSymbols=new Dictionary<string,ImageSource>();
  static string GlyphPath(string name){string p;
   switch(name){
    case "home":p="M2,10 L12,2 22,10 M5,9 L5,21 10,21 10,14 14,14 14,21 19,21 19,9";break;
    case "desktop":p="M3,4 L21,4 21,17 3,17 Z M12,17 L12,21 M8,21 L16,21";break;
    case "downloads":p="M12,2 L12,15 M6,10 L12,16 18,10 M3,17 L3,21 21,21 21,17";break;
    case "documents":p="M5,2 L15,2 20,7 20,22 5,22 Z M15,2 L15,7 20,7 M8,11 L17,11 M8,15 L17,15 M8,19 L14,19";break;
    case "pictures":p="M3,4 L21,4 21,20 3,20 Z M3,17 L9,10 14,16 18,12 21,16 M16,8 A1.3,1.3 0 1 1 16,10.6 A1.3,1.3 0 1 1 16,8";break;
    case "music":p="M9,18 L9,4 19,2 19,15 M9,6 L19,4 M9,18 C9,22 2,22 2,18 C2,14 9,14 9,18 M19,15 C19,19 12,19 12,15 C12,11 19,11 19,15";break;
    case "computer":p="M3,3 L21,3 21,16 3,16 Z M2,19 L22,19 21,21 3,21 Z";break;
    case "folder":p="M2,6 L9,6 11,8 22,8 22,21 2,21 Z M2,6 L2,4 9,4 11,6 19,6 19,8";break;case "applications":p="M4,4 L10,4 10,10 4,10 Z M14,4 L20,4 20,10 14,10 Z M4,14 L10,14 10,20 4,20 Z M14,14 L20,14 20,20 14,20 Z";break;case "trash":p="M4,6 L20,6 M8,6 L8,3 16,3 16,6 M6,6 L7,21 17,21 18,6 M10,10 L10,17 M14,10 L14,17";break;case "recent":p="M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 M12,6 L12,12 16,14";break;case "videos":p="M3,5 L21,5 21,19 3,19 Z M9,8 L16,12 9,16 Z";break;case "search":p="M10,3 A7,7 0 1 1 10,17 A7,7 0 1 1 10,3 M15,15 L21,21";break;
    default:p="M4,5 L20,5 22,15 22,20 2,20 2,15 Z M2,15 L22,15 M17,17.5 L19,17.5";break;
   }
   return p;}
  static ImageSource SidebarSymbol(string name){ImageSource img;if(sidebarSymbols.TryGetValue(name,out img))return img;string p=GlyphPath(name);
   DrawingGroup dg=new DrawingGroup();using(var dc=dg.Open()){var pen=new Pen(B("#D1D7E4"),1.55);pen.StartLineCap=pen.EndLineCap=PenLineCap.Round;pen.LineJoin=PenLineJoin.Round;dc.DrawGeometry(null,pen,Geometry.Parse(p));}var result=new DrawingImage(dg);result.Freeze();sidebarSymbols[name]=result;return result;
  }
  static ImageSource MakeIcon(bool folder){
   DrawingGroup dg=new DrawingGroup();
   using(DrawingContext dc=dg.Open()){
     if(folder) {
       var g=new LinearGradientBrush(B("#5DC5FF").Color,B("#1473D1").Color,90);
       dc.DrawGeometry(g,new Pen(B("#58B8E9"),.35),Geometry.Parse("M1.5,5 Q1.5,3 4,3 L11,3 Q12,3 13,4.7 L15,6 L28,6 Q31,6 31,9 L31,25 Q31,28 28,28 L4,28 Q1.5,28 1.5,25 Z"));
       dc.DrawRoundedRectangle(B("#D4F1FF"),null,new Rect(3,8.5,26,13),1.3,1.3);
       var front=new LinearGradientBrush(B("#9ADFFF").Color,B("#218FEA").Color,90);
       dc.DrawGeometry(front,new Pen(B("#B4E9FF"),.4),Geometry.Parse("M1,12 Q1,10 4,10 L29,10 Q32,10 32,12 L30.7,26 Q30.4,28 28,28 L4,28 Q1.8,28 1.6,26 Z"));
     } else {
       var p=new LinearGradientBrush(Colors.White,B("#D8E4F4").Color,90);
       dc.DrawGeometry(p,new Pen(B("#9DB5CF"),.6),Geometry.Parse("M6,2 L20,2 28,10 28,28 Q28,30 26,30 L6,30 Q4,30 4,28 L4,4 Q4,2 6,2 Z"));
       dc.DrawGeometry(B("#B3CDE6"),new Pen(B("#91ACC9"),.35),Geometry.Parse("M20,2 L20,10 28,10 Z"));
       for(int i=0;i<3;i++)dc.DrawRoundedRectangle(B("#9BB3CE"),null,new Rect(9,15+i*4, i==2?10:14,1.2),.6,.6);
     }
   }
   var result=new DrawingImage(dg); result.Freeze();return result;
  }
  readonly List<string> history=new List<string>(); int ix=-1;
  string current=""; CancellationTokenSource nav; List<FileRow> full=new List<FileRow>();
  ListView rows; GridView columns; TextBox address,search; TextBlock pathTitle,status,searchHint,gridCount; Button back,forward,listMode,gridMode,previousPage,nextPage; ListBox tiles; StackPanel crumbs; Grid browserArea; bool iconView=false; int page=0; const int PageSize=160; readonly Dictionary<string,Button> favorites=new Dictionary<string,Button>(StringComparer.OrdinalIgnoreCase); List<FileRow> visibleRows=new List<FileRow>();
  readonly HashSet<FileRow> selection=new HashSet<FileRow>(); bool syncingSelection=false; bool mousePressed=false, marqueeActive=false; Point marqueeStart; System.Windows.Shapes.Rectangle marquee; HashSet<FileRow> marqueeBase; ModifierKeys marqueeModifiers; long lastMarqueeTick; FileRow dragOrigin; bool fileDragging=false,operationPending=false; string transferMessage=""; FileSystemWatcher watcher; DispatcherTimer watcherDelay;
  string sort="Name"; bool descending=false; bool iconWorking=false; bool iconPending=false; HashSet<FileRow> iconTried=new HashSet<FileRow>();
  FavoriteStore favoriteStore; StackPanel customFavorites; Border favoriteDropZone; TextBlock favoritesHeader; List<string> customPaths=new List<string>(); HashSet<string> defaultFavoritePaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase); DateTime favoritesLoaded=DateTime.MinValue;
  public FinderWindow(string first,FavoriteStore store=null) { favoriteStore=store??new FavoriteStore();ReadAppearance();
   Title="WinDis Finder"; Icon=ReadIcon("finder"); Width=Math.Min(1160,SystemParameters.WorkArea.Width-24); Height=Math.Min(760,SystemParameters.WorkArea.Height-20); MinWidth=512; MinHeight=384;
   WindowStartupLocation=WindowStartupLocation.CenterScreen; FontFamily=new FontFamily("Segoe UI"); FontSize=13; Foreground=Ink;
   Background=Paper; UseLayoutRounding=true; SnapsToDevicePixels=true;
   WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.CanResize;
   WindowChrome.SetWindowChrome(this,new WindowChrome {CaptionHeight=48,ResizeBorderThickness=new Thickness(7),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(20),UseAeroCaptionButtons=false});
   try{
      using(var stream=typeof(FinderWindow).Assembly.GetManifestResourceStream("Finder.Scrollbar")){
          if(stream!=null)Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=(Style)System.Windows.Markup.XamlReader.Load(stream);
      }
   }catch{}
   Grid shell=new Grid{Margin=new Thickness(9)};shell.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(198)});shell.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
   DockPanel side=new DockPanel{Background=Brushes.Transparent,LastChildFill=true};
   StackPanel traffic=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(14,0,0,0),Height=57,VerticalAlignment=VerticalAlignment.Center};
   traffic.Children.Add(Traffic("#FF6058","Закрыть",delegate{Close();}));
   traffic.Children.Add(Traffic("#F7BE3C","Свернуть",delegate{WindowState=WindowState.Minimized;}));
   traffic.Children.Add(Traffic("#31C85C","Развернуть",delegate{WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}));
   WindowCommands((Button)traffic.Children[2]);
   DockPanel.SetDock(traffic,Dock.Top);side.Children.Add(traffic);
   StackPanel fav=new StackPanel{Margin=new Thickness(10,2,10,16)};
   favoritesHeader=Label("ИЗБРАННОЕ",11,Sub,new Thickness(11,7,0,7));fav.Children.Add(favoritesHeader);
   Favorite(fav,"⌂","Домой",Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
   Favorite(fav,"▣","Рабочий стол",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
   Favorite(fav,"↧","Загрузки",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"));
   Favorite(fav,"▤","Документы",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
   Favorite(fav,"▧","Изображения",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
   Favorite(fav,"♪","Музыка",Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
   Favorite(fav,"◉","Недавние",Environment.GetFolderPath(Environment.SpecialFolder.Recent));Favorite(fav,"▷","Видео",Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
   SidebarApp(fav,"applications","Приложения","Launchpad","WinDis.Launchpad.exe");
   foreach(var key in favorites.Keys){string n=FavoriteStore.Normalize(key);if(n!=null)defaultFavoritePaths.Add(n);}customFavorites=new StackPanel();fav.Children.Add(customFavorites);
   favoriteDropZone=new Border{Margin=new Thickness(3,5,3,7),CornerRadius=new CornerRadius(8),BorderBrush=B("#414A5A"),BorderThickness=new Thickness(1),Background=B("#2C3442"),Padding=new Thickness(7,6,7,6),ToolTip="Перетащите папку сюда: она останется на месте"};favoriteDropZone.Child=new TextBlock{Text="+  Добавить папку",Foreground=Sub,FontSize=11.5,HorizontalAlignment=HorizontalAlignment.Center};fav.Children.Add(favoriteDropZone);
   fav.Children.Add(Label("РАСПОЛОЖЕНИЯ",11,Sub,new Thickness(11,17,0,6)));Favorite(fav,"▣","Мой компьютер",Files.Computer);
   foreach(DriveInfo d in DriveInfo.GetDrives()){if(d.DriveType!=DriveType.Fixed && d.DriveType!=DriveType.Removable)continue;Favorite(fav,"◉",d.Name,d.Name);}SidebarApp(fav,"trash","Корзина","Trash","WinDis.Trash.exe");foreach(var key in favorites.Keys){string n=FavoriteStore.Normalize(key);if(n!=null)defaultFavoritePaths.Add(n);}RefreshFavorites();
   TagBar(fav);
   ScrollViewer scroll=new ScrollViewer{Content=fav,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};side.Children.Add(scroll);var sideFrame=new Border{Child=side,CornerRadius=new CornerRadius(18),Background=Liquid.Paint("#323138","#27262C","#2E2D36"),BorderBrush=Liquid.Edge,BorderThickness=new Thickness(1),Margin=new Thickness(1,1,7,1),Padding=new Thickness(1)};shell.Children.Add(sideFrame);
   Grid layout=new Grid(); layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(60)});layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(39)});layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(33)});
   Grid.SetColumn(layout,1);shell.Children.Add(layout);
   Grid head=new Grid{Background=Brushes.Transparent,Margin=new Thickness(6,4,8,2)};
   head.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   head.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
   head.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
   StackPanel leftTools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   back=Tool("‹","Назад",delegate{GoHistory(-1);});forward=Tool("›","Вперёд",delegate{GoHistory(1);});var up=Tool("↑","На уровень выше",delegate{Up();});
   foreach(Button b in new[]{back,forward,up}){b.Width=31;b.Height=31;}
   leftTools.Children.Add(CaptionedPill("Навигация",back,forward,up));
   var pathButton=Tool("→","Ввести путь (Ctrl+L)",delegate{ShowAddress();});pathButton.Width=38;pathButton.Height=31;leftTools.Children.Add(CaptionedPill("Путь",pathButton));
   head.Children.Add(leftTools);
   pathTitle=Label("Finder",20,Ink,new Thickness(12,0,9,0));pathTitle.VerticalAlignment=VerticalAlignment.Center;pathTitle.FontWeight=FontWeights.SemiBold;Grid.SetColumn(pathTitle,1);head.Children.Add(pathTitle);
   StackPanel rightTools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
   listMode=Tool("☰","Список (Ctrl+2)",delegate{SetView(false);});gridMode=Tool("▦","Значки (Ctrl+1)",delegate{SetView(true);});
   listMode.Width=gridMode.Width=31;listMode.Height=gridMode.Height=31;rightTools.Children.Add(CaptionedPill("Вид",gridMode,listMode));
   var sortButton=Tool("≡","Сортировка",delegate{});sortButton.Width=38;sortButton.Height=31;sortButton.Click+=delegate{ShowSortMenu(sortButton);};rightTools.Children.Add(CaptionedPill("Порядок",sortButton));
   var actionsButton=Tool("…","Действия с выбранными файлами",delegate{});actionsButton.Width=38;actionsButton.Height=31;actionsButton.Click+=delegate{var menu=TransferMenu();menu.PlacementTarget=actionsButton;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;};rightTools.Children.Add(CaptionedPill("Действия",actionsButton));
   Border sf=new Border{Width=152,Height=33,CornerRadius=new CornerRadius(14),Background=B("#2C2C31"),BorderBrush=B("#414856"),BorderThickness=new Thickness(1)};DockPanel sp=new DockPanel{Margin=new Thickness(10,0,7,0)};var si=new Image{Source=SidebarSymbol("search"),Width=15,Height=15,Margin=new Thickness(0,0,7,0)};DockPanel.SetDock(si,Dock.Left);sp.Children.Add(si);
   Grid searchBox=new Grid();searchHint=Label("Поиск по имени",12,Sub,new Thickness(1,0,0,0));searchHint.VerticalAlignment=VerticalAlignment.Center;searchHint.IsHitTestVisible=false;searchBox.Children.Add(searchHint);
   search=new TextBox{Padding=new Thickness(0),Background=Brushes.Transparent,BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,Foreground=Ink,CaretBrush=Ink,ToolTip="Поиск в текущей папке"};searchBox.Children.Add(search);sp.Children.Add(searchBox);sf.Child=sp;WindowChrome.SetIsHitTestVisibleInChrome(sf,true);
   filterDelay.Tick+=delegate{filterDelay.Stop();Filter();};
   search.TextChanged+=delegate{searchHint.Visibility=String.IsNullOrEmpty(search.Text)?Visibility.Visible:Visibility.Collapsed;page=0;filterDelay.Stop();if(!loadingSearch){if(full.Count>600)filterDelay.Start();else Filter();}};rightTools.Children.Add(CaptionedControl("Поиск",sf));Grid.SetColumn(rightTools,2);head.Children.Add(rightTools);
   SizeChanged+=delegate{
     bool compact=ActualWidth<812;
     shell.ColumnDefinitions[0].Width=new GridLength(compact?92:198);
     scroll.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
     sideFrame.Padding=compact?new Thickness(0):new Thickness(1);
     traffic.Margin=new Thickness(compact?6:14,0,0,0);
     leftTools.Children[1].Visibility=ActualWidth<695?Visibility.Collapsed:Visibility.Visible;
     rightTools.Children[1].Visibility=ActualWidth<610?Visibility.Collapsed:Visibility.Visible;
   };
   head.SizeChanged+=delegate{sf.Width=head.ActualWidth<620?92:head.ActualWidth<770?120:152;searchHint.Text=sf.Width<150?"Поиск":"Поиск по имени";pathTitle.FontSize=head.ActualWidth<720?17:20;};layout.Children.Add(head);
   Border bar=new Border{BorderBrush=B("#323236"),BorderThickness=new Thickness(0,1,0,1),Padding=new Thickness(17,7,17,7),Background=Paper};
   address=new TextBox{Padding=new Thickness(7,3,7,3),Background=B("#252A35"),BorderBrush=B("#3A4251"),Foreground=Ink,CaretBrush=Ink,ToolTip="Введите путь и нажмите Enter"};
   address.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){Navigate(address.Text,true);address.Visibility=Visibility.Collapsed;crumbs.Visibility=Visibility.Visible;e.Handled=true;}else if(e.Key==Key.Escape){address.Visibility=Visibility.Collapsed;crumbs.Visibility=Visibility.Visible;e.Handled=true;}};
   DockPanel pathPanel=new DockPanel();var go=Tool("+","Новая вкладка (Ctrl+T)",delegate{NewTab(null);});go.Width=32;go.Height=28;go.FontSize=18;DockPanel.SetDock(go,Dock.Right);pathPanel.Children.Add(go);Grid pathGrid=new Grid{ClipToBounds=true};crumbs=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};pathGrid.Children.Add(crumbs);pathGrid.Children.Add(address);address.Visibility=Visibility.Collapsed;address.LostKeyboardFocus+=delegate{address.Visibility=Visibility.Collapsed;crumbs.Visibility=Visibility.Visible;};pathPanel.Children.Add(pathGrid);bar.Child=pathPanel; InstallTabs(layout,bar);
   rows=new ListView{Background=Paper,BorderThickness=new Thickness(0),Margin=new Thickness(12,6,12,0),SelectionMode=SelectionMode.Extended};
   rows.AlternationCount=2; rows.Foreground=Ink; rows.SetValue(VirtualizingPanel.IsVirtualizingProperty,true);rows.SetValue(VirtualizingPanel.VirtualizationModeProperty,VirtualizationMode.Recycling);rows.SetValue(ScrollViewer.CanContentScrollProperty,true);
   Style rowStyle=new Style(typeof(ListViewItem));rowStyle.Setters.Add(new Setter(Control.ForegroundProperty,Ink));rowStyle.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent)); var alternate=new Trigger{Property=ItemsControl.AlternationIndexProperty,Value=1};alternate.Setters.Add(new Setter(Control.BackgroundProperty,B("#292E3A")));rowStyle.Triggers.Add(alternate);rowStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(5,3,6,3)));rowStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty,34.0));rowStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));rowStyle.Setters.Add(new Setter(Control.TemplateProperty,DarkListRow()));rows.ItemContainerStyle=rowStyle;rows.Resources.Add(typeof(ScrollBar),QuietScroll());
   columns=new GridView{AllowsColumnReorder=false}; Style headers=new Style(typeof(GridViewColumnHeader)); headers.Setters.Add(new Setter(Control.BackgroundProperty,B("#252A35"))); headers.Setters.Add(new Setter(Control.ForegroundProperty,Sub)); headers.Setters.Add(new Setter(Control.BorderBrushProperty,B("#34343A"))); headers.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0,0,1,1))); headers.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Left)); headers.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(6,5,5,5))); headers.Setters.Add(new Setter(Control.TemplateProperty,DarkHeader()));columns.ColumnHeaderContainerStyle=headers;
   var hdr=new GridViewColumnHeader{Content="Имя",Tag="Name"};hdr.Click+=SortClick;
   var cell=new DataTemplate();FrameworkElementFactory stack=new FrameworkElementFactory(typeof(StackPanel));stack.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);
   FrameworkElementFactory image=new FrameworkElementFactory(typeof(Image));image.SetValue(FrameworkElement.WidthProperty,25.0);image.SetValue(FrameworkElement.HeightProperty,25.0);image.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,9,0));image.SetBinding(Image.SourceProperty,new Binding("Icon"));stack.AppendChild(image);stack.AppendChild(BadgeVisual(false));
   FrameworkElementFactory txt=new FrameworkElementFactory(typeof(TextBlock));txt.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);txt.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);txt.SetValue(TextBlock.ForegroundProperty,Ink);txt.SetBinding(TextBlock.TextProperty,new Binding("DisplayName"));txt.SetBinding(FrameworkElement.ToolTipProperty,new Binding("Name"));stack.AppendChild(txt);
   cell.VisualTree=stack;columns.Columns.Add(new GridViewColumn{Header=hdr,Width=340,CellTemplate=cell});
   AddColumn("Изменён","Modified",160);AddColumn("Размер","Size",96);AddColumn("Тип","Kind",135);rows.View=columns;
   rows.MouseDoubleClick+=delegate(object s,MouseButtonEventArgs e){DependencyObject t=e.OriginalSource as DependencyObject; if(!SuppressOpen()&&t!=null && ItemsControl.ContainerFromElement(rows,t) is ListViewItem)OpenSelected();};
   rows.KeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Enter){OpenSelected();e.Handled=true;}};
   rows.SizeChanged+=delegate{double w=rows.ActualWidth;if(w>250)columns.Columns[0].Width=Math.Max(130,w-408);};rows.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate{QueueIcons();}));
      browserArea=new Grid();Grid.SetRow(browserArea,2);layout.Children.Add(browserArea);browserArea.Children.Add(rows);
   tiles=new ListBox{Background=Paper,BorderThickness=new Thickness(0),Foreground=Ink,Margin=new Thickness(12,8,12,0),Visibility=Visibility.Collapsed,SelectionMode=SelectionMode.Extended};
   var wrap=new FrameworkElementFactory(typeof(WrapPanel));tiles.ItemsPanel=new ItemsPanelTemplate(wrap);tiles.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);tiles.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);
   ConfigureTiles();
   tiles.MouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e){DependencyObject t=e.OriginalSource as DependencyObject;if(!SuppressOpen()&&t!=null&&ItemsControl.ContainerFromElement(tiles,t) is ListBoxItem)OpenSelected();};tiles.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){OpenSelected();e.Handled=true;}};browserArea.Children.Add(tiles);
   marquee=new System.Windows.Shapes.Rectangle{Fill=B("#344A9FFF"),Stroke=B("#C56DB0FF"),StrokeThickness=1,Visibility=Visibility.Collapsed,IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top};browserArea.Children.Add(marquee);Panel.SetZIndex(marquee,100);rows.SelectionChanged+=SelectionUpdated;tiles.SelectionChanged+=SelectionUpdated;browserArea.PreviewMouseLeftButtonDown+=MarqueeDown;browserArea.PreviewMouseMove+=MarqueeMove;browserArea.PreviewMouseLeftButtonUp+=MarqueeUp;browserArea.LostMouseCapture+=delegate{if(marqueeActive)EndMarquee();};
   status=Label("Готово",12,Sub,new Thickness(16,6,12,5));Border foot=new Border{BorderBrush=B("#34343A"),BorderThickness=new Thickness(0,1,0,0),Background=B("#222632"),};DockPanel footer=new DockPanel();StackPanel paging=new StackPanel{Orientation=Orientation.Horizontal};previousPage=Tool("‹","Предыдущая страница",delegate{if(page>0){page--;ShowTiles();}});nextPage=Tool("›","Следующая страница",delegate{if((page+1)*PageSize<visibleRows.Count){page++;ShowTiles();}});previousPage.Width=25;previousPage.Height=26;nextPage.Width=25;nextPage.Height=26;gridCount=Label("",12,Sub,new Thickness(7,6,7,0));paging.Children.Add(previousPage);paging.Children.Add(gridCount);paging.Children.Add(nextPage);paging.Margin=new Thickness(0,2,12,0);paging.Visibility=Visibility.Collapsed;DockPanel.SetDock(paging,Dock.Right);footer.Children.Add(paging);footer.Children.Add(status);AddInspector(layout,footer);foot.Child=footer;Grid.SetRow(foot,3);layout.Children.Add(foot);
   Content=new Border{Child=shell,CornerRadius=new CornerRadius(20),BorderBrush=B("#39404C"),BorderThickness=new Thickness(1),Background=Paper};SourceInitialized+=delegate{var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);if(source!=null)source.AddHook(MenuHook);try{int corner=2;DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,33,ref corner,4);}catch{}};AllowDrop=true;PreviewDragOver+=FileDragOver;PreviewDrop+=FileDrop;PreviewDragLeave+=delegate{if(favoriteDropZone!=null)favoriteDropZone.Background=B("#2C3442");};rows.ContextMenu=TransferMenu();tiles.ContextMenu=TransferMenu();
   rows.PreviewMouseRightButtonDown+=TargetContextItem;
   tiles.PreviewMouseRightButtonDown+=TargetContextItem;
   PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
     if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.I){e.Handled=true;if(!e.IsRepeat)ToggleInspector();return;}
     if(BrowserShortcut(e)){e.Handled=true;return;}
     if(Keyboard.Modifiers==ModifierKeys.None&&e.Key==Key.Escape&&filterTag!=0&&!(Keyboard.FocusedElement is TextBoxBase)){
        SelectTag(0);e.Handled=true;return;
     }
     if(Keyboard.Modifiers==ModifierKeys.None&&e.Key==Key.Space&&!(Keyboard.FocusedElement is TextBoxBase)&&selection.Count>0){
        e.Handled=true;if(!e.IsRepeat)QuickLook();return;
     }
     if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){
        if(e.Key==Key.Left||e.Key==Key.Right||e.Key==Key.Up){
            if(Keyboard.FocusedElement is TextBoxBase)return;
            PlaceWindow(e.Key==Key.Left?12:e.Key==Key.Right?13:14);e.Handled=true;return;
        }
     }
     if(e.Key!=Key.Delete||Keyboard.Modifiers!=ModifierKeys.None||!ActiveSelector().IsKeyboardFocusWithin||
        Keyboard.FocusedElement is TextBoxBase||!CanRecycle())return;
     e.Handled=true;
     if(!e.IsRepeat)RecycleSelection();
   };
   watcherDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};watcherDelay.Tick+=delegate{watcherDelay.Stop();if(!marqueeActive&&!fileDragging&&!operationPending)Navigate(current,false);else watcherDelay.Start();};
   PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(Keyboard.Modifiers==ModifierKeys.Alt){if(e.SystemKey==Key.Left){GoHistory(-1);e.Handled=true;}else if(e.SystemKey==Key.Right){GoHistory(1);e.Handled=true;}else if(e.SystemKey==Key.Up){Up();e.Handled=true;}}
      if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.L){address.Visibility=Visibility.Visible;crumbs.Visibility=Visibility.Collapsed;address.Focus();address.SelectAll();e.Handled=true;} if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.D1){SetView(true);e.Handled=true;} if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.D2){SetView(false);e.Handled=true;} if(Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.F){search.Focus();e.Handled=true;} if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)&&e.Key==Key.C&&!(Keyboard.FocusedElement is TextBox)){CopyPathText();e.Handled=true;} if(Keyboard.Modifiers==ModifierKeys.Control && !(Keyboard.FocusedElement is TextBox)){if(e.Key==Key.A){SelectAllVisible();e.Handled=true;}else if(e.Key==Key.C){CopyToClipboard(false);e.Handled=true;}else if(e.Key==Key.X){CopyToClipboard(true);e.Handled=true;}else if(e.Key==Key.V){PasteFromClipboard();e.Handled=true;}} if(e.Key==Key.F5){Navigate(current,false);e.Handled=true;}};
   Activated+=delegate{ReloadFavoritesIfChanged();SyncTags(true);};Closed+=delegate{if(nav!=null)nav.Cancel();if(watcher!=null)watcher.Dispose();if(watcherDelay!=null)watcherDelay.Stop();filterDelay.Stop();ClosePreview();};
   Loaded+=delegate{bool test=Environment.GetCommandLineArgs().Any(x=>x=="--bench"||x.EndsWith("-test",StringComparison.Ordinal));SetView(!test);Navigate(first,true);};
  }
  static ControlTemplate DarkListRow(){var border=new FrameworkElementFactory(typeof(Border),"RowShade");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));border.SetValue(FrameworkElement.MarginProperty,new Thickness(1,1,1,1));border.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});var rp=new FrameworkElementFactory(typeof(GridViewRowPresenter));rp.SetBinding(GridViewRowPresenter.ContentProperty,new Binding("Content"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});rp.SetBinding(GridViewRowPresenter.ColumnsProperty,new Binding("View.Columns"){RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(ListView),1)});rp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(rp);var tpl=new ControlTemplate(typeof(ListViewItem)){VisualTree=border};var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,B("#303847"),"RowShade"));tpl.Triggers.Add(hover);var selected=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};selected.Setters.Add(new Setter(Border.BackgroundProperty,B("#32588C"),"RowShade"));tpl.Triggers.Add(selected);return tpl;}
  static ControlTemplate DarkHeader(){var grid=new FrameworkElementFactory(typeof(Grid));var border=new FrameworkElementFactory(typeof(Border),"HeaderShade");border.SetValue(Border.BackgroundProperty,B("#252A35"));border.SetValue(Border.BorderBrushProperty,B("#34343A"));border.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,1,1));var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(FrameworkElement.MarginProperty,new Thickness(7,6,6,6));cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Left);cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(cp);grid.AppendChild(border);var thumb=new FrameworkElementFactory(typeof(Thumb),"PART_HeaderGripper");thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Right);thumb.SetValue(FrameworkElement.WidthProperty,5.0);thumb.SetValue(Control.BackgroundProperty,Brushes.Transparent);thumb.SetValue(FrameworkElement.CursorProperty,Cursors.SizeWE);var tb=new FrameworkElementFactory(typeof(Border));tb.SetValue(Border.BackgroundProperty,Brushes.Transparent);thumb.SetValue(Control.TemplateProperty,new ControlTemplate(typeof(Thumb)){VisualTree=tb});grid.AppendChild(thumb);var template=new ControlTemplate(typeof(GridViewColumnHeader)){VisualTree=grid};var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,B("#2A3240"),"HeaderShade"));template.Triggers.Add(hover);return template;}
  Style QuietScroll(){var embedded=Resources[typeof(ScrollBar)] as Style;if(embedded!=null)return embedded;var style=new Style(typeof(ScrollBar));style.Setters.Add(new Setter(Control.WidthProperty,8.0));style.Setters.Add(new Setter(Control.OpacityProperty,0.42));return style;}
  static ControlTemplate RoundTemplate(Type t,double radius,bool select){
   var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));border.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetBinding(ContentPresenter.HorizontalAlignmentProperty,new Binding("HorizontalContentAlignment"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});presenter.SetBinding(ContentPresenter.VerticalAlignmentProperty,new Binding("VerticalContentAlignment"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});presenter.SetBinding(FrameworkElement.MarginProperty,new Binding("Padding"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});border.AppendChild(presenter);var template=new ControlTemplate(t){VisualTree=border};
   var hover=new MultiTrigger();hover.Conditions.Add(new Condition(UIElement.IsMouseOverProperty,true));hover.Conditions.Add(new Condition(UIElement.IsEnabledProperty,true));hover.Setters.Add(new Setter(Control.BackgroundProperty,B("#343D4B")));template.Triggers.Add(hover);var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.38));template.Triggers.Add(disabled);if(select){var trigger=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};trigger.Setters.Add(new Setter(Control.BackgroundProperty,B("#335B91")));template.Triggers.Add(trigger);}return template;
  }
  StackPanel CaptionedControl(string caption,FrameworkElement visual){var group=new StackPanel{Orientation=Orientation.Vertical,Margin=new Thickness(3,0,3,0),VerticalAlignment=VerticalAlignment.Center};visual.HorizontalAlignment=HorizontalAlignment.Center;group.Children.Add(visual);System.Windows.Automation.AutomationProperties.SetName(group,caption);WindowChrome.SetIsHitTestVisibleInChrome(group,true);return group;}
  StackPanel CaptionedPill(string caption,params Button[] buttons){var stack=new StackPanel{Orientation=Orientation.Horizontal};foreach(var b in buttons)stack.Children.Add(b);var pill=new Border{Child=stack,CornerRadius=new CornerRadius(18),BorderThickness=new Thickness(1),BorderBrush=B("#47474D"),Background=Liquid.Paint("#36363A","#2D2D32","#29292F"),Padding=new Thickness(2,0,2,0)};return CaptionedControl(caption,pill);}
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
  static readonly uint menuAction=RegisterWindowMessage("WinDis.Finder.View.v5");
  IntPtr MenuHook(IntPtr hwnd,int msg,IntPtr arg,IntPtr other,ref bool handled){
   if(menuAction!=0&&msg==menuAction){handled=true;int n=unchecked((int)arg.ToInt64());Dispatcher.BeginInvoke(new Action(()=>MenuCommand(n)));}
   return IntPtr.Zero;
  }
  internal void MenuCommand(int n){
   if(!IsVisible)return;
   switch(n){
    case 1:SetView(true);break;
    case 2:SetView(false);break;
    case 3:ShowAddress();break;
    case 4:search.Focus();search.SelectAll();break;
    case 5:SelectAllVisible();break;
    case 6:selection.Clear();ApplySelection(ActiveSelector());UpdateSelectionCount();break;
    case 7:if(!String.IsNullOrEmpty(current))Navigate(current,false);break;
    case 9:GoHistory(-1);break;
    case 10:GoHistory(1);break;
    case 11:QuickLook();break;
    case 12:case 13:case 14:PlaceWindow(n);break;
    case 15:NewTab(null);break;
    case 16:if(folderTabs.Count>1)CloseTab(activeTab);break;
    case 17:NameDialog(false);break;
    case 18:NameDialog(true);break;
    case 19:Appearance();break;
    case 20:SwitchRelative(1);break;
   }
  }
  void ShowAddress(){address.Visibility=Visibility.Visible;crumbs.Visibility=Visibility.Collapsed;address.Focus();address.SelectAll();}
  void ShowSortMenu(Button anchor){var menu=DarkMenu();string[] labels={"По имени","По дате изменения","По размеру","По типу"};string[] keys={"Name","Modified","Size","Kind"};for(int i=0;i<keys.Length;i++){string key=keys[i];var item=new MenuItem{Header=labels[i],IsCheckable=true,IsChecked=sort==key};item.Click+=delegate{sort=key;descending=false;page=0;Filter();};menu.Items.Add(item);}menu.Items.Add(DarkSeparator());var reverse=new MenuItem{Header="В обратном порядке",IsCheckable=true,IsChecked=descending};reverse.Click+=delegate{descending=reverse.IsChecked;page=0;Filter();};menu.Items.Add(reverse);menu.PlacementTarget=anchor;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;}
  void SidebarApp(Panel parent,string icon,string label,string directory,string executable){string target=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..",directory,executable));if(!File.Exists(target))return;StackPanel panel=new StackPanel{Orientation=Orientation.Horizontal};panel.Children.Add(new Image{Source=SidebarSymbol(icon),Width=19,Height=19,Margin=new Thickness(1,1,11,0)});panel.Children.Add(Label(label,12.5,Ink,new Thickness(0,3,0,0)));var b=new Button{Content=panel,Padding=new Thickness(10,2,7,2),Height=34,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Left,VerticalContentAlignment=VerticalAlignment.Center,Background=Brushes.Transparent,Template=RoundTemplate(typeof(Button),8,false)};b.Click+=delegate{try{Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}catch{transferMessage="Приложение WinDis недоступно";UpdateSelectionCount();}};parent.Children.Add(b);}
  int motionCount;
  static void CancelMotion(UIElement item){if(item==null)return;item.BeginAnimation(UIElement.OpacityProperty,null);item.Opacity=1;var tr=item.RenderTransform as TranslateTransform;if(tr!=null)tr.BeginAnimation(TranslateTransform.YProperty,null);item.RenderTransform=Transform.Identity;}
  void AnimateContent(){
    CancelMotion(rows);CancelMotion(tiles);if(!SystemParameters.ClientAreaAnimation||!IsLoaded)return;var item=ActiveSelector();if(item==null)return;motionCount++;
    var shift=new TranslateTransform(0,0);item.RenderTransform=shift;var duration=new Duration(TimeSpan.FromMilliseconds(165));var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
    var opacity=new DoubleAnimation(0.82,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop};var travel=new DoubleAnimation(4,0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
    item.BeginAnimation(UIElement.OpacityProperty,opacity,HandoffBehavior.SnapshotAndReplace);shift.BeginAnimation(TranslateTransform.YProperty,travel,HandoffBehavior.SnapshotAndReplace);
  }
  static FrameworkElement ToolVector(string glyph){string data;switch(glyph){
    case "‹":data="M14.4,6.6 L9,12 L14.4,17.4";break;
    case "›":data="M9.6,6.6 L15,12 L9.6,17.4";break;
    case "↑":data="M12,19 L12,5 M6.5,10.5 L12,5 17.5,10.5";break;
    case "→":data="M5,12 L19,12 M13.5,6.5 L19,12 13.5,17.5";break;
    case "≡":data="M6,6 L18,6 M6,11 L15,11 M6,16 L12,16 M18,12 L18,20 M15.5,17.5 L18,20 20.5,17.5";break;case "…":data="M5,12 L5.3,12 M12,12 L12.3,12 M19,12 L19.3,12";break;case "☰":data="M5,7 L19,7 M5,12 L19,12 M5,17 L19,17";break;
    case "▦":data="M5,5 L10,5 10,10 5,10 Z M14,5 L19,5 19,10 14,10 Z M5,14 L10,14 10,19 5,19 Z M14,14 L19,14 19,19 14,19 Z";break;
    default:return new TextBlock{Text=glyph,FontSize=17,Foreground=Sub,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};}
    // Fixed artboard: equal visual size, center independent of font baseline or glyph side bearings.
    var canvas=new Canvas{Width=24,Height=24,IsHitTestVisible=false};var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Stroke=Sub,StrokeThickness=1.65,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,IsHitTestVisible=false};canvas.Children.Add(path);
    return new Viewbox{Width=23,Height=23,Child=canvas,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
  }
  void SetView(bool icons){bool changed=iconView!=icons;iconView=icons;rows.Visibility=icons?Visibility.Collapsed:Visibility.Visible;tiles.Visibility=icons?Visibility.Visible:Visibility.Collapsed;listMode.Background=icons?Brushes.Transparent:B("#3A4352");gridMode.Background=icons?B("#3A4352"):Brushes.Transparent;((StackPanel)gridCount.Parent).Visibility=icons?Visibility.Visible:Visibility.Collapsed;if(icons)ShowTiles();else{ApplySelection(rows);QueueIcons();}UpdateSelectionCount();if(changed)AnimateContent();}
  void ShowTiles(){int pages=Math.Max(1,(visibleRows.Count+PageSize-1)/PageSize);page=Math.Max(0,Math.Min(page,pages-1));syncingSelection=true;tiles.ItemsSource=visibleRows.Skip(page*PageSize).Take(PageSize).ToList();syncingSelection=false;ApplySelection(tiles);gridCount.Text=(page+1)+" / "+pages;previousPage.IsEnabled=page>0;nextPage.IsEnabled=page+1<pages;QueueIcons();}
  void Breadcrumb(string path){crumbs.Children.Clear();var homeButton=new Button{Content="Мой компьютер",Foreground=Ink,Background=Brushes.Transparent,FontSize=13,Padding=new Thickness(6,4,6,4),BorderThickness=new Thickness(0),Template=RoundTemplate(typeof(Button),6,false)};homeButton.Click+=delegate{Navigate(Files.Computer,true);};crumbs.Children.Add(homeButton);if(path==Files.Computer)return;var list=new List<DirectoryInfo>();try{for(var x=new DirectoryInfo(path);x!=null;x=x.Parent)list.Add(x);}catch{return;}list.Reverse();if(list.Count>4)list=new List<DirectoryInfo>{list[0],null,list[list.Count-2],list[list.Count-1]};foreach(var item in list){if(crumbs.Children.Count>0)crumbs.Children.Add(Label("›",16,Sub,new Thickness(5,2,5,0)));if(item==null){crumbs.Children.Add(Label("…",13,Sub,new Thickness(3,3,3,0)));continue;}string fullpath=item.FullName;string title=item.Parent==null?item.Root.Name.TrimEnd('\\'):item.Name;var b=new Button{Content=new TextBlock{Text=title,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Ink},Foreground=Ink,Background=Brushes.Transparent,FontSize=13,MaxWidth=item==list.Last()?264:134,ToolTip=fullpath,Tag=fullpath,Padding=new Thickness(6,4,6,4),BorderThickness=new Thickness(0),Template=RoundTemplate(typeof(Button),6,false)};b.Click+=delegate{Navigate(fullpath,true);};crumbs.Children.Add(b);}}
  void HighlightFavorites(){foreach(var f in favorites)f.Value.Background=String.Equals(f.Key.TrimEnd('\\'),current.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)?B(tint==0?"#364E6B":"#52"+FolderColors[tint].Substring(1)):Brushes.Transparent;}
  TextBlock Label(string s,double font,Brush color,Thickness m){return new TextBlock{Text=s,FontSize=font,Foreground=color,Margin=m,TextTrimming=TextTrimming.CharacterEllipsis};}
  Button Traffic(string color,string tip,Action action){Button b=new Button{Width=22,Height=28,Margin=new Thickness(0,0,0,0),VerticalAlignment=VerticalAlignment.Center,ToolTip=tip,Background=B(color),BorderThickness=new Thickness(0)};var hit=new FrameworkElementFactory(typeof(Border));hit.SetValue(Border.BackgroundProperty,Brushes.Transparent);var factory=new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse));factory.SetValue(FrameworkElement.WidthProperty,12.0);factory.SetValue(FrameworkElement.HeightProperty,12.0);factory.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);factory.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);factory.SetBinding(System.Windows.Shapes.Shape.FillProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});var layers=new FrameworkElementFactory(typeof(Grid));layers.AppendChild(factory);
   var symbol=new FrameworkElementFactory(typeof(TextBlock),"symbol");
   symbol.SetValue(TextBlock.TextProperty,color=="#FF6058"?"×":color=="#F7BE3C"?"−":"+");
   symbol.SetValue(TextBlock.ForegroundProperty,B("#A0181415"));symbol.SetValue(TextBlock.FontWeightProperty,FontWeights.Bold);
   symbol.SetValue(TextBlock.FontSizeProperty,11.0);symbol.SetValue(UIElement.OpacityProperty,0.0);
   symbol.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);symbol.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
   layers.AppendChild(symbol);hit.AppendChild(layers);
   var template=new ControlTemplate(typeof(Button)){VisualTree=hit};
   var over=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};over.Setters.Add(new Setter(UIElement.OpacityProperty,1.0,"symbol"));template.Triggers.Add(over);
   b.Template=template;b.Click+=delegate{action();};WindowChrome.SetIsHitTestVisibleInChrome(b,true);return b;}
  Button Tool(string glyph,string tip,Action a){var b=new Button{Content=ToolVector(glyph),ToolTip=tip,FontSize=24,Width=36,Height=37,Padding=new Thickness(0),Margin=new Thickness(1,0,1,0),Foreground=Sub,Background=Brushes.Transparent,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Template=RoundTemplate(typeof(Button),8,false)};b.Click+=delegate{a();};WindowChrome.SetIsHitTestVisibleInChrome(b,true);return b;}
  void Favorite(Panel p,string glyph,string label,string dest){if(string.IsNullOrEmpty(dest))return;StackPanel panel=new StackPanel{Orientation=Orientation.Horizontal};string iconName=customPaths.Contains(dest,StringComparer.OrdinalIgnoreCase)?"folder":dest==Files.Computer?"computer":label=="Недавние"?"recent":label=="Видео"?"videos":glyph=="⌂"?"home":glyph=="▣"?"desktop":glyph=="↧"?"downloads":glyph=="▤"?"documents":glyph=="▧"?"pictures":glyph=="♪"?"music":"drive"; ImageSource asset=SidebarSymbol(iconName);if(asset!=null){panel.Children.Add(new Image{Source=asset,Width=19,Height=19,Margin=new Thickness(1,1,11,0)});}else panel.Children.Add(Label(glyph,19,Accent,new Thickness(1,0,12,0)));panel.Children.Add(Label(label,12.5,Ink,new Thickness(0,3,0,0)));Button b=new Button{Content=panel,Tag=dest,Padding=new Thickness(10,2,7,2),Height=34,BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Left,Background=Brushes.Transparent,VerticalContentAlignment=VerticalAlignment.Center,Template=RoundTemplate(typeof(Button),9,false)};b.Click+=delegate{Navigate(dest,true);};p.Children.Add(b);favorites[dest]=b;}
  void AddColumn(string label,string name,double w){var h=new GridViewColumnHeader{Content=label,Tag=name};h.Click+=SortClick;columns.Columns.Add(new GridViewColumn{Header=h,Width=w,DisplayMemberBinding=new Binding(name)});}
  void SortClick(object s,RoutedEventArgs e){string x=(string)((GridViewColumnHeader)s).Tag;if(sort==x)descending=!descending;else{sort=x;descending=false;}Filter();}
  readonly DispatcherTimer filterDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(105)};
  bool loadingSearch;
  void Filter(){filterDelay.Stop();if(rows==null||search==null||status==null)return;IEnumerable<FileRow> list=full;string t=search.Text.Trim();
   if(filterTag!=0)list=list.Where(i=>(i.TagMask&filterTag)!=0);
   if(t.StartsWith("#")&&t.Length>1){
      string tag=t.Substring(1);
      list=list.Where(i=>i.TagMask!=0&&i.TagCaption.IndexOf(tag,StringComparison.CurrentCultureIgnoreCase)>=0||i.Name.IndexOf(t,StringComparison.CurrentCultureIgnoreCase)>=0);
   }else if(t.Length>0)list=list.Where(i=>i.Name.IndexOf(t,StringComparison.CurrentCultureIgnoreCase)>=0);
   Func<FileRow,object> key; if(sort=="Modified")key=r=>r.ModifiedTime;else if(sort=="Size")key=r=>r.Bytes;else if(sort=="Kind")key=r=>r.Kind;else key=r=>r.Name;
   var a=list.OrderBy(r=>!r.IsFolder);visibleRows=(descending?a.ThenByDescending(key):a.ThenBy(key)).ThenBy(r=>r.Name).ToList();selection.IntersectWith(visibleRows);syncingSelection=true;rows.ItemsSource=visibleRows;syncingSelection=false;if(iconView)ShowTiles();else ApplySelection(rows);status.Text=visibleRows.Count+" объектов"+(full.Count>=Files.Limit?" • первые 20 000":"")+" • "+current;UpdateSelectionCount();QueueIcons();
  }
  ListBox ActiveSelector(){return iconView?tiles:rows;}
  void UpdateSelectionCount(){if(status==null)return;QueueInspector();status.ToolTip=current==Files.Computer?"Мой компьютер":current;status.Text=(filterTag==0?"":DescribeTags(filterTag)+"  •  ")+visibleRows.Count+" объектов"+(selection.Count>0?"  •  Выбрано: "+selection.Count:"")+(full.Count>=Files.Limit?" • первые 20 000":"")+" • "+(current==Files.Computer?"Мой компьютер":pathTitle.Text)+(String.IsNullOrEmpty(transferMessage)?"":" • "+transferMessage);}
  void SelectionUpdated(object sender,SelectionChangedEventArgs e){
    if(syncingSelection||!Object.ReferenceEquals(sender,ActiveSelector()))return;
    foreach(object item in e.RemovedItems){var r=item as FileRow;if(r!=null)selection.Remove(r);}
    foreach(object item in e.AddedItems){var r=item as FileRow;if(r!=null)selection.Add(r);}
    UpdateSelectionCount();
  }
  void ApplySelection(ListBox box){
    if(box==null)return;syncingSelection=true;try{
      var want=box.Items.Cast<FileRow>().Where(selection.Contains).ToList();
      if(want.Count==box.Items.Count&&want.Count>0){box.SelectAll();}
      else{
       var wanted=new HashSet<FileRow>(want);
       foreach(var old in box.SelectedItems.Cast<FileRow>().ToArray())if(!wanted.Contains(old))box.SelectedItems.Remove(old);
       var have=new HashSet<FileRow>(box.SelectedItems.Cast<FileRow>());foreach(var item in want)if(!have.Contains(item))box.SelectedItems.Add(item);
      }
    }finally{syncingSelection=false;}UpdateSelectionCount();
  }
  void SelectAllVisible(){selection.Clear();selection.UnionWith(visibleRows);ApplySelection(ActiveSelector());}
  static bool IsNonItemTarget(DependencyObject target,DependencyObject root){for(var x=target;x!=null&&x!=root;){if(x is ScrollBar||x is GridViewColumnHeader)return true;try{x=VisualTreeHelper.GetParent(x);}catch{return false;}}return false;}
  void MarqueeDown(object sender,MouseButtonEventArgs e){CancelMotion(rows);CancelMotion(tiles);
    var box=ActiveSelector();var t=e.OriginalSource as DependencyObject;if(t==null||box==null||IsNonItemTarget(t,browserArea)||e.ClickCount>1)return;
    if(!box.IsMouseOver)return;
    mousePressed=true;marqueeActive=false;marqueeStart=e.GetPosition(browserArea);marqueeModifiers=Keyboard.Modifiers;marqueeBase=new HashSet<FileRow>(selection);dragOrigin=null;var container=ItemsControl.ContainerFromElement(box,t) as ListBoxItem;var row=container==null?null:container.DataContext as FileRow;if(row!=null&&!row.IsDrive&&marqueeModifiers==ModifierKeys.None){var at=e.GetPosition(container);if(iconView||at.X<Math.Min(360,columns.Columns[0].Width))dragOrigin=row;}
    // Native WPF Extended selection owns ordinary click, Ctrl toggle and Shift range.
    // A plain click on any page discards selection outside the page, while Ctrl keeps it.
    if((marqueeModifiers&(ModifierKeys.Control|ModifierKeys.Shift))==0){var onPage=new HashSet<FileRow>(box.Items.Cast<FileRow>());selection.IntersectWith(onPage);if(container==null){selection.Clear();ApplySelection(box);}UpdateSelectionCount();}
  }
  static Rect MarqueeRect(Point a,Point b){return new Rect(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(1,Math.Abs(a.X-b.X)),Math.Max(1,Math.Abs(a.Y-b.Y)));}
  static void FindContainers(DependencyObject root,List<ListBoxItem> result){if(root==null)return;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var x=VisualTreeHelper.GetChild(root,i);var item=x as ListBoxItem;if(item!=null){if(item.IsVisible&&item.ActualHeight>0)result.Add(item);}else FindContainers(x,result);}}
  List<FileRow> HitItems(Rect rect){
    var box=ActiveSelector();var containers=new List<ListBoxItem>();FindContainers(box,containers);var result=new List<FileRow>();var scroll=FindScroll(box);
    Rect viewport=new Rect(0,0,browserArea.ActualWidth,browserArea.ActualHeight);if(scroll!=null){try{var p=scroll.TranslatePoint(new Point(0,0),browserArea);viewport.Intersect(new Rect(p,new Size(scroll.ActualWidth,scroll.ActualHeight)));}catch{}}
    foreach(var item in containers){try{var p=item.TranslatePoint(new Point(0,0),browserArea);var bounds=new Rect(p,new Size(item.ActualWidth,item.ActualHeight));bounds.Intersect(viewport);if(!bounds.IsEmpty&&rect.IntersectsWith(bounds)){var r=item.DataContext as FileRow;if(r!=null)result.Add(r);}}catch{}}
    return result;
  }
  void ApplyMarquee(Point start,Point end,ModifierKeys mods,HashSet<FileRow> baseline){
    var r=MarqueeRect(start,end);var hit=HitItems(r);selection.Clear();if((mods&(ModifierKeys.Control|ModifierKeys.Shift))!=0)selection.UnionWith(baseline);
    if((mods&ModifierKeys.Control)!=0){foreach(var item in hit){if(!selection.Add(item))selection.Remove(item);}}else selection.UnionWith(hit);
    ApplySelection(ActiveSelector());marquee.Width=r.Width;marquee.Height=r.Height;marquee.Margin=new Thickness(r.X,r.Y,0,0);
  }
  void MarqueeMove(object sender,MouseEventArgs e){
    if(!mousePressed)return;if(e.LeftButton!=MouseButtonState.Pressed){EndMarquee();return;}Point p=e.GetPosition(browserArea);
    if(!marqueeActive){if(Math.Abs(p.X-marqueeStart.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(p.Y-marqueeStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;if(dragOrigin!=null){selection.Clear();if(marqueeBase.Contains(dragOrigin))selection.UnionWith(marqueeBase);else selection.Add(dragOrigin);ApplySelection(ActiveSelector());mousePressed=false;StartFileDrag();e.Handled=true;return;}marqueeActive=true;marquee.Visibility=Visibility.Visible;Mouse.Capture(browserArea,CaptureMode.SubTree);}
    p.X=Math.Max(0,Math.Min(browserArea.ActualWidth,p.X));p.Y=Math.Max(0,Math.Min(browserArea.ActualHeight,p.Y));ApplyMarquee(marqueeStart,p,marqueeModifiers,marqueeBase);e.Handled=true;
  }
  void MarqueeUp(object sender,MouseButtonEventArgs e){if(marqueeActive){Point p=e.GetPosition(browserArea);p.X=Math.Max(0,Math.Min(browserArea.ActualWidth,p.X));p.Y=Math.Max(0,Math.Min(browserArea.ActualHeight,p.Y));ApplyMarquee(marqueeStart,p,marqueeModifiers,marqueeBase);e.Handled=true;}EndMarquee();}
  void EndMarquee(){bool drag=marqueeActive;mousePressed=false;marqueeActive=false;dragOrigin=null;if(marquee!=null)marquee.Visibility=Visibility.Collapsed;if(drag){lastMarqueeTick=Stopwatch.GetTimestamp();if(Mouse.Captured==browserArea)Mouse.Capture(null);}}
  bool SuppressOpen(){return marqueeActive||(lastMarqueeTick!=0&&(Stopwatch.GetTimestamp()-lastMarqueeTick)*1000.0/Stopwatch.Frequency<350);}
  static Separator DarkSeparator(){var b=new FrameworkElementFactory(typeof(Border));b.SetValue(Border.BackgroundProperty,B("#484B54"));b.SetValue(FrameworkElement.HeightProperty,1.0);b.SetValue(FrameworkElement.MarginProperty,new Thickness(8,4,8,4));var sep=new Separator{Template=new ControlTemplate(typeof(Separator)){VisualTree=b}};return sep;}
  static ContextMenu DarkMenu(){
    var menu=new ContextMenu{Foreground=B("#F0F1F4"),Background=Brushes.Transparent,MinWidth=194,Padding=new Thickness(0)};
    var frame=new FrameworkElementFactory(typeof(Border));frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));frame.SetValue(Border.BackgroundProperty,B("#292B31"));frame.SetValue(Border.BorderBrushProperty,B("#484B54"));frame.SetValue(Border.BorderThicknessProperty,new Thickness(1));frame.SetValue(Border.PaddingProperty,new Thickness(5));var presenter=new FrameworkElementFactory(typeof(ItemsPresenter));frame.AppendChild(presenter);menu.Template=new ControlTemplate(typeof(ContextMenu)){VisualTree=frame};
    var style=new Style(typeof(MenuItem));style.Setters.Add(new Setter(Control.ForegroundProperty,B("#F0F1F4")));style.Setters.Add(new Setter(Control.FontSizeProperty,12.5));style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty,29.0));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,5,8,5)));
    var row=new FrameworkElementFactory(typeof(Border),"MenuShade");row.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));row.SetValue(Border.BackgroundProperty,Brushes.Transparent);
    var line=new FrameworkElementFactory(typeof(DockPanel));line.SetValue(FrameworkElement.MarginProperty,new Thickness(8,3,8,3));line.SetValue(DockPanel.LastChildFillProperty,true);
    var check=new FrameworkElementFactory(typeof(TextBlock),"Tick");check.SetValue(TextBlock.TextProperty,"✓");check.SetValue(TextBlock.ForegroundProperty,Accent);check.SetValue(FrameworkElement.WidthProperty,18.0);check.SetValue(UIElement.VisibilityProperty,Visibility.Hidden);check.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);check.SetValue(DockPanel.DockProperty,Dock.Left);line.AppendChild(check);
    var gesture=new FrameworkElementFactory(typeof(TextBlock));gesture.SetBinding(TextBlock.TextProperty,new Binding("InputGestureText"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});gesture.SetValue(TextBlock.ForegroundProperty,Sub);gesture.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);gesture.SetValue(FrameworkElement.MarginProperty,new Thickness(14,0,0,0));gesture.SetValue(DockPanel.DockProperty,Dock.Right);line.AppendChild(gesture);
    var content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(ContentPresenter.ContentSourceProperty,"Header");content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);line.AppendChild(content);row.AppendChild(line);
    var tpl=new ControlTemplate(typeof(MenuItem)){VisualTree=row};var hilite=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};hilite.Setters.Add(new Setter(Border.BackgroundProperty,B("#3D4B65"),"MenuShade"));tpl.Triggers.Add(hilite);var checkedState=new Trigger{Property=MenuItem.IsCheckedProperty,Value=true};checkedState.Setters.Add(new Setter(UIElement.VisibilityProperty,Visibility.Visible,"Tick"));tpl.Triggers.Add(checkedState);var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.42));tpl.Triggers.Add(disabled);style.Setters.Add(new Setter(Control.TemplateProperty,tpl));menu.Resources.Add(typeof(MenuItem),style);
    var sepStyle=new Style(typeof(Separator));var divider=new FrameworkElementFactory(typeof(Border));divider.SetValue(Border.BackgroundProperty,B("#454951"));divider.SetValue(FrameworkElement.HeightProperty,1.0);divider.SetValue(FrameworkElement.MarginProperty,new Thickness(8,4,8,4));sepStyle.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(Separator)){VisualTree=divider}));menu.Resources.Add(typeof(Separator),sepStyle);
    return menu;
  }
  void ReloadFavoritesIfChanged(){try{if(File.GetLastWriteTimeUtc(favoriteStore.PathName)!=favoritesLoaded)RefreshFavorites();}catch{}}
  void RefreshFavorites(){if(customFavorites==null)return;foreach(var old in customPaths)favorites.Remove(old);customFavorites.Children.Clear();customPaths=favoriteStore.Load().Where(p=>!defaultFavoritePaths.Contains(p)).ToList();favoritesLoaded=File.GetLastWriteTimeUtc(favoriteStore.PathName);
    foreach(var path in customPaths){string label=Path.GetFileName(path.TrimEnd('\\'));if(String.IsNullOrEmpty(label))label=path;Favorite(customFavorites,"◉",label,path);var button=favorites[path];button.ToolTip=path;var menu=DarkMenu();var remove=new MenuItem{Header="Убрать из избранного"};remove.Click+=delegate{try{favoriteStore.Remove(path);RefreshFavorites();}catch(Exception ex){transferMessage=ex.Message;UpdateSelectionCount();}};menu.Items.Add(remove);menu.Items.Add(DarkSeparator());var up=new MenuItem{Header="Выше"};up.Click+=delegate{try{favoriteStore.Move(path,-1);RefreshFavorites();}catch{}};var down=new MenuItem{Header="Ниже"};down.Click+=delegate{try{favoriteStore.Move(path,1);RefreshFavorites();}catch{}};menu.Items.Add(up);menu.Items.Add(down);menu.Opened+=delegate{int i=customPaths.IndexOf(path);up.IsEnabled=i>0;down.IsEnabled=i>=0&&i<customPaths.Count-1;};button.ContextMenu=menu;}
    HighlightFavorites();
  }
  bool IsFavoriteDrop(DependencyObject target){for(var x=target;x!=null&&x!=this;){if(x==favoriteDropZone||x==favoritesHeader)return true;if(x==customFavorites&&!(target is Button))return true;if(x is Button)return false;try{x=VisualTreeHelper.GetParent(x);}catch{return false;}}return false;}
  void AddFavoritePaths(string[] paths){try{int before=customPaths.Count;favoriteStore.Add(paths,defaultFavoritePaths);RefreshFavorites();int added=customPaths.Count-before;transferMessage=added>0?"В избранное добавлено: "+added+" (папки не перемещены)":"Нет новых доступных локальных папок";UpdateSelectionCount();}catch(Exception ex){transferMessage="Не удалось сохранить избранное: "+ex.Message;UpdateSelectionCount();}}
  void TargetContextItem(object sender,MouseButtonEventArgs e){
    var box=sender as ListBox;
    var target=e.OriginalSource as DependencyObject;
    if(box==null||target==null||IsNonItemTarget(target,box))return;
    var container=ItemsControl.ContainerFromElement(box,target) as ListBoxItem;
    var row=container==null?null:container.Content as FileRow;
    if(row!=null&&selection.Contains(row))return; // Preserve a multi-selection.
    selection.Clear();
    if(row!=null)selection.Add(row);
    ApplySelection(box);
  }
  bool CanRecycle(){
    return !operationPending&&!fileDragging&&!marqueeActive&&current!=Files.Computer&&
           selection.Count>0&&selection.All(item=>!item.IsDrive);
  }
  ContextMenu TransferMenu(){
    var menu=DarkMenu();
    var look=new MenuItem{Header="Быстрый просмотр",InputGestureText="Пробел"};
    look.Click+=delegate{QuickLook();};
    var tagItem=new MenuItem{Header="Теги…"};
    tagItem.Click+=delegate{Dispatcher.BeginInvoke(new Action(ChooseTags));};
    var newFolder=new MenuItem{Header="Новая папка…",InputGestureText="Ctrl+Shift+N"};
    var rename=new MenuItem{Header="Переименовать…",InputGestureText="F2"};
    var openTab=new MenuItem{Header="Открыть в новой вкладке",InputGestureText="Ctrl+Enter"};
    var tune=new MenuItem{Header="Настроить вид…",InputGestureText="Ctrl+J"};
    newFolder.Click+=delegate{Dispatcher.BeginInvoke(new Action(()=>NameDialog(false)));};
    rename.Click+=delegate{Dispatcher.BeginInvoke(new Action(()=>NameDialog(true)));};
    openTab.Click+=delegate{if(selection.Count==1)NewTab(selection.First().Path);};
    tune.Click+=delegate{Dispatcher.BeginInvoke(new Action(Appearance));};
    menu.Items.Add(openTab);menu.Items.Add(newFolder);menu.Items.Add(rename);
    var info=new MenuItem{Header=ShowingDetails?"Скрыть сведения":"Показать сведения",InputGestureText="Ctrl+I"};
    info.Click+=delegate{ToggleInspector();};
    menu.Items.Add(look);menu.Items.Add(info);menu.Items.Add(tagItem);menu.Items.Add(tune);menu.Items.Add(DarkSeparator());
    var cut=new MenuItem{Header="Вырезать",InputGestureText="Ctrl+X"};
    var copy=new MenuItem{Header="Копировать",InputGestureText="Ctrl+C"};
    var paste=new MenuItem{Header="Вставить",InputGestureText="Ctrl+V"};
    var pathItem=new MenuItem{Header="Копировать путь",InputGestureText="Ctrl+Shift+C"};
    var recycle=new MenuItem{Header="Удалить в корзину",InputGestureText="Del",Foreground=B("#FFFF827C")};
    var complete=new MenuItem{Header=RemovalMenu.Full,Foreground=B("#FFFF827C"),Visibility=Visibility.Collapsed};
    complete.Click+=delegate{
      var paths=SelectedPaths();
      if(!CanRecycle()||paths.Length!=1||!File.Exists(paths[0])||!RemovalMenu.Candidate(paths[0]))return;
      string dir=current;
      RemovalMenu.Open(paths[0],true,()=>{if(IsLoaded&&current==dir&&!operationPending)Navigate(dir,false);});
    };
    pathItem.Click+=delegate{CopyPathText();};
    cut.Click+=delegate{CopyToClipboard(true);};
    copy.Click+=delegate{CopyToClipboard(false);};
    paste.Click+=delegate{PasteFromClipboard();};
    recycle.Click+=delegate{RecycleSelection();};
    menu.Items.Add(cut);menu.Items.Add(copy);menu.Items.Add(DarkSeparator());
    menu.Items.Add(paste);menu.Items.Add(DarkSeparator());menu.Items.Add(pathItem);
    menu.Items.Add(DarkSeparator());menu.Items.Add(recycle);menu.Items.Add(complete);
    menu.Opened+=delegate{
      openTab.Visibility=selection.Count==1&&selection.First().IsFolder?Visibility.Visible:Visibility.Collapsed;
      newFolder.IsEnabled=!operationPending&&current!=Files.Computer&&!String.IsNullOrEmpty(current);
      rename.IsEnabled=newFolder.IsEnabled&&selection.Count==1&&!selection.First().IsDrive;
      cut.IsEnabled=copy.IsEnabled=SelectedPaths().Length>0&&!operationPending;
      paste.IsEnabled=current!=Files.Computer&&!operationPending;
      tagItem.IsEnabled=selection.Any(r=>!r.IsDrive);look.IsEnabled=pathItem.IsEnabled=selection.Count>0;
      recycle.IsEnabled=CanRecycle();
      var paths=SelectedPaths();
      bool one=paths.Length==1&&File.Exists(paths[0]);
      recycle.Header=one&&RemovalMenu.IsLink(paths[0])?RemovalMenu.Only:"Удалить в корзину";
      complete.Visibility=one&&RemovalMenu.Candidate(paths[0])?Visibility.Visible:Visibility.Collapsed;
      complete.IsEnabled=recycle.IsEnabled;
    };
    return menu;
  }
  void RecycleSelection(){
    if(!CanRecycle())return;
    string folder=current;
    string[] paths=SelectedPaths();
    if(paths.Length==0)return;
    string prompt=paths.Length==1?"Переместить «"+Path.GetFileName(paths[0])+"» в корзину?":
      "Переместить в корзину выбранные объекты ("+paths.Length+")?\n\n"+
      String.Join("\n",paths.Take(5).Select(p=>"• "+Path.GetFileName(p)))+
      (paths.Length>5?"\n… и ещё "+(paths.Length-5):"");
    operationPending=true;
    bool accepted=false;
    try{
      accepted=MessageBox.Show(this,prompt,"WinDis Finder",MessageBoxButton.YesNo,
          MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }finally{
      if(!accepted){operationPending=false;if(folder==current)Navigate(current,false);}
    }
    if(!accepted)return;
    var hwnd=new WindowInteropHelper(this).Handle;
    transferMessage="Перемещение в корзину…";UpdateSelectionCount();
    var worker=new Thread(delegate(){
      FileOps.Result result=FileOps.Recycle(folder,paths,hwnd);
      Dispatcher.BeginInvoke(new Action(delegate{
        operationPending=false;
        if(!IsVisible)return;
        transferMessage=result.Message;
        Navigate(current,false);
        if(!result.Succeeded&&!result.Cancelled)
          MessageBox.Show(this,result.Message,"WinDis Finder",MessageBoxButton.OK,MessageBoxImage.Warning);
      }));
    });
    worker.SetApartmentState(ApartmentState.STA);
    worker.IsBackground=false;
    worker.Start();
  }
  string[] SelectedPaths(){return selection.Where(r=>!r.IsDrive).Select(r=>r.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();}
  static DataObject FileData(string[] paths,bool move){var data=new DataObject();data.SetData(DataFormats.FileDrop,paths);data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes(move?2:1)));return data;}
  static bool DecodeData(IDataObject data,out string[] paths,out bool move){
    paths=null;move=false;if(data==null)return false;try{
      paths=data.GetData(DataFormats.FileDrop) as string[];if(paths==null||paths.Length==0||paths.Length>20000||paths.Any(p=>String.IsNullOrWhiteSpace(p)||!Path.IsPathRooted(p))){paths=null;return false;}
      var drop=data.GetData("Preferred DropEffect");var stream=drop as MemoryStream;byte[] bytes=stream==null?drop as byte[]:stream.ToArray();if(bytes!=null&&bytes.Length>=4)move=(BitConverter.ToInt32(bytes,0)&2)!=0;return true;
    }catch{paths=null;return false;}
  }
  string SelectionPathText(){var p=selection.Select(r=>r.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();return p.Length==1?p[0]:String.Join(" ",p.Select(x=>"\""+x+"\""));}
  void CopyPathText(){if(selection.Count==0)return;try{Clipboard.SetText(SelectionPathText());transferMessage=selection.Count==1?"Путь скопирован":"Пути скопированы в кавычках";UpdateSelectionCount();}catch{transferMessage="Буфер обмена недоступен";UpdateSelectionCount();}}
  void CopyToClipboard(bool move){string[] paths=SelectedPaths();if(paths.Length==0)return;try{Clipboard.SetDataObject(FileData(paths,move),true);transferMessage=(move?"Вырезано: ":"Скопировано: ")+paths.Length;UpdateSelectionCount();}catch(Exception){transferMessage="Буфер обмена недоступен";UpdateSelectionCount();}}
  void PasteFromClipboard(){if(current==Files.Computer||operationPending)return;try{var data=Clipboard.GetDataObject();string[] paths;bool move;if(!DecodeData(data,out paths,out move)){transferMessage="В буфере обмена нет файлов";UpdateSelectionCount();return;}RunTransfer(paths,current,move,true);}catch{transferMessage="Не удалось прочитать буфер обмена";UpdateSelectionCount();}}
  void StartFileDrag(){if(fileDragging||operationPending)return;var paths=SelectedPaths();if(paths.Length==0)return;fileDragging=true;lastMarqueeTick=Stopwatch.GetTimestamp();try{var effect=DragDrop.DoDragDrop(ActiveSelector(),FileData(paths,false),DragDropEffects.Copy|DragDropEffects.Move|DragDropEffects.Link);if(effect==DragDropEffects.Move||effect==DragDropEffects.Copy)Navigate(current,false);}catch{}finally{fileDragging=false;lastMarqueeTick=Stopwatch.GetTimestamp();EndMarquee();}}
  string TargetFolder(DependencyObject target){
    for(var x=target;x!=null&&x!=this;){var item=x as ListBoxItem;if(item!=null){var row=item.DataContext as FileRow;return row!=null&&row.IsFolder?row.Path:null;}var btn=x as Button;if(btn!=null&&btn.Tag is string){string targetPath=(string)btn.Tag;return targetPath==Files.Computer?null:targetPath;}if(x is ScrollBar||x is GridViewColumnHeader)return null;if(x==browserArea)return current==Files.Computer?null:current;try{x=VisualTreeHelper.GetParent(x);}catch{return null;}}
    return null;
  }
  static bool ShouldMove(string[] paths,string dest,DragDropKeyStates keys){if((keys&DragDropKeyStates.ControlKey)!=0)return false;if((keys&DragDropKeyStates.ShiftKey)!=0)return true;try{return paths.All(p=>String.Equals(Path.GetPathRoot(p),Path.GetPathRoot(dest),StringComparison.OrdinalIgnoreCase));}catch{return false;}}
  void FileDragOver(object sender,DragEventArgs e){string[] paths;bool ignored;if(IsFavoriteDrop(e.OriginalSource as DependencyObject)){if(DecodeData(e.Data,out paths,out ignored)){e.Effects=(e.AllowedEffects&DragDropEffects.Link)!=0?DragDropEffects.Link:(e.AllowedEffects&DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;if(favoriteDropZone!=null)favoriteDropZone.Background=B("#36598B");}else e.Effects=DragDropEffects.None;e.Handled=true;return;}if(favoriteDropZone!=null)favoriteDropZone.Background=B("#2C3442");var dest=TargetFolder(e.OriginalSource as DependencyObject);if(operationPending||String.IsNullOrWhiteSpace(dest)||!DecodeData(e.Data,out paths,out ignored)){e.Effects=DragDropEffects.None;e.Handled=true;return;}
    bool move=ShouldMove(paths,dest,e.KeyStates);var chosen=move?DragDropEffects.Move:DragDropEffects.Copy;if((e.AllowedEffects&chosen)==0)chosen=(e.AllowedEffects&DragDropEffects.Copy)!=0?DragDropEffects.Copy:(e.AllowedEffects&DragDropEffects.Move)!=0?DragDropEffects.Move:DragDropEffects.None;
    e.Effects=chosen;e.Handled=true;
  }
  void FileDrop(object sender,DragEventArgs e){string[] paths;bool ignored;if(favoriteDropZone!=null)favoriteDropZone.Background=B("#2C3442");if(IsFavoriteDrop(e.OriginalSource as DependencyObject)){if(DecodeData(e.Data,out paths,out ignored))AddFavoritePaths(paths);e.Effects=DragDropEffects.None;e.Handled=true;return;}string dest=TargetFolder(e.OriginalSource as DependencyObject);if(operationPending||String.IsNullOrWhiteSpace(dest)||!DecodeData(e.Data,out paths,out ignored)){e.Effects=DragDropEffects.None;e.Handled=true;return;}bool move=ShouldMove(paths,dest,e.KeyStates);DragDropEffects chosen=move?DragDropEffects.Move:DragDropEffects.Copy;if((e.AllowedEffects&chosen)==0){if((e.AllowedEffects&DragDropEffects.Copy)!=0){chosen=DragDropEffects.Copy;move=false;}else if((e.AllowedEffects&DragDropEffects.Move)!=0){chosen=DragDropEffects.Move;move=true;}else{e.Effects=DragDropEffects.None;e.Handled=true;return;}}
    // Own the operation entirely. Returning None prevents an external drag source from deleting originals
    // on a speculative move acknowledgment before the asynchronous filesystem operation completes.
    e.Effects=DragDropEffects.None;e.Handled=true;RunTransfer(paths,dest,move,false);
  }
  void RunTransfer(string[] paths,string dest,bool move,bool fromClipboard,bool interactive=true){
    if(operationPending)return;operationPending=true;transferMessage=(move?"Перемещение":"Копирование")+"…";UpdateSelectionCount();
    var worker=new Thread(delegate(){FileOps.Result result=null;string error=null;try{result=FileOps.Execute(paths,dest,move,interactive,CancellationToken.None);}catch(Exception ex){error=ex.Message;}Dispatcher.BeginInvoke(new Action(delegate{
      operationPending=false;transferMessage=error!=null?error:result==null?"Операция не выполнена":result.Message;
      if(result!=null&&result.Succeeded&&fromClipboard&&move){try{string[] latest;bool latestMove;if(DecodeData(Clipboard.GetDataObject(),out latest,out latestMove)&&latestMove&&paths.SequenceEqual(latest,StringComparer.OrdinalIgnoreCase))Clipboard.Clear();}catch{}}
      if(current!=Files.Computer)Navigate(current,false);UpdateSelectionCount();
      if(interactive&&(error!=null||(result!=null&&!result.Succeeded&&!result.Cancelled)))MessageBox.Show(transferMessage,"WinDis Finder",MessageBoxButton.OK,MessageBoxImage.Information);
    }));});worker.SetApartmentState(ApartmentState.STA);worker.IsBackground=true;worker.Start();
  }
  int watcherQueued;
  void WatchFolder(string path){if(watcher!=null){watcher.Dispose();watcher=null;}try{if(path==Files.Computer||!Path.IsPathRooted(path)||path.StartsWith("\\\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return;watcher=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Size|NotifyFilters.LastWrite,IncludeSubdirectories=false};FileSystemEventHandler changed=delegate{
       if(Interlocked.Exchange(ref watcherQueued,1)!=0)return;
       Dispatcher.BeginInvoke(new Action(delegate{
         Interlocked.Exchange(ref watcherQueued,0);
         if(IsLoaded&&current==path&&watcherDelay!=null){watcherDelay.Stop();watcherDelay.Start();}
       }),DispatcherPriority.Background);
    };watcher.Error+=delegate{changed(null,null);};watcher.Created+=changed;watcher.Deleted+=changed;watcher.Changed+=changed;watcher.Renamed+=delegate(object a,RenamedEventArgs b){changed(a,b);};watcher.EnableRaisingEvents=true;}catch{if(watcher!=null){watcher.Dispose();watcher=null;}}}
  void QueueIcons(){if(rows==null||tiles==null||visibleRows==null||visibleRows.Count==0)return;if(iconWorking){iconPending=true;return;}int offset=0;if(!iconView){var scroll=FindScroll(rows);if(scroll!=null)offset=Math.Max(0,(int)scroll.VerticalOffset);}
   var batch=visibleRows.Skip(iconView?page*PageSize:offset).Take(iconView?PageSize:54).Where(r=>!r.IsFolder&&!r.NativeIconReady&&!iconTried.Contains(r)).ToList();if(batch.Count==0)return;foreach(var r in batch)iconTried.Add(r);iconWorking=true;iconPending=false;
   var snapshot=full;var thread=new Thread(delegate(){try{foreach(var r in batch){if(!Object.ReferenceEquals(snapshot,full))break;ImageSource img=null;try{img=NativeIcons.Resolve(r);}catch{}if(img!=null)Dispatcher.BeginInvoke(new Action(delegate{if(Object.ReferenceEquals(snapshot,full))r.SetNativeIcon(img);}),DispatcherPriority.Background);}}finally{try{Dispatcher.BeginInvoke(new Action(delegate{iconWorking=false;if(iconPending){iconPending=false;QueueIcons();}}),DispatcherPriority.Background);}catch{}}});
   thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
  }
  static ScrollViewer FindScroll(DependencyObject root){if(root==null)return null;for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var x=VisualTreeHelper.GetChild(root,i);if(x is ScrollViewer)return (ScrollViewer)x;var y=FindScroll(x);if(y!=null)return y;}return null;}
  async void Navigate(string path,bool push,int historyTarget=-1,FolderTab destination=null,FolderTab closeAfter=null,string reveal=null){if(String.IsNullOrWhiteSpace(path))return;try{if(path!=Files.Computer)path=Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));}catch(Exception){status.Text="Некорректный путь";return;}
    if(nav!=null)nav.Cancel();watcherDelay.Stop();var token=nav=new CancellationTokenSource();status.Text="Загрузка…";
    try{var data=await Task.Run(()=>Files.Read(path,token.Token));if(token!=nav||token.IsCancellationRequested)return;
      if(destination!=null)CommitTab(destination,closeAfter);
      if(historyTarget>=0)ix=historyTarget;
      if(push&&(ix<0||!String.Equals(history[ix],path,StringComparison.OrdinalIgnoreCase))){if(ix+1<history.Count)history.RemoveRange(ix+1,history.Count-ix-1);history.Add(path);ix=history.Count-1;}
      bool refreshing=destination==null&&String.Equals(current,path,StringComparison.OrdinalIgnoreCase);var keep=refreshing?new HashSet<string>(selection.Select(r=>r.Path),StringComparer.OrdinalIgnoreCase):new HashSet<string>(StringComparer.OrdinalIgnoreCase);if(reveal!=null){keep.Clear();keep.Add(reveal);}
      string priorSearch=destination!=null?destination.Query:refreshing&&reveal==null?search.Text:"";int oldPage=page;if(!refreshing){ClosePreview();transferMessage="";}current=path;address.Text=path==Files.Computer?"Мой компьютер":path;Breadcrumb(path);HighlightFavorites();page=refreshing?oldPage:0;pathTitle.Text=path==Files.Computer?"Мой компьютер":Path.GetFileName(path.TrimEnd('\\'));if(String.IsNullOrEmpty(pathTitle.Text))pathTitle.Text=path;
      selection.Clear();full=data;SyncTags(false);
      if(destination!=null)keep=destination.Selected;
      int nextTag=destination!=null?destination.Tag:refreshing&&reveal==null?filterTag:0;
      if(nextTag!=filterTag)SetTagFilter(nextTag);
      selection.UnionWith(data.Where(r=>keep.Contains(r.Path)));iconTried.Clear();
      loadingSearch=true;search.Text=priorSearch;loadingSearch=false;
      if(destination!=null)page=destination.Page;
      Filter();if(!refreshing||watcher==null)WatchFolder(path);back.IsEnabled=ix>0;forward.IsEnabled=ix<history.Count-1;
      if(destination!=null&&destination.Icons!=iconView)SetView(destination.Icons);
      DisplayActiveTab(destination,reveal,token);if(!refreshing)AnimateContent();
    } catch(OperationCanceledException){} catch(Exception ex){if(token==nav){status.Text="Не удалось открыть: "+ex.Message;address.Text=current;}}
  }
  internal void RevealFile(string folder,string target){Navigate(folder,true,-1,null,null,target);}
  void GoHistory(int delta){int n=ix+delta;if(n<0||n>=history.Count)return;string p=history[n];Navigate(p,false,n);}
  static T FindVisual<T>(DependencyObject root) where T:DependencyObject{if(root is T)return (T)root;for(int n=0;n<VisualTreeHelper.GetChildrenCount(root);n++){var child=FindVisual<T>(VisualTreeHelper.GetChild(root,n));if(child!=null)return child;}return null;}
  public async Task<bool> FavoritesTest(string root){
    for(int i=0;i<200&&current!=root;i++)await Task.Delay(20);if(current!=root||!IsFavoriteDrop(favoriteDropZone)||!IsFavoriteDrop(favoritesHeader))return false;
    string a=Path.Combine(root,"Favorite A"),b=Path.Combine(root,"Favorite B"),f=Path.Combine(root,"fixture.txt");
    AddFavoritePaths(new[]{a,b,a+"\\",f});if(customPaths.Count!=2||customFavorites.Children.Count!=2)return false;
    var reload=new FavoriteStore(favoriteStore.PathName);if(!reload.Load().SequenceEqual(new[]{a,b},StringComparer.OrdinalIgnoreCase))return false;
    reload.Move(b,-1);RefreshFavorites();if(!customPaths.SequenceEqual(new[]{b,a},StringComparer.OrdinalIgnoreCase))return false;
    reload.Add(new[]{a},defaultFavoritePaths);if(reload.Load().Count!=2)return false;
    UpdateLayout();var bm=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bm.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bm));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Favorites-QA.png")))png.Save(fs);
    var button=favorites[b];var menu=button.ContextMenu;menu.PlacementTarget=button;menu.Placement=PlacementMode.Right;menu.IsOpen=true;await Task.Delay(100);menu.UpdateLayout();if(menu.ActualHeight<=0||menu.ActualWidth<150)return false;var mm=new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth),(int)Math.Ceiling(menu.ActualHeight),96,96,PixelFormats.Pbgra32);mm.Render(menu);var mp=new PngBitmapEncoder();mp.Frames.Add(BitmapFrame.Create(mm));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Favorites-Menu-QA.png")))mp.Save(fs);menu.IsOpen=false;
    reload.Remove(b);RefreshFavorites();if(customPaths.Count!=1||customPaths[0]!=a||!Directory.Exists(b)||!Directory.Exists(a)||!File.Exists(f))return false;
    var h=new WindowInteropHelper(this).Handle;
    foreach(int cmd in new[]{2,1,5,6,3,4}){
      if(!TestPost(h,menuAction,(IntPtr)cmd,IntPtr.Zero))return false;
      await Task.Delay(70);
      if(cmd==2&&iconView||cmd==1&&!iconView||cmd==5&&selection.Count!=visibleRows.Count||cmd==6&&selection.Count!=0||cmd==3&&!address.IsVisible||cmd==4&&!search.IsVisible)return false;
    }
    return true;
  }
  public async Task<bool> CaptionTest(string root){
    for(int i=0;i<200&&current!=root;i++)await Task.Delay(20);if(current!=root||visibleRows.Count!=6)return false;SetView(true);await Task.Delay(220);UpdateLayout();
    for(int i=0;i<tiles.Items.Count;i++){var item=tiles.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;if(item==null)return false;var cap=FindVisual<TextBlock>(item);var image=FindVisual<Image>(item);if(cap==null||image==null||Math.Abs(cap.ActualHeight-32)>0.75||cap.LineHeight!=16||cap.LineStackingStrategy!=LineStackingStrategy.BlockLineHeight||cap.TextTrimming!=TextTrimming.CharacterEllipsis||cap.TextWrapping!=TextWrapping.Wrap)return false;
      Point captionPos=cap.TranslatePoint(new Point(0,0),item),imagePos=image.TranslatePoint(new Point(0,image.ActualHeight),item);
      if(captionPos.Y<imagePos.Y||captionPos.Y+cap.ActualHeight>item.ActualHeight+.75||!Object.Equals(cap.ToolTip,((FileRow)item.DataContext).Name))return false;
    }
    foreach(int dpi in new[]{96,120,144}){double scale=dpi/96.0;var bmp=new RenderTargetBitmap((int)Math.Ceiling(ActualWidth*scale),(int)Math.Ceiling(ActualHeight*scale),dpi,dpi,PixelFormats.Pbgra32);bmp.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Labels-"+dpi+"dpi.png")))png.Save(fs);}
    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Labels-QA.txt"),"6 synthetic long Latin/Cyrillic names; each caption exactly 32 DIP / 2x16 line height, contained in 100 DIP tile below icon; tooltip full name; render at 96/120/144 DPI (scaled offscreen render, not actual monitor swap).");
    return true;
  }
  [DllImport("user32.dll",EntryPoint="PostMessageW")] static extern bool TestPost(IntPtr h,uint m,IntPtr w,IntPtr l);
  public async Task<bool> ReferenceTest(string root){
    for(int i=0;i<200&&current!=root;i++)await Task.Delay(20);if(current!=root||visibleRows.Count<18)return false;SetView(true);await Task.Delay(220);UpdateLayout();if(tiles.Items.Count!=visibleRows.Count)return false;var item=tiles.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;if(item==null||Math.Abs(item.ActualWidth-92)>1||Math.Abs(item.ActualHeight-100)>1)return false;
    if(Environment.GetCommandLineArgs().Contains("--gallery")){
       pathTitle.Text="Проекты";Breadcrumb(@"C:\Студия\Проекты");status.Text=visibleRows.Count+" объекта";UpdateLayout();
    }
    var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Reference-QA.png")))png.Save(fs);
    return true;
  }
  public async Task<bool> MotionUiTest(string root){
    for(int i=0;i<200&&current!=root;i++)await Task.Delay(20);if(current!=root||visibleRows.Count!=2)return false;UpdateLayout();
    foreach(var button in new[]{back,forward}){var element=button.Content as FrameworkElement;if(element==null||element.ActualWidth!=23||element.ActualHeight!=23)return false;Point center=element.TranslatePoint(new Point(element.ActualWidth/2,element.ActualHeight/2),button);if(Math.Abs(center.X-button.ActualWidth/2)>.8||Math.Abs(center.Y-button.ActualHeight/2)>.8)return false;}
    rows.SelectedItems.Add(visibleRows[0]);int initial=motionCount;SetView(true);SetView(false);SetView(true);if(!iconView||selection.Count!=1||tiles.SelectedItems.Count!=1)return false;
    await Task.Delay(210);if(Math.Abs(tiles.Opacity-1)>.01)return false;var tr=tiles.RenderTransform as TranslateTransform;if(tr!=null&&Math.Abs(tr.Y)>.01)return false;
    if(SystemParameters.ClientAreaAnimation&&motionCount<initial+3)return false;if(!SystemParameters.ClientAreaAnimation&&motionCount!=initial)return false;
    int beforeSearch=motionCount;search.Text="B.txt";if(tiles.Items.Count!=1||motionCount!=beforeSearch)return false;search.Text="";Navigate(root,false);await Task.Delay(220);if(motionCount!=beforeSearch)return false;
    string folder=Path.Combine(root,"A folder");Navigate(folder,true);for(int i=0;i<100&&current!=folder;i++)await Task.Delay(20);if(current!=folder||visibleRows.Count!=0)return false;GoHistory(-1);for(int i=0;i<100&&current!=root;i++)await Task.Delay(20);if(current!=root||visibleRows.Count!=2)return false;
    await Task.Delay(210);SetView(false);await Task.Delay(210);UpdateLayout();var bm=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bm.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bm));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Motion-QA.png")))png.Save(fs);
    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Motion-QA.txt"),"Animation enabled="+SystemParameters.ClientAreaAnimation+"; transitions="+motionCount+"; 165ms; equal 23px artboards centered within 0.8 DIP; rapid switches, nav/back, stable selection and no motion on search/same-directory refresh passed.");
    return true;
  }
  public async Task<bool> IconUiTest(string root){
   for(int i=0;i<200&&current!=root;i++)await Task.Delay(20);if(current!=root||full.Count<3)return false;QueueIcons();for(int i=0;i<150&&full.Where(r=>r.IsShortcut).Any(r=>!r.NativeIconReady);i++)await Task.Delay(20);
   var shortcuts=full.Where(r=>r.IsShortcut).ToList();if(shortcuts.Count!=4||shortcuts.Any(r=>!r.NativeIconReady||r.DisplayName==r.Name||(r.Path.EndsWith(".url",StringComparison.OrdinalIgnoreCase)?r.Kind!="Ссылка":r.Kind!="Ярлык")))return false;
   UpdateLayout();var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(this);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Icons-List-QA.png")))enc.Save(fs);
   SetView(true);UpdateLayout();var g=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);g.Render(this);var ge=new PngBitmapEncoder();ge.Frames.Add(BitmapFrame.Create(g));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Icons-Grid-QA.png")))ge.Save(fs);return tiles.Items.Count==full.Count;
  }
  public async Task<bool> TransferUiTest(string root){
    for(int i=0;i<200&&current!=root;i++)await Task.Delay(20);if(current!=root||visibleRows.Count!=3)return false;UpdateLayout();
    var folder=visibleRows.First(r=>r.IsFolder);var folderIndex=visibleRows.IndexOf(folder);var item=rows.ItemContainerGenerator.ContainerFromIndex(folderIndex) as ListViewItem;if(item==null||TargetFolder(item)!=folder.Path)return false;
    var file=visibleRows.First(r=>!r.IsFolder);var fileItem=rows.ItemContainerGenerator.ContainerFromIndex(visibleRows.IndexOf(file)) as ListViewItem;if(fileItem==null||TargetFolder(fileItem)!=null)return false;
    SetView(true);UpdateLayout();var tile=tiles.ItemContainerGenerator.ContainerFromIndex(folderIndex) as ListBoxItem;if(tile==null||TargetFolder(tile)!=folder.Path)return false;
    if(!ShouldMove(new[]{file.Path},folder.Path,DragDropKeyStates.None)||ShouldMove(new[]{file.Path},folder.Path,DragDropKeyStates.ControlKey))return false;
    var paths=visibleRows.Where(r=>!r.IsFolder).Select(r=>r.Path).ToArray();foreach(var r in visibleRows.Where(r=>!r.IsFolder))selection.Add(r);ApplySelection(tiles);
    var data=FileData(SelectedPaths(),false);string[] decoded;bool move;if(!DecodeData(data,out decoded,out move)||move||decoded.Length!=2)return false;
    RunTransfer(decoded,folder.Path,false,false,false);for(int i=0;i<300&&operationPending;i++)await Task.Delay(20);if(operationPending)return false;
    foreach(var f in paths){var target=Path.Combine(folder.Path,Path.GetFileName(f));if(!File.Exists(f)||!File.Exists(target)||File.ReadAllText(f)!=File.ReadAllText(target))return false;}
    // Existing target must refuse complete batch; no overwrites.
    var original=File.ReadAllText(Path.Combine(folder.Path,Path.GetFileName(paths[0])));RunTransfer(paths,folder.Path,true,false,false);for(int i=0;i<300&&operationPending;i++)await Task.Delay(20);if(operationPending||!paths.All(File.Exists)||File.ReadAllText(Path.Combine(folder.Path,Path.GetFileName(paths[0])))!=original)return false;
    // Remove only test copies from the disposable destination, then move originals.
    foreach(var f in paths)File.Delete(Path.Combine(folder.Path,Path.GetFileName(f)));
    RunTransfer(paths,folder.Path,true,false,false);for(int i=0;i<300&&operationPending;i++)await Task.Delay(20);if(operationPending||paths.Any(File.Exists)||!paths.All(f=>File.Exists(Path.Combine(folder.Path,Path.GetFileName(f)))))return false;
    for(int i=0;i<150&&visibleRows.Count!=1;i++)await Task.Delay(20);if(visibleRows.Count!=1)return false;
    return true;
  }
  bool RecycleMenuTest(ContextMenu menu,bool expected){
    menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent,menu));
    var item=menu.Items.OfType<MenuItem>().SingleOrDefault(i=>i.InputGestureText=="Del");
    return item!=null&&item.IsEnabled==expected&&item.Header.ToString()=="Удалить в корзину";
  }
  public async Task<bool> SelectionUiTest(string root){
    for(int i=0;i<200&&current!=root;i++)await Task.Delay(20);if(current!=root||visibleRows.Count!=12||rows.SelectionMode!=SelectionMode.Extended||tiles.SelectionMode!=SelectionMode.Extended)return false;UpdateLayout();
    if(!RecycleMenuTest(rows.ContextMenu,false)||!RecycleMenuTest(tiles.ContextMenu,false))return false;
    var shortcut=visibleRows.Single(x=>RemovalMenu.IsLink(x.Path));
    rows.SelectedItems.Add(shortcut);
    foreach(var menu in new[]{rows.ContextMenu,tiles.ContextMenu}){
        menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent,menu));
        if(!menu.Items.OfType<MenuItem>().Any(i=>i.IsEnabled&&i.Visibility==Visibility.Visible&&i.Header as string==RemovalMenu.Full)||
           !menu.Items.OfType<MenuItem>().Any(i=>i.IsEnabled&&i.Header as string==RemovalMenu.Only))return false;
    }
    rows.SelectedItems.Clear();
    // Exercise native Extended selector SelectionChanged via Ctrl-style add/toggle and Shift-style range.
    rows.SelectedItems.Add(visibleRows[0]);rows.SelectedItems.Add(visibleRows[2]);if(selection.Count!=2)return false;rows.SelectedItems.Remove(visibleRows[0]);if(selection.Count!=1)return false;
    rows.SelectedItems.Clear();for(int i=2;i<=5;i++)rows.SelectedItems.Add(visibleRows[i]);if(selection.Count!=4)return false;
    if(!RecycleMenuTest(rows.ContextMenu,true))return false;
    SetView(true);UpdateLayout();if(tiles.SelectedItems.Count!=4||selection.Count!=4)return false;
    if(!RecycleMenuTest(tiles.ContextMenu,true)||!RecycleMenuTest(TransferMenu(),true))return false;
    operationPending=true;
    try{if(!RecycleMenuTest(tiles.ContextMenu,false))return false;}
    finally{operationPending=false;}
    if(new FileOps.RecycleGuard().PreDeleteItem(0,IntPtr.Zero)>=0)return false;
    // Use realized WPF visual containers to calculate real rectangles; reverse endpoints to test up/down.
    var a=tiles.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem;var b=tiles.ItemContainerGenerator.ContainerFromIndex(2) as ListBoxItem;if(a==null||b==null)return false;
    Point s=a.TranslatePoint(new Point(2,2),browserArea),e=b.TranslatePoint(new Point(b.ActualWidth-2,b.ActualHeight-2),browserArea);
    ApplyMarquee(s,e,ModifierKeys.None,new HashSet<FileRow>());int down=selection.Count;if(down<3)return false;ApplyMarquee(e,s,ModifierKeys.None,new HashSet<FileRow>());if(selection.Count!=down)return false;
    var baseline=new HashSet<FileRow>(selection);ApplyMarquee(s,e,ModifierKeys.Control,baseline);if(selection.Count!=0)return false;ApplyMarquee(s,e,ModifierKeys.Shift,baseline);if(selection.Count!=down)return false;
    SelectAllVisible();if(selection.Count!=12||tiles.SelectedItems.Count!=12||!status.Text.Contains("Выбрано: 12"))return false;string[] decoded;bool move;if(!DecodeData(FileData(SelectedPaths(),true),out decoded,out move)||!move||decoded.Length!=12)return false;if(!DecodeData(FileData(SelectedPaths(),false),out decoded,out move)||move)return false;if(!SelectionPathText().StartsWith("\"")||!SelectionPathText().Contains("Test-00.txt"))return false;
    SetView(false);UpdateLayout();if(rows.SelectedItems.Count!=12)return false;
    var c=rows.ItemContainerGenerator.ContainerFromIndex(0) as ListViewItem;var d=rows.ItemContainerGenerator.ContainerFromIndex(3) as ListViewItem;if(c==null||d==null)return false;
    Point s2=c.TranslatePoint(new Point(10,2),browserArea),e2=d.TranslatePoint(new Point(110,d.ActualHeight-2),browserArea);ApplyMarquee(s2,e2,ModifierKeys.None,new HashSet<FileRow>());int listDown=selection.Count;if(listDown!=4)return false;ApplyMarquee(e2,s2,ModifierKeys.None,new HashSet<FileRow>());if(selection.Count!=listDown)return false;
    marquee.Visibility=Visibility.Visible;UpdateLayout();var bm=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bm.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bm));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Selection-QA.png")))png.Save(fs);marquee.Visibility=Visibility.Collapsed;
    Navigate(Path.Combine(root,"Folder"),true);for(int i=0;i<100&&current==root;i++)await Task.Delay(20);if(selection.Count!=0||rows.SelectedItems.Count!=0||visibleRows.Count!=0)return false;GoHistory(-1);for(int i=0;i<100&&current!=root;i++)await Task.Delay(20);return selection.Count==0&&visibleRows.Count==12;
  }
  public async Task<bool> BenchUI(string root,int n){var sw=Stopwatch.StartNew();for(int i=0;i<200&&current!=root;i++)await Task.Delay(10);if(current!=root||full.Count!=n)return false;UpdateLayout();long list=sw.ElapsedMilliseconds;sw.Restart();SetView(true);UpdateLayout();long gridMs=sw.ElapsedMilliseconds;if(tiles.Items.Count!=PageSize)return false;SelectAllVisible();if(selection.Count!=1000||tiles.SelectedItems.Count!=PageSize)return false;page=1;ShowTiles();if(tiles.Items.Count!=PageSize||tiles.SelectedItems.Count!=PageSize||selection.Count!=1000)return false;search.Text="Fixture-0042.txt";for(int i=0;i<80&&tiles.Items.Count!=1;i++)await Task.Delay(20);if(tiles.Items.Count!=1||selection.Count!=1)return false;File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Perf-QA.txt"),"Synthetic entries="+n+"; first list ready and layout ms="+list+"; switch to bounded icon grid layout ms="+gridMs+"; max visible page="+PageSize+"; search, second page and multi-selection passed.");return true;}
  public async Task<bool> UiTest(string root){
  for(int n=0;n<40&&current!=root;n++)await Task.Delay(50); if(current!=root||full.Count!=2)return false;
  if(!await CheckTags(root))return false;
  rows.SelectedItem=visibleRows.First(f=>!f.IsFolder);QuickLook();
  for(int n=0;n<75&&!(previewBody.Content is TextBox);n++)await Task.Delay(20);
  if(!(previewBody.Content is TextBox)||((TextBox)previewBody.Content).Text!="fixture")return false;
  StepPreview(-1);if(viewing==null||!viewing.IsFolder)return false;ClosePreview();
  MenuCommand(12);UpdateLayout();double leftX=Left;MenuCommand(13);UpdateLayout();if(Left<=leftX)return false;
  MenuCommand(14);UpdateLayout();if(Left<=leftX||Width>SystemParameters.WorkArea.Width)return false;
  search.Text="B.txt";if(rows.Items.Count!=1)return false; search.Text=""; if(rows.Items.Count!=2)return false; Navigate(Path.Combine(root,"A folder"),true); for(int n=0;n<40&&current==root;n++)await Task.Delay(50);if(current==root||rows.Items.Count!=0)return false; GoHistory(-1);for(int n=0;n<40&&current!=root;n++)await Task.Delay(50); if(current!=root||rows.Items.Count!=2)return false;Navigate(Files.Computer,true);for(int i=0;i<80&&current!=Files.Computer;i++)await Task.Delay(20);if(current!=Files.Computer||full.Count<1||full.Any(d=>!d.IsDrive))return false;GoHistory(-1);for(int i=0;i<80&&current!=root;i++)await Task.Delay(20);if(current!=root||rows.Items.Count!=2)return false; UpdateLayout();RenderTargetBitmap bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bmp.Render(this);BitmapEncoder enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));using(var stm=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-QA.png")))enc.Save(stm);SetView(true);if(tiles.Items.Count!=2)return false;search.Text="B.txt";if(tiles.Items.Count!=1)return false;search.Text="";UpdateLayout();var g=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);g.Render(this);var ge=new PngBitmapEncoder();ge.Frames.Add(BitmapFrame.Create(g));using(var gs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Grid-QA.png")))ge.Save(gs);return true;}
  void Up(){if(current==""||current==Files.Computer)return;DirectoryInfo d=Directory.GetParent(current);if(d!=null)Navigate(d.FullName,true);else Navigate(Files.Computer,true);}
  void OpenSelected(){FileRow r=(iconView?tiles.SelectedItem:rows.SelectedItem) as FileRow;if(r==null||selection.Count>1||SuppressOpen())return;if(r.IsFolder)Navigate(r.Path,true);else{
    string ext=Path.GetExtension(r.Path).ToLowerInvariant();string[] blocked={".exe",".msi",".bat",".cmd",".ps1",".vbs",".js",".jse",".scr",".com",".lnk",".url",".reg",".hta",".wsh"};
    if(blocked.Contains(ext)&&MessageBox.Show("Запустить "+r.Name+"?","WinDis Finder",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    try{Process.Start(new ProcessStartInfo(r.Path){UseShellExecute=true});}catch(Exception ex){status.Text=ex.Message;}
  }}
 }
 public static class Program {
  [STAThread] public static int Main(string[] args){
   if(args.Length==1&&args[0]=="--preview-test")return FinderWindow.TestPreview();
   if(args.Length>0&&args[0]=="--tabs-test")return FinderWindow.TestTabs();
   if(args.Length>0&&args[0]=="--favorites-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis-Favorites-QA-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);string aa=Path.Combine(p,"Favorite A"),bb=Path.Combine(p,"Favorite B"),ff=Path.Combine(p,"fixture.txt"),settings=Path.Combine(p,"favorites.v1.txt");Directory.CreateDirectory(aa);Directory.CreateDirectory(bb);File.WriteAllText(ff,"fixture");try{var favApp=new Application();var win=new FinderWindow(p,new FavoriteStore(settings));win.ShowInTaskbar=false;bool ok=false;win.Loaded+=async delegate{try{ok=await win.FavoritesTest(p);}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Favorites-error.txt"),ex.ToString());}finally{win.Close();}};favApp.Run(win);return ok?0:14;}finally{if(File.Exists(settings))File.Delete(settings);File.Delete(ff);Directory.Delete(aa);Directory.Delete(bb);Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--caption-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis Finder - label QA "+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);string[] names={"Cities Skylines II (2023)","Microsoft.ServiceFabric Runtime Package x64","Очень длинное имя папки для испытания","Сборка проекта — версия 2026 и резерв","Короткое имя","LongContinuousNameWithoutSpaces_2026_abcdefghijk"};try{foreach(var n in names)Directory.CreateDirectory(Path.Combine(p,n));var labelApp=new Application();var w=new FinderWindow(p);w.ShowInTaskbar=false;bool ok=false;w.Loaded+=async delegate{try{ok=await w.CaptionTest(p);}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Labels-error.txt"),ex.ToString());}finally{w.Close();}};labelApp.Run(w);return ok?0:13;}finally{foreach(var n in names)Directory.Delete(Path.Combine(p,n));Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--reference-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis Finder - synthetic workspace");if(Directory.Exists(p))p+="-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(p);string[] names={"01 Проекты","02 Документы","03 Архив","Анимация","Библиотека","Видеомонтаж","Графика","Дизайн","Загрузки","Иконки","Игровая сцена","Изображения","Исходники","Материалы","Модели","Музыка","Портфолио","Референсы","Сборки","Текстуры","Шейдеры","Экспорт"};try{foreach(var n in names)Directory.CreateDirectory(Path.Combine(p,n));var appRef=new Application();var w=new FinderWindow(p);w.ShowInTaskbar=false;bool ok=false;w.Loaded+=async delegate{try{ok=await w.ReferenceTest(p);}finally{w.Close();}};appRef.Run(w);return ok?0:12;}finally{foreach(var n in names)Directory.Delete(Path.Combine(p,n));Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--motion-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis-Finder-Motion-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);string sub=Path.Combine(p,"A folder"),file=Path.Combine(p,"B.txt");Directory.CreateDirectory(sub);File.WriteAllText(file,"fixture");try{var motionApp=new Application();var w=new FinderWindow(p);w.ShowInTaskbar=false;bool ok=false;w.Loaded+=async delegate{try{ok=await w.MotionUiTest(p);}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Motion-error.txt"),ex.ToString());}finally{w.Close();}};motionApp.Run(w);return ok?0:11;}finally{File.Delete(file);Directory.Delete(sub);Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--transfer-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis-Finder-Transfer-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);string sub=Path.Combine(p,"Destination");Directory.CreateDirectory(sub);string[] names={"One.txt","Two.txt"};try{foreach(var n in names)File.WriteAllText(Path.Combine(p,n),"fixture "+n);var transferApp=new Application();var w=new FinderWindow(p);w.ShowInTaskbar=false;bool ok=false;w.Loaded+=async delegate{try{ok=await w.TransferUiTest(p);}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Transfer-error.txt"),ex.ToString());}finally{w.Close();}};transferApp.Run(w);return ok?0:10;}finally{foreach(var n in names){foreach(var q in new[]{Path.Combine(p,n),Path.Combine(sub,n)})if(File.Exists(q))File.Delete(q);}Directory.Delete(sub);Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--selection-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis-Finder-Selection-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);string sub=Path.Combine(p,"Folder");Directory.CreateDirectory(sub);var paths=new List<string>();try{for(int i=0;i<11;i++){var f=Path.Combine(p,"Test-"+i.ToString("D2")+(i==10?".lnk":".txt"));File.WriteAllText(f,"fixture");paths.Add(f);}var testApp=new Application();var w=new FinderWindow(p);w.ShowInTaskbar=false;bool ok=false;w.Loaded+=async delegate{try{ok=await w.SelectionUiTest(p);}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-Selection-error.txt"),ex.ToString());}finally{w.Close();}};testApp.Run(w);return ok?0:9;}finally{foreach(var f in paths)File.Delete(f);Directory.Delete(sub);Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--icons-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis-Finder-Icons-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);var fixtures=new[]{ "Google Chrome.lnk","Steam.lnk","Custom application.lnk","Local icon example.url"};object w=null;try{w=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));dynamic shell=w;string[] targets={Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Google","Chrome","Application","chrome.exe"),"C:\\Game\\Steam.exe",Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","notepad.exe")};for(int i=0;i<3;i++){dynamic l=shell.CreateShortcut(Path.Combine(p,fixtures[i]));l.TargetPath=targets[i];l.Save();Marshal.ReleaseComObject((object)l);}File.WriteAllText(Path.Combine(p,fixtures[3]),"[InternetShortcut]\r\nURL=https://example.invalid\r\nIconFile="+targets[2]+"\r\nIconIndex=0\r\n");var iconApp=new Application();var win=new FinderWindow(p);win.ShowInTaskbar=false;bool ok=false;win.Loaded+=async delegate{try{ok=await win.IconUiTest(p);}finally{win.Close();}};iconApp.Run(win);return ok?0:8;}finally{if(w!=null)Marshal.ReleaseComObject(w);foreach(var f in fixtures){var path=Path.Combine(p,f);if(File.Exists(path))File.Delete(path);}Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--bench"){string p=Path.Combine(Path.GetTempPath(),"WinDis-Finder-Perf-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);var paths=new List<string>();try{for(int i=0;i<1000;i++){var f=Path.Combine(p,"Fixture-"+i.ToString("D4")+".txt");File.WriteAllText(f,"test");paths.Add(f);}var appBench=new Application();var w=new FinderWindow(p);w.ShowInTaskbar=false;bool ok=false;w.Loaded+=async delegate{try{ok=await w.BenchUI(p,1000);}finally{w.Close();}};appBench.Run(w);return ok?0:4;}finally{foreach(var f in paths)File.Delete(f);Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--ui-test"){string p=Path.Combine(Path.GetTempPath(),"WinDis-Finder-UI-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(p);string dir=Path.Combine(p,"A folder"),file=Path.Combine(p,"B.txt");Directory.CreateDirectory(dir);File.WriteAllText(file,"fixture");try{var uiApp=new Application();var win=new FinderWindow(p);win.ShowInTaskbar=false;bool okay=false;win.Loaded+=async delegate{try{okay=await win.UiTest(p);}catch(Exception ex){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Finder-QA-error.txt"),ex.ToString());}finally{win.Close();}};uiApp.Run(win);return okay?0:3;}finally{File.Delete(file);Directory.Delete(dir);Directory.Delete(p);}}
   if(args.Length>0&&args[0]=="--self-test"){
     string p=Path.Combine(Path.GetTempPath(),"WinDis-Finder-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);string dir=Path.Combine(p,"A folder"), file=Path.Combine(p,"B.txt");Directory.CreateDirectory(dir);File.WriteAllText(file,"fixture");
     try{var rows=Files.Read(p,CancellationToken.None);if(rows.Count!=2||!rows.Any(r=>r.IsFolder&&r.Name=="A folder")||!rows.Any(r=>r.Name=="B.txt"&&r.Bytes==7))return 1; if(FinderWindow.FolderIcon==null||FinderWindow.DriveIcon==null)return 2;var drives=Files.Read(Files.Computer,CancellationToken.None);if(drives.Count<1||drives.Any(d=>!d.IsDrive||!d.IsFolder))return 5;return 0;}finally{File.Delete(file);Directory.Delete(dir);Directory.Delete(p);}
   }
   if(args.Length==2&&args[0]=="--reveal"){
      try{
        string target=Path.GetFullPath(args[1]);string folder=Path.GetDirectoryName(target);
        if(String.IsNullOrEmpty(folder)||!Directory.Exists(folder))return 2;
        var revealApp=new Application();var explorer=new FinderWindow(folder);
        explorer.Loaded+=delegate{explorer.RevealFile(folder,target);};revealApp.Run(explorer);return 0;
      }catch{return 2;}
   }
   var app=new Application();int view=0;bool mode=args.Length==1&&args[0].StartsWith("--view-",StringComparison.Ordinal)&&int.TryParse(args[0].Substring(7),out view)&&(view>=1&&view<=4||view>=12&&view<=14||view==19);
   string first=!mode&&args.Length>0?(args[0]=="--computer"?Files.Computer:args[0]):Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
   var window=new FinderWindow(first);if(mode)window.Loaded+=delegate{window.Dispatcher.BeginInvoke(new Action(()=>window.MenuCommand(view)),DispatcherPriority.ContextIdle);};app.Run(window);return 0;
  }
 }
}
