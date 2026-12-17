param(
 [Parameter(Mandatory=$true)][string]$Exe,
 [int]$Count=2,
 [string]$ExpectedVersion='2.2.0-rc.5'
)
[Console]::OutputEncoding=[Text.UTF8Encoding]::new()
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
function Find-Element($Root,[string]$Property,[string]$Value) {
 $p=if($Property -eq 'Name'){[System.Windows.Automation.AutomationElement]::NameProperty}else{[System.Windows.Automation.AutomationElement]::AutomationIdProperty}
 $condition=New-Object System.Windows.Automation.PropertyCondition($p,$Value)
 $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
}
function Window-Root($Process) {
 $Process.Refresh()
 if($Process.HasExited -or $Process.MainWindowHandle -eq 0){return $null}
 try { [System.Windows.Automation.AutomationElement]::FromHandle($Process.MainWindowHandle) }
 catch [System.Windows.Automation.ElementNotAvailableException] { return $null }
}
function Wait-For($Description,[scriptblock]$Probe,[int]$Milliseconds=15000) {
 $watch=[Diagnostics.Stopwatch]::StartNew()
 do {
  $found=& $Probe
  if($found){return $found}
  Start-Sleep -Milliseconds 140
 } while($watch.ElapsedMilliseconds -lt $Milliseconds)
 throw "Timed out: $Description"
}
$exe=(Resolve-Path -LiteralPath $Exe).Path
for($i=1;$i -le $Count;$i++){
 $p=Start-Process -FilePath $exe -WorkingDirectory (Split-Path -LiteralPath $exe) -WindowStyle Normal -PassThru
 try {
  $root=Wait-For 'main window' { Window-Root $p }
  if(!$root.Current.Name.StartsWith('DeltaVT '+$ExpectedVersion+' ·',[StringComparison]::Ordinal)){throw 'Candidate title/version mismatch'}
  if($root.Current.ProcessId -ne $p.Id){throw 'Automation selected the wrong process'}
  $script:lastResult='not observed'
  $script:lastStatus='not observed'
  $script:lastCounter='not observed'
  try {
  $summary=Wait-For 'automatic diagnosis to finish' {
   $window=Window-Root $p
   if($null -eq $window){return}
   $el=Find-Element $window Id DResult
   $statusEl=Find-Element $window Id DStatus
   $meterEl=Find-Element $window Id DScanMeter
   $script:lastResult=if($null -eq $el){'element not available'}else{$el.Current.Name}
   if($null -ne $statusEl){$script:lastStatus=$statusEl.Current.Name}
   if($null -ne $meterEl){$script:lastCounter=$meterEl.Current.Name}
   if($null -ne $el -and $el.Current.Name -and $el.Current.Name -notlike '*正在读取*'){ $el }
  }
  } catch {
   throw ("App {0}: result '{1}', scan '{2}', meter '{3}'; {4}" -f $p.Id,$script:lastResult,$script:lastStatus,$script:lastCounter,$_.Exception.Message)
  }
  $counter=Wait-For 'four diagnostic rows' {
   $window=Window-Root $p
   if($null -eq $window){return}
   $el=Find-Element $window Id DScanMeter
   if($null -ne $el -and $el.Current.Name -match '^[0-4] / 4$'){ $el }
  }
  $summaryText=$summary.Current.Name
  $coverageText=$counter.Current.Name
  $root=Window-Root $p
  $go=Find-Element $root Id DMode
  if($null -eq $go -or !$go.Current.IsEnabled){throw 'Original mode page entry is missing'}
  $go.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  $mode=Wait-For 'original mode page' { Find-Element $root Name '选择默认模式' }
  if($null -eq $mode){throw 'Mode page did not render'}
  $apply=Find-Element $root Id Apply
  if($null -eq $apply -or $apply.Current.Name -notin @('应用游戏模式','核对启动配置','授权读取启动项','重新读取启动项','等待重启 · 无需再应用','当前无需切换','重新检测')){throw 'Game profile did not present an evidence-based action'}
  $dev=Find-Element $root Id Dev
  if($null -eq $dev -or !$dev.Current.IsEnabled){throw 'Development profile selector missing'}
  $dev.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  $devApply=Wait-For 'development profile choice' {
   $b=Find-Element (Window-Root $p) Id Apply
   if($null -ne $b -and $b.Current.Name -eq '应用开发模式' -and $b.Current.IsEnabled){$b}
  }
  $split=Find-Element (Window-Root $p) Id CSplit
  $split.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  $restart=Wait-For 'split workflow' { Find-Element (Window-Root $p) Id CStepRestart }
  if($restart.Current.IsEnabled){throw 'Restart was enabled without an applied configuration'}
  Write-Output ("COLD START {0}: {1}; game profile match {2}; version and both profiles plus split flow verified, no application" -f $i,$summaryText,$coverageText)
 } finally {
  $p.Refresh()
  if(!$p.HasExited){$null=$p.CloseMainWindow();if(!$p.WaitForExit(5000)){Stop-Process -Id $p.Id}}
 }
}
