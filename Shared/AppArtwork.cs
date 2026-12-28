using System;
using System.IO;

// The Shell catalog exposes raw app IDs. Dock pins use their shell:AppsFolder addresses.
internal static class AppArtwork {
    internal const string Prefix=@"shell:AppsFolder\";
    internal const string Player="Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic";
    internal const string Calculator="Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";

    internal static string Raw(string value){
        if(String.IsNullOrEmpty(value))return null;
        return value.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase)?value.Substring(Prefix.Length):value;
    }
    internal static bool IsPlayer(string value){
        return String.Equals(Raw(value),Player,StringComparison.OrdinalIgnoreCase);
    }
    internal static string PlayerFromImage(string path){
        if(String.IsNullOrWhiteSpace(path))return null;
        try{
            if(!String.Equals(Path.GetFileName(path),"Microsoft.Media.Player.exe",StringComparison.OrdinalIgnoreCase))return null;
            var package=new DirectoryInfo(Path.GetDirectoryName(path));
            if(package.Name.StartsWith("Microsoft.ZuneMusic_",StringComparison.OrdinalIgnoreCase)
              && package.Name.EndsWith("_8wekyb3d8bbwe",StringComparison.OrdinalIgnoreCase)
              && package.Parent!=null && package.Parent.Name.Equals("WindowsApps",StringComparison.OrdinalIgnoreCase))return Player;
        }catch(ArgumentException){}
        return null;
    }
    internal static string Asset(string value){
        string app=Raw(value);
        if(String.IsNullOrEmpty(app))return null;
        if(IsPlayer(app)||PlayerFromImage(app)!=null)return "music";
        if(String.Equals(app,Calculator,StringComparison.OrdinalIgnoreCase))return "calculator";
        if(String.Equals(app,"Microsoft.Windows.Photos_8wekyb3d8bbwe!App",StringComparison.OrdinalIgnoreCase))return "photos";
        if(String.Equals(app,"Microsoft.WindowsTerminal_8wekyb3d8bbwe!App",StringComparison.OrdinalIgnoreCase))return "terminal";
        return null;
    }
}
