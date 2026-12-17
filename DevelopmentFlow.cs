using System;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;

enum ProfileChoice { Game, Development, Restore }
enum ProfileOutcome { Applied=31, AlreadySelected=32, Stale=33, Unverified=34, Rejected=35, NoBackup=36, FirmwareMissing=37 }

static class StartupProfileFlow {
 internal static string WorkerArgument(ProfileChoice choice) {
  switch(choice) {
   case ProfileChoice.Game:return "--apply-game-profile";
   case ProfileChoice.Development:return "--apply-development-profile";
   case ProfileChoice.Restore:return "--restore-original-profile";
   default:throw new ArgumentOutOfRangeException("choice");
  }
 }
 internal static bool TryChoice(string arg,out ProfileChoice choice) {
  foreach(ProfileChoice supported in new[]{ProfileChoice.Game,ProfileChoice.Development,ProfileChoice.Restore}) {
   if(arg==WorkerArgument(supported)){choice=supported;return true;}
  }
  choice=ProfileChoice.Development;
  return false;
 }
 internal static bool? Desired(ProfileChoice choice,Func<bool?> original) {
  switch(choice) {
   case ProfileChoice.Game:return true;
   case ProfileChoice.Development:return false;
   case ProfileChoice.Restore:return original();
   default:throw new ArgumentOutOfRangeException("choice");
  }
 }
 internal static ProfileOutcome Apply(bool? baseline,bool? desired,Func<bool?> read,Action disk,Action backup,Action<bool?> set) {
  if(baseline==desired)return ProfileOutcome.AlreadySelected;
  disk();
  if(read()!=baseline)return ProfileOutcome.Stale;
  backup();
  if(read()!=baseline)return ProfileOutcome.Stale;
  set(desired);
  return read()==desired?ProfileOutcome.Applied:ProfileOutcome.Unverified;
 }
}

