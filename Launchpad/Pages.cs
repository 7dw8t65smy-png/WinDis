using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WinDis.Launchpad {
 public sealed partial class MainWindow {
   readonly Dictionary<Entry,Button> tiles=new Dictionary<Entry,Button>();
   readonly StackPanel pages=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Height=24};
   int page, pageCount, capacity, columns, wheel;
   double tileWidth;
   List<Entry> filtered;
   List<Entry> pageSource;
   string lastQuery,lastGroup;
   readonly TranslateTransform slide=new TranslateTransform();
   double InnerWidth{get{return Width-frame.Margin.Left-frame.Margin.Right;}}
   void SetupPages(Grid panel){
     Grid.SetRow(pages,4);panel.Children.Add(pages);
     grid.RenderTransform=slide;
     sc.PreviewMouseWheel+=(o,e)=>{
        if(pageCount<=1||sc.ScrollableHeight>1)return;
        e.Handled=true;
        if(Math.Sign(wheel)!=Math.Sign(e.Delta))wheel=0;
        wheel+=e.Delta;
        if(Math.Abs(wheel)<120)return;
        Turn(page-Math.Sign(wheel),false);
        wheel=0;
     };
     PreviewKeyDown+=(o,e)=>{
        if(e.Handled||pageCount<=1||Keyboard.Modifiers!=ModifierKeys.None)return;
        var step=e.Key==Key.PageDown?1:e.Key==Key.PageUp?-1:0;
        if(grid.IsKeyboardFocusWithin){
           if(e.Key==Key.Right&&grid.Children[grid.Children.Count-1].IsKeyboardFocusWithin)step=1;
           if(e.Key==Key.Left&&grid.Children[0].IsKeyboardFocusWithin)step=-1;
        }
        if(step==0)return;
        Turn(page+step,grid.IsKeyboardFocusWithin);
        e.Handled=true;
     };
   }
   void Turn(int next,bool moveFocus){
     if(next<0||next>=pageCount||next==page)return;
     bool forward=next>page;
     page=next;DrawGrid();
     if(moveFocus&&grid.Children.Count>0)grid.Children[forward?0:grid.Children.Count-1].Focus();
     else search.Focus();
     if(animated){
        var transition=new DoubleAnimation(forward?22:-22,0,TimeSpan.FromMilliseconds(168)){
          EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
        slide.BeginAnimation(TranslateTransform.XProperty,transition);
     }
   }
   void PageControls(){
     pages.Children.Clear();
     pages.Visibility=pageCount>1?Visibility.Visible:Visibility.Collapsed;
     if(pageCount<2)return;
     int first=Math.Max(0,Math.Min(page-4,pageCount-9));
     for(int i=first;i<Math.Min(pageCount,first+9);i++){
        int next=i;
        var mark=new Border{Width=i==page?16:7,Height=7,CornerRadius=new CornerRadius(4),
            Background=i==page?primary:B("#72DEECFF"),VerticalAlignment=VerticalAlignment.Center};
        var dot=MakeButton(mark,new Thickness(),24,23);
        dot.Focusable=false;
        dot.ToolTip="Страница "+(i+1)+" из "+pageCount;
        System.Windows.Automation.AutomationProperties.SetName(dot,(string)dot.ToolTip);
        dot.Click+=delegate{Turn(next,false);};
        pages.Children.Add(dot);
     }
   }
   void DrawGrid(){
     string q=search.Text.Trim();
     if(pageSource!=entries||lastQuery!=q||lastGroup!=category){
        if(pageSource!=entries)tiles.Clear();
        pageSource=entries;lastQuery=q;lastGroup=category;page=wheel=0;
        slide.BeginAnimation(TranslateTransform.XProperty,null);
        filtered=entries.Where(a=>q.Length==0?DefaultVisible(a)&&DiskCatalog.HasArtwork(a)&&(category=="Все"||Group(a)==category)
                    :a.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0)
            .OrderBy(a=>q.Length==0?Priority(a):0).ThenBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
     }
     grid.Children.Clear();
     ShowActions(q);
     double available=Math.Max(90,InnerWidth-58);
     columns=Math.Max(1,Math.Min(7,(int)(available/92)));
     double width=Math.Floor(available/columns)-6;
     double space=Height-frame.Margin.Top-frame.Margin.Bottom-130-grid.Children.Count*62;
     int rows=Math.Max(1,(int)((space-24)/107));
     if(filtered.Count<=columns*(int)(space/107))rows=Math.Max(1,(int)(space/107));
     capacity=columns*rows;
     if(width!=tileWidth||tiles.Count>capacity*2){tiles.Clear();tileWidth=width;}
     pageCount=(filtered.Count+capacity-1)/capacity;
     page=Math.Max(0,Math.Min(page,pageCount-1));
     var items=filtered.Skip(page*capacity).Take(capacity).ToList();
     selected=items.FirstOrDefault();
     foreach(var entry in items){
       Button button;
       if(!tiles.TryGetValue(entry,out button))tiles.Add(entry,button=MakeTile(entry));
       grid.Children.Add(button);
     }
     PageControls();
     count.Text=quick!=null?"":entries.Count==0?"Подготовка списка приложений…":filtered.Count==0?"Ничего не найдено":"";
     count.Visibility=count.Text==""?Visibility.Collapsed:Visibility.Visible;
     sc.ScrollToTop();
   }
   Button MakeTile(Entry entry){
       if(entry.Icon==null)DiskCatalog.SearchIcon(entry);
       StackPanel tile=new StackPanel{Width=tileWidth-4,HorizontalAlignment=HorizontalAlignment.Center};
       if(entry.Icon!=null){var icon=new Image{Source=entry.Icon,Width=64,Height=64,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0)};RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);var plate=Liquid.AppIcon(icon,entry.Name,64,Catalogue.IsOriginal(entry));plate.Margin=new Thickness(0,3,0,7);tile.Children.Add(plate);}else{var mono=new Border{Width=64,Height=64,CornerRadius=new CornerRadius(14),Background=B("#44768EAA"),Margin=new Thickness(0,3,0,7),HorizontalAlignment=HorizontalAlignment.Center,Child=new TextBlock{Text=entry.Name.Substring(0,Math.Min(2,entry.Name.Length)).ToUpperInvariant(),Foreground=primary,FontSize=26,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};tile.Children.Add(mono);}
       tile.Children.Add(new TextBlock{Text=entry.Name,Foreground=primary,FontSize=13.5,FontWeight=FontWeights.Medium,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,MaxHeight=21,Margin=new Thickness(3,0,3,0)});
       var button=MakeButton(tile,new Thickness(0),tileWidth,101);button.Margin=new Thickness(3,3,3,3);button.ToolTip=entry.Name;button.Tag=entry;Entry captured=entry;button.Click+=delegate{Open(captured);};
       var target=System.IO.Path.IsPathRooted(captured.Path)?captured.Path:@"shell:AppsFolder\"+captured.Path;
       if(RemovalMenu.Candidate(target)){
           var menu=new ContextMenu{Background=B("#FF292B31"),Foreground=primary,BorderBrush=Liquid.Edge,Padding=new Thickness(5)};
           menu.Opened+=delegate{removalMenuOpen=true;};
           menu.Closed+=delegate{removalMenuOpen=false;leftWasDown=(GetAsyncKeyState(1)&0x8000)!=0;};
           var open=new MenuItem{Header="Открыть"};open.Click+=delegate{Open(captured);};menu.Items.Add(open);
           Action<bool> remove=full=>{menu.IsOpen=false;if(RemovalMenu.Open(target,full,()=>{if(!closed)LoadAsync();}))RequestClose();};
           if(RemovalMenu.IsLink(target)){var only=new MenuItem{Header=RemovalMenu.Only};only.Click+=delegate{remove(false);};menu.Items.Add(only);}
           var allFiles=new MenuItem{Header=RemovalMenu.Full,Foreground=B("#FFFF8C8A")};
           allFiles.Click+=delegate{remove(true);};menu.Items.Add(allFiles);button.ContextMenu=menu;
       }
       return button;
   }
   bool CheckPages(){
     var seen=new HashSet<Entry>();
     for(int i=0;i<pageCount;i++){
        Turn(i,false);
        UpdateLayout();
        if(grid.Children.Count>capacity||sc.ScrollableHeight>1||selected!=filtered[i*capacity])return false;
        foreach(Button b in grid.Children)if(!seen.Add((Entry)b.Tag))return false;
     }
     Turn(0,false);
     return seen.Count==filtered.Count;
   }
 }
}
