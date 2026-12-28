using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
[assembly:AssemblyTitle("WinDis")]
[assembly:AssemblyProduct("WinDis")]
[assembly:AssemblyVersion("5.0.2.0")]
static class Launcher {
    static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    static bool Running(string path) {
        foreach(var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))) {
            using(p)try{if(String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return true;}catch{}
        }
        return false;
    }
    [STAThread] static int Main(string[] args) {
        try {
            string target=Path.Combine(root,"ControlCenter","WinDis.ControlCenter.exe");
            string startup=Path.Combine(root,"Start.vbs");
            if(!File.Exists(target)||!File.Exists(startup))throw new FileNotFoundException("Проверьте целостность папки WinDis.");
            if(Array.IndexOf(args,"--check")>=0)return 0;
            bool active=File.Exists(Path.Combine(root,"State","original.json"));
            if(!active){
                var choice=MessageBox.Show("Включить WinDis для текущего пользователя?\n\nWinDis изменит обои и оформление рабочего стола, добавит автозапуск, скроет основную панель задач и назначит клавишу Windows для поиска приложений. На рабочем столе появится ярлык восстановления.\n\nДа — включить. Нет — только посмотреть настройки.",
                    "WinDis",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2);
                if(choice==DialogResult.Cancel)return 0;
                if(choice==DialogResult.Yes){
                    var host=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"PowerShell","7","pwsh.exe");
                    if(!File.Exists(host))host=Path.Combine(Environment.SystemDirectory,"WindowsPowerShell","v1.0","powershell.exe");
                    var task=new ProcessStartInfo(host,"-NoProfile -NonInteractive -File \""+Path.Combine(root,"Activate-WinDis.ps1")+"\""){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
                    using(var activation=Process.Start(task)){
                        string error=activation.StandardError.ReadToEnd();
                        activation.WaitForExit();
                        if(activation.ExitCode!=0)throw new InvalidOperationException("Не удалось включить WinDis. Проверьте раздел установки в README.\n\n"+error.Substring(0,Math.Min(420,error.Length)));
                    }
                }
            }
            if(active &&
                 (!Running(Path.Combine(root,"Desktop","WinDisTopBar.exe"))||!Running(Path.Combine(root,"Dock","WinDis.Dock.exe")))) {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"wscript.exe"),"\""+startup+"\""){WorkingDirectory=root, UseShellExecute=false});
            }
            Process.Start(new ProcessStartInfo(target,"--settings --category=desktop"){WorkingDirectory=Path.GetDirectoryName(target),UseShellExecute=false});
            return 0;
        }catch(Exception e){
            if(Array.IndexOf(args,"--check")<0)MessageBox.Show(e.Message,"WinDis",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 1;
        }
    }
}
