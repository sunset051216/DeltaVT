using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Reflection;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
[assembly: AssemblyTitle("DeltaVT")]
[assembly: AssemblyVersion("2.1.1.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

partial class Mode {
 static Window w;
 static bool live, choice, test, firmware;
 static bool? saved;
 static string target;
 static string sys=Environment.SystemDirectory;
 static string Run(string file,string args){
  var info=new ProcessStartInfo(Path.Combine(sys,file),args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
  using(var p=Process.Start(info)){
   string output=p.StandardOutput.ReadToEnd();
   p.WaitForExit();
   if(p.ExitCode!=0)throw new Exception(file+" 执行失败，错误码 "+p.ExitCode+"。请检查管理员权限。");
   return output;
  }
 }
 static bool? Parse(string manager,string loader){
  if(Regex.IsMatch(manager,@"(?im)^\s*bootsequence\s+"))throw new Exception("已存在一次性启动安排。请完成该次启动后再试。");
  var id=Regex.Match(manager,@"(?im)^\s*default\s+(\{[0-9a-f-]{36}\})\s*$");
  Guid guid;
  if(!id.Success || !Guid.TryParse(id.Groups[1].Value,out guid) ||
     !Regex.IsMatch(loader,@"(?im)^\S+\s+"+Regex.Escape(id.Groups[1].Value)+@"\s*$"))
    throw new Exception("无法核对默认 Windows 启动项。");
  if(target!=null && target!=id.Groups[1].Value)throw new Exception("默认启动项已更换，请重新打开软件。");
  target=id.Groups[1].Value;
  if(!Regex.IsMatch(loader,@"(?im)^\s*osdevice\s+partition="+Regex.Escape(Path.GetPathRoot(sys).TrimEnd('\\'))+@"\s*$") ||
     !Regex.IsMatch(loader,@"(?im)^\s*path\s+\\Windows\\system32\\winload\.efi\s*$"))
    throw new Exception("默认启动项与本机 Windows 不匹配，已停止操作。");
  if(!Regex.IsMatch(loader,@"(?im)^\s*hypervisorlaunchtype\b"))return null;
  var m=Regex.Match(loader,@"(?im)^\s*hypervisorlaunchtype\s+(Auto|Off)\s*$");
  if(!m.Success)throw new Exception("无法识别默认启动项的 Hyper-V 设置。");
  return m.Groups[1].Value.ToLowerInvariant()=="off";
 }
 static bool? Read(){return Parse(Run("bcdedit.exe","/enum {bootmgr} /v"),Run("bcdedit.exe","/enum {default} /v"));}
 static bool RunningGame(){
  using(var q=new ManagementObjectSearcher("SELECT HypervisorPresent FROM Win32_ComputerSystem"))
   foreach(ManagementObject pc in q.Get())return !(bool)pc["HypervisorPresent"];
  throw new Exception("无法读取虚拟化状态。");
 }
 static bool FirmwareEnabled(){
  using(var q=new ManagementObjectSearcher("SELECT VirtualizationFirmwareEnabled FROM Win32_Processor"))
   foreach(ManagementObject cpu in q.Get())return (bool)cpu["VirtualizationFirmwareEnabled"];
  throw new Exception("无法读取固件虚拟化状态。");
 }
 static void CheckDisk(){
  using(var q=new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftVolumeEncryption","SELECT ProtectionStatus, ConversionStatus FROM Win32_EncryptableVolume WHERE DriveLetter='"+Path.GetPathRoot(sys).TrimEnd('\\')+"'"))
   foreach(ManagementObject disk in q.Get())if((uint)disk["ProtectionStatus"]==0 && (uint)disk["ConversionStatus"]==0)return;
  throw new Exception("未能确认系统盘已完全解密。为避免触发恢复密钥提示，已停止修改。");
 }
 static string Label(bool game){return game?"游戏模式":"开发模式";}
 static Button B(string id){return (Button)w.FindName(id);}
 static TextBlock T(string id){return (TextBlock)w.FindName(id);}
 static Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
 static void Card(string name,bool selected){
  B(name).Background=ColorOf(selected?"#EDF5FF":"#FFFFFF");
  B(name).BorderBrush=ColorOf(selected?"#1265ED":"#DDE3EB");
  T(name.Substring(0,1)).Text=selected?"已选择":"";
 }
 static void Select(bool game){
  choice=game;
  T("Now").Text=live?"监控程序未运行":"监控程序运行中";
  T("Next").Text=saved.HasValue?Label(saved.Value):"系统默认";
  Card("Game",game);Card("Dev",!game);
  T("Hint").Text=game?"游戏模式会停用 WSL2、Docker 和依赖 Hyper-V 的安全保护。仅建议在确认有虚拟化冲突时使用。":"允许 Hyper-V 自动启动，供 WSL2 和 Docker 使用。三角洲行动可能再次提示虚拟化冲突。";
  B("Apply").IsEnabled=choice!=saved || saved!=live;
  B("Apply").Content=choice!=saved?"设为默认"+Label(game):saved!=live?"重启应用设置":"设置已生效";
  if(!firmware && game){
   T("Hint").Text="未检测到固件虚拟化支持。请先检查 BIOS 中的 Intel VT-x 或 AMD SVM，再重新打开软件。";
   B("Apply").Content="请先检查 BIOS";
   B("Apply").IsEnabled=false;
  }
 }
 static string Command(bool? game){
  if(!game.HasValue)return "/deletevalue "+target+" hypervisorlaunchtype";
  return "/set "+target+" hypervisorlaunchtype "+(game.Value?"off":"auto");
 }
 static void EnsureUnchanged(){
  if(Read()!=saved)throw new Exception("启动设置已更改，请重新打开软件。");
 }
 static void Apply(){
  if(test)return;
  try{
   EnsureUnchanged();
   if(!B("Apply").IsEnabled)return;
   if(choice!=saved){
    if(MessageBox.Show(w,"将"+Label(choice)+"设为默认模式？\n\n"+T("Hint").Text+"\n\n设置会一直保留，直到你再次切换。","确认保存",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
    CheckDisk();
    EnsureUnchanged();
    BackupFirst();
    Run("bcdedit.exe",Command(choice));
    saved=Read();
    if(saved!=choice)throw new Exception("保存后的启动项未通过验证，请重新打开窗口核对。");
    Select(choice);Refresh();
    if(live==choice){MessageBox.Show(w,"已保存。当前状态与所选模式一致。","DeltaVT");return;}
   }
   if(MessageBox.Show(w,"现在重启以应用"+Label(choice)+"？\n\n请先保存所有工作。选择“否”可稍后手动重启。","确认重启",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
    EnsureUnchanged();
    Run("shutdown.exe","/r /t 0");
   }
  }catch(Exception e){MessageBox.Show(w,e.Message,"操作未完成",MessageBoxButton.OK,MessageBoxImage.Warning);}
 }
 static void Motion(Button b){
  if(!SystemParameters.ClientAreaAnimation)return;
  var s=new ScaleTransform();b.RenderTransform=s;
  Action<double> scale=v=>{var a=new DoubleAnimation(v,TimeSpan.FromMilliseconds(110));s.BeginAnimation(ScaleTransform.ScaleXProperty,a);s.BeginAnimation(ScaleTransform.ScaleYProperty,a);};
  b.MouseEnter+=(o,e)=>scale(1.012);b.MouseLeave+=(o,e)=>scale(1);
  b.PreviewMouseLeftButtonDown+=(o,e)=>scale(.98);b.PreviewMouseLeftButtonUp+=(o,e)=>scale(1.012);
 }
 static void Reject(string manager,string loader){
  try{Parse(manager,loader);}catch(Exception){return;}
  throw new Exception("Unexpected acceptance: "+loader);
 }
 static void Verify(){
  firmware=true;
  const string id="{abcd1234-1234-1234-1234-123456789abc}";
  string manager="default "+id+"\r\n";
  string loader="identifier "+id+"\r\nosdevice partition="+Path.GetPathRoot(sys).TrimEnd('\\')+"\r\npath \\Windows\\system32\\winload.efi\r\n";
  if(Parse(manager,loader)!=null)throw new Exception("system default");
  Reject(manager+"bootsequence {test}",loader);
  Reject(manager,loader.Replace("winload.efi","winload.exe"));
  Reject(manager,loader.Replace("partition=","vhd="));
  Reject(manager,loader.Replace(id,"{another}"));
  Reject(manager,loader+"hypervisorlaunchtype unknown");
  Reject("",loader);
  foreach(bool a in new[]{true,false})foreach(bool b in new[]{true,false}){
   live=a;saved=b;Select(b);
   if(B("Apply").IsEnabled!=(a!=b))throw new Exception("state");
   B(b?"Dev":"Game").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(choice==b||!B("Apply").IsEnabled)throw new Exception("select");
   if(Parse(manager,loader+"hypervisorlaunchtype "+(b?"Off":"Auto"))!=b ||
      Command(b)!="/set "+id+" hypervisorlaunchtype "+(b?"off":"auto"))throw new Exception("parse");
  }
  firmware=false;Select(true);
  if(B("Apply").IsEnabled)throw new Exception("firmware");
  firmware=true;live=false;saved=false;Select(true);
  ExtraTests();
  w.Show();w.UpdateLayout();
  Snapshot("test.png");
  Page(1);Snapshot("delta.png");
  Page(2);Snapshot("games.png");
  w.Hide();
  tray.ContextMenuStrip.Items[0].PerformClick();
  if(!w.IsVisible)throw new Exception("restore window");
  w.Close();
 }
 static void Snapshot(string path){
  w.UpdateLayout();
  var panel=(FrameworkElement)w.FindName("Panel");
  var bmp=new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth*2),(int)Math.Ceiling(panel.ActualHeight*2),192,192,PixelFormats.Pbgra32);
  bmp.Render(panel);
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
  using(var f=File.Create(path))png.Save(f);
 }
 [STAThread] static int Main(string[] args){
  test=args.Length==1&&args[0]=="--test";
  try{
   if(!test&&!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)){
    using(var child=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--managed"){UseShellExecute=true,Verb="runas"})){
     child.WaitForExit();
     if(child.ExitCode==21)InstallUpdate();
     return 0;
    }
   }
   var app=new Application();
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))w=(Window)XamlReader.Load(stream);
   B("Game").Click+=(o,e)=>Select(true);B("Dev").Click+=(o,e)=>Select(false);B("Apply").Click+=(o,e)=>Apply();
   foreach(string id in new[]{"Game","Dev","Apply"})Motion(B(id));
   using(var icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("Mode.ico")){
    var image=new IconBitmapDecoder(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames;
    ((Image)w.FindName("Brand")).Source=image[image.Count-1];
   }
   Bind();
   if(test){Verify();return 0;}
   live=RunningGame();firmware=!live || FirmwareEnabled();saved=Read();Select(saved.HasValue?saved.Value:live);
   StartTools(args.Length==1 && args[0]=="--managed");
   if(SystemParameters.ClientAreaAnimation){
    var panel=(FrameworkElement)w.FindName("Panel");
    panel.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)));
    bool closing=false;
    w.Closing+=(o,e)=>{if(closing||!w.IsVisible)return;e.Cancel=true;closing=true;var fade=new DoubleAnimation(0,TimeSpan.FromMilliseconds(120));fade.Completed+=(x,y)=>w.Close();panel.BeginAnimation(UIElement.OpacityProperty,fade);};
   }
   app.Run(w);return updating?21:0;
  }catch(Exception ex){
   if(test)File.WriteAllText("test-error.txt",ex.ToString());
   else if(!(ex is System.ComponentModel.Win32Exception && ((System.ComponentModel.Win32Exception)ex).NativeErrorCode==1223))MessageBox.Show(ex.Message,"DeltaVT 操作未完成");
   return 1;
  }
 }
}
