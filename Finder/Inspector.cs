using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WinDis.Finder {
 public sealed partial class FinderWindow {
    readonly DispatcherTimer inspectorDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(110)};
    readonly StackPanel details=new StackPanel();
    Border inspector;
    int inspection;
    FileRow shownItem;
    int shownTags;
    bool ShowingDetails{get{return inspector!=null&&inspector.Visibility==Visibility.Visible;}}
    void AddInspector(Grid layout,DockPanel footer){
        var box=new ScrollViewer{Content=details,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        inspector=new Border{Child=box,Padding=new Thickness(14,10,10,12),Margin=new Thickness(6,5,1,7),
            HorizontalAlignment=HorizontalAlignment.Right,Background=B("#2A2A30"),BorderBrush=B("#414149"),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Visibility=Visibility.Collapsed};
        Grid.SetRow(inspector,2);Panel.SetZIndex(inspector,5);layout.Children.Add(inspector);
        var button=Tool("…","Сведения и просмотр (Ctrl+I)",ToggleInspector);
        button.Width=36;button.Height=30;
        var symbol=Label("\uE946",16,Sub,new Thickness());symbol.FontFamily=new FontFamily("Segoe Fluent Icons");button.Content=symbol;
        DockPanel.SetDock(button,Dock.Right);footer.Children.Insert(0,button);
        inspectorDelay.Tick+=delegate{inspectorDelay.Stop();Inspect();};
        SizeChanged+=delegate{if(ShowingDetails)FitInspector();};
        Closed+=delegate{inspection++;inspectorDelay.Stop();};
    }
    void FitInspector(){
        inspector.Width=Math.Max(216,Math.Min(296,ActualWidth*.229));
        bool room=ActualWidth>=728;
        browserArea.Margin=ShowingDetails&&room?new Thickness(0,0,inspector.Width+5,0):new Thickness();
    }
    void ToggleInspector(){
        bool open=!ShowingDetails;
        inspector.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        FitInspector();inspection++;inspectorDelay.Stop();details.Children.Clear();shownItem=null;
        if(!open)return;
        if(SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast){
            var t=new TranslateTransform();inspector.RenderTransform=t;
            t.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(14,0,TimeSpan.FromMilliseconds(165)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        Inspect();
    }
    void QueueInspector(){
        if(!ShowingDetails)return;
        if(selection.Count==1&&shownItem!=null&&selection.Contains(shownItem)&&shownTags==shownItem.TagMask&&!inspectorDelay.IsEnabled)return;
        inspection++;inspectorDelay.Stop();inspectorDelay.Start();
    }
    void Detail(string name,string value){
        if(String.IsNullOrEmpty(value)||value=="—")return;
        var line=new DockPanel{Margin=new Thickness(0,5,2,5)};
        var caption=Label(name,12,Sub,new Thickness(0,0,6,0));caption.Width=76;line.Children.Add(caption);
        var text=Label(value,12,Ink,new Thickness());text.TextAlignment=TextAlignment.Right;
        text.TextWrapping=TextWrapping.Wrap;text.ToolTip=value;line.Children.Add(text);
        details.Children.Add(line);
    }
    Button DetailAction(string title,Action handler){
        var b=new Button{Content=title,Foreground=Ink,Height=30,FontSize=12,Margin=new Thickness(0,7,3,0),
            Template=RoundTemplate(typeof(Button),10,false),Background=B("#414149"),BorderThickness=new Thickness(0)};
        b.Click+=delegate{handler();};details.Children.Add(b);return b;
    }
    async void Inspect(){
        int ticket=++inspection;
        if(!ShowingDetails)return;
        var item=shownItem=selection.Count==1?selection.First():null;
        shownTags=item==null?0:item.TagMask;
        details.Children.Clear();
        ((ScrollViewer)inspector.Child).ScrollToHome();
        var header=new DockPanel();
        var close=Tool("×","Скрыть сведения",ToggleInspector);close.Width=27;close.Height=25;
        DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
        var heading=Label("Сведения",14,Ink,new Thickness(1,3,0,0));heading.FontWeight=FontWeights.SemiBold;
        header.Children.Add(heading);details.Children.Add(header);
        var art=new Image{Source=item==null?FolderIcon:item.Icon,Width=122,Height=116,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.HighQuality);
        var hero=new Border{Height=135,Margin=new Thickness(0,4,4,3),Child=art,CornerRadius=new CornerRadius(10)};
        details.Children.Add(hero);
        string title=item!=null?item.DisplayName:selection.Count>0?"Выбрано  "+selection.Count:"Выберите объект";
        var label=Label(title,15,Ink,new Thickness(0,1,4,9));label.FontWeight=FontWeights.SemiBold;
        label.TextAlignment=TextAlignment.Center;label.ToolTip=title;details.Children.Add(label);
        details.Children.Add(new Border{Height=1,Background=B("#414149"),Margin=new Thickness(0,1,5,6)});
        if(item==null){
            var group=selection.Count==0?visibleRows.AsEnumerable():selection.AsEnumerable();
            int folders=0,files=0;double sum=0;
            foreach(var r in group){if(r.IsFolder||r.IsDrive)folders++;else{files++;sum+=r.Bytes;}}
            Detail("Папок",folders.ToString());Detail("Файлов",files.ToString());
            if(files>0)Detail("Файлы",sum>=1048576?(sum/1048576).ToString("0.#")+" МБ":Math.Ceiling(sum/1024)+" КБ");
            if(selection.Count>0)DetailAction("Копировать пути",CopyPathText);
            return;
        }
        Detail("Тип",item.Kind);Detail("Размер",item.Size);Detail("Изменён",item.Modified);
        Detail("Теги",item.TagCaption);
        var info=Label("",12,Sub,new Thickness(0,4,4,5));info.TextAlignment=TextAlignment.Center;details.Children.Add(info);
        DetailAction("Быстрый просмотр",QuickLook);DetailAction("Копировать путь",CopyPathText);
        if(!item.IsDrive)DetailAction("Теги…",ChooseTags);
        if(item.IsFolder||item.IsDrive||item.IsShortcut)return;
        await decodeGate.WaitAsync();
        try{
            if(ticket!=inspection)return;
            var content=await Task.Run(()=>ReadPreview(item,490));
            if(ticket!=inspection||!ShowingDetails)return;
            if(content.Picture!=null){art.Width=inspector.Width-40;art.Height=134;art.Source=content.Picture;}
            else if(!String.IsNullOrEmpty(content.Text)){
                var text=Label(content.Text.Substring(0,Math.Min(450,content.Text.Length)),11,Ink,new Thickness(11));
                text.TextWrapping=TextWrapping.Wrap;text.FontFamily=new FontFamily("Consolas");
                hero.Background=B("#1D1D21");hero.Child=text;
            }
            info.Text=content.Info??"";
        }catch{if(ticket==inspection)info.Text="Предпросмотр недоступен";}
        finally{decodeGate.Release();}
    }
 }
}
