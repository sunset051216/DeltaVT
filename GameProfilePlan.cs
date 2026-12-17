using System;
using System.Collections.Generic;

enum GameMatch { Unknown, Met, Unmet, Pending }
enum GameProfileAction { Apply, VerifyBoot, Restart, Recheck, NoChange }

sealed class GameProfilePlan {
 internal GameMatch Cpu,Io,Hypervisor,NextBoot;
 internal GameProfileAction Action;
 internal int Matched,Unknown,Pending,Unmet;
 internal bool BootNeedsAuthorization;
 internal string BootDetail;
 static GameMatch Match(bool? observation) { return observation==true?GameMatch.Met:observation==false?GameMatch.Unmet:GameMatch.Unknown; }
 internal static GameProfilePlan Evaluate(Signals s) {
  var p=new GameProfilePlan();
  p.Cpu=Match(DiagnosticRules.CpuState(s));
  p.Io=(s.Iommu==IoMode.Active||s.FirmwareIommu==FirmwareTableState.Present)?GameMatch.Met:GameMatch.Unknown;
  p.Hypervisor=s.Hypervisor==true?(s.Boot==BootMode.Off?GameMatch.Pending:GameMatch.Unmet):s.Hypervisor==false?GameMatch.Met:GameMatch.Unknown;
  p.NextBoot=s.Boot==BootMode.Off?GameMatch.Met:s.Boot==BootMode.Unknown?GameMatch.Unknown:GameMatch.Unmet;
  p.BootNeedsAuthorization=DiagnosticRules.NeedsBootAuthorization(s);
  if(s.Boot==BootMode.Unknown&&!p.BootNeedsAuthorization)p.BootDetail=DiagnosticRules.BootStatus(s);
  if(s.Boot==BootMode.Off)p.Action=s.Hypervisor==true?GameProfileAction.Restart:s.Hypervisor==false?GameProfileAction.NoChange:GameProfileAction.Recheck;
  else if(s.Boot==BootMode.Unknown && s.Hypervisor!=true)p.Action=GameProfileAction.VerifyBoot;
  else p.Action=GameProfileAction.Apply;
  foreach(var state in new[]{p.Cpu,p.Io,p.Hypervisor,p.NextBoot}){
   if(state==GameMatch.Met)p.Matched++;
   else if(state==GameMatch.Unknown)p.Unknown++;
   else if(state==GameMatch.Pending)p.Pending++;
   else p.Unmet++;
  }
  return p;
 }
 internal string Meter {get{return Matched+" / 4";}}
 internal string Breakdown {
  get{
   var info=new List<string>{Matched+" 项符合"};
   int otherUnknown=Unknown-(BootNeedsAuthorization?1:0);
   if(otherUnknown>0)info.Add(otherUnknown+" 项未确认");
   if(BootNeedsAuthorization)info.Add("1 项需授权读取");
   if(Unmet>0)info.Add(Unmet+" 项未符合");
   if(Pending>0)info.Add(Pending+" 项待重启");
   return string.Join(" · ",info);
  }
 }
 internal string Title {
  get{
   switch(Action){
    case GameProfileAction.NoChange:return "Windows 虚拟机监控程序已按游戏配置关闭";
    case GameProfileAction.Restart:return "游戏启动配置已保存，等待重启";
    case GameProfileAction.Apply:return "可应用游戏启动配置";
    case GameProfileAction.VerifyBoot:return BootNeedsAuthorization?"下次启动项需要授权读取":BootDetail??"先核对下次启动配置";
    default:return "重新检测当前 Windows 状态";
   }
  }
 }
 internal string ModeHint {
  get{
   switch(Action){
    case GameProfileAction.NoChange:return "系统已按游戏配置运行，不用再切换。"+(Unknown>0?"待核实项不算不符合。":"");
    case GameProfileAction.Restart:return "本次监控程序还在运行。保存工作后自行重启，无需重复应用。";
    case GameProfileAction.Apply:return "仅调整下次启动。游戏配置会暂停 WSL2、Docker 和依赖虚拟化的 Windows 防护。";
    case GameProfileAction.VerifyBoot:return BootNeedsAuthorization?"Windows 保护启动项。点「授权读取启动项」即可只读核对。":"先只读核对下次启动配置，不更改设置。";
    default:return "已保存游戏配置。当前运行状态还没核实，无需重复应用。";
   }
  }
 }
}
