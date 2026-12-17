using System;
using System.Text;
using System.IO;
using System.Xml;
using System.Text.RegularExpressions;

enum BootMode { Unknown, Unspecified, Auto, Off }
enum IoMode { Unknown, Active, DisabledAtBoot, NotDetectedAtBoot }
enum VbsMode { Unknown, Disabled, Configured, Running }
enum Problem { Auto, CpuNotice, IoNotice, SecurityNotice }
enum NextStep { SystemInfo, CpuGuide, IoGuide, WindowsSecurity, PreviewReport, TencentSupport }

sealed class Signals {
 internal bool? CpuFirmware, Hypervisor, DmaAvailable, HvciConfigured, HvciRunning;
 internal BootMode Boot;
 internal bool BootReadAllowed, HypervisorStartedHere, CpuNativeFirmware;
 internal string BootEvidence,FirmwareIommuTable;
 internal FirmwareTableState FirmwareIommu;
 internal BootReadIssue BootIssue;
 internal IoMode Iommu;
 internal bool? HyperVFeature, VmPlatformFeature, WslFeature, SandboxFeature, WslServiceRunning, ComputeRunning;
 internal VbsMode Vbs;
}

sealed class EvidenceRow {
 internal readonly string Name, Value, Source;
 internal EvidenceRow(string name,string value,string source) { Name=name; Value=value; Source=source; }
}

sealed class Recommendation {
 internal readonly string Title, Explanation, CodeNote;
 internal readonly NextStep Action;
 internal Recommendation(string title,string explanation,NextStep action,string codeNote) {
  Title=title; Explanation=explanation; Action=action; CodeNote=codeNote;
 }
}

static class SafeTargets {
 internal static string For(NextStep step) {
  switch(step) {
   case NextStep.SystemInfo: return "msinfo32.exe";
   case NextStep.CpuGuide: return "https://support.microsoft.com/en-us/windows/experience/enable-virtualization-on-windows";
   case NextStep.IoGuide: return "https://learn.microsoft.com/en-us/windows/security/hardware-security/kernel-dma-protection-for-thunderbolt";
   case NextStep.WindowsSecurity: return "ms-settings:windowsdefender";
   case NextStep.TencentSupport: return "https://kf.qq.com/";
   default: return null;
  }
 }
 internal static string Label(NextStep step) {
  switch(step) {
   case NextStep.SystemInfo: return "打开 Windows 系统信息";
   case NextStep.CpuGuide: return "打开微软虚拟化指南";
   case NextStep.IoGuide: return "打开微软 DMA 核对指引";
   case NextStep.WindowsSecurity: return "打开 Windows 安全中心";
   case NextStep.TencentSupport: return "打开腾讯客服";
   case NextStep.PreviewReport: return "预览诊断报告";
   default: throw new ArgumentOutOfRangeException("step");
  }
 }
}

