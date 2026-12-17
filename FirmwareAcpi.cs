using System;
using System.Runtime.InteropServices;
using System.Text;

enum FirmwareTableState { Unavailable, Absent, NoHardware, Malformed, Present }
enum BootReadIssue { None, RequiresAuthorization, Reading, Canceled, ReadFailed, TimedOut, UnrecognizedOutput, AccessDenied, DefaultEntryUnavailable, WorkerFailed }

static class FirmwareAcpi {
 const uint AcpiProvider=0x41435049;
 const int MaxTable=1024*1024;
 [DllImport("kernel32.dll",SetLastError=true)]
 static extern uint GetSystemFirmwareTable(uint provider,uint table,[Out] byte[] bytes,uint size);
 static ushort Word(byte[] b,int p){return (ushort)(b[p]|b[p+1]<<8);}
 static uint Dword(byte[] b,int p){return (uint)(b[p]|b[p+1]<<8|b[p+2]<<16|b[p+3]<<24);}
 static ulong Qword(byte[] b,int p){return Dword(b,p)|((ulong)Dword(b,p+4)<<32);}
 internal static FirmwareTableState Parse(string signature,byte[] bytes) {
  if(bytes==null)return FirmwareTableState.Absent;
  if(signature!="DMAR"&&signature!="IVRS")return FirmwareTableState.Malformed;
  if(bytes.Length<48||bytes.Length>MaxTable||Encoding.ASCII.GetString(bytes,0,4)!=signature||
     Dword(bytes,4)!=(uint)bytes.Length)return FirmwareTableState.Malformed;
  int checksum=0;
  foreach(byte value in bytes)checksum=(checksum+value)&255;
  if(checksum!=0)return FirmwareTableState.Malformed;
  bool hardware=false;
  for(int offset=48;offset<bytes.Length;){
   if(bytes.Length-offset<4)return FirmwareTableState.Malformed;
   int length=Word(bytes,offset+2);
   if(length<4||length>bytes.Length-offset)return FirmwareTableState.Malformed;
   int type=signature=="DMAR"?Word(bytes,offset):bytes[offset];
   int min=signature=="DMAR"?(type==0?16:0):(type==0x10?24:type==0x11||type==0x40?40:0);
   if(min>0){
    if(length<min)return FirmwareTableState.Malformed;
    ulong address=Qword(bytes,offset+8);
    if(address==0||(address&0xFFF)!=0)return FirmwareTableState.Malformed;
    hardware=true;
   }
   offset+=length;
  }
  return hardware?FirmwareTableState.Present:FirmwareTableState.NoHardware;
 }
 static FirmwareTableState Probe(string signature) {
  uint id=(uint)(signature[0]|signature[1]<<8|signature[2]<<16|signature[3]<<24);
  try {
   uint length=GetSystemFirmwareTable(AcpiProvider,id,null,0);
   if(length==0)return Marshal.GetLastWin32Error()==1168?FirmwareTableState.Absent:FirmwareTableState.Unavailable;
   if(length<48||length>MaxTable)return FirmwareTableState.Malformed;
   var bytes=new byte[length];
   uint bytesRead=GetSystemFirmwareTable(AcpiProvider,id,bytes,length);
   return bytesRead==length?Parse(signature,bytes):FirmwareTableState.Unavailable;
  }catch(EntryPointNotFoundException){return FirmwareTableState.Unavailable;}
 }
 internal static void Read(Signals s) {
  FirmwareTableState dmar=Probe("DMAR");
  if(dmar==FirmwareTableState.Present){s.FirmwareIommu=dmar;s.FirmwareIommuTable="DMAR";return;}
  FirmwareTableState ivrs=Probe("IVRS");
  if(ivrs==FirmwareTableState.Present){s.FirmwareIommu=ivrs;s.FirmwareIommuTable="IVRS";return;}
  s.FirmwareIommu=(FirmwareTableState)Math.Max((int)dmar,(int)ivrs);
  if(s.FirmwareIommu==FirmwareTableState.Absent&&(dmar==FirmwareTableState.Unavailable||ivrs==FirmwareTableState.Unavailable))
   s.FirmwareIommu=FirmwareTableState.Unavailable;
  if(s.FirmwareIommu==FirmwareTableState.NoHardware||s.FirmwareIommu==FirmwareTableState.Malformed)
   s.FirmwareIommuTable=dmar==s.FirmwareIommu?"DMAR":"IVRS";
 }
}
