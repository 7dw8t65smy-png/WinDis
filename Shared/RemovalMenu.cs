using System;
using System.IO;
using System.Diagnostics;
using System.Windows;

internal static class RemovalMenu
{
    internal const string Full = "Удалить приложение полностью…";
    internal const string Only = "Удалить ярлык";
    internal static readonly string Root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
        String.Equals(new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory).Name,"Icons",StringComparison.OrdinalIgnoreCase)?@"..\..":".."));
    internal static bool IsLink(string path){
        return !String.IsNullOrEmpty(path)&&(path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".url",StringComparison.OrdinalIgnoreCase));
    }
    internal static bool Candidate(string path){
        if(String.IsNullOrWhiteSpace(path)||path.IndexOfAny(new[]{'"','\n','\r'})>=0)return false;
        if(path.StartsWith(@"shell:AppsFolder\",StringComparison.OrdinalIgnoreCase))return true;
        if(!Path.IsPathRooted(path))return false;
        if(IsLink(path))return true;
        return path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
            &&!path.StartsWith(Root+"\\",StringComparison.OrdinalIgnoreCase)
            &&!path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool Open(string path,bool full,Action finished=null){
        try{
            if(String.IsNullOrWhiteSpace(path)||path.IndexOfAny(new[]{'"','\r','\n'})>=0||path.EndsWith("\\"))throw new IOException("Недопустимый путь.");
            var handler=Path.Combine(Root,"Trash","WinDis.Remove.exe");
            var arg=(full?"--full ":"--only ")+"\""+path+"\"";
            var p=Process.Start(new ProcessStartInfo(handler,arg){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(handler)});
            if(p==null)throw new IOException("Не удалось открыть окно удаления.");
            if(finished==null)p.Dispose();
            else{
                var ui=System.Windows.Threading.Dispatcher.CurrentDispatcher;
                p.Exited+=delegate{p.Dispose();if(!ui.HasShutdownStarted)ui.BeginInvoke(finished);};
                p.EnableRaisingEvents=true;
            }
            return true;
        }catch(Exception e){MessageBox.Show("Не удалось открыть удаление.\n"+e.Message,"WinDis");return false;}
    }
}
