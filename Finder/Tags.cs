using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Data;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace WinDis.Finder {
 public sealed partial class FinderWindow {
    // Per-user path labels. Never write into a document, its alternate streams or its folder.
    static readonly string[] TagNames={"Красный","Оранжевый","Жёлтый","Зелёный","Синий","Фиолетовый","Серый"};
    static readonly string[] TagColors={"#FF5B56","#FF9C34","#FFD437","#36CB68","#429BFF","#BF80F8","#A2A2AA"};
    static readonly ImageSource[] Badges=new ImageSource[128];
    static ImageSource Badge(int mask){
        if(mask<=0||mask>127)return null;
        if(Badges[mask]!=null)return Badges[mask];
        var g=new DrawingGroup();
        using(var dc=g.Open()){
            var pen=new Pen(Paper,1.3);
            int x=6;
            for(int n=0;n<TagNames.Length;n++)if((mask&(1<<n))!=0){
                dc.DrawEllipse(B(TagColors[n]),pen,new Point(x,6),5.4,5.4);x+=8;
            }
        }
        var image=new DrawingImage(g);image.Freeze();Badges[mask]=image;return image;
    }
    static FrameworkElementFactory BadgeVisual(bool tile){
        var mark=new FrameworkElementFactory(typeof(Image));
        mark.SetBinding(Image.SourceProperty,new Binding("TagImage"));
        mark.SetBinding(FrameworkElement.ToolTipProperty,new Binding("TagCaption"));
        mark.SetValue(FrameworkElement.HeightProperty,13.0);
        mark.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Right);
        mark.SetValue(FrameworkElement.VerticalAlignmentProperty,tile?VerticalAlignment.Bottom:VerticalAlignment.Center);
        mark.SetValue(FrameworkElement.MarginProperty,tile?new Thickness(0,0,9,5):new Thickness(0,0,5,0));
        return mark;
    }
    readonly List<Button> tagButtons=new List<Button>();
    string tagFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WinDis","Finder","tags.v1.tsv");
    int filterTag;
    DateTime tagsChanged=DateTime.MinValue;
    Dictionary<string,int> tags=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
    static Dictionary<string,int> LoadTags(string filename){
        var map=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(filename))return map;
        foreach(string line in File.ReadLines(filename)){
            string[] fields=line.Split('\t');int mask;
            if(fields.Length!=2||!Int32.TryParse(fields[0],out mask)||mask<=0||mask>127)continue;
            try{map[Encoding.UTF8.GetString(Convert.FromBase64String(fields[1]))]=mask;}catch(FormatException){}
        }
        return map;
    }
    int Mask(string file){int result;return tags.TryGetValue(file,out result)?result:0;}
    void SyncTags(bool refresh){
        try{
            DateTime stamp=File.GetLastWriteTimeUtc(tagFile);
            if(refresh&&stamp==tagsChanged)return;
            if(stamp!=tagsChanged){tags=LoadTags(tagFile);tagsChanged=stamp;}
            foreach(var r in full)r.TagMask=Mask(r.Path);
            if(refresh)Filter();
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static ImageSource TagImageFor(int mask){return Badge(mask);}
    public static string DescribeTags(int mask){
        return String.Join(", ",TagNames.Where((name,index)=>(mask&(1<<index))!=0));
    }
    void ChangeTags(string[] paths,int bit,bool set,string movedTo=null){
        if(paths.Length==0)return;
        try{
            using(var gate=new Mutex(false,@"Local\WinDis.Finder.Tags.v1")){
                bool held=false;
                try{
                    try{held=gate.WaitOne(350);}catch(AbandonedMutexException){held=true;}
                    if(!held)throw new IOException("Повторите через секунду");
                    tags=LoadTags(tagFile);
                    if(movedTo!=null){
                        string from=paths[0],prefix=from+Path.DirectorySeparatorChar;
                        var moved=tags.Where(e=>String.Equals(e.Key,from,StringComparison.OrdinalIgnoreCase)||e.Key.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).ToArray();
                        if(moved.Length==0)return;
                        foreach(var entry in moved)tags.Remove(entry.Key);
                        foreach(var entry in moved)tags[movedTo+entry.Key.Substring(from.Length)]=entry.Value;
                    }else foreach(var f in paths){
                        int mask=bit==0?0:set?Mask(f)|bit:Mask(f)&~bit;
                        if(mask==0)tags.Remove(f);else tags[f]=mask;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(tagFile));
                    string next=tagFile+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try{
                        File.WriteAllLines(next,tags.Select(p=>p.Value+"\t"+Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Key))));
                        if(File.Exists(tagFile))File.Replace(next,tagFile,null);else File.Move(next,tagFile);
                    }finally{if(File.Exists(next))File.Delete(next);}
                }finally{if(held)gate.ReleaseMutex();}
            }
            tagsChanged=DateTime.MinValue;SyncTags(true);
        }catch(Exception e){status.Text="Не удалось записать теги. "+e.Message;}
    }
    void SelectTag(int bit){
        SetTagFilter(filterTag==bit?0:bit);
        page=0;Filter();
    }
    void SetTagFilter(int value){
        filterTag=value;
        for(int i=0;i<tagButtons.Count;i++){
            tagButtons[i].Background=(1<<i)==filterTag?B("#60616B"):Brushes.Transparent;
            tagButtons[i].Opacity=filterTag==0||filterTag==(1<<i)?1:.55;
        }
    }
    void TagBar(Panel sidebar){
        sidebar.Children.Add(Label("ТЕГИ В ПАПКЕ",11,Sub,new Thickness(11,17,0,4)));
        var strip=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        for(int i=0;i<TagNames.Length;i++){
            int bit=1<<i;
            var dot=new Image{Source=Badge(bit),Width=14,Height=14};
            var button=new Button{Content=dot,Width=23,Height=26,Cursor=System.Windows.Input.Cursors.Hand,
                ToolTip=TagNames[i]+" · фильтр в этой папке",BorderThickness=new Thickness(0),Padding=new Thickness(0),
                Template=RoundTemplate(typeof(Button),8,false),Background=Brushes.Transparent};
            System.Windows.Automation.AutomationProperties.SetName(button,TagNames[i]);
            button.Click+=delegate{SelectTag(bit);};
            tagButtons.Add(button);strip.Children.Add(button);
        }
        sidebar.Children.Add(strip);
    }
    void ChooseTags(){
        string[] paths=SelectedPaths();if(paths.Length==0)return;
        var menu=DarkMenu();
        for(int i=0;i<TagNames.Length;i++){
            int bit=1<<i;
            bool present=paths.All(f=>(Mask(f)&bit)!=0);
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(new Image{Source=Badge(bit),Width=14,Height=14});
            row.Children.Add(Label(TagNames[i],14,Ink,new Thickness(9,0,0,0)));
            var item=new MenuItem{Header=row,IsChecked=present};
            item.Click+=delegate{ChangeTags(paths,bit,!present);};menu.Items.Add(item);
        }
        var clear=new MenuItem{Header="Снять все теги"};
        clear.Click+=delegate{ChangeTags(paths,0,false);};menu.Items.Add(DarkSeparator());menu.Items.Add(clear);
        menu.PlacementTarget=ActiveSelector();menu.Placement=PlacementMode.MousePoint;menu.IsOpen=true;
    }
    async System.Threading.Tasks.Task<bool> CheckTags(string root){
        string original=tagFile;
        tagFile=Path.Combine(Path.GetTempPath(),"WinDis-tags-"+Guid.NewGuid().ToString("N")+".tsv");
        try{
            string a=Path.Combine(root,"B.txt"),b=Path.Combine(root,"A folder");
            ChangeTags(new[]{a,b},1,true);ChangeTags(new[]{a},16,true);
            if(Mask(a)!=17||Mask(b)!=1||LoadTags(tagFile).Count!=2)return false;
            SelectTag(16);if(visibleRows.Count!=1||visibleRows[0].TagImage==null)return false;
            SelectTag(16);if(visibleRows.Count!=2)return false;
            search.Text="#красный";if(visibleRows.Count!=2)return false;search.Clear();
            ChangeTags(new[]{a,b},0,false);
            await System.Threading.Tasks.Task.Yield();
            return Mask(a)==0&&LoadTags(tagFile).Count==0&&File.ReadAllText(a)=="fixture";
        }finally{
            if(File.Exists(tagFile))File.Delete(tagFile);
            tagFile=original;tagsChanged=DateTime.MinValue;SyncTags(false);
        }
    }
 }
}
