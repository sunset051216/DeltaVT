$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
New-Item -ItemType Directory -Force out | Out-Null
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /win32icon:Mode.ico /resource:Main.xaml /resource:Mode.ico /r:"$fw\WPF\PresentationFramework.dll" /r:"$fw\WPF\PresentationCore.dll" /r:"$fw\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Management.dll /resource:DeltaVT.cer /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:out\DeltaVT.exe Mode.cs Tools.cs Updates.cs
if($LASTEXITCODE){throw 'Build failed'}
$p=Start-Process -FilePath .\out\DeltaVT.exe -ArgumentList '--test' -WindowStyle Hidden -Wait -PassThru
if($p.ExitCode -ne 0){throw (Get-Content test-error.txt -Raw)}
Write-Output 'Build and tests passed'
