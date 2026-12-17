using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

sealed class DiagnosticPanel {
 readonly Window owner;
 readonly Func<Signals> read;
 readonly Action<string> open,copy;
 readonly ComboBox problem;
 readonly TextBox code;
 readonly Button primary,rescan,report,details;
 readonly FrameworkElement detailsPanel;
 readonly StackPanel evidence;
 Task<Signals> pending;
 Signals signals;
 Recommendation recommendation;
 GameProfileAction? primaryProfileAction;
 BootMode recentBoot;
 DateTime recentBootAt;
 string recentBootSource;
 internal Action<GameProfileAction> RequestProfileAction;
 internal bool Busy { get; private set; }
 internal int EvidenceCount { get { return evidence.Children.Count; } }
 internal Signals Captured { get { return signals; } }
 internal event Action<Signals> Refreshed;

 internal DiagnosticPanel(Window owner):this(owner,WindowsSignals.Read,Launch,Clipboard.SetText){}
 internal DiagnosticPanel(Window owner,Func<Signals> read,Action<string> open,Action<string> copy) {
  this.owner=owner; this.read=read; this.open=open; this.copy=copy;
  problem=Find<ComboBox>("DProblem");code=Find<TextBox>("DCode");
  primary=Find<Button>("DPrimary");rescan=Find<Button>("DRescan");report=Find<Button>("DReport");
  details=Find<Button>("DDetails");detailsPanel=Find<FrameworkElement>("DDetailsPanel");
  evidence=Find<StackPanel>("DEvidence");
  foreach(Problem p in Enum.GetValues(typeof(Problem)))problem.Items.Add(DiagnosticRules.ProblemLabel(p));
  problem.SelectedIndex=(int)Problem.Auto;
  problem.SelectionChanged+=(o,e)=>RenderRecommendation();
  code.TextChanged+=(o,e)=>RenderRecommendation();
  primary.Click+=(o,e)=>Primary();
  Find<Button>("DRowCpu").Click+=(o,e)=>Take(NextStep.CpuGuide);
  Find<Button>("DRowIo").Click+=(o,e)=>Take(NextStep.IoGuide);
  Find<Button>("DRowHypervisor").Click+=(o,e)=>ProfileRow(false);
  Find<Button>("DRowBoot").Click+=(o,e)=>ProfileRow(true);
  Find<Button>("DRowSecurity").Click+=(o,e)=>Take(NextStep.WindowsSecurity);
  rescan.Click+=async(o,e)=>await RefreshAsync();
  report.Click+=(o,e)=>Take(NextStep.PreviewReport);
  details.Click+=(o,e)=>{
   bool show=detailsPanel.Visibility!=Visibility.Visible;
   detailsPanel.Visibility=show?Visibility.Visible:Visibility.Collapsed;
   details.Content=show?"收起检查详情":"检查详情";
  };
  var codeInputs=Find<FrameworkElement>("DInputs");
  var tune=Find<Button>("DTune");
  tune.Click+=(o,e)=>{
   bool show=codeInputs.Visibility!=Visibility.Visible;
   codeInputs.Visibility=show?Visibility.Visible:Visibility.Collapsed;
   tune.Content=show?"收起报错信息":"报错信息";
   if(show)code.Focus();
  };
  Enable(false);
  Find<TextBlock>("DResult").Text="正在读取 Windows 状态…";
 }
 T Find<T>(string id) where T:FrameworkElement {return (T)owner.FindName(id);}
 Problem Selected { get {return problem.SelectedIndex>=0?(Problem)problem.SelectedIndex:Problem.Auto;} }
 internal void OpenCandidateStep(Problem scenario,bool showErrors,bool showDetails) {
  problem.SelectedIndex=(int)scenario;
  if(showErrors){Find<FrameworkElement>("DInputs").Visibility=Visibility.Visible;Find<Button>("DTune").Content="收起报错信息";code.Focus();}
  if(showDetails){detailsPanel.Visibility=Visibility.Visible;details.Content="收起检查详情";}
  RefreshCandidateStep();
 }
 async void RefreshCandidateStep(){await RefreshAsync();}
 internal void SetBootIssue(BootReadIssue issue) {
  if(signals==null||signals.Boot!=BootMode.Unknown)return;
  signals.BootIssue=issue;RenderRecommendation();RenderEvidence();Notify();
 }
 internal void SetVerifiedBoot(BootMode value,string source=null) {
  recentBoot=value;recentBootAt=DateTime.Now;recentBootSource=source??"已核对默认启动项";
  if(signals!=null){signals.Boot=value;signals.BootIssue=BootReadIssue.None;signals.BootEvidence=value==BootMode.Unknown?null:recentBootAt.ToString("HH:mm")+" · "+recentBootSource;RenderRecommendation();RenderEvidence();Notify();}
 }
 void ApplyRecentBoot() {
  if(recentBoot==BootMode.Unknown || DateTime.Now-recentBootAt>TimeSpan.FromMinutes(2))return;
  // This observation comes from the explicitly started signed worker; current readings outrank it.
  if(signals.Boot==BootMode.Unknown){signals.Boot=recentBoot;signals.BootIssue=BootReadIssue.None;signals.BootEvidence=recentBootAt.ToString("HH:mm")+" · "+recentBootSource;}
 }
 void Notify(){var draw=Refreshed;if(draw!=null)draw(signals);}
 void Primary(){
  if(primaryProfileAction.HasValue&&RequestProfileAction!=null){RequestProfileAction(primaryProfileAction.Value);return;}
  if(recommendation!=null)Take(recommendation.Action);
 }
 void ProfileRow(bool bootOnly) {
  if(Busy||signals==null)return;
  if(RequestProfileAction==null){Take(NextStep.SystemInfo);return;}
  if(bootOnly){RequestProfileAction(GameProfilePlan.Evaluate(signals).NextBoot==GameMatch.Unmet?GameProfileAction.Apply:GameProfileAction.VerifyBoot);return;}
  var plan=GameProfilePlan.Evaluate(signals);
  if(plan.Action==GameProfileAction.Apply||plan.Action==GameProfileAction.VerifyBoot)RequestProfileAction(plan.Action);
 }
 internal void SetAceCode(string value) {code.Text=DiagnosticRules.Code(value);}
 internal async void EnsureStarted() {if(signals==null&&!Busy)await RefreshAsync();}
 void Enable(bool enabled) {
  primary.IsEnabled=report.IsEnabled=details.IsEnabled=enabled;
  rescan.IsEnabled=enabled;
 }
 void RenderRecommendation() {
  if(signals==null)return;
  recommendation=DiagnosticRules.Decide(signals,Selected,code.Text);
  primaryProfileAction=null;
  var plan=GameProfilePlan.Evaluate(signals);
  string codeText=DiagnosticRules.Code(code.Text);
  string title=DiagnosticRules.Summary(signals,Selected),advice=DiagnosticRules.ShortAdvice(signals,Selected,code.Text);
  if(RequestProfileAction!=null&&Selected==Problem.Auto){
   title=plan.Title;advice=plan.ModeHint;
   if(codeText.Length>0)advice+=" ACE "+codeText+" 尚未定位。";
   if(plan.Action==GameProfileAction.Apply&&plan.Cpu==GameMatch.Unmet) {
    title="先核对 CPU 虚拟化";
    recommendation=new Recommendation(title,"按设备厂商说明核对固件。",NextStep.CpuGuide,"");
   } else if(plan.Action==GameProfileAction.Apply&&plan.Io==GameMatch.Unmet) {
    title="先核对 VT-d / IOMMU";
    recommendation=new Recommendation(title,"可查看设备厂商及 Microsoft 指引。",NextStep.IoGuide,"");
   } else if(plan.Action==GameProfileAction.Apply||plan.Action==GameProfileAction.VerifyBoot||plan.Action==GameProfileAction.Recheck) {
    primaryProfileAction=plan.Action;
   } else {
    recommendation=new Recommendation(title,advice,NextStep.PreviewReport,"");
   }
  }
  Find<TextBlock>("DResult").Text=title;
  Find<TextBlock>("DAdvice").Text=advice;
  primary.Content=primaryProfileAction==GameProfileAction.Apply?"一键应用游戏配置":primaryProfileAction==GameProfileAction.VerifyBoot?(plan.BootNeedsAuthorization?"授权读取启动项":"重新读取启动项"):primaryProfileAction==GameProfileAction.Recheck?"重新检测":SafeTargets.Label(recommendation.Action);
  report.Visibility=!primaryProfileAction.HasValue&&recommendation.Action==NextStep.PreviewReport?Visibility.Collapsed:Visibility.Visible;
 }
 static string Label(bool? value,string yes,string no){return value==true?yes:value==false?no:"待核实";}
 void Quick(string id,string state,string note,bool? healthy) {
  var box=Find<TextBlock>("DQuick"+id);
  box.Text=state;
  box.Foreground=(Brush)new BrushConverter().ConvertFromString(healthy==true?"#1A6048":healthy==false?"#AD441B":"#242221");
  Find<TextBlock>("DSub"+id).Text=note;
 }
 void RenderEvidence() {
  var plan=GameProfilePlan.Evaluate(signals);
  bool? cpu=DiagnosticRules.CpuState(signals);
  Quick("Cpu",Label(cpu,cpu==true&&signals.CpuFirmware!=true&&!signals.CpuNativeFirmware?"本次启动可用":"已启用","未启用"),
   signals.CpuNativeFirmware?"Windows 原生固件状态":signals.HypervisorStartedHere?"本次 Windows 启动日志":"Windows 固件报告",cpu);
  bool? io=plan.Io==GameMatch.Met?(bool?)true:plan.Io==GameMatch.Unmet?(bool?)false:null;
  string ioDisplay=signals.FirmwareIommu==FirmwareTableState.Present?"固件已公开":signals.Iommu==IoMode.Active?"运行态已确认":
   signals.FirmwareIommu==FirmwareTableState.Absent?"未见固件表":signals.FirmwareIommu==FirmwareTableState.Malformed?"固件表校验失败":
   signals.FirmwareIommu==FirmwareTableState.NoHardware?"未见有效硬件描述":"未取得固件表";
  Quick("Io",ioDisplay,(signals.FirmwareIommuTable!=null?"ACPI "+signals.FirmwareIommuTable+" · ":"")+DiagnosticRules.IoRuntimeNote(signals),io);
  Quick("Hypervisor",signals.Hypervisor==false?"已关闭":plan.Hypervisor==GameMatch.Pending?"仍运行 · 待重启":signals.Hypervisor==true?"运行中":"待核实",
   plan.Hypervisor==GameMatch.Met?"符合游戏配置":"Windows 当前报告",plan.Hypervisor==GameMatch.Met?(bool?)true:plan.Hypervisor==GameMatch.Unmet?(bool?)false:null);
  string bootDisplay=signals.Boot==BootMode.Off?"已设为游戏":signals.Boot==BootMode.Auto?"已设为开发":signals.Boot==BootMode.Unspecified?"未配置游戏模式":DiagnosticRules.BootStatus(signals);
  Quick("Boot",bootDisplay,signals.BootEvidence??(signals.Boot==BootMode.Unknown?"只读，不改设置":"默认 Windows 启动项"),
   plan.NextBoot==GameMatch.Met?(bool?)true:plan.NextBoot==GameMatch.Unmet?(bool?)false:null);
  var monitor=Find<Button>("DRowHypervisor");
  monitor.Content=signals.Hypervisor==false?"已关闭 · 无需切换":RequestProfileAction==null?"查看系统信息":
   plan.Action==GameProfileAction.Apply?"一键应用游戏配置":plan.Action==GameProfileAction.VerifyBoot?"请核对下次启动项":
   plan.Action==GameProfileAction.Restart?"无需重复应用":"待重新检测";
  monitor.IsEnabled=signals.Hypervisor!=false&&(RequestProfileAction==null||plan.Action==GameProfileAction.Apply||plan.Action==GameProfileAction.VerifyBoot)&&signals.BootIssue!=BootReadIssue.Reading;
  Find<Button>("DRowBoot").Content=RequestProfileAction==null?"查看系统信息":plan.NextBoot==GameMatch.Unmet?"一键应用游戏配置":
   plan.NextBoot==GameMatch.Met?"重新核对":plan.BootNeedsAuthorization?"授权读取启动项":"重新读取启动项";
  Find<Button>("DRowBoot").IsEnabled=signals.BootIssue!=BootReadIssue.Reading;
  string vbs=signals.Vbs==VbsMode.Running?"运行":signals.Vbs==VbsMode.Configured?"未运行":signals.Vbs==VbsMode.Disabled?"未启用":"待核实";
  Find<TextBlock>("DQuickSecurity").Text="VBS "+vbs+" · 内存完整性 "+Label(signals.HvciRunning,"运行","未运行")+"（不计分）";
  Find<TextBlock>("DScanMeter").Text=plan.Meter;
  Find<TextBlock>("DScoreLabel").Text=plan.Unknown>0||plan.Pending>0?"符合游戏配置\n"+plan.Breakdown:"符合游戏配置";
  evidence.Children.Clear();
  foreach(var row in DiagnosticRules.Evidence(signals)) {
   var block=new StackPanel{Margin=new Thickness(0,4,0,5)};
   block.Children.Add(new TextBlock{Text=row.Name,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeights.SemiBold});
   block.Children.Add(new TextBlock{Text=row.Value,TextWrapping=TextWrapping.Wrap});
   block.Children.Add(new TextBlock{Text=row.Source,TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brushes.DimGray});
   evidence.Children.Add(block);
  }
 }
 internal async Task RefreshAsync() {
  if(Busy)return;
  Busy=true;Enable(false);Find<TextBlock>("DStatus").Text="正在检测…";
  try {
   if(pending==null || pending.IsCompleted)pending=Task.Run(read);
   var scan=pending;
   if(await Task.WhenAny(scan,Task.Delay(TimeSpan.FromSeconds(12)))==scan) {
    signals=await scan;ApplyRecentBoot();
    Find<TextBlock>("DStatus").Text="检测于 "+DateTime.Now.ToString("HH:mm");
   } else {
    signals=new Signals();Find<TextBlock>("DStatus").Text="查询超时，可重试";
   }
  } catch(Exception) {
   signals=new Signals();Find<TextBlock>("DStatus").Text="未能读取，可重试";
  } finally {
   Busy=false; RenderRecommendation();RenderEvidence();Enable(true);
   Notify();
  }
 }
 void Take(NextStep step) {
  if(step==NextStep.PreviewReport) {
   if(signals!=null)PreviewReport(DiagnosticRules.Report(signals,Selected,code.Text));
   return;
  }
  string target=SafeTargets.For(step);
  if(target==null)return;
  try{open(target);}
  catch(Exception){MessageBox.Show(owner,"Windows 未能打开入口，请在开始菜单或浏览器中查找。","DeltaVT",MessageBoxButton.OK,MessageBoxImage.Information);}
 }
 static void Launch(string target) {
  string destination=target=="msinfo32.exe"?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32","msinfo32.exe"):target;
  using(var opened=Process.Start(new ProcessStartInfo(destination){UseShellExecute=true})){}
 }
 Button DialogButton(string label,bool primary) {
  var button=new Button{Content=label,Width=100,Height=34,Margin=new Thickness(0,0,8,0),FontSize=13};
  button.Style=(Style)owner.FindResource(primary?(object)typeof(Button):"DiagnosticSecondary");
  return button;
 }
 void PreviewReport(string value) {
  var dlg=new Window{Owner=owner,Title="DeltaVT · 报告预览",Width=600,Height=440,
   WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=owner.FontFamily,FontSize=14,Background=owner.Background};
  NameScope.SetNameScope(dlg,new NameScope());
  var panel=new DockPanel{Margin=new Thickness(14)};
  var note=new TextBlock{Text="报告只含检测状态和报错码。需要反馈时，复制后可交给腾讯客服。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
  DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);
  var footer=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,0)};
  var copyButton=DialogButton("复制报告",true);
  copyButton.Click+=(o,e)=>{
   try{copy(value);copyButton.Content="已复制";}
   catch(System.Runtime.InteropServices.ExternalException){copyButton.Content="重试复制";}
  };
  dlg.RegisterName("CopyReport",copyButton);footer.Children.Add(copyButton);
  var support=DialogButton("腾讯客服",false);support.Click+=(o,e)=>Take(NextStep.TencentSupport);footer.Children.Add(support);
  var close=DialogButton("关闭",false);close.IsCancel=true;close.Click+=(o,e)=>dlg.Close();footer.Children.Add(close);
  DockPanel.SetDock(footer,Dock.Bottom);panel.Children.Add(footer);
  var view=new TextBox{Text=value,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(8),
   VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
  dlg.RegisterName("ReportText",view);panel.Children.Add(view);dlg.Content=panel;dlg.ShowDialog();
 }
}
