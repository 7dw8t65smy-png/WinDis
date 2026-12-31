using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Button=System.Windows.Controls.Button;
using Image=System.Windows.Controls.Image;
using ContextMenu=System.Windows.Controls.ContextMenu;
using MenuItem=System.Windows.Controls.MenuItem;
using HorizontalAlignment=System.Windows.HorizontalAlignment;

public partial class TopBar {
 ContextMenu currentMenu;
 readonly System.Collections.Generic.List<Button> menus=new System.Collections.Generic.List<Button>();
 TextBlock battery;
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr h,int cmd);
 static readonly uint finderAction=RegisterWindowMessage("WinDis.Finder.View.v5");
 void CloseMenus(ContextMenu except){
   foreach(var m in new[]{brandMenu,layoutMenu,currentMenu})if(m!=null&&m!=except)m.IsOpen=false;
 }
 void Toggle(Button button,ContextMenu menu){
   if(menu.IsOpen){menu.IsOpen=false;return;}
   CloseMenus(menu);currentMenu=menu;menu.PlacementTarget=button;menu.IsOpen=true;
 }
 void SetBrand(Button b){
   string p=Path.Combine(root,"assets","brand","WinDis-256.png");
   if(File.Exists(p)){
    var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.UriSource=new Uri(p);bitmap.DecodePixelWidth=128;bitmap.EndInit();bitmap.Freeze();
    var logo=new Image{Source=bitmap,Width=20,Height=20};
    RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);b.Content=logo;
    b.Padding=new Thickness(7,0,7,0);b.ToolTip="WinDis";System.Windows.Automation.AutomationProperties.SetName(b,"WinDis");
   }
 }
 void MenuGroup(StackPanel row,string name,string[] labels,Action[] actions,bool bold=false){
   var b=MakeButton(name,null);
   b.Content=new BarCaption(name,15,bold?FontWeights.Bold:FontWeights.Medium,Color.FromRgb(12,16,24));
   b.Padding=new Thickness(9,0,9,0);
   System.Windows.Automation.AutomationProperties.SetName(b,name);
   var menu=new ContextMenu();
   for(int i=0;i<labels.Length;i++)Item(menu,labels[i],actions[i]);
   WinDisMenuTheme.Apply(menu,false);AttachDismissal(menu,b);menus.Add(b);
   b.Click+=delegate{Toggle(b,menu);};
   b.MouseEnter+=delegate{if(currentMenu!=null&&currentMenu.IsOpen&&currentMenu!=menu)Toggle(b,menu);};
   row.Children.Add(b);
 }
 void Folder(string path){
   if(!Directory.Exists(path)){System.Media.SystemSounds.Exclamation.Play();return;}
   Launch(Path.Combine(root,"Finder","WinDisFinder.exe"),"\""+path+"\"");
 }
 IntPtr FindWindowForMenu(){
   IntPtr candidate=IntPtr.Zero,active=GetForegroundWindow();
   foreach(var p in Process.GetProcessesByName("WinDisFinder")){
     using(p)try{
       if(!String.Equals(p.MainModule.FileName,Path.Combine(root,"Finder","WinDisFinder.exe"),StringComparison.OrdinalIgnoreCase))continue;
       IntPtr h=p.MainWindowHandle;
       if(h==IntPtr.Zero)continue;
       if(h==active||h==lastLayoutForeground)return h;
       if(candidate==IntPtr.Zero||IsIconic(candidate))candidate=h;
     }catch{}
   }
   return candidate;
 }
 void FindCommand(int n){
   IntPtr h=FindWindowForMenu();
   if(h==IntPtr.Zero){
     if(n==8||n==11||n==16||n==18)return;
     if(n==2||n==3||n==4||n==1||n>=12&&n<=14||n==19)Launch(Path.Combine(root,"Finder","WinDisFinder.exe"),"--view-"+n);
     else OpenFiles();
     return;
   }
   if(n==8){ShowWindowAsync(h,6);return;}
   if(IsIconic(h))ShowWindowAsync(h,9);SetForegroundWindow(h);
   if(n>0)PostMessage(h,finderAction,(IntPtr)n,IntPtr.Zero);
 }
 void BuildMenus(StackPanel left){
   MenuGroup(left,"Finder",new[]{"Открыть Finder","Новое окно","Настройки WinDis"},new Action[]{()=>FindCommand(0),OpenComputer,OpenSettings},true);
   MenuGroup(left,"Файл",new[]{"Новое окно Finder","Новая вкладка    Ctrl+T","Новая папка…","Переименовать…","Быстрый просмотр    Пробел","Документы","Загрузки","Корзина"},new Action[]{OpenFiles,()=>FindCommand(15),()=>FindCommand(17),()=>FindCommand(18),()=>FindCommand(11),()=>Folder(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),()=>Folder(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")),()=>Launch(Path.Combine(root,"Trash","WinDis.Trash.exe"),null)});
   MenuGroup(left,"Правка",new[]{"Выбрать всё в Finder","Снять выделение","Найти в папке…"},new Action[]{()=>FindCommand(5),()=>FindCommand(6),()=>FindCommand(4)});
   MenuGroup(left,"Вид",new[]{"Значки","Список","Настроить вид…    Ctrl+J","Обновить Finder","Выровнять значки рабочего стола","Изменить виджеты…"},new Action[]{()=>FindCommand(1),()=>FindCommand(2),()=>FindCommand(19),()=>FindCommand(7),()=>DesktopCommand("--align"),()=>DesktopCommand("--widgets")});
   MenuGroup(left,"Переход",new[]{"Назад","Вперёд","Перейти к папке…","Домой","Рабочий стол","Мой компьютер","Приложения"},new Action[]{()=>FindCommand(9),()=>FindCommand(10),()=>FindCommand(3),()=>Folder(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),()=>Folder(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),OpenComputer,OpenLaunchpad});
   MenuGroup(left,"Окно",new[]{"Обзор окон    Ctrl+Alt+M","Свернуть Finder","Показать Finder","Левая половина экрана","Правая половина экрана","По центру","Следующая вкладка","Закрыть вкладку","Запущенные приложения"},new Action[]{OpenOverview,()=>FindCommand(8),()=>FindCommand(0),()=>FindCommand(12),()=>FindCommand(13),()=>FindCommand(14),()=>FindCommand(20),()=>FindCommand(16),OpenTray});
   MenuGroup(left,"Справка",new[]{"Руководство WinDis","О системе"},new Action[]{()=>Launch("notepad.exe","\""+Path.Combine(root,"README.md")+"\""),()=>Launch("ms-settings:about",null)});
 }
 void Fit(double width){
   int n=width<670?1:width<790?3:width<940?5:7;
   for(int i=0;i<menus.Count;i++)menus[i].Visibility=i<n?Visibility.Visible:Visibility.Collapsed;
 }
 void StatusStrip(StackPanel row){
   var power=MakeButton("",()=>Launch("ms-settings:batterysaver",null));
   battery=new TextBlock{FontFamily=new FontFamily("Segoe Fluent Icons"),FontSize=19,Foreground=White};
   power.Content=battery;power.Padding=new Thickness(6,0,6,0);power.Height=26;
   row.Children.Add(power);UpdatePower();
   var search=GlyphButton("Быстрый поиск  ·  Ctrl+Alt+Пробел","search",OpenSpotlight);
   row.Children.Add(search);
   row.Children.Add(GlyphButton("Пункт управления","control",()=>Companion("ControlCenter","WinDis.ControlCenter.exe","ms-settings:")));
 }
 void UpdatePower(){
   if(battery==null)return;
   var b=(Button)battery.Parent;
   try{
     var power=SystemInformation.PowerStatus;
     float level=power.BatteryLifePercent;
     if(power.BatteryChargeStatus==BatteryChargeStatus.Unknown||(power.BatteryChargeStatus&BatteryChargeStatus.NoSystemBattery)!=0||level<0||level>1){b.Visibility=Visibility.Collapsed;return;}
     b.Visibility=Visibility.Visible;
     battery.Text=char.ConvertFromUtf32((power.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online?0xE85A:0xE850)+Math.Min(9,(int)(level*10)));
     b.ToolTip="Батарея · "+Math.Round(level*100)+"%";
   }catch{b.Visibility=Visibility.Collapsed;}
 }
}
