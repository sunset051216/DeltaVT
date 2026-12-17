param(
 [string]$OutputDirectory = 'out',
 [switch]$Smoke,
 [switch]$LocalCandidate
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$dir = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$common = @('/nologo','/target:winexe','/platform:x64','/win32icon:Mode.ico',
 "/r:$fw\WPF\PresentationFramework.dll","/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\WindowsBase.dll",
 '/r:System.Xaml.dll','/r:System.Management.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
 '/resource:Main.xaml','/resource:Mode.ico','/resource:DeltaVT.cer')
$sources = @('Mode.cs','Tools.cs','Updates.cs','DiagnosticRules.cs','WindowsSignals.cs','DiagnosticsWindow.cs',
 'DiagnosticsPreview.cs','DiagnosticsTests.cs','DiagnosticsUiTests.cs','DevelopmentFlow.cs','DevelopmentFlowTests.cs','GameProfilePlan.cs','GameProfileTests.cs','FirmwareAcpi.cs','FirmwareAcpiTests.cs','BcdReader.cs','BcdReadTests.cs')
$full = Join-Path $dir 'DeltaVT.exe'
$preview = Join-Path $dir 'DeltaVT-Diagnostics-Preview.exe'
& "$fw\csc.exe" @common "/out:$full" @sources
if($LASTEXITCODE){throw 'Main build failed'}
& "$fw\csc.exe" @common /define:DIAGNOSTICS_PREVIEW "/out:$preview" @sources
if($LASTEXITCODE){throw 'Diagnostics build failed'}
function Run-Check($exe,$mode,$errorFile) {
 $p = Start-Process -FilePath $exe -ArgumentList $mode -WorkingDirectory $dir -WindowStyle Hidden -Wait -PassThru
 if($p.ExitCode -ne 0) {
  $detail = Join-Path $dir $errorFile
  if(Test-Path -LiteralPath $detail){throw (Get-Content -LiteralPath $detail -Raw -Encoding UTF8)}
  throw "$exe $mode exited $($p.ExitCode)"
 }
}
Run-Check $full '--test' 'test-error.txt'
Run-Check $preview '--test' 'test-error.txt'
Get-Content -LiteralPath (Join-Path $dir 'diagnostics-test.txt') -Encoding UTF8
if($Smoke) {
 Run-Check $preview '--smoke' 'diagnostics-error.txt'
 Write-Output 'Live Windows diagnostics smoke passed'
}
if($LocalCandidate) {
 $candidate=Join-Path $dir 'DeltaVT-2.2.0-rc.5.exe'
 & "$fw\csc.exe" @common /define:LOCAL_RC "/out:$candidate" @sources
 if($LASTEXITCODE){throw 'Local release-candidate build failed'}
 Run-Check $candidate '--test' 'test-error.txt'
 if($Smoke){Run-Check $candidate '--smoke' 'diagnostics-error.txt'}
 Write-Output 'Local candidate built and verified'
}
Write-Output "Build and tests passed: $dir"
