using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

namespace WinDis.Finder {
 public sealed partial class FinderWindow {
    const int DefaultIconSize=79;
    // Legacy 96/120/144 DPI baseline cases use a fixed size, independent of user settings.
    int iconDimension=63,tint;
    static readonly string[] ColorsByName={"Голубой","Индиго","Сиреневый","Розовый","Оранжевый","Зелёный","Графит"};
    static readonly string[] FolderColors={"#4CC7F6","#7186FA","#BE6DE9","#F0699A","#FBAA4F","#48C68B","#87919D"};
    readonly string appearancePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinDis","Finder","appearance.v1.txt");
    bool testWindow;
    void ReadAppearance(){
        testWindow=Environment.GetCommandLineArgs().Any(x=>x=="--bench"||x.EndsWith("-test",StringComparison.Ordinal));
        if(testWindow)return;
        iconDimension=DefaultIconSize;
        try{
            if(!File.Exists(appearancePath))return;
            var options=File.ReadAllLines(appearancePath);int number;
            if(options.Length>0&&Int32.TryParse(options[0],out number))iconDimension=Math.Min(139,Math.Max(47,number));
            if(options.Length>1&&Int32.TryParse(options[1],out number)&&number>=0&&number<FolderColors.Length)tint=number;
            FolderIcon=TintedFolder(tint);
        }catch{}
    }
    void SaveAppearance(){
        if(testWindow)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(appearancePath));
            string temp=appearancePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllLines(temp,new[]{iconDimension.ToString(),tint.ToString()});
            if(File.Exists(appearancePath))File.Replace(temp,appearancePath,null);else File.Move(temp,appearancePath);
        }catch(IOException){status.Text="Не удалось сохранить вид";}catch(UnauthorizedAccessException){status.Text="Нет доступа к настройкам";}
    }
    static readonly System.Collections.Generic.Dictionary<string,ImageSource> stamped=new System.Collections.Generic.Dictionary<string,ImageSource>();
    public static ImageSource FolderArt(string name){
        if(String.IsNullOrEmpty(name))return FolderIcon;
        string glyph;
        switch(name.ToLowerInvariant()){
            case "downloads":case "загрузки":glyph="downloads";break;
            case "music":case "музыка":glyph="music";break;
            case "documents":case "документы":glyph="documents";break;
            case "videos":case "видео":glyph="videos";break;
            case "pictures":case "изображения":glyph="pictures";break;
            case "desktop":case "рабочий стол":glyph="desktop";break;
            case "applications":case "приложения":glyph="applications";break;
            default:return FolderIcon;
        }
        ImageSource img;if(stamped.TryGetValue(glyph,out img))return img;
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawImage(FolderIcon,new Rect(0,0,100,100));
            var art=Geometry.Parse(GlyphPath(glyph));
            dc.PushTransform(new TranslateTransform(33,41));
            dc.PushTransform(new ScaleTransform(1.43,1.43));
            dc.PushTransform(new TranslateTransform(0,1.05));
            dc.DrawGeometry(null,new Pen(B("#38FFFFFF"),1.8){LineJoin=PenLineJoin.Round},art);
            dc.Pop();
            dc.DrawGeometry(null,new Pen(B("#50200E42"),1.9){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},art);
            dc.Pop();dc.Pop();
        }
        drawing.Freeze();img=new DrawingImage(drawing);img.Freeze();stamped[glyph]=img;return img;
    }
    static ImageSource TintedFolder(int value){
        if(value==0)return StandardFolder;
        var col=(Color)ColorConverter.ConvertFromString(FolderColors[value]);
        Color light=Color.FromRgb((byte)(col.R*.69+78),(byte)(col.G*.69+78),(byte)(col.B*.69+78));
        Color deep=Color.FromRgb((byte)(col.R*.88),(byte)(col.G*.84),(byte)(col.B*.92));
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,100,100));
            dc.DrawGeometry(new LinearGradientBrush(light,deep,90),null,Geometry.Parse("M 5,82 L 5,21 Q 5,15 11,15 L 29,15 Q 32,15 35,18 L 39,22 Q 42,25 45,25 L 89,25 Q 95,25 95,31 L 95,82 Z"));
            dc.DrawRoundedRectangle(B("#AAFBFBFB"),null,new Rect(9,27,82,21),4,4);
            dc.DrawRoundedRectangle(Brushes.White,null,new Rect(8,30,84,21),4,4);
            dc.DrawRoundedRectangle(new LinearGradientBrush(light,deep,90),null,new Rect(5,32,90,54),6,6);
            dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(95,255,255,255),Color.FromArgb(0,255,255,255),90),null,new Rect(6,32,88,8),4,4);
        }
        drawing.Freeze();var icon=new DrawingImage(drawing);icon.Freeze();return icon;
    }
    void ConfigureTiles(){
   var tileStyle=new Style(typeof(ListBoxItem));tileStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));tileStyle.Setters.Add(new Setter(FrameworkElement.WidthProperty,iconDimension+29.0));tileStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty,iconDimension+37.0));tileStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(4)));tileStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Center));tileStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty,VerticalAlignment.Center));tileStyle.Setters.Add(new Setter(Control.TemplateProperty,RoundTemplate(typeof(ListBoxItem),10,true)));tiles.ItemContainerStyle=tileStyle;tiles.Resources[typeof(ScrollBar)]=QuietScroll();
   var tileData=new DataTemplate();var tileStack=new FrameworkElementFactory(typeof(StackPanel));tileStack.SetValue(FrameworkElement.WidthProperty,iconDimension+25.0);
   var ti=new FrameworkElementFactory(typeof(Image));ti.SetValue(FrameworkElement.WidthProperty,(double)iconDimension);ti.SetValue(FrameworkElement.HeightProperty,(double)iconDimension);ti.SetValue(FrameworkElement.MarginProperty,new Thickness(0,1,0,1));ti.SetValue(RenderOptions.BitmapScalingModeProperty,BitmapScalingMode.HighQuality);ti.SetBinding(Image.SourceProperty,new Binding("Icon"));var iconLayer=new FrameworkElementFactory(typeof(Grid));iconLayer.AppendChild(ti);iconLayer.AppendChild(BadgeVisual(true));tileStack.AppendChild(iconLayer);
   var tt=new FrameworkElementFactory(typeof(TextBlock));tt.SetBinding(TextBlock.TextProperty,new Binding("DisplayName"));tt.SetBinding(FrameworkElement.ToolTipProperty,new Binding("Name"));tt.SetValue(TextBlock.TextAlignmentProperty,TextAlignment.Center);tt.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);tt.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);tt.SetValue(FrameworkElement.HeightProperty,32.0);tt.SetValue(TextBlock.LineHeightProperty,16.0);tt.SetValue(TextBlock.LineStackingStrategyProperty,LineStackingStrategy.BlockLineHeight);tt.SetValue(TextBlock.FontSizeProperty,12.0);tileStack.AppendChild(tt);tileData.VisualTree=tileStack;tiles.ItemTemplate=tileData;
    }
    void ApplyStyle(int dimension,int color,bool persist){
        if(color!=tint){
            tint=color;FolderIcon=TintedFolder(color);stamped.Clear();HighlightFavorites();
            foreach(var row in full)row.UpdateFolder();DrawTabs();
        }
        dimension=Math.Max(47,Math.Min(139,dimension));
        if(iconDimension!=dimension){
            iconDimension=dimension;
            ConfigureTiles();ShowTiles();
        }
        if(ShowingDetails){shownItem=null;QueueInspector();}
        if(persist)SaveAppearance();
    }
    void AdjustSize(int by){
        if(!iconView)SetView(true);
        ApplyStyle(iconDimension+by,tint,true);
    }
    static Button SheetButton(string text,Action action,bool primary=false){
        var b=new Button{Content=text,Width=112,Height=33,FontSize=13,Cursor=Cursors.Hand,
            Foreground=Ink,Template=RoundTemplate(typeof(Button),12,false),Background=primary?Accent:B("#434348")};
        b.Click+=delegate{action();};return b;
    }
    Window Sheet(string title,double width,double height,out StackPanel stack){
        var w=new Window{Title=title,Owner=this,Width=width,Height=height,ShowInTaskbar=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Foreground=Ink,
            FontFamily=FontFamily};
        stack=new StackPanel{Margin=new Thickness(23,16,23,14)};
        var caption=Label(title,18,Ink,new Thickness(0,0,0,12));caption.FontWeight=FontWeights.SemiBold;
        caption.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){if(e.LeftButton==MouseButtonState.Pressed)w.DragMove();};
        stack.Children.Add(caption);
        var frame=new Border{Child=stack,Background=Liquid.Panel,BorderBrush=Liquid.Edge,CornerRadius=new CornerRadius(22),BorderThickness=new Thickness(1)};
        w.Content=frame;w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;w.Close();}};
        w.Loaded+=delegate{Liquid.Pop(frame);};return w;
    }
    void Appearance(){
        int nextTint=tint;
        StackPanel stack;var win=Sheet("Вид папок",420,342,out stack);
        var preview=new Image{Source=FolderIcon,Width=89,Height=89,Margin=new Thickness(0,0,0,7)};
        stack.Children.Add(preview);
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        stack.Children.Add(row);
        var size=Label("",13,Sub,new Thickness(2,14,0,1));stack.Children.Add(size);
        var slider=new Slider{Minimum=47,Maximum=139,TickFrequency=4,IsSnapToTickEnabled=true,
            Value=iconDimension,Margin=new Thickness(0,6,0,15)};
        Action show=()=>{
            int dimension=(int)slider.Value;
            size.Text="Размер значков   "+dimension+" пт";preview.Source=TintedFolder(nextTint);
            preview.RenderTransformOrigin=new Point(.5,.5);
            preview.RenderTransform=new ScaleTransform(.54+.46*dimension/139.0,.54+.46*dimension/139.0);
            for(int j=0;j<row.Children.Count;j++)((Button)row.Children[j]).Background=j==nextTint?B("#7B7B83"):Brushes.Transparent;
        };
        for(int i=0;i<FolderColors.Length;i++){
            int index=i;
            var colorButton=new Button{Content=new System.Windows.Shapes.Ellipse{Width=22,Height=22,Fill=B(FolderColors[i])},
                Template=RoundTemplate(typeof(Button),16,false),Height=32,Width=32,Margin=new Thickness(4,0,4,0),
                ToolTip=ColorsByName[i],Cursor=Cursors.Hand};
            colorButton.Click+=delegate{nextTint=index;show();};row.Children.Add(colorButton);
        }
        slider.ValueChanged+=delegate{show();};stack.Children.Add(slider);
        var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var reset=SheetButton("Стандартный",()=>{slider.Value=DefaultIconSize;nextTint=0;show();});controls.Children.Add(reset);
        var cancel=SheetButton("Отменить",win.Close);cancel.Margin=new Thickness(8,0,8,0);controls.Children.Add(cancel);
        var apply=SheetButton("Готово",()=>{ApplyStyle((int)slider.Value,nextTint,true);win.Close();},true);
        apply.IsDefault=true;controls.Children.Add(apply);stack.Children.Add(controls);show();win.ShowDialog();
    }
 }
}
