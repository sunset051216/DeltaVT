using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;

sealed class BcdReadResult {
 internal readonly BootMode Mode;
 internal readonly BootReadIssue Issue;
 internal readonly bool Structured;
 internal BcdReadResult(BootMode mode,BootReadIssue issue,bool structured=false){Mode=mode;Issue=issue;Structured=structured;}
 internal string Source {get{return Structured?"Windows BCD 结构化读取":"BCDEdit 兼容读取";}}
 internal int ToExit(){
  if(Mode!=BootMode.Unknown) {
   int baseCode=Structured?71:61;
   return baseCode+(Mode==BootMode.Off?0:Mode==BootMode.Auto?1:2);
  }
  switch(Issue){
   case BootReadIssue.RequiresAuthorization:return 60;
   case BootReadIssue.TimedOut:return 65;
   case BootReadIssue.UnrecognizedOutput:return 66;
   case BootReadIssue.AccessDenied:return 67;
   case BootReadIssue.DefaultEntryUnavailable:return 68;
   default:return 64;
  }
 }
 internal static BcdReadResult FromExit(int exit) {
  if(exit>=61&&exit<=63||exit>=71&&exit<=73) {
   int offset=exit%10;
   return new BcdReadResult(offset==1?BootMode.Off:offset==2?BootMode.Auto:BootMode.Unspecified,BootReadIssue.None,exit>=71);
  }
  switch(exit){
   case 60:return new BcdReadResult(BootMode.Unknown,BootReadIssue.RequiresAuthorization);
   case 64:return new BcdReadResult(BootMode.Unknown,BootReadIssue.ReadFailed);
   case 65:return new BcdReadResult(BootMode.Unknown,BootReadIssue.TimedOut);
   case 66:return new BcdReadResult(BootMode.Unknown,BootReadIssue.UnrecognizedOutput);
   case 67:return new BcdReadResult(BootMode.Unknown,BootReadIssue.AccessDenied);
   case 68:return new BcdReadResult(BootMode.Unknown,BootReadIssue.DefaultEntryUnavailable);
   default:return new BcdReadResult(BootMode.Unknown,BootReadIssue.WorkerFailed);
  }
 }
}

