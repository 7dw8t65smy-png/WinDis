using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinDis.Finder {
 public sealed partial class FinderWindow {
    Window viewer;
    ContentControl previewBody;
    TextBlock previewTitle,previewInfo;
    FileRow viewing;
    int previewVersion;
    static readonly SemaphoreSlim decodeGate=new SemaphoreSlim(1);
    sealed class PreviewData {
        public BitmapSource Picture;
        public string Text;
        public string Info;
    }
    static PreviewData ReadPreview(FileRow file,int maxSide=1440){
        var result=new PreviewData();
        if(file.IsFolder||file.IsDrive||file.IsShortcut||!FavoriteStore.LocalFolder(Path.GetDirectoryName(file.Path)))return result;
        string ext=Path.GetExtension(file.Path).ToLowerInvariant();
        bool image=new[]{".bmp",".jpg",".jpeg",".png",".gif",".tiff",".tif"}.Contains(ext);
        bool text=new[]{".txt",".md",".log",".cs",".ps1",".ini",".xml",".json",".csv",".css",".js",".ts",".html",".py",".yaml",".yml",".svg",".cpp",".h",".rs",".go"}.Contains(ext);
        if(!image&&!text)return result;
        var attrs=File.GetAttributes(file.Path);
        if((attrs&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0)return result;
        using(var stream=new FileStream(file.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(image){
                if(stream.Length>32*1024*1024){result.Info="Изображение больше 32 МБ";return result;}
                var header=BitmapFrame.Create(stream,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                int w=header.PixelWidth,h=header.PixelHeight;
                if((long)w*h>60000000||Math.Min(w,h)<1){result.Info="Слишком большое изображение";return result;}
                stream.Position=0;
                var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
                if(w>=h)bitmap.DecodePixelWidth=Math.Min(maxSide,w);else bitmap.DecodePixelHeight=Math.Min(Math.Min(maxSide,1080),h);
                bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
                result.Picture=bitmap;result.Info=w+" × "+h+" пикс.";
            }else{
                using(var reader=new StreamReader(stream,Encoding.UTF8,true,4096)){
                    var chars=new char[32769];
                    int n=reader.ReadBlock(chars,0,chars.Length);
                    string data=new string(chars,0,Math.Min(32768,n));
                    if(!data.Contains('\0'))result.Text=data;
                    if(n==chars.Length)result.Info="Показаны первые 32 768 символов";
                }
            }
        }
        return result;
    }
    void ClosePreview(){if(viewer!=null)viewer.Close();}
    void QuickLook(){
        if(viewer!=null){ClosePreview();return;}
        var currentFile=ActiveSelector().SelectedItem as FileRow;
        if(currentFile==null||!selection.Contains(currentFile))currentFile=visibleRows.FirstOrDefault(r=>selection.Contains(r));
        if(currentFile==null){status.Text="Для просмотра выберите файл";return;}
        var area=SystemParameters.WorkArea;
        var w=viewer=new Window{Title="Быстрый просмотр",Owner=this,ShowInTaskbar=false,WindowStyle=WindowStyle.None,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=Math.Min(752,area.Width-30),Height=Math.Min(533,area.Height-30),
            ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,FontFamily=FontFamily,Background=Brushes.Transparent};
        var dock=new DockPanel{Margin=new Thickness(13,9,13,9)};
        var head=new DockPanel{Height=42,Background=Brushes.Transparent};
        head.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)w.DragMove();};
        head.Children.Add(Traffic("#FF6058","Закрыть (Пробел)",w.Close));
        var prev=Tool("‹","Назад",()=>StepPreview(-1));
        var next=Tool("›","Вперёд",()=>StepPreview(1));
        DockPanel.SetDock(next,Dock.Right);head.Children.Add(next);
        DockPanel.SetDock(prev,Dock.Right);head.Children.Add(prev);
        previewTitle=Label("",16,Ink,new Thickness(12,0,5,0));previewTitle.FontWeight=FontWeights.SemiBold;
        previewTitle.VerticalAlignment=VerticalAlignment.Center;head.Children.Add(previewTitle);
        DockPanel.SetDock(head,Dock.Top);dock.Children.Add(head);
        previewInfo=Label("",12,Sub,new Thickness(9,11,9,5));previewInfo.TextAlignment=TextAlignment.Center;
        DockPanel.SetDock(previewInfo,Dock.Bottom);dock.Children.Add(previewInfo);
        previewBody=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        dock.Children.Add(new Border{Background=B("#DD161619"),CornerRadius=new CornerRadius(14),Padding=new Thickness(12),Child=previewBody});
        var shell=new Border{Child=dock,Background=Liquid.Panel,BorderBrush=Liquid.Edge,CornerRadius=new CornerRadius(22),BorderThickness=new Thickness(1)};
        w.Content=shell;
        w.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape||e.Key==Key.Space){e.Handled=true;if(!e.IsRepeat)w.Close();}
            else if(e.Key==Key.Left||e.Key==Key.Right){StepPreview(e.Key==Key.Left?-1:1);e.Handled=true;}
        };
        w.Closed+=delegate{previewVersion++;viewer=null;viewing=null;previewBody=null;previewTitle=previewInfo=null;};
        w.Show();Liquid.Pop(shell);ShowPreview(currentFile);
    }
    void StepPreview(int delta){
        if(viewing==null)return;
        int n=visibleRows.FindIndex(f=>f.Path==viewing.Path)+delta;
        if(n<0||n>=visibleRows.Count)return;
        var target=visibleRows[n];
        selection.Clear();selection.Add(target);
        if(iconView&&page!=n/PageSize){page=n/PageSize;ShowTiles();}
        var box=ActiveSelector();ApplySelection(box);UpdateSelectionCount();box.ScrollIntoView(target);
        ShowPreview(target);
    }
    async void ShowPreview(FileRow file){
        int version=++previewVersion;viewing=file;
        previewTitle.Text=file.Name;
        previewInfo.Text=file.Kind+"    "+file.Size+"    "+file.Modified;
        previewBody.Content=new Image{Source=file.Icon,Height=136,Stretch=Stretch.Uniform};
        await decodeGate.WaitAsync();
        try{
            if(version!=previewVersion)return;
            var data=await Task.Run(()=>ReadPreview(file));
            if(version!=previewVersion)return;
            if(data.Picture!=null)previewBody.Content=new Image{Source=data.Picture,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly};
            if(data.Text!=null)previewBody.Content=new TextBox{Text=data.Text,Background=Brushes.Transparent,
                IsReadOnly=true,BorderThickness=new Thickness(0),Foreground=Ink,FontFamily=new FontFamily("Consolas"),
                FontSize=14,Padding=new Thickness(6),TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            if(!String.IsNullOrEmpty(data.Info))previewInfo.Text+="    "+data.Info;
        }catch(Exception){if(version==previewVersion)previewInfo.Text+="    Просмотр недоступен";}
        finally{decodeGate.Release();}
    }
    void PlaceWindow(int mode){
        var work=SystemParameters.WorkArea;
        WindowState=WindowState.Normal;
        double gap=8;
        if(mode==14){
            Width=Math.Min(1100,work.Width*.84);Height=Math.Min(720,work.Height*.85);
            Left=work.Left+(work.Width-Width)/2;Top=work.Top+(work.Height-Height)/2;
        }else{
            Width=Math.Max(MinWidth,(work.Width-3*gap)/2);
            Height=work.Height-gap*2;Top=work.Top+gap;
            Left=mode==12?work.Left+gap:work.Right-gap-Width;
        }
    }
    void WindowCommands(Button green){
        var menu=DarkMenu();
        foreach(var i in new[]{12,13,14}){
            var item=new MenuItem{Header=i==12?"Левая половина экрана":i==13?"Правая половина экрана":"По центру"};
            item.Click+=delegate{PlaceWindow(i);};menu.Items.Add(item);
        }
        green.ContextMenu=menu;green.ToolTip="Развернуть · правая кнопка — размещение окна";
        Liquid.Hover(green,1.12);
    }
    public static int TestPreview(){
        var temp=Path.Combine(Path.GetTempPath(),"WinDis-Look-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try{
            var file=new FileRow{Path=Path.Combine(temp,"preview.txt")};
            File.WriteAllText(file.Path,"Первый абзац\n"+new string('a',40000));
            var text=ReadPreview(file);
            if(text.Text.Length!=32768||!text.Text.StartsWith("Первый"))return 1;
            File.Delete(file.Path);
            file.Path=Path.Combine(temp,"test.png");
            File.Copy(Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","Desktop","WinDis-Night.png")),file.Path);
            var image=ReadPreview(file);
            File.Delete(file.Path);
            if(image.Picture==null||!image.Picture.IsFrozen||image.Picture.PixelWidth>1440)return 2;
            file.Path=Path.Combine(temp,"example.exe");if(ReadPreview(file).Picture!=null)return 3;
            return 0;
        }finally{foreach(string f in Directory.GetFiles(temp))File.Delete(f);Directory.Delete(temp);}
    }
 }
}
