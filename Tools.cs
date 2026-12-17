using System;
using System.Management;
using System.Windows;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

partial class Mode {
 static Forms.NotifyIcon tray;
 static bool? secure,tpm;
 static DiagnosticPanel diagnostic;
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
 static string State(bool? b){return b.HasValue?(b.Value?"已启用":"未启用"):"待核实";}
 static void Refresh(){
  string old=test?"Auto":Original();
  T("Backup").Text=old==null?"首次修改前自动备份":"已备份原配置  ·  "+old;
  B("Restore").IsEnabled=old!=null&&Decode(old)!=saved;
  RenderCompatibility();
 }
 static void RenderCompatibility(){
  T("Secure").Text="TPM 2.0  "+State(tpm)+"     安全启动  "+State(secure);
  string result=tpm==false||secure==false?"存在未启用项":tpm==null||secure==null?"信息不全，请手动核实":"两项检查通过";
  T("Val").Text=result+"。遇到 VAN 9001 或 9003 时请核对 TPM 和安全启动，其他限制请按具体错误码排查。";
  T("War").Text=result+"。战区要求 TPM 2.0 和安全启动，切换 Hyper-V 无法替代这两项设置。";
 }
 static bool checkingCompatibility;
 static async void RefreshCompatibilityReadOnly(){
  if(checkingCompatibility)return;
  checkingCompatibility=true;
  T("Secure").Text="正在读取 TPM 与安全启动…";
  try{
   var states=await System.Threading.Tasks.Task.Run(()=>Tuple.Create(
    Probe(Tpm),
    Probe(()=>{var value=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State","UEFISecureBootEnabled",null);return value is int?(bool?)((int)value==1):null;})
   ));
   tpm=states.Item1;secure=states.Item2;RenderCompatibility();
  }catch(Exception){tpm=secure=null;RenderCompatibility();}
  finally{checkingCompatibility=false;}
 }
 static void Page(int index){
  T("Heading").Text=new[]{"启动模式","三角洲行动","游戏检查"}[index];
  for(int i=0;i<3;i++){
   var tab=B(new[]{"Home","Delta","Compat"}[i]);
   tab.Background=ColorOf(i==index?"#E5E4E1":"#F0F0EE");
   tab.Foreground=ColorOf(i==index?"#171716":"#57534D");tab.BorderBrush=tab.Background;
   var view=(FrameworkElement)w.FindName(new[]{"Modes","Guide","Checks"}[i]);
   view.Visibility=i==index?Visibility.Visible:Visibility.Collapsed;
   if(i==index&&!test&&SystemParameters.ClientAreaAnimation)view.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(155)));
  }
  ((FrameworkElement)w.FindName("SummaryHeader")).Visibility=index==1?Visibility.Collapsed:Visibility.Visible;
  if(ProfileControls)CandidateFooter(index);
  if(index==1&&!test&&diagnostic!=null&&w.IsLoaded)diagnostic.EnsureStarted();
 }
 static void Bind(){
  B("Home").Click+=(o,e)=>Page(0);B("Delta").Click+=(o,e)=>Page(1);B("Compat").Click+=(o,e)=>Page(2);
  B("Restore").Click+=(o,e)=>Restore();
  B("DMode").Click+=(o,e)=>Page(0);
  diagnostic=test?new DiagnosticPanel(w,()=>new Signals(),value=>{},value=>{}):new DiagnosticPanel(w);

  B("Tray").Click+=(o,e)=>{if(!test)w.Hide();};
  foreach(var id in new[]{"Home","Delta","Compat","Restore","Tray","DPrimary","DRescan","DDetails","DReport","DMode","DTune","Update"})Motion(B(id));
  Page(0);
 }
 static void ShowMain(){w.Show();w.WindowState=WindowState.Normal;w.Activate();}
 static void Switch(bool game){ShowMain();Page(0);Select(game);Apply();}
 static void StartTools(bool managed,bool checkUpdates){
  secure=Probe(()=>{var value=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State","UEFISecureBootEnabled",null);return value is int?(bool?)((int)value==1):null;});
  tpm=Probe(Tpm);Refresh();
  CreateTray();
  if(!checkUpdates)return;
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
  live=false;firmware=true;secure=true;tpm=null;Refresh();
  if(!T("Val").Text.Contains("信息不全"))throw new Exception("unknown");
  tpm=false;Refresh();if(!T("War").Text.Contains("未启用"))throw new Exception("TPM");
  tpm=true;Refresh();B("Update").Content="v"+current.ToString(3)+" · 检查更新";
  if(!T("War").Text.Contains("通过"))throw new Exception("requirements");
  CreateTray();
  if(!tray.Visible||tray.ContextMenuStrip.Items.Count!=4)throw new Exception("tray");
  UpdateTests();
 }
}
