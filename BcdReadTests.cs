using System;
static class BcdReadTests {
 internal static int Count {get;private set;}
 static void Check(string name,bool ok){if(!ok)throw new Exception("BCD READ FAIL: "+name);Count++;}
 static string Loader(string heading,string idLabel,string mode){
  return heading+"\r\n-------------------\r\n"+idLabel+"                  {11111111-1111-1111-1111-111111111111}\r\n"+
   "device                  partition=C:\r\npath                    \\WINDOWS\\system32\\winload.efi\r\n"+
   "description             Windows 11\r\n"+mode;
 }
 internal static void Run(){
  string zh=Loader("Windows 启动加载器","标识符","hypervisorlaunchtype    Off\r\n");
  Check("RC4 rejects Windows Chinese output",DiagnosticRules.ParseBoot(zh)==BootMode.Unknown);
  Check("RC5 handles Chinese label without relying on text",BcdReader.ParseLoader(zh)==BootMode.Off);
  Check("fallback handles English without changing English support",BcdReader.ParseLoader(Loader("Windows Boot Loader","identifier","hypervisorlaunchtype   Auto"))==BootMode.Auto);
  Check("verified loader with field missing is unspecified",BcdReader.ParseLoader(Loader("Windows 启动加载器","标识符",""))==BootMode.Unspecified);
  Check("unrecognized switch value is not guessed",BcdReader.ParseLoader(Loader("Windows 启动加载器","标识符","hypervisorlaunchtype   Invalid"))==BootMode.Unknown);
  Check("ambiguous response is rejected",BcdReader.ParseLoader(zh+zh)==BootMode.Unknown);
  Check("requires a Windows loader, not a random GUID",BcdReader.ParseLoader(zh.Replace("winload.efi","grubx64.efi"))==BootMode.Unknown);
  Check("arbitrary GUID elsewhere is not accepted as identifier",BcdReader.ParseLoader(zh.Replace("标识符                  {11111111-1111-1111-1111-111111111111}","description stuff")+"\r\ndescription {11111111-1111-1111-1111-111111111111}\r\n")==BootMode.Unknown);
  Check("guid-like id of all zeroes is refused",BcdReader.ParseLoader(zh.Replace("11111111-1111-1111-1111-111111111111","00000000-0000-0000-0000-000000000000"))==BootMode.Unknown);
  Check("bounded text",BcdReader.ParseLoader(new string('a',40000)+zh)==BootMode.Unknown);
  Check("structured Windows integer domains remain strict",BcdReader.DecodeStructured(0)==BootMode.Off&&BcdReader.DecodeStructured(1)==BootMode.Auto&&BcdReader.DecodeStructured(2)==BootMode.Unknown);
  int fallbacks=0;
  BcdReadResult fromWmi=BcdReader.Prefer(()=>new BcdReadResult(BootMode.Off,BootReadIssue.None,true),()=>{fallbacks++;return null;});
  Check("successful structured read does not invoke CLI",fromWmi.Mode==BootMode.Off&&fromWmi.Structured&&fallbacks==0);
  BcdReadResult fromCli=BcdReader.Prefer(()=>new BcdReadResult(BootMode.Unknown,BootReadIssue.ReadFailed),()=>{fallbacks++;return new BcdReadResult(BootMode.Off,BootReadIssue.None);});
  Check("failure falls back to verified loader text",fromCli.Mode==BootMode.Off&&!fromCli.Structured&&fallbacks==1);
  Check("format, timeout and access failures are distinct through worker",BcdReadResult.FromExit(65).Issue==BootReadIssue.TimedOut&&BcdReadResult.FromExit(66).Issue==BootReadIssue.UnrecognizedOutput&&BcdReadResult.FromExit(67).Issue==BootReadIssue.AccessDenied&&BcdReadResult.FromExit(60).Issue==BootReadIssue.RequiresAuthorization);
  Check("worker keeps source",BcdReadResult.FromExit(new BcdReadResult(BootMode.Auto,BootReadIssue.None,true).ToExit()).Structured);
 }
}
