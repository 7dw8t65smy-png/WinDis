using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;

namespace WinDis.Trash {
 public sealed class DeletedItem {
   public string Name {get;set;} public string Original {get;set;} public string Id {get;set;} public bool Folder {get;set;} public DateTime DeletedTime {get;set;} public long Bytes {get;set;} public ImageSource Icon {get;set;}
   public string Date {get{return DeletedTime==DateTime.MinValue?"—":(DeletedTime.Kind==DateTimeKind.Local?DeletedTime:DateTime.SpecifyKind(DeletedTime,DateTimeKind.Utc).ToLocalTime()).ToString("dd.MM.yyyy HH:mm");}}
   public string Size {get{return Folder||Bytes<0?"—":Bytes<1024?Bytes+" B":Bytes<1048576?(Bytes/1024.0).ToString("0.#")+" KB":Bytes<1073741824?(Bytes/1048576.0).ToString("0.#")+" MB":(Bytes/1073741824.0).ToString("0.#")+" GB";}}
   public string Location {get{return String.IsNullOrEmpty(Original)?"—":Original;}}
 }
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct ShellIconInfo{
  public IntPtr hIcon;public int index;public uint attrs;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string display;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;
 }
 public static class Bin {
  static readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>(StringComparer.OrdinalIgnoreCase);
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(string path,uint attr,out ShellIconInfo info,uint size,uint flags);
  [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
  static object Prop(dynamic item,string p){try{return item.ExtendedProperty(p);}catch{return null;}}
  static string Str(object v){try{return v==null?"":Convert.ToString(v);}catch{return "";}}
  static DateTime Time(object v){try{return v==null?DateTime.MinValue:Convert.ToDateTime(v);}catch{return DateTime.MinValue;}}
  static long Size(object v){try{return v==null?-1:Convert.ToInt64(v);}catch{return -1;}}
  static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))try{Marshal.ReleaseComObject(obj);}catch{}}
  static ImageSource Asset(string name){try{var p=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","assets","icons-v2",name+"@2x.png"));if(!File.Exists(p))return null;var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.UriSource=new Uri(p);image.EndInit();image.Freeze();return image;}catch{return null;}}
  public static ImageSource TrashIcon=Asset("trash");
  static ImageSource TypeIcon(string name,bool folder){
    var key=folder?"folder":Path.GetExtension(name);ImageSource cached;if(icons.TryGetValue(key,out cached))return cached;
    if(folder){cached=Asset("folder");icons[key]=cached;return cached;}
    ShellIconInfo info;try{if(SHGetFileInfo("sample"+key,0x80,out info,(uint)Marshal.SizeOf(typeof(ShellIconInfo)),0x100|0x10)!=IntPtr.Zero&&info.hIcon!=IntPtr.Zero){try{var b=Imaging.CreateBitmapSourceFromHIcon(info.hIcon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());b.Freeze();cached=b;}finally{DestroyIcon(info.hIcon);}}}catch{}
    cached=cached??Asset("file");icons[key]=cached;return cached;
  }
  static DeletedItem Read(dynamic item,bool includeIcon=true){
    // The Shell exposes ZIP archives as navigable folders and may hide their extension.
    string name=Str(Prop(item,"System.FileName"));
    string ext=Str(Prop(item,"System.FileExtension"));
    bool folder=false;
    try{folder=item.IsFolder;}catch{}
    if(folder){
        string attrs=Str(Prop(item,"System.FileAttributes"));
        uint bits;
        if(UInt32.TryParse(attrs,out bits))folder=(bits&(uint)FileAttributes.Directory)!=0;
        else if(attrs.Length>0&&attrs.All(c=>"RASHDTNOCILPEXU".Contains(Char.ToUpperInvariant(c))))
            folder=attrs.IndexOf("D",StringComparison.OrdinalIgnoreCase)>=0;
        else if(!String.IsNullOrEmpty(ext)&&ext.StartsWith("."))folder=false;
    }
    if(String.IsNullOrEmpty(name)){
        name=Str(Prop(item,"System.ItemNameDisplay"));
        if(String.IsNullOrEmpty(name))name=Str(item.Name);
        if(!folder&&!String.IsNullOrEmpty(ext)&&ext.StartsWith(".")&&!name.EndsWith(ext,StringComparison.OrdinalIgnoreCase))name+=ext;
    }
    var r=new DeletedItem{Name=name,Original=Str(Prop(item,"System.Recycle.DeletedFrom")),Id=Str(item.Path),Folder=folder,DeletedTime=Time(Prop(item,"System.Recycle.DateDeleted")),Bytes=Size(Prop(item,"System.Size"))};if(includeIcon)r.Icon=TypeIcon(r.Name,r.Folder);return r;
  }
  // Shell Recycle Bin virtual folder; no direct $Recycle.Bin enumeration or file content reads.
  public static List<DeletedItem> List(string onlyName=null,string onlyOriginal=null){
    var result=new List<DeletedItem>();object shell=null,folder=null,items=null;try{
      shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));dynamic app=shell;folder=app.NameSpace(10);if(folder==null)throw new InvalidOperationException("Системная корзина недоступна.");dynamic f=folder;items=f.Items();dynamic collection=items;int total=collection.Count;
      for(int i=0;i<total;i++){object o=null;try{o=collection.Item(i);dynamic item=o;
        if(onlyName!=null){string n=Str(item.Name);if(!String.Equals(n,onlyName,StringComparison.OrdinalIgnoreCase)&&!String.Equals(n,Path.GetFileNameWithoutExtension(onlyName),StringComparison.OrdinalIgnoreCase))continue;}
        DeletedItem entry=Read(item);if(onlyName!=null&&(!String.Equals(entry.Name,onlyName,StringComparison.OrdinalIgnoreCase)||!String.Equals(entry.Original,onlyOriginal,StringComparison.OrdinalIgnoreCase)))continue;
        if(!String.IsNullOrEmpty(entry.Id)&&!String.IsNullOrEmpty(entry.Name))result.Add(entry);
      }catch{}finally{Release(o);}}
    }finally{Release(items);Release(folder);Release(shell);}
    return result.OrderByDescending(r=>r.DeletedTime).ThenBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
  }
  public static string Restore(DeletedItem expected){
    // Refuse ambiguous or unsafe paths. The actual restore is the canonical Shell verb.
    if(expected==null||String.IsNullOrEmpty(expected.Original)||String.IsNullOrEmpty(expected.Name)||expected.Name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||expected.Name=="."||expected.Name=="..")return "Не удалось определить исходный путь. Используйте системную корзину.";
    string destination;try{if(!Path.IsPathRooted(expected.Original)||expected.Original.StartsWith("\\\\"))return "Для сетевого расположения используйте системную корзину.";var drive=new DriveInfo(Path.GetPathRoot(expected.Original));if(drive.DriveType!=DriveType.Fixed)return "Для съёмного или сетевого диска используйте системную корзину.";destination=Path.GetFullPath(Path.Combine(expected.Original,expected.Name));if(!String.Equals(Path.GetDirectoryName(destination).TrimEnd('\\'),Path.GetFullPath(expected.Original).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return "Некорректный исходный путь.";if(File.Exists(destination)||Directory.Exists(destination))return "Исходное имя уже занято; ничего не перезаписано.";if(!Directory.Exists(expected.Original))return "Исходная папка недоступна. Используйте системную корзину.";}catch{return "Исходный путь недоступен.";}
    object shell=null,folder=null,items=null;try{
      shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));dynamic app=shell;folder=app.NameSpace(10);dynamic f=folder;items=f.Items();dynamic collection=items;bool issued=false;
      for(int i=0;i<(int)collection.Count;i++){object o=null;try{o=collection.Item(i);dynamic item=o;if(!String.Equals(Str(item.Path),expected.Id,StringComparison.OrdinalIgnoreCase))continue;var actual=Read(item,false);
        if(!String.Equals(actual.Name,expected.Name,StringComparison.OrdinalIgnoreCase)||!String.Equals(actual.Original,expected.Original,StringComparison.OrdinalIgnoreCase)||actual.Folder!=expected.Folder||actual.DeletedTime!=expected.DeletedTime)return "Запись корзины изменилась. Обновите список.";
        if(File.Exists(destination)||Directory.Exists(destination))return "Исходное имя уже занято; ничего не перезаписано.";
        item.InvokeVerb("undelete");issued=true;break;
      }finally{Release(o);}}
      if(!issued)return "Объект больше не найден в корзине.";
      for(int n=0;n<40;n++){if(expected.Folder?Directory.Exists(destination):File.Exists(destination))return null;Thread.Sleep(75);}
      return "Восстановление не подтверждено. Проверьте системную корзину.";
    }catch(Exception ex){return "Не удалось восстановить: "+ex.Message;}finally{Release(items);Release(folder);Release(shell);}
  }
 }
 public sealed class TrashWindow:Window {
  static SolidColorBrush B(string v){return (SolidColorBrush)new BrushConverter().ConvertFromString(v);}
  static readonly Brush Ink=B("#EEF0F4"),Sub=B("#A7AEBB"),Paper=B("#171B24"),PanelColor=B("#292F3D");
  List<DeletedItem> all=new List<DeletedItem>();ListView rows;TextBox search;TextBlock status,placeholder;Button restore,refresh;bool busy=false,closed=false,testMode;
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
  public TrashWindow(bool test){
    testMode=test;Title="WinDis — Корзина";Icon=Bin.TrashIcon;Width=1030;Height=690;MinWidth=720;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterScreen;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;Background=Paper;FontFamily=new FontFamily("Segoe UI");FontSize=13;Foreground=Ink;UseLayoutRounding=true;SnapsToDevicePixels=true;
    WindowChrome.SetWindowChrome(this,new WindowChrome {CaptionHeight=62,ResizeBorderThickness=new Thickness(7),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(20),UseAeroCaptionButtons=false});
    SourceInitialized+=delegate{try{int corner=2;DwmSetWindowAttribute(new WindowInteropHelper(this).Handle,33,ref corner,4);}catch{}};
    Grid layout=new Grid{Margin=new Thickness(10)};layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(65)});layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(61)});layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});layout.RowDefinitions.Add(new RowDefinition{Height=new GridLength(39)});
    DockPanel top=new DockPanel{LastChildFill=true};StackPanel traffic=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(11,0,16,0)};
    traffic.Children.Add(Traffic("#FF6058","Закрыть",delegate{Close();}));traffic.Children.Add(Traffic("#F7BE3C","Свернуть",delegate{WindowState=WindowState.Minimized;}));traffic.Children.Add(Traffic("#31C85C","Развернуть",delegate{WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}));DockPanel.SetDock(traffic,Dock.Left);top.Children.Add(traffic);
    StackPanel brand=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};brand.Children.Add(new Image{Source=Bin.TrashIcon,Width=40,Height=40,Margin=new Thickness(0,0,10,0)});brand.Children.Add(new TextBlock{Text="Корзина",Foreground=Ink,FontSize=22,FontWeight=FontWeights.Medium,VerticalAlignment=VerticalAlignment.Center});top.Children.Add(brand);layout.Children.Add(top);
    DockPanel tools=new DockPanel{Margin=new Thickness(8,5,8,7)};
    restore=Action("Восстановить",delegate{RestoreSelected();},true);restore.IsEnabled=false;DockPanel.SetDock(restore,Dock.Left);tools.Children.Add(restore);
    refresh=Action("Обновить",delegate{Load();},false);DockPanel.SetDock(refresh,Dock.Left);tools.Children.Add(refresh);
    var native=Action("Системная корзина ↗",delegate{if(!testMode)Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"shell:RecycleBinFolder"));},false);DockPanel.SetDock(native,Dock.Left);tools.Children.Add(native);
    Border sf=new Border{Width=240,Height=37,CornerRadius=new CornerRadius(12),Background=PanelColor,BorderBrush=B("#414A5A"),BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Right};
    Grid input=new Grid{Margin=new Thickness(12,1,7,1)};placeholder=new TextBlock{Text="Поиск по имени или пути",Foreground=Sub,VerticalAlignment=VerticalAlignment.Center,FontSize=12,IsHitTestVisible=false};input.Children.Add(placeholder);
    search=new TextBox{Background=Brushes.Transparent,Foreground=Ink,CaretBrush=Ink,BorderThickness=new Thickness(0),Padding=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center};search.TextChanged+=delegate{placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Filter();};input.Children.Add(search);sf.Child=input;tools.Children.Add(sf);Grid.SetRow(tools,1);layout.Children.Add(tools);
    rows=new ListView{Margin=new Thickness(8,3,8,0),Foreground=Ink,Background=Paper,BorderThickness=new Thickness(0),SelectionMode=SelectionMode.Extended,AlternationCount=2};
    rows.SetValue(VirtualizingPanel.IsVirtualizingProperty,true);rows.SetValue(VirtualizingPanel.VirtualizationModeProperty,VirtualizationMode.Recycling);rows.SetValue(ScrollViewer.CanContentScrollProperty,true);
    var rowStyle=new Style(typeof(ListViewItem));rowStyle.Setters.Add(new Setter(Control.ForegroundProperty,Ink));rowStyle.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));rowStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty,34.0));rowStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));rowStyle.Setters.Add(new Setter(Control.TemplateProperty,RowTemplate()));var alt=new Trigger{Property=ItemsControl.AlternationIndexProperty,Value=1};alt.Setters.Add(new Setter(Control.BackgroundProperty,B("#202530")));rowStyle.Triggers.Add(alt);rows.ItemContainerStyle=rowStyle;
    GridView columns=new GridView{AllowsColumnReorder=false};var headerStyle=new Style(typeof(GridViewColumnHeader));headerStyle.Setters.Add(new Setter(Control.ForegroundProperty,Sub));headerStyle.Setters.Add(new Setter(Control.BackgroundProperty,B("#202530")));headerStyle.Setters.Add(new Setter(Control.BorderBrushProperty,B("#303643")));headerStyle.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0,0,1,1)));headerStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Left));headerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,6,5,6)));headerStyle.Setters.Add(new Setter(Control.TemplateProperty,HeaderTemplate()));columns.ColumnHeaderContainerStyle=headerStyle;
    var dt=new DataTemplate();var stack=new FrameworkElementFactory(typeof(StackPanel));stack.SetValue(StackPanel.OrientationProperty,Orientation.Horizontal);var image=new FrameworkElementFactory(typeof(Image));image.SetValue(FrameworkElement.WidthProperty,24.0);image.SetValue(FrameworkElement.HeightProperty,24.0);image.SetValue(FrameworkElement.MarginProperty,new Thickness(4,0,9,0));image.SetBinding(Image.SourceProperty,new Binding("Icon"));stack.AppendChild(image);var txt=new FrameworkElementFactory(typeof(TextBlock));txt.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);txt.SetValue(TextBlock.ForegroundProperty,Ink);txt.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);txt.SetBinding(TextBlock.TextProperty,new Binding("Name"));txt.SetBinding(FrameworkElement.ToolTipProperty,new Binding("Name"));stack.AppendChild(txt);dt.VisualTree=stack;
    columns.Columns.Add(new GridViewColumn{Header="Имя",Width=280,CellTemplate=dt});var loc=new DataTemplate();var locationText=new FrameworkElementFactory(typeof(TextBlock));locationText.SetBinding(TextBlock.TextProperty,new Binding("Location"));locationText.SetBinding(FrameworkElement.ToolTipProperty,new Binding("Location"));locationText.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);locationText.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);loc.VisualTree=locationText;columns.Columns.Add(new GridViewColumn{Header="Исходная папка",Width=320,CellTemplate=loc});columns.Columns.Add(new GridViewColumn{Header="Удалён",Width=155,DisplayMemberBinding=new Binding("Date")});columns.Columns.Add(new GridViewColumn{Header="Размер",Width=90,DisplayMemberBinding=new Binding("Size")});rows.View=columns;
    rows.SizeChanged+=delegate{double w=rows.ActualWidth;if(w>550){columns.Columns[0].Width=Math.Max(170,(w-255)*.45);columns.Columns[1].Width=Math.Max(160,(w-255)*.55);}};
    rows.SelectionChanged+=delegate{Update();};Grid.SetRow(rows,2);layout.Children.Add(rows);
    status=new TextBlock{Text="Загрузка…",Foreground=Sub,FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(14,0,6,0),TextTrimming=TextTrimming.CharacterEllipsis};var foot=new Border{Child=status,BorderBrush=B("#303643"),BorderThickness=new Thickness(0,1,0,0)};Grid.SetRow(foot,3);layout.Children.Add(foot);
    Content=new Border{Child=layout,CornerRadius=new CornerRadius(20),BorderBrush=B("#39404C"),BorderThickness=new Thickness(1),Background=Paper};
    Closed+=delegate{closed=true;};Loaded+=delegate{if(!test)Load();};PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){Close();e.Handled=true;}else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){search.Focus();e.Handled=true;}else if(e.Key==Key.F5){Load();e.Handled=true;}};
  }
  Button Traffic(string color,string tip,Action action){var b=new Button{Width=22,Height=28,VerticalAlignment=VerticalAlignment.Center,ToolTip=tip,Background=B(color),BorderThickness=new Thickness(0)};var hit=new FrameworkElementFactory(typeof(Border));hit.SetValue(Border.BackgroundProperty,Brushes.Transparent);var shape=new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse));shape.SetValue(FrameworkElement.WidthProperty,12.0);shape.SetValue(FrameworkElement.HeightProperty,12.0);shape.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);shape.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);shape.SetBinding(System.Windows.Shapes.Shape.FillProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});hit.AppendChild(shape);b.Template=new ControlTemplate(typeof(Button)){VisualTree=hit};b.Click+=delegate{action();};WindowChrome.SetIsHitTestVisibleInChrome(b,true);return b;}
  Button Action(string label,Action action,bool primary){var b=new Button{Content=label,Padding=new Thickness(15,8,15,8),Background=B(primary?"#305D98":"#292F3D"),Foreground=Ink,BorderThickness=new Thickness(0),Height=37,Margin=new Thickness(0,0,9,0),VerticalAlignment=VerticalAlignment.Center};var border=new FrameworkElementFactory(typeof(Border),"Shade");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));border.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);presenter.SetBinding(FrameworkElement.MarginProperty,new Binding("Padding"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});border.AppendChild(presenter);var tpl=new ControlTemplate(typeof(Button)){VisualTree=border};var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,B(primary?"#386EB4":"#3B4657"),"Shade"));tpl.Triggers.Add(hover);var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};disabled.Setters.Add(new Setter(UIElement.OpacityProperty,0.42));tpl.Triggers.Add(disabled);b.Template=tpl;b.Click+=delegate{action();};return b;}
  static ControlTemplate HeaderTemplate(){var grid=new FrameworkElementFactory(typeof(Grid));var border=new FrameworkElementFactory(typeof(Border),"Shade");border.SetValue(Border.BackgroundProperty,B("#1C212B"));border.SetValue(Border.BorderBrushProperty,B("#303643"));border.SetValue(Border.BorderThicknessProperty,new Thickness(0,0,1,1));var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(FrameworkElement.MarginProperty,new Thickness(7,6,6,6));cp.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Left);cp.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(cp);grid.AppendChild(border);var thumb=new FrameworkElementFactory(typeof(Thumb),"PART_HeaderGripper");thumb.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Right);thumb.SetValue(FrameworkElement.WidthProperty,5.0);thumb.SetValue(FrameworkElement.CursorProperty,Cursors.SizeWE);var tb=new FrameworkElementFactory(typeof(Border));tb.SetValue(Border.BackgroundProperty,Brushes.Transparent);thumb.SetValue(Control.TemplateProperty,new ControlTemplate(typeof(Thumb)){VisualTree=tb});grid.AppendChild(thumb);return new ControlTemplate(typeof(GridViewColumnHeader)){VisualTree=grid};}
  static ControlTemplate RowTemplate(){var border=new FrameworkElementFactory(typeof(Border),"Shade");border.SetValue(Border.CornerRadiusProperty,new CornerRadius(7));border.SetValue(FrameworkElement.MarginProperty,new Thickness(1));border.SetBinding(Border.BackgroundProperty,new Binding("Background"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});var rp=new FrameworkElementFactory(typeof(GridViewRowPresenter));rp.SetBinding(GridViewRowPresenter.ContentProperty,new Binding("Content"){RelativeSource=new RelativeSource(RelativeSourceMode.TemplatedParent)});rp.SetBinding(GridViewRowPresenter.ColumnsProperty,new Binding("View.Columns"){RelativeSource=new RelativeSource(RelativeSourceMode.FindAncestor,typeof(ListView),1)});rp.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(rp);var tpl=new ControlTemplate(typeof(ListViewItem)){VisualTree=border};var select=new Trigger{Property=ListBoxItem.IsSelectedProperty,Value=true};select.Setters.Add(new Setter(Border.BackgroundProperty,B("#32588C"),"Shade"));tpl.Triggers.Add(select);return tpl;}
  void Filter(){if(rows==null)return;string q=search.Text.Trim();rows.ItemsSource=all.Where(r=>q.Length==0||r.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0||r.Original.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();Update();}
  void Update(){if(status==null)return;status.Text=rows.Items.Count+" объектов"+(rows.SelectedItems.Count>0?"  •  Выбрано: "+rows.SelectedItems.Count:"")+"    •    Восстановление возвращает объект в исходную папку.";restore.IsEnabled=!busy&&rows.SelectedItems.Count>0;refresh.IsEnabled=!busy;}
  void Load(){if(busy||testMode)return;busy=true;status.Text="Загрузка системной корзины…";restore.IsEnabled=refresh.IsEnabled=false;var thread=new Thread(delegate(){try{var r=Bin.List();Dispatcher.BeginInvoke(new Action(delegate{if(closed)return;all=r;busy=false;Filter();}));}catch(Exception ex){Dispatcher.BeginInvoke(new Action(delegate{if(closed)return;busy=false;Update();status.Text=ex.Message;}));}});thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();}
  void RestoreSelected(){if(busy||testMode)return;var selected=rows.SelectedItems.Cast<DeletedItem>().ToList();if(selected.Count==0)return;if(MessageBox.Show("Восстановить выбранные объекты ("+selected.Count+") в исходные папки?\nСуществующие файлы не будут перезаписаны.","WinDis — Корзина",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
    busy=true;status.Text="Восстановление…";restore.IsEnabled=refresh.IsEnabled=false;var worker=new Thread(delegate(){int done=0;var errors=new List<string>();foreach(var e in selected){string err=Bin.Restore(e);if(err==null)done++;else errors.Add(e.Name+": "+err);}List<DeletedItem> current=null;try{current=Bin.List();}catch{}Dispatcher.BeginInvoke(new Action(delegate{if(closed)return;busy=false;if(current!=null)all=current;Filter();if(errors.Count>0)MessageBox.Show("Восстановлено: "+done+" из "+selected.Count+"\n"+String.Join("\n",errors.Take(8)),"WinDis — Корзина",MessageBoxButton.OK,MessageBoxImage.Information);else status.Text="Восстановлено: "+done+" • "+rows.Items.Count+" объектов";}));});worker.SetApartmentState(ApartmentState.STA);worker.IsBackground=true;worker.Start();}
  public bool TestUI(List<DeletedItem> fixture){all=fixture;Filter();if(rows.Items.Count!=1)return false;search.Text="no-match";if(rows.Items.Count!=0)return false;search.Text="";rows.SelectedItems.Add(fixture[0]);if(rows.SelectedItems.Count!=1||!restore.IsEnabled)return false;UpdateLayout();var bm=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);bm.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bm));using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Trash-QA.png")))png.Save(fs);return true;}
 }
 public static class Program {
  [STAThread] public static int Main(string[] args){
    if(args.Length>0&&args[0]=="--self-test"){
      string p=Path.Combine(Path.GetTempPath(),"WinDis-Trash-QA-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);string name="WinDis synthetic "+Guid.NewGuid().ToString("N")+".txt",file=Path.Combine(p,name);File.WriteAllText(file,"WinDis disposable synthetic fixture");bool restored=false;
      try{
        FileSystem.DeleteFile(file,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
        if(File.Exists(file))return 2;List<DeletedItem> rows=null;for(int n=0;n<25;n++){rows=Bin.List(name,p);if(rows.Count==1)break;Thread.Sleep(100);}
        if(rows==null||rows.Count!=1){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Trash-QA.txt"),"Synthetic item lookup unavailable (no actual bin item was restored).");return 3;}
        var app=new Application();var win=new TrashWindow(true);win.ShowInTaskbar=false;bool ui=false;win.Loaded+=delegate{win.Dispatcher.BeginInvoke(new Action(delegate{try{ui=win.TestUI(rows);}finally{win.Close();}}),DispatcherPriority.ApplicationIdle);};app.Run(win);
        string error=Bin.Restore(rows[0]);restored=File.Exists(file)&&File.ReadAllText(file)=="WinDis disposable synthetic fixture";File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Trash-QA.txt"),"Synthetic item found="+(rows.Count==1)+"; date metadata="+(rows[0].DeletedTime!=DateTime.MinValue)+"; date displayed local="+rows[0].Date+"; size metadata="+rows[0].Bytes+"; UI search/select="+ui+"; restore confirmed="+restored+"; result="+(error??"ok")+"; no other bin item modified.");return ui&&restored&&error==null?0:4;
      }finally{if(File.Exists(file))File.Delete(file);if(Directory.Exists(p)&&Directory.GetFileSystemEntries(p).Length==0)Directory.Delete(p);}
    }
    var a=new Application();a.Run(new TrashWindow(false));return 0;
  }
 }
}
