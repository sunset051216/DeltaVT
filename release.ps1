[CmdletBinding()]
param([string]$OutputDirectory='out\release-stable\2.2.0')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$dir=(New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$names=@('DeltaVT.exe','update.txt','DeltaVT-win-x64.zip','SHA256SUMS.txt')
foreach($name in $names){if(Test-Path -LiteralPath (Join-Path $dir $name)){throw "Stable asset already exists: $name. Choose another staging directory."}}
$qa=(New-Item -ItemType Directory -Path (Join-Path $dir ('qa-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')))).FullName
$build=Join-Path $qa 'build'
& .\build.ps1 -OutputDirectory $build -Smoke
$stage=(New-Item -ItemType Directory -Path (Join-Path $qa 'assets')).FullName
$exe=Join-Path $stage 'DeltaVT.exe'
Copy-Item -LiteralPath (Join-Path $build 'DeltaVT.exe') -Destination $exe
$version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$meta=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
if($version -ne '2.2.0' -or $meta.ProductVersion -ne $version){throw 'Default production build did not produce stable 2.2.0'}
$public=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $PWD 'DeltaVT.cer'))
$signer=Get-Item "Cert:\CurrentUser\My\$($public.Thumbprint)" -ErrorAction SilentlyContinue
$sdk=Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Windows Kits\10\bin\*\x64\signtool.exe'
$sign=Get-ChildItem -Path $sdk -ErrorAction SilentlyContinue | Sort-Object {[version]$_.Directory.Parent.Name} | Select-Object -Last 1
if($null -eq $signer -or !$signer.HasPrivateKey -or $null -eq $sign){throw 'Original signing identity or SDK unavailable'}
& ($sign.FullName) sign /fd SHA256 /sha1 $signer.Thumbprint $exe
if($LASTEXITCODE){throw 'Stable Authenticode signing failed'}
$signature=Get-AuthenticodeSignature -LiteralPath $exe
if(($signature.SignerCertificate.Thumbprint -ne $public.Thumbprint) -or ($signature.Status -in @('NotSigned','HashMismatch','NotSupportedFileFormat'))){throw 'Signature validation failed'}

$hash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$header="v$version $hash"
$key=[Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($signer)
try{$sig=$key.SignData([Text.Encoding]::ASCII.GetBytes($header),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)}
finally{$key.Dispose()}
$manifest=Join-Path $stage 'update.txt'
"$header $([Convert]::ToBase64String($sig))" | Set-Content -LiteralPath $manifest -Encoding ascii
$zip=Join-Path $stage 'DeltaVT-win-x64.zip'
Compress-Archive -LiteralPath @($exe,$manifest,(Join-Path $PWD 'README.md'),(Join-Path $PWD 'DeltaForce.md'),(Join-Path $PWD 'Lucide-LICENSE.txt')) -DestinationPath $zip
$extracted=Join-Path $qa 'extracted'
Expand-Archive -LiteralPath $zip -DestinationPath $extracted
$unpacked=Join-Path $extracted 'DeltaVT.exe'
if((Get-FileHash -LiteralPath $unpacked -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash){throw 'Archive round-trip hash mismatch'}
$members=@(Get-ChildItem -LiteralPath $extracted -File | ForEach-Object Name | Sort-Object)
if(($members -join ',') -ne 'DeltaForce.md,DeltaVT.exe,Lucide-LICENSE.txt,README.md,update.txt'){throw 'Unexpected archive contents'}
$winPS=Join-Path $env:windir 'System32\WindowsPowerShell\v1.0\powershell.exe'
& $winPS -NoProfile -MTA -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'verify-local-rc.ps1') -Exe $unpacked -ExpectedVersion $version -Count 2
if($LASTEXITCODE){throw 'Cold-start verification failed'}

$oldManifest=Join-Path $qa 'public-latest-update.txt'
$oldExe=Join-Path $qa 'public-2.1.1.exe'
$repo='https://github.com/sunset051216/DeltaVT/releases'
Invoke-WebRequest -UseBasicParsing -Uri "$repo/latest/download/update.txt" -OutFile $oldManifest
Invoke-WebRequest -UseBasicParsing -Uri "$repo/download/v2.1.1/DeltaVT.exe" -OutFile $oldExe
& $winPS -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'verify-legacy-manifest.ps1') -LegacyExe $oldExe -LegacyManifest $oldManifest -Certificate (Join-Path $PWD 'DeltaVT.cer') -Manifest $manifest -Asset $unpacked
if($LASTEXITCODE){throw 'Compatibility with published v2.1.1 failed'}

$names[0..2] | ForEach-Object {"$((Get-FileHash -LiteralPath (Join-Path $stage $_) -Algorithm SHA256).Hash.ToLowerInvariant())  $_"} |
 Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Encoding ascii
foreach($name in $names){Copy-Item -LiteralPath (Join-Path $stage $name) -Destination (Join-Path $dir $name)}
Write-Output "Stable signed assets staged locally: $dir"
Get-Content -LiteralPath (Join-Path $dir 'SHA256SUMS.txt')