partial class Mode {
 static ProfileChoice candidateChoice;
 static bool candidateApplying,candidateRestartPending;
 static int InspectCandidateBoot(){
  try{
   using(var identity=WindowsIdentity.GetCurrent())
    if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return 60;
   return WindowsSignals.ReadBoot().ToExit();
  }catch(Exception){return 64;}
 }
 static Task<int> RunCandidateWorker(string argument) {
  return Task.Run(()=>{
   var info=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,argument){UseShellExecute=true,Verb="runas"};
   using(var child=Process.Start(info)){
    if(child==null)return 0;
    child.WaitForExit();return child.ExitCode;
   }
  });
 }
 static async Task VerifyCandidateBoot() {
  if(candidateApplying)return;
  candidateApplying=true;diagnostic.SetBootIssue(BootReadIssue.Reading);UpdateCandidateControls();
  try {
   var result=BcdReadResult.FromExit(await RunCandidateWorker("--inspect-next-boot"));
   if(result.Mode!=BootMode.Unknown)diagnostic.SetVerifiedBoot(result.Mode,result.Source);
   else diagnostic.SetBootIssue(result.Issue);
  }catch(System.ComponentModel.Win32Exception e) {
   diagnostic.SetBootIssue(e.NativeErrorCode==1223?BootReadIssue.Canceled:BootReadIssue.WorkerFailed);
  }finally{candidateApplying=false;UpdateCandidateControls();}
 }
 static async void CandidateGameAction(GameProfileAction action) {
  if(test||diagnostic==null)return;
  if(action==GameProfileAction.Apply)await RequestCandidateChange(ProfileChoice.Game);
  else if(action==GameProfileAction.VerifyBoot)await VerifyCandidateBoot();
  else if(action==GameProfileAction.Recheck)await diagnostic.RefreshAsync();
 }
 static GameProfilePlan CandidatePlan(){return diagnostic!=null&&diagnostic.Captured!=null?GameProfilePlan.Evaluate(diagnostic.Captured):null;}
 static void SetupCandidateActions() {
  T("GameTitle").Text="游戏模式";T("GameSubtitle").Text="下次启动暂停监控程序";
  T("DevTitle").Text="开发模式";T("DevSubtitle").Text="WSL2 与 Docker · Auto";
  AutomationProperties.SetName(B("Game"),"游戏模式");
  AutomationProperties.SetName(B("Dev"),"开发模式");
  B("Game").IsEnabled=B("Dev").IsEnabled=true;
  B("Game").Click+=(o,e)=>SelectCandidateMode(ProfileChoice.Game);
  B("Dev").Click+=(o,e)=>SelectCandidateMode(ProfileChoice.Development);
  B("CSplit").Click+=(o,e)=>{
   var steps=(FrameworkElement)w.FindName("CSteps");
   bool show=steps.Visibility!=Visibility.Visible;
   steps.Visibility=show?Visibility.Visible:Visibility.Collapsed;
   B("CSplit").Content=show?"收起分步":"分步调整";
  };
  B("CStepCheck").Click+=(o,e)=>{Page(1);diagnostic.OpenCandidateStep(Problem.Auto,false,true);};
  B("Apply").Click+=async(o,e)=>await CandidateApplySelected();
  B("CStepApply").Click+=async(o,e)=>await CandidateApplySelected();
  B("Restore").Click+=async(o,e)=>{if(!test)await RequestCandidateChange(ProfileChoice.Restore);};
  B("CStepRestart").Click+=(o,e)=>{if(!test)RestartCandidate();};
  foreach(var id in new[]{"Game","Dev","Apply","CSplit","CStepCheck","CStepApply","CStepRestart","Restore"})Motion(B(id));
  SelectCandidateMode(ProfileChoice.Game);
 }
 static void CandidateFooter(int index) {
  var footer=(FrameworkElement)w.FindName("MainFooter");
  footer.Visibility=index==0?Visibility.Visible:Visibility.Collapsed;
  B("Restore").Visibility=index==0?Visibility.Visible:Visibility.Collapsed;
  B("Restore").IsEnabled=!candidateApplying;
  T("Backup").Text="首次修改前保留原配置";
 }
 static void SelectCandidateMode(ProfileChoice selection) {
  candidateChoice=selection;
  bool game=selection==ProfileChoice.Game;
  Card("Game",game);Card("Dev",!game);
  B("Apply").Content=game?"应用游戏模式":"应用开发模式";
  B("CSplit").Visibility=Visibility.Visible;
  T("Hint").Text=game?"下次启动暂停 Windows 监控程序，也会暂停 WSL2、Docker 和依赖它的 Windows 防护。":
   "允许 Windows 下次启动加载监控程序，供 WSL2、Docker 和相关 Windows 防护使用。";
  UpdateCandidateControls();
 }
 static void UpdateCandidateControls() {
  var plan=CandidatePlan();
  bool game=candidateChoice==ProfileChoice.Game;
  var summary=T("CGameSummary");summary.Visibility=game?Visibility.Visible:Visibility.Collapsed;
  bool actionable=!game;
  if(game){
   actionable=plan!=null&&(plan.Action==GameProfileAction.Apply||plan.Action==GameProfileAction.VerifyBoot||plan.Action==GameProfileAction.Recheck);
   string action=plan==null?"正在读取当前状态…":plan.Action==GameProfileAction.Apply?"应用游戏模式":plan.Action==GameProfileAction.VerifyBoot?(plan.BootNeedsAuthorization?"授权读取启动项":"重新读取启动项"):plan.Action==GameProfileAction.Restart?"等待重启 · 无需再应用":plan.Action==GameProfileAction.NoChange?"当前无需切换":"重新检测";
   B("Apply").Content=action;
   B("CStepApply").Content=plan!=null&&plan.Action==GameProfileAction.Apply?"② 应用所选模式":"② "+action;
   summary.Text=plan==null?"正在根据当前检测结果生成方案":plan.Breakdown+"（仅配置状态）";
   if(plan!=null)T("Hint").Text=plan.ModeHint;
  }else{B("Apply").Content="应用开发模式";B("CStepApply").Content="② 应用所选模式";}
  B("Apply").IsEnabled=B("CStepApply").IsEnabled=!candidateApplying&&actionable;
  B("Restore").IsEnabled=!candidateApplying;
  B("CStepRestart").IsEnabled=candidateRestartPending&&!candidateApplying;
 }
 static async Task CandidateApplySelected() {
  if(test)return;
  if(candidateChoice!=ProfileChoice.Game){await RequestCandidateChange(candidateChoice);return;}
  var plan=CandidatePlan();
  if(plan==null)return;
  if(plan.Action==GameProfileAction.Apply)await RequestCandidateChange(ProfileChoice.Game);
  else if(plan.Action==GameProfileAction.VerifyBoot)await VerifyCandidateBoot();
  else if(plan.Action==GameProfileAction.Recheck)await diagnostic.RefreshAsync();
 }
 static async Task RequestCandidateChange(ProfileChoice selection) {
  if(candidateApplying)return;
  if(selection==ProfileChoice.Game){var plan=CandidatePlan();if(plan!=null&&plan.Action!=GameProfileAction.Apply)return;}
  string headline=selection==ProfileChoice.Game?"应用游戏模式":selection==ProfileChoice.Development?"应用开发模式":"恢复原配置";
  string question=selection==ProfileChoice.Game?"设置为游戏模式？这会在下次启动暂停监控程序、WSL2/Docker 和依赖它的 Windows 防护。":
   selection==ProfileChoice.Development?"设置为开发模式？允许 Windows 在下次启动加载监控程序。":
   "恢复首次保存的启动配置？如果原配置为 Off，下次启动同样会暂停监控程序及其依赖项。";
  if(MessageBox.Show(w,question+"\n本操作不会立即重启。",headline,
    MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
  candidateApplying=true;UpdateCandidateControls();
  try {
   int exit=await RunCandidateWorker(StartupProfileFlow.WorkerArgument(selection));
   if(exit==(int)ProfileOutcome.Applied||exit==(int)ProfileOutcome.AlreadySelected){
    if(selection==ProfileChoice.Game)diagnostic.SetVerifiedBoot(BootMode.Off);
    if(selection==ProfileChoice.Development)diagnostic.SetVerifiedBoot(BootMode.Auto);
    if(selection==ProfileChoice.Restore){diagnostic.SetVerifiedBoot(BootMode.Unknown);await diagnostic.RefreshAsync();}
   }
   switch((ProfileOutcome)exit) {
    case ProfileOutcome.Applied:
     candidateRestartPending=true;
     T("Next").Text=selection==ProfileChoice.Restore?"已恢复":selection==ProfileChoice.Game?"游戏模式":"开发模式";
     T("CActionStatus").Text="已保存，重启后生效。";
     ((FrameworkElement)w.FindName("CSteps")).Visibility=Visibility.Visible;
     B("CSplit").Content="收起分步";
     break;
    case ProfileOutcome.AlreadySelected:
     T("CActionStatus").Text="默认启动项已经是所选配置。";break;
    case ProfileOutcome.Stale:
     candidateRestartPending=false;
     T("CActionStatus").Text="启动项在检查时有变化，没有应用。";break;
    case ProfileOutcome.Rejected:
     candidateRestartPending=false;
     T("CActionStatus").Text="启动项、系统盘或原配置备份未通过校验，没有应用。";break;
    case ProfileOutcome.NoBackup:
     T("CActionStatus").Text="未找到这个启动项的原配置备份。";break;
    case ProfileOutcome.FirmwareMissing:
     T("CActionStatus").Text="未检测到 CPU 固件虚拟化，请先在诊断页核实。";break;
    default:
     candidateRestartPending=false;
     T("CActionStatus").Text="未能确认是否保存。请重新核对配置后再重启。";break;
   }
  } catch(System.ComponentModel.Win32Exception e) {
   T("CActionStatus").Text=e.NativeErrorCode==1223?"已取消授权，没有应用。":"管理员检查未能启动，没有应用。";
  } finally {candidateApplying=false;UpdateCandidateControls();}
 }
 static void RestartCandidate() {
  if(!candidateRestartPending)return;
  if(MessageBox.Show(w,"请保存正在编辑的文件。现在重启 Windows？","重启使设置生效",
    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
  try{Run("shutdown.exe","/r /t 0");candidateRestartPending=false;UpdateCandidateControls();}
  catch(Exception){T("CActionStatus").Text="未能发起重启。可在保存工作后从 Windows 开始菜单重启。";}
 }
 // This narrow worker is reachable only in LOCAL_RC. It accepts three fixed requests, never a raw command or target.
 static int ApplyStartupProfileInElevatedProcess(ProfileChoice selection) {
  bool attempted=false;
  try {
   using(var identity=WindowsIdentity.GetCurrent())
    if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return (int)ProfileOutcome.Rejected;
   target=null;
   saved=Read();
   string original=selection==ProfileChoice.Restore?Original():null;
   if(selection==ProfileChoice.Restore&&original==null)return (int)ProfileOutcome.NoBackup;
   var desired=StartupProfileFlow.Desired(selection,()=>Decode(original));
   if(saved==desired)return (int)ProfileOutcome.AlreadySelected;
   if(selection==ProfileChoice.Game && RunningGame() && !FirmwareEnabled())return (int)ProfileOutcome.FirmwareMissing;
   Action backup=selection==ProfileChoice.Restore?(Action)(()=>{}):BackupFirst;
   return (int)StartupProfileFlow.Apply(saved,desired,Read,CheckDisk,backup,value=>{
    attempted=true;
    Run("bcdedit.exe",Command(value));
   });
  }catch(Exception){return (int)(attempted?ProfileOutcome.Unverified:ProfileOutcome.Rejected);}
 }
}
