using System;
using System.Text;

static class FirmwareAcpiTests {
 internal static int Count {get;private set;}
 static void Check(string name,bool ok){if(!ok)throw new Exception("FIRMWARE FAIL: "+name);Count++;}
 static void Sum(byte[] b){b[9]=0; int n=0;foreach(byte v in b)n+=v;b[9]=unchecked((byte)-n);}
 static byte[] Fixture(string signature,int type,int size,ulong baseAddress){
  var b=new byte[48+size];Array.Copy(Encoding.ASCII.GetBytes(signature),b,4);
  Array.Copy(BitConverter.GetBytes(b.Length),0,b,4,4);b[8]=1;b[48]=(byte)type;
  Array.Copy(BitConverter.GetBytes((ushort)size),0,b,50,2);
  if(size>=16)Array.Copy(BitConverter.GetBytes(baseAddress),0,b,56,8);
  Sum(b);return b;
 }
 internal static void Run(){
  var dmar=Fixture("DMAR",0,16,0xFED90000);
  Check("valid Intel hardware descriptor",FirmwareAcpi.Parse("DMAR",dmar)==FirmwareTableState.Present);
  Check("valid AMD legacy hardware descriptor",FirmwareAcpi.Parse("IVRS",Fixture("IVRS",0x10,24,0xFED80000))==FirmwareTableState.Present);
  Check("valid AMD modern hardware descriptor",FirmwareAcpi.Parse("IVRS",Fixture("IVRS",0x40,40,0xFED80000))==FirmwareTableState.Present);
  Check("empty table does not imply active hardware",FirmwareAcpi.Parse("DMAR",Fixture("DMAR",1,12,0))==FirmwareTableState.NoHardware);
  Check("misaligned base is invalid",FirmwareAcpi.Parse("DMAR",Fixture("DMAR",0,16,0xFED90001))==FirmwareTableState.Malformed);
  var bad=(byte[])dmar.Clone();bad[20]^=1;
  Check("bad checksum is rejected",FirmwareAcpi.Parse("DMAR",bad)==FirmwareTableState.Malformed);
  bad=(byte[])dmar.Clone();bad[50]=255;Sum(bad);
  Check("bad length record is rejected even with good checksum",FirmwareAcpi.Parse("DMAR",bad)==FirmwareTableState.Malformed);
  bad=(byte[])dmar.Clone();bad[4]++;Sum(bad);
  Check("bad ACPI table length is rejected",FirmwareAcpi.Parse("DMAR",bad)==FirmwareTableState.Malformed);
  Check("wrong signature is rejected",FirmwareAcpi.Parse("IVRS",dmar)==FirmwareTableState.Malformed);
  Check("absent result not proof that IOMMU is off",FirmwareAcpi.Parse("DMAR",null)==FirmwareTableState.Absent);
  Check("short AMD extended definition does not count",FirmwareAcpi.Parse("IVRS",Fixture("IVRS",0x11,24,0xFED80000))==FirmwareTableState.Malformed);
  var s=new Signals{FirmwareIommu=FirmwareTableState.Present,FirmwareIommuTable="DMAR",Hypervisor=false,CpuFirmware=true,BootIssue=BootReadIssue.RequiresAuthorization};
  var plan=GameProfilePlan.Evaluate(s);
  Check("firmware exposure can score without I/O runtime log",plan.Matched==3&&plan.Io==GameMatch.Met&&s.Iommu==IoMode.Unknown);
  Check("requires auth not failed, unknown or unmet",plan.Unknown==1&&plan.Unmet==0&&plan.BootNeedsAuthorization&&plan.Breakdown.Contains("需授权读取"));
  Check("firmware evidence is not reported as current DMA on",DiagnosticRules.Report(s,Problem.Auto,"").Contains("运行态未观测"));
  s.BootIssue=BootReadIssue.ReadFailed;
  Check("failed authorized read is separate",DiagnosticRules.BootStatus(s)=="读取启动项失败"&&!GameProfilePlan.Evaluate(s).BootNeedsAuthorization);
  s.BootIssue=BootReadIssue.Canceled;
  Check("cancellation does not look like failure or scoring miss",DiagnosticRules.BootStatus(s)=="已取消授权"&&GameProfilePlan.Evaluate(s).Unmet==0);
 }
}
