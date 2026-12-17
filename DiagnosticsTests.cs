using System;
using System.Text;

static class DiagnosticsTests {
 static int passed;
 static void Check(string name, bool ok) {
  if(!ok) throw new Exception("FAIL: "+name);
  passed++;
 }
 internal static int Count { get { return passed; } }
 internal static void Run() {
  string entry="Windows Boot Loader\r\nidentifier {10c1922f-5514-4d2c-9106-81fc60b3845e}\r\n";
  Check("successful host launch supersedes hidden firmware bit", DiagnosticRules.CpuState(new Signals{CpuFirmware=false,Hypervisor=true,HypervisorStartedHere=true})==true);
  Check("earlier boot is rejected", !DiagnosticRules.BootEventInScope(new DateTime(2026,12,17,0,45,59,DateTimeKind.Utc),new DateTime(2026,12,17,0,46,0,DateTimeKind.Utc),new DateTime(2026,12,17,0,55,0,DateTimeKind.Utc)));
  Check("current boot event accepted", DiagnosticRules.BootEventInScope(new DateTime(2026,12,17,0,46,10,DateTimeKind.Utc),new DateTime(2026,12,17,0,46,0,DateTimeKind.Utc),new DateTime(2026,12,17,0,55,0,DateTimeKind.Utc)));
  Check("future event is rejected", !DiagnosticRules.BootEventInScope(new DateTime(2026,12,17,1,0,0,DateTimeKind.Utc),new DateTime(2026,12,17,0,46,0,DateTimeKind.Utc),new DateTime(2026,12,17,0,55,0,DateTimeKind.Utc)));
  Check("IOMMU event confirms I/O enabled", DiagnosticRules.DecodeIommuEvent("<Event><EventData><Data Name='HardwarePresent'>true</Data><Data Name='HardwareEnabled'>true</Data></EventData></Event>")==IoMode.Active);
  Check("IOMMU event reports present but not enabled", DiagnosticRules.DecodeIommuEvent("<Event><EventData><Data Name='HardwarePresent'>true</Data><Data Name='HardwareEnabled'>false</Data></EventData></Event>")==IoMode.DisabledAtBoot);
  Check("IOMMU contradictory or incomplete values remain unknown", DiagnosticRules.DecodeIommuEvent("<Event><EventData><Data Name='HardwarePresent'>false</Data><Data Name='HardwareEnabled'>true</Data></EventData></Event>")==IoMode.Unknown && DiagnosticRules.DecodeIommuEvent("<Event />")==IoMode.Unknown);
  Check("IOMMU hardware not reported at boot is not a BIOS diagnosis", DiagnosticRules.DecodeIommuEvent("<Event><EventData><Data Name='HardwarePresent'>false</Data><Data Name='HardwareEnabled'>false</Data></EventData></Event>")==IoMode.NotDetectedAtBoot);
  Check("only allow known optional-feature values", DiagnosticRules.FeatureEnabled(1)==true && DiagnosticRules.FeatureEnabled(2)==false && DiagnosticRules.FeatureEnabled(3)==false && DiagnosticRules.FeatureEnabled(4)==null);
  Check("optional feature does not imply a running subsystem", !DiagnosticRules.Report(new Signals{WslFeature=true},Problem.Auto,"").Contains("WSL 服务：运行中"));
  Check("permission limitation is named instead of vague unknown", DiagnosticRules.Evidence(new Signals())[3].Value.Contains("需授权读取启动项"));
  Check("four independently validated layers count as four identified", DiagnosticRules.ResolvedLayers(new Signals{CpuFirmware=false,Hypervisor=true,HypervisorStartedHere=true,Iommu=IoMode.Active,Vbs=VbsMode.Running,HvciRunning=false})==4);
  Check("BCD Auto", DiagnosticRules.ParseBoot(entry+"hypervisorlaunchtype     Auto\r\n")==BootMode.Auto);
  Check("BCD Off", DiagnosticRules.ParseBoot(entry+"hypervisorlaunchtype     Off\r\n")==BootMode.Off);
  Check("BCD absent explicit mode", DiagnosticRules.ParseBoot(entry)==BootMode.Unspecified);
  Check("BCD read failure stays unknown", DiagnosticRules.ParseBoot("Access is denied.")==BootMode.Unknown);
  Check("BCD unexpected mode stays unknown", DiagnosticRules.ParseBoot(entry+"hypervisorlaunchtype     Other")==BootMode.Unknown);
  Check("BCD unexpected extra record stays unknown", DiagnosticRules.ParseBoot(entry+entry)==BootMode.Unknown);
  Check("CPU firmware positive observed", DiagnosticRules.CpuState(new Signals{CpuFirmware=true,Hypervisor=false})==true);
  Check("CPU firmware negative confirmed only with no detected hypervisor", DiagnosticRules.CpuState(new Signals{CpuFirmware=false,Hypervisor=false})==false);
  Check("CPU firmware negative plus hypervisor not diagnosed as off", DiagnosticRules.CpuState(new Signals{CpuFirmware=false,Hypervisor=true})==null);
  Check("CPU firmware negative + unobserved hypervisor is inconclusive", DiagnosticRules.CpuState(new Signals{CpuFirmware=false})==null);
  Check("Hypervisor presence alone not proof of firmware state", DiagnosticRules.CpuState(new Signals{Hypervisor=true})==null);
  Check("VBS configured not running", DiagnosticRules.DecodeVbs(1)==VbsMode.Configured);
  Check("VBS disabled and running are distinct", DiagnosticRules.DecodeVbs(0)==VbsMode.Disabled && DiagnosticRules.DecodeVbs(2)==VbsMode.Running);
  Check("unrecognized VBS value stays unknown", DiagnosticRules.DecodeVbs(70)==VbsMode.Unknown);
  Check("HVCI missing WMI array is unknown", DiagnosticRules.HasProperty(null,2)==null);
  Check("HVCI is not Credential Guard", DiagnosticRules.HasProperty(new uint[]{1,3},2)==false && DiagnosticRules.HasProperty(new uint[]{0},2)==false);
  Check("HVCI present with multiple services", DiagnosticRules.HasProperty(new uint[]{1,2},2)==true);
  Check("DMA capability does not equate to firmware setting", DiagnosticRules.Evidence(new Signals{DmaAvailable=true})[1].Value.Contains("未取得固件表"));
  Check("DMA absence does not imply disabled firmware", DiagnosticRules.Evidence(new Signals{DmaAvailable=false})[1].Value.Contains("未取得固件表"));
  Check("conflicting current/next settings are shown independently", DiagnosticRules.Evidence(new Signals{Hypervisor=true,Boot=BootMode.Off})[2].Value.Contains("已检测到") && DiagnosticRules.Evidence(new Signals{Hypervisor=true,Boot=BootMode.Off})[3].Value.Contains("Off"));
  Check("secure Windows settings suggested for configured HVCI not running", DiagnosticRules.Decide(new Signals{HvciConfigured=true,HvciRunning=false}, Problem.Auto, "").Action==NextStep.WindowsSecurity);
  Check("UEFI guide based on firmware evidence", DiagnosticRules.Decide(new Signals{CpuFirmware=false,Hypervisor=false},Problem.Auto,"").Action==NextStep.CpuGuide);
  Check("I/O prompt explicit and independent of CPU", DiagnosticRules.Decide(new Signals{CpuFirmware=true,DmaAvailable=true},Problem.IoNotice,"1005").Action==NextStep.IoGuide);
  Check("Windows security prompt routed to Windows Security", DiagnosticRules.Decide(new Signals{},Problem.SecurityNotice,"").Action==NextStep.WindowsSecurity);
  Check("hypervisor present is not diagnosed as conflict", DiagnosticRules.Decide(new Signals{CpuFirmware=true,Hypervisor=true},Problem.CpuNotice,"").Action==NextStep.SystemInfo);
  Check("ACE 1005 not falsely mapped to Hyper-V", DiagnosticRules.Decide(new Signals{CpuFirmware=true,Hypervisor=true,Vbs=VbsMode.Running},Problem.Auto,"1005").Action==NextStep.PreviewReport);
  Check("ACE 1005 retains uncertainty even with firmware evidence", DiagnosticRules.Decide(new Signals{CpuFirmware=false,Hypervisor=false},Problem.Auto,"1005").CodeNote.Contains("不能单凭"));
  Check("unknown error prioritized for report without guessing cause", DiagnosticRules.Decide(new Signals{},Problem.Auto,"123456").Action==NextStep.PreviewReport);
  Check("invalid free text never included in report", !DiagnosticRules.Report(new Signals{},Problem.Auto,@"C:\Users\secret").Contains("secret"));
  Check("ACE code normalization bounded", DiagnosticRules.Code(" ace 1005 ")=="1005" && DiagnosticRules.Code("1https://test")=="");
  Check("report contains only whitelisted fields and sanitized code", DiagnosticRules.Report(new Signals{HvciConfigured=true,HvciRunning=false},Problem.Auto,"ACE 1005").Contains("已配置 / 未运行"));
  Check("explicit user opening only trusted action targets", SafeTargets.For(NextStep.WindowsSecurity)=="ms-settings:windowsdefender" && SafeTargets.For(NextStep.TencentSupport)=="https://kf.qq.com/" && SafeTargets.For(NextStep.PreviewReport)==null && SafeTargets.For((NextStep)99)==null);
 }
}
