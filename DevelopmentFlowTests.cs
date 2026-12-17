using System;
using System.Collections.Generic;
using System.Text;

static class DevelopmentFlowTests {
 internal static int Count { get; private set; }
 static void Check(string name,bool valid){if(!valid)throw new Exception("PROFILE FAIL: "+name); Count++;}
 internal static void Run() {
  var events=new StringBuilder();
  Action disk=()=>events.Append("disk;");
  Action backup=()=>events.Append("backup;");
  Action<bool?> set=value=>events.Append(value==true?"off;":value==false?"auto;":"default;");
  var auto=new Queue<bool?>(new bool?[]{true,true,false});
  var full=StartupProfileFlow.Apply(true,false,()=>auto.Dequeue(),disk,backup,set);
  Check("development Auto after disk and backup",full==ProfileOutcome.Applied&&events.ToString()=="disk;backup;auto;");
  events.Clear();
  var game=new Queue<bool?>(new bool?[]{false,false,true});
  var gameResult=StartupProfileFlow.Apply(false,true,()=>game.Dequeue(),disk,backup,set);
  Check("original game profile after same safeguards",gameResult==ProfileOutcome.Applied&&events.ToString()=="disk;backup;off;");
  events.Clear();
  var restore=new Queue<bool?>(new bool?[]{false,false,null});
  var restored=StartupProfileFlow.Apply(false,null,()=>restore.Dequeue(),disk,()=>{},set);
  Check("restore original default, never additional BCD fields",restored==ProfileOutcome.Applied&&events.ToString()=="disk;default;");
  events.Clear();
  var already=StartupProfileFlow.Apply(false,false,()=>null,disk,backup,set);
  Check("already selected is a no-op",already==ProfileOutcome.AlreadySelected&&events.Length==0);
  events.Clear();
  var firstRace=StartupProfileFlow.Apply(null,true,()=>true,disk,backup,set);
  Check("stop when startup choice changed before backup",firstRace==ProfileOutcome.Stale&&events.ToString()=="disk;");
  events.Clear();
  var second=new Queue<bool?>(new bool?[]{true,null});
  var secondRace=StartupProfileFlow.Apply(true,false,()=>second.Dequeue(),disk,backup,set);
  Check("stop when startup choice changed after backup",secondRace==ProfileOutcome.Stale&&events.ToString()=="disk;backup;");
  events.Clear();
  bool rejected=false;
  try{StartupProfileFlow.Apply(null,true,()=>null,()=>{throw new InvalidOperationException();},backup,set);}
  catch(InvalidOperationException){rejected=true;}
  Check("disk refusal never reaches backup or set",rejected&&events.Length==0);
  bool failedBackup=false;
  try{StartupProfileFlow.Apply(null,true,()=>null,disk,()=>{throw new InvalidOperationException();},set);}
  catch(InvalidOperationException){failedBackup=true;}
  Check("backup refusal never writes profile",failedBackup&&events.ToString()=="disk;");
  events.Clear();
  var unconfirmed=StartupProfileFlow.Apply(true,false,()=>true,disk,backup,set);
  Check("post-write mismatch is not marked successful",unconfirmed==ProfileOutcome.Unverified&&events.ToString()=="disk;backup;auto;");
  ProfileChoice choice;
  Check("fixed worker routes reject raw arguments",StartupProfileFlow.TryChoice("--apply-game-profile",out choice)&&choice==ProfileChoice.Game &&
   StartupProfileFlow.TryChoice("--apply-development-profile",out choice)&&choice==ProfileChoice.Development&&
   StartupProfileFlow.TryChoice("--restore-original-profile",out choice)&&choice==ProfileChoice.Restore&&
   !StartupProfileFlow.TryChoice("hypervisorlaunchtype off",out choice));
  Check("restore uses only first backup",StartupProfileFlow.Desired(ProfileChoice.Restore,()=>null)==null&&StartupProfileFlow.Desired(ProfileChoice.Restore,()=>true)==true);
 }
}
