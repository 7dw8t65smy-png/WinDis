using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinDis.Finder {
 public sealed partial class FinderWindow {
    static bool ValidName(string leaf){
        if(String.IsNullOrWhiteSpace(leaf)||leaf.Length>255||leaf.EndsWith(".")||leaf.EndsWith(" ")||
           leaf.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return false;
        string stem=leaf.Split('.')[0].TrimEnd().ToUpperInvariant();
        if(new[]{"CON","AUX","PRN","NUL","CONIN$","CONOUT$"}.Contains(stem))return false;
        if(stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&Char.IsDigit(stem[3]))return false;
        return true;
    }
    static string Mapped(string original,string from,string to){
        if(String.IsNullOrEmpty(original))return original;
        if(String.Equals(original,from,StringComparison.OrdinalIgnoreCase))return to;
        string prefix=from+Path.DirectorySeparatorChar;
        return original.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)?to+original.Substring(from.Length):original;
    }
    void MoveReferences(string from,string target){
        var all=folderTabs.Concat(closedTabs);
        foreach(var t in all){
            t.Folder=Mapped(t.Folder,from,target);
            t.History=t.History.Select(p=>Mapped(p,from,target)).ToList();
            t.Selected=new System.Collections.Generic.HashSet<string>(t.Selected.Select(p=>Mapped(p,from,target)),StringComparer.OrdinalIgnoreCase);
        }
        for(int i=0;i<history.Count;i++)history[i]=Mapped(history[i],from,target);
        if(!testWindow)ChangeTags(new[]{from},0,false,target);
        DrawTabs();
    }
    static string ChangeNameOnDisk(string parent,FileRow item,string leaf){
        if(!ValidName(leaf))throw new IOException("Недопустимое имя файла или папки");
        if(!Directory.Exists(parent))throw new DirectoryNotFoundException("Папка больше недоступна");
        string target=Path.Combine(parent,leaf);
        if(item!=null&&String.Equals(item.Path,target,StringComparison.Ordinal))return target;
        if(item!=null&&(item.IsDrive||!String.Equals(Path.GetDirectoryName(item.Path).TrimEnd('\\'),parent.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Объект не в текущей папке");
        if((File.Exists(target)||Directory.Exists(target))&&(item==null||!String.Equals(item.Path,target,StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Это имя уже занято");
        if(item==null)Directory.CreateDirectory(target);
        else if(item.IsFolder)Directory.Move(item.Path,target);
        else File.Move(item.Path,target);
        return target;
    }
    void NameDialog(bool rename){
        if(operationPending||String.IsNullOrEmpty(current)||current==Files.Computer||fileDragging)return;
        var item=rename&&selection.Count==1?selection.First():null;
        if(rename&&(item==null||item.IsDrive))return;
        string parent=current;
        string leaf=rename?item.DisplayName:"Новая папка";
        StackPanel stack;var win=Sheet(rename?"Переименовать":"Новая папка",435,206,out stack);
        var input=new TextBox{Text=leaf,Foreground=Ink,CaretBrush=Ink,Background=B("#46464B"),FontSize=15,
            Height=37,Padding=new Thickness(9,5,9,5),BorderBrush=Accent,BorderThickness=new Thickness(1),MaxLength=255,
            VerticalContentAlignment=VerticalAlignment.Center};
        stack.Children.Add(input);
        var error=Label("",12,B("#FFFF8C89"),new Thickness(0,7,0,10));error.Height=29;error.TextWrapping=TextWrapping.Wrap;
        stack.Children.Add(error);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=SheetButton("Отменить",win.Close);cancel.Margin=new Thickness(0,0,9,0);
        var apply=SheetButton(rename?"Сохранить":"Создать",()=>{},true);
        apply.IsDefault=true;
        apply.Click+=async delegate{
            if(operationPending||current!=parent)return;
            string proposed=input.Text.Trim();
            if(item!=null&&item.IsShortcut)proposed+=Path.GetExtension(item.Name);
            if(!ValidName(proposed)){error.Text="Проверьте имя и специальные символы";return;}
            if(item!=null&&!item.IsFolder&&!String.Equals(Path.GetExtension(item.Name),Path.GetExtension(proposed),StringComparison.OrdinalIgnoreCase)){
                if(MessageBox.Show(win,"Изменить расширение файла? Файл может открываться в другой программе.","WinDis Finder",
                    MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            }
            cancel.IsEnabled=apply.IsEnabled=input.IsEnabled=false;operationPending=true;
            try{
                string target=await Task.Run(()=>ChangeNameOnDisk(parent,item,proposed));
                if(rename&&item.Path!=target)MoveReferences(item.Path,target);
                if(win.IsVisible)win.Close();
                if(IsLoaded&&current==parent)Navigate(parent,false,-1,null,null,target);
            }catch(Exception e){error.Text=e.Message;error.ToolTip=e.Message;}
            finally{operationPending=false;cancel.IsEnabled=apply.IsEnabled=input.IsEnabled=true;}
        };
        actions.Children.Add(cancel);actions.Children.Add(apply);stack.Children.Add(actions);
        win.Loaded+=delegate{input.Focus();input.Select(0,rename&&!item.IsFolder&&!item.IsShortcut?Path.GetFileNameWithoutExtension(leaf).Length:leaf.Length);};
        win.ShowDialog();
    }
    async Task ExerciseNames(string root){
        if(ValidName("NUL.txt")||ValidName(@"..\escape")||ValidName("a:b")||ValidName("folder."))throw new Exception("name validation");
        string folder=ChangeNameOnDisk(root,null,"Новая папка");
        bool collision=false;
        try{ChangeNameOnDisk(root,null,"Новая папка");}catch(IOException){collision=true;}
        if(!collision)throw new Exception("duplicate folder");
        Navigate(root,false,-1,null,null,folder);
        await WaitForTab(()=>selection.Count==1&&selection.First().Path==folder,"created folder");
        string target=ChangeNameOnDisk(root,selection.First(),"Новое имя");
        if(Directory.Exists(folder)||!Directory.Exists(target))throw new Exception("rename");
    }
 }
}
