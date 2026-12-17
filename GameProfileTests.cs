using System;
static class GameProfileTests {
 internal static int Count {get;private set;}
 static void Check(string name,bool condition){if(!condition)throw new Exception("GAME PLAN FAIL: "+name);Count++;}
 internal static void Run(){
  var all=GameProfilePlan.Evaluate(new Signals{CpuFirmware=true,Iommu=IoMode.Active,Hypervisor=false,Boot=BootMode.Off});
  Check("4 of 4 means all four profile conditions",all.Matched==4&&all.Unknown==0&&all.Action==GameProfileAction.NoChange);
  var live=GameProfilePlan.Evaluate(new Signals{CpuFirmware=false,Hypervisor=true,HypervisorStartedHere=true,Iommu=IoMode.Active,Boot=BootMode.Auto,Vbs=VbsMode.Running,HvciRunning=true});
  Check("host running and Auto do not count, despite health evidence",live.Matched==2&&live.Hypervisor==GameMatch.Unmet&&live.NextBoot==GameMatch.Unmet&&live.Action==GameProfileAction.Apply);
  var next=GameProfilePlan.Evaluate(new Signals{CpuFirmware=true,Iommu=IoMode.Active,Hypervisor=true,Boot=BootMode.Off});
  Check("saved game profile plus running monitor is pending not four",next.Matched==3&&next.Hypervisor==GameMatch.Pending&&next.Action==GameProfileAction.Restart);
  var stopped=GameProfilePlan.Evaluate(new Signals{CpuFirmware=true,Hypervisor=false,Boot=BootMode.Off,DmaAvailable=true});
  Check("stopped is desired, no historical or capability-only I/O point",stopped.Matched==3&&stopped.Io==GameMatch.Unknown&&stopped.Action==GameProfileAction.NoChange);
  var unknown=GameProfilePlan.Evaluate(new Signals{CpuFirmware=true,Hypervisor=false});
  Check("stopped with unknown next profile checks before applying",unknown.Matched==2&&unknown.Unknown==2&&unknown.Action==GameProfileAction.VerifyBoot);
  var missing=GameProfilePlan.Evaluate(new Signals{CpuFirmware=false,Hypervisor=false,Iommu=IoMode.DisabledAtBoot,Boot=BootMode.Off});
  Check("runtime remapping off alone does not prove firmware IOMMU is absent",missing.Matched==2&&missing.Cpu==GameMatch.Unmet&&missing.Io==GameMatch.Unknown&&missing.Action==GameProfileAction.NoChange);
  var noHardware=GameProfilePlan.Evaluate(new Signals{Iommu=IoMode.NotDetectedAtBoot,Hypervisor=false,Boot=BootMode.Off});
  Check("not observed is not forced disabled",noHardware.Io==GameMatch.Unknown&&noHardware.Cpu==GameMatch.Unknown);
  var unknownLive=GameProfilePlan.Evaluate(new Signals{CpuFirmware=true,Iommu=IoMode.Active,Hypervisor=true});
  Check("Windows action can apply after privileged no-op check if mode is unknown",unknownLive.Matched==2&&unknownLive.NextBoot==GameMatch.Unknown&&unknownLive.Action==GameProfileAction.Apply);
  var guarded=GameProfilePlan.Evaluate(new Signals{CpuFirmware=true,Iommu=IoMode.Active,Hypervisor=false,Boot=BootMode.Off,Vbs=VbsMode.Running,HvciRunning=true});
  Check("VBS and HVCI do not enter the readiness score",guarded.Matched==all.Matched);
 }
}
