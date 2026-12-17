using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

static class DiagnosticsUiTests {
 internal static void Require(bool condition,string name) { if(!condition)throw new Exception("UI FAIL: "+name); }
 static void PumpUntil(Func<bool> ready) {
  var frame=new DispatcherFrame();
  var limit=DateTime.UtcNow.AddSeconds(8);
  var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(15)};
  timer.Tick+=(o,e)=>{if(ready()||DateTime.UtcNow>=limit){timer.Stop();frame.Continue=false;}};
  timer.Start(); Dispatcher.PushFrame(frame);
  Require(ready(),"async scan completes");
 }
 internal static void Run(Window w, Func<Func<Signals>,Action<string>,Action<string>,DiagnosticPanel> attach,bool candidate) {
  string copied=null,target=null;
  int scans=0;
  var p=attach(()=>{scans++;return new Signals{CpuFirmware=true,Hypervisor=true,Vbs=VbsMode.Running,HvciConfigured=true,HvciRunning=true};},
   value=>target=value,value=>copied=value);
  GameProfileAction? intent=null;
  if(candidate)p.RequestProfileAction=action=>intent=action;
  PumpUntil(()=>!p.Busy&&scans==1);
  Require(((Button)w.FindName("Delta")).IsVisible && ((FrameworkElement)w.FindName("Guide")).IsVisible,"original sidebar and integrated tab visible");
  Require(Application.Current.Windows.Count==1,"only main shell is opened");
  Require(p.EvidenceCount==8,"all evidence rows rendered");
  Require(((TextBlock)w.FindName("DQuickCpu")).Text=="已启用" && ((TextBlock)w.FindName("DQuickIo")).Text=="未取得固件表" && ((TextBlock)w.FindName("DQuickHypervisor")).Text=="运行中" && ((TextBlock)w.FindName("DQuickSecurity")).Text=="VBS 运行 · 内存完整性 运行（不计分）","four visible layers show independent evidence");
  var filter=(FrameworkElement)w.FindName("DInputs");
  Require(filter.Visibility==Visibility.Collapsed,"optional input does not block auto detection");
  ((Button)w.FindName("DTune")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Require(filter.Visibility==Visibility.Visible,"optional error refinement opens only after click");
  ((Button)w.FindName("DTune")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  var detail=(FrameworkElement)w.FindName("DDetailsPanel");

  var detailButton=(Button)w.FindName("DDetails");
  Require(detail.Visibility==Visibility.Collapsed,"details collapsed by default");
  detailButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Require(detail.Visibility==Visibility.Visible,"expand details in the same tab");
  detailButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Require(detail.Visibility==Visibility.Collapsed,"collapse details again");
  var choice=(ComboBox)w.FindName("DProblem");
  var code=(TextBox)w.FindName("DCode");
  var primary=(Button)w.FindName("DPrimary");
  var rescan=(Button)w.FindName("DRescan");
  var report=(Button)w.FindName("DReport");
  var modalDriver=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(20)};
  modalDriver.Tick+=(o,e)=>{
   foreach(Window dlg in Application.Current.Windows) {
    if(dlg.Owner!=w || !dlg.IsVisible)continue;
    modalDriver.Stop();
    var preview=(TextBox)dlg.FindName("ReportText");
    if(preview==null||!preview.IsReadOnly||!preview.Text.Contains("ACE 1005")||copied!=null){dlg.Close();return;}
    ((Button)dlg.FindName("CopyReport")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    dlg.Close();return;
   }
  };
  code.Text="1005";
  Require((string)primary.Content==(candidate?"一键应用游戏配置":"预览诊断报告"),"candidate has apply intent; standalone still offers report");
  if(candidate){
   primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Require(intent==GameProfileAction.Apply,"main diagnostic button requests exactly the game-profile apply path");
   ((Button)w.FindName("DRowBoot")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Require(intent==GameProfileAction.VerifyBoot,"boot row requests a distinct read-only verification");
   p.SetBootIssue(BootReadIssue.Canceled);
   Require(((TextBlock)w.FindName("DQuickBoot")).Text=="已取消授权","cancel renders inline and does not say incompatible");
   p.SetBootIssue(BootReadIssue.ReadFailed);
   Require(((TextBlock)w.FindName("DQuickBoot")).Text=="读取启动项失败","authorized read failure is called out inline");
   ((Button)w.FindName("DRowCpu")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Require(target==SafeTargets.For(NextStep.CpuGuide),"CPU row only opens firmware guidance");
   Require(((TextBlock)w.FindName("DScanMeter")).Text=="1 / 4","score counts profile match, not probes completed");
  }else Require(report.Visibility==Visibility.Collapsed,"no duplicate report CTA");
  Require(((TextBlock)w.FindName("DAdvice")).Text.Contains("1005"),"code uncertainty kept in a short explanation");
  modalDriver.Start();
  var closeFallback=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(5)};
  closeFallback.Tick+=(o,e)=>{closeFallback.Stop();foreach(Window dlg in Application.Current.Windows)if(dlg.Owner==w){dlg.Close();break;}};
  closeFallback.Start();
  (candidate?report:primary).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  modalDriver.Stop();closeFallback.Stop();
  Require(copied!=null&&copied.Contains("ACE 1005")&&!copied.Contains(Environment.UserName),"copy only after explicit preview action");
  choice.SelectedIndex=(int)Problem.IoNotice;
  primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Require(target==SafeTargets.For(NextStep.IoGuide),"I/O action opens official guide only");
  choice.SelectedIndex=(int)Problem.SecurityNotice;
  primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  Require(target==SafeTargets.For(NextStep.WindowsSecurity),"HVCI action opens Windows settings only");
  w.Dispatcher.BeginInvoke((Action)(()=>rescan.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));
  PumpUntil(()=>!p.Busy&&scans==2);
  Require(p.EvidenceCount==8&&p.Captured.Hypervisor==true,"rescan refreshes real fixture evidence");
  ((Button)w.FindName("DMode")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  var apply=(Button)w.FindName("Apply");
  Require(((FrameworkElement)w.FindName("Modes")).IsVisible,"mode navigation preserves original page");
  Require(apply.IsEnabled==candidate,"profiles available only in candidate UI");
  if(candidate){
   Require((string)apply.Content=="应用游戏模式","default Game choice can be applied");
   ((Button)w.FindName("Dev")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Require((string)apply.Content=="应用开发模式"&&apply.IsEnabled,"development choice can be applied");
   ((Button)w.FindName("CSplit")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Require(((FrameworkElement)w.FindName("CSteps")).IsVisible,"split workflow opens");
   Require(((Button)w.FindName("CStepApply")).IsEnabled&&!((Button)w.FindName("CStepRestart")).IsEnabled,
    "same apply step, restart locked before an actual confirmed save");
   Require(((Button)w.FindName("Restore")).IsVisible,"rollback entry remains on modes page");
   p.SetVerifiedBoot(BootMode.Off);
   ((Button)w.FindName("Game")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   Require(!apply.IsEnabled&&(string)apply.Content=="等待重启 · 无需再应用","already configured does not offer a second write (content="+apply.Content+", enabled="+apply.IsEnabled+", boot="+p.Captured.Boot+", host="+p.Captured.Hypervisor+")");
   Require(((TextBlock)w.FindName("CGameSummary")).Text.Contains("待重启"),"pending restart separate from unmet");

  }
 }
}
