using System;
using System.Management;
using System.Windows;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

partial class Mode {
 static Forms.NotifyIcon tray;
 static bool? secure,tpm,vbs;
 static string OriginalKey {get{return @"SOFTWARE\DeltaVT\Original\"+target;}}
 static string Encode(bool? mode){return !mode.HasValue?"Default":mode.Value?"Off":"Auto";}
 static bool? Decode(string value){
  switch(value){case "Default":return null;case "Off":return true;case "Auto":return false;}
  throw new Exception("备份值无效，已停止操作。");
 }
 static string Original(){
  using(var k=Registry.LocalMachine.OpenSubKey(OriginalKey)){
   if(k==null)return null;
   var value=k.GetValue("Launch") as string;
   Decode(value);
   return value;
  }
 }
 static void BackupFirst(){
  if(Original()!=null)return;
  using(var k=Registry.LocalMachine.CreateSubKey(OriginalKey))k.SetValue("Launch",Encode(saved));
  if(Original()!=Encode(saved))throw new Exception("未能验证原配置备份，已停止修改。");
 }
 static void Restore(){
  if(test)return;
  try{
   EnsureUnchanged();
   var prior=Decode(Original());
   if(prior==saved)return;
   if(MessageBox.Show(w,"恢复首次备份的设置 "+Encode(prior)+"？\n恢复 Off 会停用依赖虚拟化的安全保护及 WSL2。保存后请手动重启。","恢复原配置",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
   CheckDisk();EnsureUnchanged();
   Run("bcdedit.exe",Command(prior));
   saved=Read();
   if(saved!=prior)throw new Exception("未通过恢复校验，请核对启动项。");
   Select(saved.HasValue?saved.Value:live);Refresh();Page(0);
   MessageBox.Show(w,"原配置已恢复。请保存工作并手动重启。");
  }catch(Exception e){MessageBox.Show(w,e.Message,"恢复未完成");}
 }
 static bool? Probe(Func<bool?> query){
  try{return query();}
  catch(ManagementException){return null;}
  catch(UnauthorizedAccessException){return null;}
  catch(System.Runtime.InteropServices.COMException){return null;}
 }
 static bool? Tpm(){
  using(var q=new ManagementObjectSearcher(@"root\CIMV2\Security\MicrosoftTpm","SELECT SpecVersion,IsEnabled_InitialValue,IsActivated_InitialValue FROM Win32_Tpm"))
   foreach(ManagementObject row in q.Get()){
    if(row["SpecVersion"]==null||row["IsEnabled_InitialValue"]==null||row["IsActivated_InitialValue"]==null)return null;
    return ((string)row["SpecVersion"]).Split(',')[0].Trim()=="2.0" && (bool)row["IsEnabled_InitialValue"] && (bool)row["IsActivated_InitialValue"];
   }
  return null;
 }
 static bool? Vbs(){
  using(var q=new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard","SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard"))
   foreach(ManagementObject row in q.Get())if(row["VirtualizationBasedSecurityStatus"]!=null)return (uint)row["VirtualizationBasedSecurityStatus"]==2;
  return null;
 }
 static string State(bool? b){return b.HasValue?(b.Value?"已启用":"未启用"):"待核实";}
 static void Refresh(){
  string old=test?"Auto":Original();
  T("Backup").Text=old==null?"首次修改前自动备份":"已备份原配置  ·  "+old;
  B("Restore").IsEnabled=old!=null&&Decode(old)!=saved;
  T("Result").Text=!firmware?"先检查 BIOS 虚拟化":live?"未发现监控程序占用迹象":saved==true?"已设置游戏模式，请先重启验证":"可能存在 Hyper-V 冲突";
  T("Advice").Text=!firmware?"在任务管理器的 CPU 页面确认虚拟化状态，按厂商说明检查 Intel VT-x 或 AMD SVM。":live?"若仍有弹窗，先退出模拟器或沙盒，再按腾讯指引核对 VT-d 或 IOMMU。无需重复关闭 Hyper-V。":"如果游戏提示虚拟化未开启或被占用，可重启对照测试。仅凭监控程序运行无法确定原因。";
  T("Facts").Text="CPU 虚拟化  "+(firmware?"可用":"待核实")+"     VBS  "+State(vbs)+"\nWindows 监控程序  "+(live?"未运行":"运行中");
  B("Fix").IsEnabled=firmware&&!live;
  B("Fix").Content=!firmware?"请先核对固件设置":live?"无需切换":saved==true?"确认重启":"切换到游戏模式";
  T("Secure").Text="TPM 2.0  "+State(tpm)+"     安全启动  "+State(secure);
  string result=tpm==false||secure==false?"存在未启用项":tpm==null||secure==null?"信息不全，请手动核实":"两项检查通过";
  T("Val").Text=result+"。遇到 VAN 9001 或 9003 时请核对 TPM 和安全启动，其他限制请按具体错误码排查。";
  T("War").Text=result+"。战区要求 TPM 2.0 和安全启动，切换 Hyper-V 无法替代这两项设置。";
 }
 static void Page(int index){
  T("Heading").Text=new[]{"启动模式","三角洲行动","游戏检查"}[index];
  for(int i=0;i<3;i++){
   var tab=B(new[]{"Home","Delta","Compat"}[i]);
   tab.Background=ColorOf(i==index?"#DFE9FF":"#F4F7FC");
   tab.Foreground=ColorOf(i==index?"#1146C7":"#405774");tab.BorderBrush=tab.Background;
   var view=(FrameworkElement)w.FindName(new[]{"Modes","Guide","Checks"}[i]);
   view.Visibility=i==index?Visibility.Visible:Visibility.Collapsed;
   if(i==index&&!test&&SystemParameters.ClientAreaAnimation)view.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(155)));
  }
 }
 static void Bind(){
  B("Home").Click+=(o,e)=>Page(0);B("Delta").Click+=(o,e)=>Page(1);B("Compat").Click+=(o,e)=>Page(2);
  B("Restore").Click+=(o,e)=>Restore();
  B("Fix").Click+=(o,e)=>{Select(true);Apply();};
  B("Tray").Click+=(o,e)=>{if(!test)w.Hide();};
  foreach(var id in new[]{"Home","Delta","Compat","Restore","Tray","Fix","Update"})Motion(B(id));
  Page(0);
 }
 static void ShowMain(){w.Show();w.WindowState=WindowState.Normal;w.Activate();}
 static void Switch(bool game){ShowMain();Page(0);Select(game);Apply();}
 static void StartTools(bool managed){
  secure=Probe(()=>{var value=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State","UEFISecureBootEnabled",null);return value is int?(bool?)((int)value==1):null;});
  tpm=Probe(Tpm);vbs=Probe(Vbs);Refresh();
  CreateTray();
  B("Update").Click+=(o,e)=>CheckUpdate(managed,true);
  w.Loaded+=(o,e)=>CheckUpdate(managed,false);
 }
 static void CreateTray(){
  var menu=new Forms.ContextMenuStrip();
  menu.Items.Add("打开 DeltaVT",null,(o,e)=>ShowMain());
  menu.Items.Add("游戏模式",null,(o,e)=>Switch(true));
  menu.Items.Add("开发模式",null,(o,e)=>Switch(false));
  menu.Items.Add("退出",null,(o,e)=>w.Close());
  tray=new Forms.NotifyIcon{Text="DeltaVT "+current.ToString(3),Icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath),ContextMenuStrip=menu,Visible=true};
  tray.DoubleClick+=(o,e)=>ShowMain();
  w.Closed+=(o,e)=>{tray.Dispose();menu.Dispose();};
 }
 static void ExtraTests(){
  foreach(var value in new bool?[]{true,false,null})if(Decode(Encode(value))!=value)throw new Exception("backup");
  if(Command(null)!="/deletevalue "+target+" hypervisorlaunchtype")throw new Exception("reset");
  foreach(bool active in new[]{true,false})foreach(bool vt in new[]{true,false}){
   live=!active;firmware=vt;Refresh();
   if(B("Fix").IsEnabled!=(active&&vt))throw new Exception("diagnosis");
  }
  live=false;firmware=true;secure=true;tpm=null;Refresh();
  if(!T("Val").Text.Contains("信息不全"))throw new Exception("unknown");
  tpm=false;Refresh();if(!T("War").Text.Contains("未启用"))throw new Exception("TPM");
  tpm=true;vbs=true;Refresh();B("Update").Content="v"+current.ToString(3)+" · 检查更新";
  if(!T("War").Text.Contains("通过"))throw new Exception("requirements");
  CreateTray();
  if(!tray.Visible||tray.ContextMenuStrip.Items.Count!=4)throw new Exception("tray");
  UpdateTests();
 }
}
