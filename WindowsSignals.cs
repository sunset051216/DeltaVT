using System;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Management;
using System.Security.Principal;
using System.Text;

static class WindowsSignals {
 const uint PF_VIRT_FIRMWARE_ENABLED=21;
 [System.Runtime.InteropServices.DllImport("kernel32.dll")]
 [return:System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
 static extern bool IsProcessorFeaturePresent(uint feature);

 static T TryRead<T>(Func<T> read,T fallback) {
  try { return read(); }
  catch(EventLogException) { return fallback; }
  catch(ManagementException) { return fallback; }
  catch(UnauthorizedAccessException) { return fallback; }
  catch(System.Runtime.InteropServices.COMException) { return fallback; }
  catch(System.ComponentModel.Win32Exception) { return fallback; }
  catch(InvalidOperationException) { return fallback; }
  catch(System.Security.SecurityException) { return fallback; }
 }
 static ManagementObjectSearcher Search(string scope,string query) {
  return new ManagementObjectSearcher(scope,query,new EnumerationOptions {
   ReturnImmediately=true, Rewindable=false, Timeout=TimeSpan.FromSeconds(3)
  });
 }
 static bool? ReadFlag(string type,string field) {
  using(var search=Search(@"root\CIMV2","SELECT "+field+" FROM "+type))
  using(var rows=search.Get()) {
   bool? result=null;
   foreach(ManagementObject row in rows) using(row) {
    var item=row[field] as bool?;
    if(!item.HasValue || (result.HasValue && item.Value!=result.Value))return null;
    result=item;
   }
   return result;
  }
 }
 static bool ReadGuard(Signals target) {
  const string fields="VirtualizationBasedSecurityStatus, SecurityServicesConfigured, SecurityServicesRunning, AvailableSecurityProperties";
  using(var search=Search(@"root\Microsoft\Windows\DeviceGuard","SELECT "+fields+" FROM Win32_DeviceGuard"))
  using(var rows=search.Get()) {
   foreach(ManagementObject row in rows) using(row) {
    var vbs=DiagnosticRules.DecodeVbs(row["VirtualizationBasedSecurityStatus"] as uint?);
    var configured=DiagnosticRules.HasProperty(row["SecurityServicesConfigured"] as uint[],2);
    var running=DiagnosticRules.HasProperty(row["SecurityServicesRunning"] as uint[],2);
    var dma=DiagnosticRules.HasProperty(row["AvailableSecurityProperties"] as uint[],3);
    target.Vbs=vbs; target.HvciConfigured=configured; target.HvciRunning=running; target.DmaAvailable=dma;
    return true;
   }
  }
  return false;
 }
 static DateTime? ReadBootTime() {
  using(var search=Search(@"root\CIMV2","SELECT LastBootUpTime FROM Win32_OperatingSystem"))
  using(var rows=search.Get())
   foreach(ManagementObject row in rows)using(row) {
    string value=row["LastBootUpTime"] as string;
    if(!string.IsNullOrEmpty(value))return ManagementDateTimeConverter.ToDateTime(value);
   }
  return null;
 }
 static bool ReadLaunchEvents(Signals target) {
  DateTime? boot=ReadBootTime();
  if(!boot.HasValue)return false;
  DateTime now=DateTime.UtcNow;
  // Structured events are scoped to this boot. Never reuse yesterday's positive VT/IOMMU evidence.
  string stamp=boot.Value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",CultureInfo.InvariantCulture);
  const string provider="Microsoft-Windows-Hyper-V-Hypervisor";
  string xpath="*[System[Provider[@Name='"+provider+"'] and (EventID=1 or EventID=129) and TimeCreated[@SystemTime >= '"+stamp+"']]]";
  var query=new EventLogQuery("System",PathType.LogName,xpath){ReverseDirection=true};
  bool sawIo=false;
  using(var reader=new EventLogReader(query))
   for(int remaining=8;remaining>0;remaining--)using(var item=reader.ReadEvent(TimeSpan.FromMilliseconds(300))) {
    if(item==null)break;
    if(item.ProviderName!=provider || !item.TimeCreated.HasValue || !DiagnosticRules.BootEventInScope(item.TimeCreated.Value,boot.Value,now))continue;
    if(item.Id==1)target.HypervisorStartedHere=true;
    else if(item.Id==129&&!sawIo){target.Iommu=DiagnosticRules.DecodeIommuEvent(item.ToXml());sawIo=true;}
    if(target.HypervisorStartedHere&&sawIo)break;
   }
  return target.HypervisorStartedHere||sawIo;
 }
 static bool ReadFeatures(Signals target) {
  const string query="SELECT Name,InstallState FROM Win32_OptionalFeature WHERE Name='Microsoft-Hyper-V-All' OR Name='VirtualMachinePlatform' OR Name='Microsoft-Windows-Subsystem-Linux' OR Name='Containers-DisposableClientVM'";
  using(var search=Search(@"root\CIMV2",query))
  using(var rows=search.Get())
   foreach(ManagementObject row in rows)using(row) {
    bool? enabled=DiagnosticRules.FeatureEnabled(row["InstallState"] as uint?);
    switch(row["Name"] as string){
     case "Microsoft-Hyper-V-All":target.HyperVFeature=enabled;break;
     case "VirtualMachinePlatform":target.VmPlatformFeature=enabled;break;
     case "Microsoft-Windows-Subsystem-Linux":target.WslFeature=enabled;break;
     case "Containers-DisposableClientVM":target.SandboxFeature=enabled;break;
    }
   }
  return true;
 }
 static bool ReadServices(Signals target) {
  const string query="SELECT Name,State FROM Win32_Service WHERE Name='vmcompute' OR Name='WSLService' OR Name='LxssManager'";
  using(var search=Search(@"root\CIMV2",query))
  using(var rows=search.Get())
   foreach(ManagementObject row in rows)using(row) {
    string state=row["State"] as string;
    if(string.IsNullOrEmpty(state))continue;
    bool running="Running".Equals(state,StringComparison.OrdinalIgnoreCase);
    switch(row["Name"] as string) {
     case "vmcompute":target.ComputeRunning=running;break;
     case "WSLService":target.WslServiceRunning=running;break;
     case "LxssManager":if(target.WslServiceRunning!=true)target.WslServiceRunning=running;break;
    }
   }
  return true;
 }
 internal static BcdReadResult ReadBoot(){return BcdReader.Read();}
 internal static Signals Read() {
  var result=new Signals();
  result.Hypervisor=TryRead(()=>ReadFlag("Win32_ComputerSystem","HypervisorPresent"),(bool?)null);
  result.CpuFirmware=TryRead(()=>ReadFlag("Win32_Processor","VirtualizationFirmwareEnabled"),(bool?)null);
  TryRead(()=>ReadGuard(result),false);
  result.CpuNativeFirmware=IsProcessorFeaturePresent(PF_VIRT_FIRMWARE_ENABLED);
  FirmwareAcpi.Read(result);
  if(result.Hypervisor==true)TryRead(()=>ReadLaunchEvents(result),false);
  TryRead(()=>ReadFeatures(result),false);
  TryRead(()=>ReadServices(result),false);
  result.BootReadAllowed=TryRead(()=>{
   using(var identity=WindowsIdentity.GetCurrent())
    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
  },false);
  if(result.BootReadAllowed){
   var read=TryRead(ReadBoot,new BcdReadResult(BootMode.Unknown,BootReadIssue.ReadFailed));
   result.Boot=read.Mode;result.BootIssue=read.Issue;
   if(read.Mode!=BootMode.Unknown)result.BootEvidence=read.Source;
  }else result.BootIssue=BootReadIssue.RequiresAuthorization;
  return result;
 }
}