static class DiagnosticRules {
 internal static BootMode ParseBoot(string output) {
  if(string.IsNullOrEmpty(output) || Regex.Matches(output,@"(?im)^[ \t]*identifier[ \t]+\{[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\}[ \t]*\r?$").Count!=1)
   return BootMode.Unknown;
  var fields=Regex.Matches(output,@"(?im)^[ \t]*hypervisorlaunchtype(?=[ \t\r\n]|$)([^\r\n]*)");
  if(fields.Count==0)return BootMode.Unspecified;
  if(fields.Count!=1)return BootMode.Unknown;
  string value=fields[0].Groups[1].Value.Trim();
  if(value.Equals("Auto",StringComparison.OrdinalIgnoreCase))return BootMode.Auto;
  if(value.Equals("Off",StringComparison.OrdinalIgnoreCase))return BootMode.Off;
  return BootMode.Unknown;
 }
 internal static bool? CpuState(Signals s) {
  if(s.CpuFirmware==true || s.CpuNativeFirmware || (s.Hypervisor==true && s.HypervisorStartedHere))return true;
  return s.CpuFirmware==false && s.Hypervisor==false ? (bool?)false : null;
 }
 internal static bool BootEventInScope(DateTime at,DateTime boot,DateTime now) {
  var utc=at.ToUniversalTime();
  return utc>=boot.ToUniversalTime()&&utc<=now.ToUniversalTime();
 }
 internal static IoMode DecodeIommuEvent(string xml) {
  if(string.IsNullOrEmpty(xml))return IoMode.Unknown;
  try {
   var doc=new XmlDocument{XmlResolver=null};
   using(var source=new StringReader(xml))
   using(var reader=XmlReader.Create(source,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null}))doc.Load(reader);
   var set=doc.SelectNodes("/*[local-name()='Event']/*[local-name()='EventData']/*[local-name()='Data']");
   bool? present=null,enabled=null;
   foreach(XmlElement elem in set) {
    string name=elem.GetAttribute("Name"),value=elem.InnerText.Trim();
    if(name!="HardwarePresent"&&name!="HardwareEnabled")continue;
    bool flag;
    if(value=="1")flag=true;
    else if(value=="0")flag=false;
    else if(!bool.TryParse(value,out flag))return IoMode.Unknown;
    if(name=="HardwarePresent"){if(present.HasValue)return IoMode.Unknown;present=flag;}
    else {if(enabled.HasValue)return IoMode.Unknown;enabled=flag;}
   }
   if(present==true&&enabled==true)return IoMode.Active;
   if(present==true&&enabled==false)return IoMode.DisabledAtBoot;
   if(present==false&&enabled==false)return IoMode.NotDetectedAtBoot;
   return IoMode.Unknown;
  }catch(XmlException){return IoMode.Unknown;}
 }
 internal static bool? FeatureEnabled(uint? state) {
  if(state==1)return true;
  if(state==2||state==3)return false;
  return null;
 }
 internal static int ResolvedLayers(Signals s) {
  return (CpuState(s).HasValue?1:0)+(s.Iommu!=IoMode.Unknown?1:0)+(s.Hypervisor.HasValue?1:0)+(s.Vbs!=VbsMode.Unknown&&s.HvciRunning.HasValue?1:0);
 }
 internal static string IoStatus(Signals s) {
  switch(s.Iommu){
   case IoMode.Active:return "重映射已启用";
   case IoMode.DisabledAtBoot:return "本次启动未启用";
   case IoMode.NotDetectedAtBoot:return "未检测到硬件";
   default:return s.DmaAvailable==true?"支持 DMA 防护":"未见启动证据";
  }
 }
 internal static bool NeedsBootAuthorization(Signals s) {
  return s.Boot==BootMode.Unknown&&(s.BootIssue==BootReadIssue.RequiresAuthorization||
   (s.BootIssue==BootReadIssue.None&&!s.BootReadAllowed));
 }
 internal static string BootStatus(Signals s) {
  if(s.Boot!=BootMode.Unknown)return BootText(s.Boot);
  if(s.BootIssue==BootReadIssue.Reading)return "正在读取启动项";
  if(s.BootIssue==BootReadIssue.Canceled)return "已取消授权";
  if(s.BootIssue==BootReadIssue.TimedOut)return "读取启动项超时";
  if(s.BootIssue==BootReadIssue.UnrecognizedOutput)return "无法识别启动项输出";
  if(s.BootIssue==BootReadIssue.AccessDenied)return "Windows 仍拒绝读取";
  if(s.BootIssue==BootReadIssue.DefaultEntryUnavailable)return "未识别到默认 Windows 启动项";
  if(s.BootIssue==BootReadIssue.WorkerFailed)return "读取进程未返回结果";
  if(s.BootIssue==BootReadIssue.ReadFailed)return "读取启动项失败";
  return NeedsBootAuthorization(s)?"需授权读取启动项":"读取启动项失败";
 }
 internal static string FirmwareIoStatus(Signals s) {
  switch(s.FirmwareIommu){
   case FirmwareTableState.Present:return "固件已公开 IOMMU";
   case FirmwareTableState.Absent:return "固件未公开 IOMMU 表";
   case FirmwareTableState.NoHardware:return "固件表未报告有效硬件";
   case FirmwareTableState.Malformed:return "固件表校验未通过";
   default:return "未取得固件表";
  }
 }
 internal static string IoRuntimeNote(Signals s) {
  if(s.Iommu==IoMode.Active)return "本次启动重映射已启用";
  if(s.Iommu==IoMode.DisabledAtBoot)return "本次启动重映射未启用";
  if(s.Iommu==IoMode.NotDetectedAtBoot)return "本次运行日志未报告硬件";
  return "运行态未观测";
 }
 internal static VbsMode DecodeVbs(uint? state) {
  switch(state) {
   case 0: return VbsMode.Disabled;
   case 1: return VbsMode.Configured;
   case 2: return VbsMode.Running;
   default: return VbsMode.Unknown;
  }
 }
 internal static bool? HasProperty(uint[] values,uint property) {
  if(values==null)return null;
  return Array.IndexOf(values,property)>=0;
 }
 internal static string Code(string text) {
  var match=Regex.Match((text??"").Trim(),@"\A(?:ACE[ \t]*[-:]?[ \t]*)?([0-9]{1,6})\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  return match.Success?match.Groups[1].Value:"";
 }
 internal static string ProblemLabel(Problem problem) {
  switch(problem) {
   case Problem.CpuNotice:return "提示 CPU 虚拟化未开启或被占用";
   case Problem.IoNotice:return "提示 VT-d / IOMMU 未开启";
   case Problem.SecurityNotice:return "提示内存完整性或 VBS 异常";
   default:return "自动检查（不确定弹窗类型）";
  }
 }
 static string BootText(BootMode boot) {
  switch(boot) {
   case BootMode.Auto: return "Auto：允许加载，不代表当前正在运行";
   case BootMode.Off: return "Off：默认启动项配置，不代表当前状态";
   case BootMode.Unspecified: return "未显式设置：按 Windows 默认或继承策略";
   default: return "待核实";
  }
 }
 static string VbsText(VbsMode vbs) {
  switch(vbs) {
   case VbsMode.Disabled: return "未启用";
   case VbsMode.Configured: return "已启用，但未运行";
   case VbsMode.Running: return "已启用且正在运行";
   default: return "待核实";
  }
 }
 static string State(bool? x,string yes,string no) { return x==true?yes:x==false?no:"待核实"; }
 internal static EvidenceRow[] Evidence(Signals s) {
  return new[]{
   new EvidenceRow("CPU 固件虚拟化 · VT-x / SVM",
    State(CpuState(s),s.CpuFirmware==true||s.CpuNativeFirmware?"固件已启用":"本次启动可用","Windows 报告未启用"),
    s.HypervisorStartedHere&&s.Hypervisor==true&&s.CpuFirmware!=true?"当前会话监控程序存在；本次启动事件 1 验证":s.CpuNativeFirmware?"Windows 原生固件状态 · PF_VIRT_FIRMWARE_ENABLED":"Win32_Processor · VirtualizationFirmwareEnabled"),
   new EvidenceRow("I/O 虚拟化 · VT-d / IOMMU",
    FirmwareIoStatus(s)+"；"+IoRuntimeNote(s),
    (s.FirmwareIommuTable==null?"Windows ACPI 固件表":"Windows ACPI "+s.FirmwareIommuTable)+
    (s.Iommu!=IoMode.Unknown?"；运行态来自本次启动事件 129":"；ACPI 不用于证明当前重映射状态")),
   new EvidenceRow("Windows 虚拟机监控程序",
    State(s.Hypervisor,"已检测到 · 运行中","未检测到"),"Win32_ComputerSystem；运行不等于与游戏冲突"),
   new EvidenceRow("默认 Windows 启动项 · Hypervisor",
    BootStatus(s),s.BootEvidence??"BCD 只读查询；默认项与本次运行情况分开"),
   new EvidenceRow("VBS · 基于虚拟化的安全性",VbsText(s.Vbs),"Win32_DeviceGuard · VirtualizationBasedSecurityStatus"),
   new EvidenceRow("HVCI · 内存完整性",
    State(s.HvciConfigured,"已配置","未配置")+" / "+State(s.HvciRunning,"正在运行","未运行"),
    "Win32_DeviceGuard · 分开读取配置与运行状态"),
   new EvidenceRow("Windows 虚拟化组件",
    "Hyper-V： "+State(s.HyperVFeature,"已启用","未启用")+"　虚拟机平台： "+State(s.VmPlatformFeature,"已启用","未启用")+
    "　沙盒： "+State(s.SandboxFeature,"已启用","未启用"),"Win32_OptionalFeature · 已启用不代表有虚拟机正在运行"),
   new EvidenceRow("WSL 与虚拟机服务",
    "WSL 组件： "+State(s.WslFeature,"已启用","未启用")+"　WSL 服务： "+State(s.WslServiceRunning,"运行中","未运行")+
    "　虚拟机计算服务： "+State(s.ComputeRunning,"运行中","未运行"),"Windows 组件和服务；未启动或枚举用户发行版")
  };
 }
 internal static Recommendation Decide(Signals s,Problem problem,string inputCode) {
  string code=Code(inputCode);
  string note=code=="1005"?"ACE 1005：未找到官方公开资料确认唯一根因，不能单凭错误码判定 Hyper-V 冲突。":
   code!=""?"ACE "+code+"：未收录可核实的官方映射，按弹窗原文及 Windows 证据继续排查。":"";
  if(problem==Problem.IoNotice && s.Iommu==IoMode.Active)
   return new Recommendation("本次启动已启用 I/O 重映射","Windows 启动日志已确认 I/O 重映射。若游戏仍提示未启用，请保留完整弹窗。",NextStep.PreviewReport,note);
  if(problem==Problem.IoNotice)
   return new Recommendation("核对 I/O 虚拟化，而不是重复切换 Hyper-V",
    "VT-d / IOMMU 与 CPU 的 VT-x / SVM 不同。可在 Windows 系统信息查看内核 DMA 保护，再按设备厂商资料核对 UEFI；DMA 保护为关也不能单独证明 IOMMU 未启用。",NextStep.IoGuide,note);
  if(problem==Problem.SecurityNotice)
   return new Recommendation("查看 Windows 安全中心提供的状态",
    "在“设备安全性 → 内核隔离”核对内存完整性；如果 Windows 列出不兼容的驱动，请向设备或驱动厂商核对更新。不要因游戏提示关闭安全功能。",NextStep.WindowsSecurity,note);
  if(CpuState(s)==false)
   return new Recommendation("先核实固件 CPU 虚拟化",
    "Windows 报告 CPU 虚拟化未启用。打开微软指南，并按电脑厂商说明核对 UEFI 的 Intel VT-x 或 AMD SVM；这不是自动修复，也不代表已定位游戏报错。",NextStep.CpuGuide,note);
  if(s.Vbs==VbsMode.Configured || (s.HvciConfigured==true && s.HvciRunning==false))
   return new Recommendation("检查已配置但未运行的 Windows 安全功能",
    "当配置和运行状态不一致时，先查看 Windows 安全中心的提示。该发现不证明它是游戏报错的原因。",NextStep.WindowsSecurity,note);
  if(problem==Problem.CpuNotice)
   return new Recommendation("继续核对 Windows 系统信息",
    "查看“系统摘要”的虚拟化与内核 DMA 保护。已检测到监控程序不等于发生冲突；如果仍弹窗，请保留完整报错并联系腾讯客服。",NextStep.SystemInfo,note);
  if(code!="")
   return new Recommendation("保留现场，核对完整弹窗",
    "先预览只包含状态和错误码的报告，再按需要自行复制并随完整弹窗交给腾讯客服。诊断不会上传，也不会保证游戏能通过检查。",NextStep.PreviewReport,note);
  return new Recommendation("查看 Windows 的另一份只读证据",
   "在“系统摘要”核对虚拟化、基于虚拟化的安全性与内核 DMA 保护。没有足够证据时，不猜测虚拟化冲突。若有弹窗，选择与原文一致的项目。",NextStep.SystemInfo,note);
 }
 internal static string Summary(Signals s,Problem problem) {
  if(problem==Problem.IoNotice)
   return s.Iommu==IoMode.Active?"本次启动已启用 I/O 重映射":s.Iommu==IoMode.DisabledAtBoot?"本次启动未启用 I/O 重映射":s.DmaAvailable==true?"检测到 DMA 防护能力":"暂未确认 VT-d / IOMMU";
  if(problem==Problem.SecurityNotice) {
   if(s.HvciRunning==true)return "内存完整性正在运行";
   if(s.HvciRunning==false)return "内存完整性未运行";
   return "暂未读取到内存完整性状态";
  }
  if(CpuState(s)==false)return "Windows 报告 CPU 虚拟化未启用";
  if(s.HvciConfigured==true&&s.HvciRunning==false)return "内存完整性已配置，但未运行";
  if(s.Vbs==VbsMode.Configured)return "VBS 已启用，但未运行";
  if(CpuState(s)==true&&s.Iommu==IoMode.Active)return "CPU 与 I/O 虚拟化均可用";
  if(s.Hypervisor==true)return "检测到 Windows 监控程序";
  if(CpuState(s)==true)return "CPU 虚拟化已启用";
  if(s.Hypervisor==false)return "未检测到 Windows 监控程序";
  return "暂未找到明确原因";
 }
 internal static string ShortAdvice(Signals s,Problem problem,string inputCode) {
  var decision=Decide(s,problem,inputCode);
  string code=Code(inputCode);
  string advice;
  if(problem==Problem.IoNotice)advice=s.Iommu==IoMode.Active?"Windows 已确认本次的 I/O 重映射。若游戏仍提示未启用，请保留完整弹窗。":"VT-d / IOMMU 与 CPU 虚拟化不是同一项。可查看对应的 Windows 说明。";
  else if(decision.Action==NextStep.CpuGuide)advice="按微软指南核对 BIOS 里的 Intel VT-x 或 AMD SVM。";
  else if(decision.Action==NextStep.WindowsSecurity)advice="到 Windows 安全中心的「设备安全性 → 内核隔离」核对状态。";
  else if(decision.Action==NextStep.PreviewReport)advice=code!=""?"ACE "+code+" 尚未定位；可查看报告，反馈时附上完整弹窗。":"可查看已核实的状态，再与游戏完整弹窗对照。";
  else if(s.Hypervisor==true)advice="仅凭监控程序运行无法判断冲突。可按弹窗提示继续排查。";
  else advice="可打开 Windows 系统信息核对。遇到弹窗，也可以在下方选择提示类型。";
  if(code.Length>0 && decision.Action!=NextStep.PreviewReport)advice+=" 仅凭 "+code+" 不能确认原因。";
  if(code.Length==0 && !string.IsNullOrWhiteSpace(inputCode))advice+=" 报错码请输入数字。";
  return advice;
 }
 internal static string Report(Signals s,Problem problem,string inputCode) {
  var rec=Decide(s,problem,inputCode);
  var b=new StringBuilder("DeltaVT · 只读诊断报告\r\n");
  b.AppendLine("排查场景："+ProblemLabel(problem));
  b.AppendLine("符合游戏配置："+GameProfilePlan.Evaluate(s).Breakdown+"（非游戏可运行性判定）");
  if(rec.CodeNote.Length>0)b.AppendLine(rec.CodeNote);
  foreach(var row in Evidence(s))b.AppendLine(row.Name+"："+row.Value);
  b.AppendLine("建议："+rec.Title);
  b.AppendLine("本报告不判断游戏是否可通过检测。");
  return b.ToString();
 }
}