static class BcdReader {
 const uint DefaultObject=0x23000003, HypervisorLaunch=0x250000F0, WindowsLoader=0x10200003;
 const string BootManager="{9dea862c-5cdd-4e70-acc1-f32b344d4795}";
 static readonly InvokeMethodOptions Timeout=new InvokeMethodOptions{Timeout=TimeSpan.FromSeconds(6)};
 static BcdReadResult Miss(BootReadIssue issue){return new BcdReadResult(BootMode.Unknown,issue);}
 internal static BootMode DecodeStructured(ulong value){return value==0?BootMode.Off:value==1?BootMode.Auto:BootMode.Unknown;}
 internal static BcdReadResult Prefer(Func<BcdReadResult> wmi,Func<BcdReadResult> cli) {
  var primary=wmi();
  if(primary.Mode!=BootMode.Unknown)return primary;
  var alternate=cli();
  return alternate.Mode==BootMode.Unknown&&alternate.Issue==BootReadIssue.ReadFailed&&
    (primary.Issue==BootReadIssue.DefaultEntryUnavailable||primary.Issue==BootReadIssue.AccessDenied)?primary:alternate;
 }
 internal static BcdReadResult Read(){return Prefer(Structured,Compatible);}
 static bool Success(ManagementBaseObject result){return result!=null && true.Equals(result["ReturnValue"]);}
 static ManagementBaseObject Element(ManagementObject obj,uint type) {
  using(var props=obj.GetMethodParameters("GetElement")){
   props["Type"]=type;
   using(var result=obj.InvokeMethod("GetElement",props,Timeout))
    return Success(result)?result["Element"] as ManagementBaseObject:null;
  }
 }
 static ManagementObject OpenObject(ManagementScope scope,ManagementObject store,Guid id,uint? expectedType) {
  using(var props=store.GetMethodParameters("OpenObject")){
   props["Id"]=id.ToString("B");
   using(var result=store.InvokeMethod("OpenObject",props,Timeout)){
    if(!Success(result))return null;
    using(var value=result["Object"] as ManagementBaseObject){
     if(value==null||!id.ToString("B").Equals(value["Id"] as string,StringComparison.OrdinalIgnoreCase)||
        (expectedType.HasValue&&!expectedType.Value.Equals(value["Type"])))return null;
    }
   }
  }
  return new ManagementObject(scope,new ManagementPath("BcdObject.StoreFilePath=\"\",Id=\""+id.ToString("B")+"\""),null);
 }
 static BcdReadResult Structured() {
  try{
   var scope=new ManagementScope(@"\\.\root\WMI",new ConnectionOptions {
    Impersonation=ImpersonationLevel.Impersonate,EnablePrivileges=true,Timeout=TimeSpan.FromSeconds(5)
   });
   scope.Connect();
   using(var type=new ManagementClass(scope,new ManagementPath("BcdStore"),null))
   using(var query=type.GetMethodParameters("OpenStore")){
    query["File"]="";
    using(var open=type.InvokeMethod("OpenStore",query,Timeout))
     if(!Success(open))return Miss(BootReadIssue.ReadFailed);
   }
   using(var store=new ManagementObject(scope,new ManagementPath("BcdStore.FilePath=\"\""),null))
   using(var manager=OpenObject(scope,store,Guid.Parse(BootManager),null)){
    if(manager==null)return Miss(BootReadIssue.DefaultEntryUnavailable);
    Guid id;
    using(var entry=Element(manager,DefaultObject)){
     if(entry==null || !Guid.TryParseExact(entry["Id"] as string,"B",out id)||id==Guid.Empty)return Miss(BootReadIssue.DefaultEntryUnavailable);
    }
    using(var loader=OpenObject(scope,store,id,WindowsLoader)){
     if(loader==null)return Miss(BootReadIssue.DefaultEntryUnavailable);
     using(var response=loader.InvokeMethod("EnumerateElementTypes",null,Timeout)) {
      if(!Success(response))return Miss(BootReadIssue.ReadFailed);
      var types=response["Types"] as uint[];
      if(types==null)return Miss(BootReadIssue.UnrecognizedOutput);
      if(Array.IndexOf(types,HypervisorLaunch)<0)return new BcdReadResult(BootMode.Unspecified,BootReadIssue.None,true);
     }
     using(var value=Element(loader,HypervisorLaunch)){
      if(value==null||!(value["Integer"] is ulong))return Miss(BootReadIssue.UnrecognizedOutput);
      var mode=DecodeStructured((ulong)value["Integer"]);
      return mode==BootMode.Unknown?Miss(BootReadIssue.UnrecognizedOutput):new BcdReadResult(mode,BootReadIssue.None,true);
     }
    }
   }
  }catch(UnauthorizedAccessException){return Miss(BootReadIssue.AccessDenied);}
   catch(System.Security.SecurityException){return Miss(BootReadIssue.AccessDenied);}
   catch(ManagementException e){return Miss(e.ErrorCode==ManagementStatus.AccessDenied?BootReadIssue.AccessDenied:e.ErrorCode==ManagementStatus.Timedout?BootReadIssue.TimedOut:BootReadIssue.ReadFailed);}
   catch(System.Runtime.InteropServices.COMException){return Miss(BootReadIssue.ReadFailed);}
   catch(InvalidOperationException){return Miss(BootReadIssue.ReadFailed);}
 }
 static bool Header(string text,out Guid id) {
  id=Guid.Empty;
  if(string.IsNullOrWhiteSpace(text)||text.Length>32768)return false;
  string[] lines=text.Split('\n');
  int divider=-1;
  for(int i=0;i<lines.Length;i++){
   if(!Regex.IsMatch(lines[i].Trim(),@"^-{5,}$"))continue;
   if(divider!=-1)return false;
   divider=i;
  }
  if(divider<1||divider+1>=lines.Length)return false;
  var first=Regex.Match(lines[divider+1],@"^[^\r\n{}]+?[ \t]+(\{[0-9a-fA-F-]{36}\})[ \t]*\r?$");
  return first.Success&&Guid.TryParseExact(first.Groups[1].Value,"B",out id)&&id!=Guid.Empty;
 }
 internal static BootMode ParseLoader(string text){return ParseLoader(text,null);}
 static BootMode ParseLoader(string text,Guid? expected) {
  Guid id;
  if(!Header(text,out id)||(expected.HasValue&&id!=expected.Value) ||
     Regex.Matches(text,@"(?im)^[ \t]*path[ \t]+\\(?:WINDOWS|WINNT)\\system32\\winload\.(?:efi|exe)[ \t]*\r?$").Count!=1)return BootMode.Unknown;
  var fields=Regex.Matches(text,@"(?im)^[ \t]*hypervisorlaunchtype(?=[ \t\r\n]|$)([^\r\n]*)");
  if(fields.Count==0)return BootMode.Unspecified;
  if(fields.Count!=1)return BootMode.Unknown;
  string val=fields[0].Groups[1].Value.Trim();
  if(val.Equals("Off",StringComparison.OrdinalIgnoreCase))return BootMode.Off;
  if(val.Equals("Auto",StringComparison.OrdinalIgnoreCase))return BootMode.Auto;
  return BootMode.Unknown;
 }
 sealed class Query {
  internal readonly string Output;internal readonly BootReadIssue Issue;
  internal Query(string output,BootReadIssue issue){Output=output;Issue=issue;}
 }
 static Query RunEnum(string selector) {
  // Callers pass only {default}, BOOTMGR or a normalized GUID from the manager's actual default field.
  var cmd=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"bcdedit.exe"),"/enum "+selector+" /v") {
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
  };
  try{using(var child=new Process{StartInfo=cmd}){
   var output=new StringBuilder();var error=new StringBuilder();
   child.OutputDataReceived+=(sender,e)=>{if(e.Data!=null&&output.Length<32768)output.AppendLine(e.Data);};
   child.ErrorDataReceived+=(sender,e)=>{if(e.Data!=null&&error.Length<32768)error.AppendLine(e.Data);};
   if(!child.Start())return new Query(null,BootReadIssue.ReadFailed);
   child.BeginOutputReadLine();child.BeginErrorReadLine();
   if(!child.WaitForExit(5000)){
    try{child.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    return new Query(null,BootReadIssue.TimedOut);
   }
   child.WaitForExit();
   if(child.ExitCode==0)return new Query(output.ToString(),BootReadIssue.None);
   string message=output.ToString()+error.ToString();
   bool denied=Regex.IsMatch(message,@"Access is denied|访问被拒绝|拒绝访问|0x80070005",RegexOptions.IgnoreCase);
   return new Query(null,denied?BootReadIssue.AccessDenied:BootReadIssue.ReadFailed);
  }}catch(System.ComponentModel.Win32Exception e){return new Query(null,e.NativeErrorCode==5?BootReadIssue.AccessDenied:BootReadIssue.ReadFailed);}
   catch(InvalidOperationException){return new Query(null,BootReadIssue.ReadFailed);}
 }
 static BcdReadResult Compatible() {
  var direct=RunEnum("{default}");
  BootMode mode=ParseLoader(direct.Output);
  if(mode!=BootMode.Unknown)return new BcdReadResult(mode,BootReadIssue.None);
  if(direct.Issue==BootReadIssue.AccessDenied||direct.Issue==BootReadIssue.TimedOut)return Miss(direct.Issue);
  var manager=RunEnum("BOOTMGR");Guid managerId;
  if(manager.Issue==BootReadIssue.AccessDenied||manager.Issue==BootReadIssue.TimedOut)return Miss(manager.Issue);
  if(manager.Issue==BootReadIssue.None&&Header(manager.Output,out managerId)&&managerId==Guid.Parse(BootManager)){
   var matches=Regex.Matches(manager.Output,@"(?im)^[ \t]*default[ \t]+(\{[0-9a-f-]{36}\})[ \t]*\r?$");
   Guid id;
   if(matches.Count!=1||!Guid.TryParseExact(matches[0].Groups[1].Value,"B",out id)||id==Guid.Empty)return Miss(BootReadIssue.DefaultEntryUnavailable);
   var explicitLoader=RunEnum(id.ToString("B"));
   if(explicitLoader.Issue!=BootReadIssue.None)return Miss(explicitLoader.Issue);
   mode=ParseLoader(explicitLoader.Output,id);
   return mode==BootMode.Unknown?Miss(BootReadIssue.UnrecognizedOutput):new BcdReadResult(mode,BootReadIssue.None);
  }
  return Miss(direct.Issue==BootReadIssue.None||manager.Issue==BootReadIssue.None?BootReadIssue.UnrecognizedOutput:BootReadIssue.ReadFailed);
 }
}
