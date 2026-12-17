using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

partial class Mode {
 static void PreparePreview() {
  w.Title="DeltaVT · 诊断预览";
  B("Game").IsEnabled=B("Dev").IsEnabled=B("Apply").IsEnabled=false;
  B("Game").Background=B("Dev").Background=ColorOf("#FFFFFF");
  B("Game").BorderBrush=B("Dev").BorderBrush=ColorOf("#E0DEDA");
  B("Tray").Visibility=Visibility.Collapsed;
  B("Restore").Visibility=Visibility.Collapsed;
  ((FrameworkElement)w.FindName("MainFooter")).Visibility=Visibility.Collapsed;
  B("Apply").Content="预览中不切换启动模式";
  B("Update").IsEnabled=false;B("Update").Content="本地诊断预览";
  T("Hint").Text="旧版的启动模式在这里。这个预览用于体验新的三角洲诊断。";
  T("Now").Text="正在检测…";T("Next").Text="正在检测…";
  T("Secure").Text="TPM 2.0 和安全启动请在完整版本查看";
  T("Val").Text="与本页的 CPU 虚拟化诊断是两项不同的检查。";
  T("War").Text="请以游戏弹窗为准。";
  B("Home").Click+=(o,e)=>Page(0);
  B("DMode").Click+=(o,e)=>Page(0);
  B("Delta").Click+=(o,e)=>Page(1);
  B("Compat").Click+=(o,e)=>{Page(2);if(StableRelease&&!test)RefreshCompatibilityReadOnly();};
  foreach(string id in new[]{"Home","Delta","Compat","DPrimary","DRescan","DDetails","DReport","DMode","DTune"})Motion(B(id));
 }
 static void PreviewStatus(Signals s) {
  T("Now").Text=s.Hypervisor==true?"运行中":s.Hypervisor==false?"已关闭":"待核实";
  T("Next").Text=s.Boot==BootMode.Auto?"自动启动":s.Boot==BootMode.Off?"已设为游戏":s.Boot==BootMode.Unspecified?"Windows 默认":DiagnosticRules.BootStatus(s);
  if(ProfileControls)UpdateCandidateControls();
 }
 static void BrandRelease() {
  string version=localRc?LocalCandidateVersion:current.ToString(3);
  w.Title="DeltaVT "+version+(localRc?" · 本地候选版":" · 虚拟化助手");
  B("Update").IsEnabled=StableRelease;
  B("Update").Content=localRc?version+" · 本地":"v"+version+" · 检查更新";
 }
 static int PreviewMain(Application app,string[] args) {
  bool smoke=args.Length==1&&args[0]=="--smoke";
  PreparePreview();
  if(ProfileControls){BrandRelease();SetupCandidateActions();}
  if(test) {
   Page(1);w.Show();w.UpdateLayout();
   DiagnosticsTests.Run();
   DevelopmentFlowTests.Run();
   GameProfileTests.Run();
   FirmwareAcpiTests.Run();
   BcdReadTests.Run();
   VerifyLegacyBootGuards();
   UpdateTests();
   DiagnosticsUiTests.Require(!B("Restore").IsVisible,"legacy restore unavailable in candidate");
   DiagnosticsUiTests.Run(w,(read,open,copy)=>{
    diagnostic=new DiagnosticPanel(w,read,open,copy);diagnostic.Refreshed+=PreviewStatus;
    w.Dispatcher.BeginInvoke((Action)(()=>diagnostic.EnsureStarted()));
    return diagnostic;
   },ProfileControls);
   File.WriteAllText("diagnostics-test.txt","PASS "+(DiagnosticsTests.Count+DevelopmentFlowTests.Count+GameProfileTests.Count+FirmwareAcpiTests.Count+BcdReadTests.Count)+" rule checks and integrated WPF interaction smoke.");
   w.Close();return 0;
  }
  diagnostic=new DiagnosticPanel(w);diagnostic.Refreshed+=PreviewStatus;
  if(ProfileControls)diagnostic.RequestProfileAction=CandidateGameAction;
  if(smoke||(args.Length==1&&args[0]=="--ace1005"))diagnostic.SetAceCode("1005");
  Page(1);
  w.Loaded+=(o,e)=>diagnostic.EnsureStarted();
  if(StableRelease&&!smoke){B("Update").Click+=(o,e)=>CheckUpdate(true,true);w.Loaded+=(o,e)=>CheckUpdate(true,false);}
  int result=0;
  if(smoke) w.Loaded+=async(o,e)=>{
   try{
    int waits=0;
    while(diagnostic.Busy&&waits++<150)await Task.Delay(100);
    if(diagnostic.Busy||diagnostic.Captured==null||diagnostic.EvidenceCount!=8)throw new Exception("Live Windows probe did not render.");
    if(T("DResult").ActualHeight<=0||B("DPrimary").ActualHeight<=0||!B("Delta").IsVisible)throw new Exception("Incomplete primary layout.");
    File.WriteAllText("diagnostics-live-summary.txt",DiagnosticRules.Report(diagnostic.Captured,Problem.Auto,"1005"));
    Snapshot("diagnostics-preview.png");
    B("DDetails").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    Snapshot("diagnostics-details.png");
    B("DMode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if(!((FrameworkElement)w.FindName("Modes")).IsVisible )throw new Exception("Preview mode navigation failed.");
    await Task.Delay(220);
    Snapshot("diagnostics-mode.png");
    if(ProfileControls){
     B("CSplit").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     Snapshot("diagnostics-mode-steps.png");
    }
   }catch(Exception ex){result=1;File.WriteAllText("diagnostics-error.txt",ex.ToString());}
   finally{w.Close();}
  };
  app.Run(w);return result;
 }
}
