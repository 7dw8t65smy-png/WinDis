using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class DesktopIcons {
    bool stacks;
    string openStack;
    readonly string stacksFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"stacks.flag");
    static string CategoryFor(Entry e){
        if(e.Computer||e.Trash||e.Folder)return null;
        if(e.App)return "Приложения";
        switch(Path.GetExtension(e.Path).ToLowerInvariant()){
            case ".lnk":case ".url":return "Ярлыки";
            case ".jpg":case ".jpeg":case ".png":case ".webp":case ".gif":case ".bmp":case ".heic":case ".tiff":case ".svg":return "Изображения";
            case ".wav":case ".mp3":case ".flac":case ".ogg":case ".aac":case ".m4a":return "Музыка";
            case ".mp4":case ".avi":case ".mkv":case ".webm":case ".mov":return "Видео";
            case ".zip":case ".rar":case ".tar":case ".gz":case ".7z":return "Архивы";
            case ".pdf":return "PDF";
            case ".doc":case ".docx":case ".rtf":case ".pptx":case ".xlsx":case ".md":case ".txt":case ".csv":case ".odt":return "Документы";
            default:return "Другие файлы";
        }
    }
    IEnumerable<Entry> DesktopEntries(){
        if(!stacks)return GetEntries();
        var result=new List<Entry>();
        foreach(var group in GetEntries().GroupBy(CategoryFor)){
            if(group.Key==null||group.Count()<2){result.AddRange(group);continue;}
            string key="stack:"+group.Key;
            var files=group.ToList();
            result.Add(new Entry{Key=key,Path=key,Art="folder",Stack=files,
                Name=(openStack==key?"▾ ":"")+group.Key+" · "+files.Count});
            if(openStack==key)result.AddRange(files);
        }
        return result;
    }
    void ChangeStacks(bool enabled){
        if(!fixture)try{
            if(enabled)File.WriteAllText(stacksFile,"1");else if(File.Exists(stacksFile))File.Delete(stacksFile);
        }catch{System.Media.SystemSounds.Exclamation.Play();return;}
        stacks=enabled;openStack=null;signature="";Refresh();
    }
    void ToggleStack(Entry entry){
        openStack=openStack==entry.Key?null:entry.Key;
        signature="";Refresh();
    }
    void StackChoice(ContextMenu m){
        var item=new MenuItem{Header="Группировать в стопки",IsCheckable=true,IsChecked=stacks};
        item.Click+=delegate{m.IsOpen=false;ChangeStacks(item.IsChecked);};m.Items.Add(item);
        if(openStack!=null)Menu(m,"Свернуть все стопки",()=>{openStack=null;signature="";Refresh();});
    }
    Grid StackGlyph(Entry e){
        var layer=new Grid{Width=82,Height=80,Margin=new Thickness(0,0,0,4)};
        for(int i=2;i>=0;i--){
            var face=new Border{Width=58,Height=58,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1),
                BorderBrush=Liquid.Edge,Background=i==0?Liquid.Panel:Liquid.Rail,
                RenderTransformOrigin=new Point(.5,.8),
                RenderTransform=new RotateTransform(i==0?0:i==1?-12:12)};
            if(i==0)face.Child=new Image{Source=Graphic(e.Stack[0]),Width=46,Height=46};
            layer.Children.Add(face);
        }
        return layer;
    }
    Border WireStack(Border b,Entry entry){
        var m=new ContextMenu{PlacementTarget=b};
        Menu(m,entry.Key==openStack?"Свернуть стопку":"Развернуть стопку",()=>ToggleStack(entry));
        Menu(m,"Открыть папку рабочего стола",()=>Launch(Path.Combine(root,"Finder","WinDisFinder.exe"),"\""+dirs[0]+"\""));
        Menu(m,"Отключить стопки",()=>ChangeStacks(false));
        m.Opened+=delegate{menuOpen=true;};m.Closed+=delegate{menuOpen=false;};
        WireSelection(b,entry,m);WinDisMenuTheme.Apply(m,true);b.ContextMenu=m;
        return b;
    }
    void CheckStacks(){
        var original=GetEntries().Select(e=>e.Key).OrderBy(k=>k).ToArray();
        ChangeStacks(true);
        var group=DesktopEntries().First(e=>e.Stack!=null);
        if(group.Stack.Count<2||group.Stack.Any(e=>!File.Exists(e.Path)))throw new Exception("Invalid stack");
        if(selectionTiles[group.Key].ContextMenu.Items.OfType<MenuItem>().Any(item=>item.Header as string==RemovalMenu.Full))throw new Exception("Stack removal exposed");
        ToggleStack(group);
        if(!group.Stack.All(e=>DesktopEntries().Any(item=>item.Key==e.Key)))throw new Exception("Stack expansion");
        ToggleStack(group);ChangeStacks(false);
        if(!DesktopEntries().Select(e=>e.Key).OrderBy(k=>k).SequenceEqual(original))throw new Exception("Stack round trip");
    }
}
