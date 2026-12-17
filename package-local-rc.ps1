[CmdletBinding()]
param([string]$OutputDirectory='out\release-candidates\2.2.0-rc.5')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$drop=(New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$releaseName='DeltaVT-2.2.0-rc.5-win-x64.zip'
$final=Join-Path $drop $releaseName
if(Test-Path -LiteralPath $final){throw 'A candidate already exists here; choose another output directory.'}
$qa=(New-Item -ItemType Directory -Path (Join-Path $drop ('qa-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fff')))).FullName
$build=Join-Path $qa 'build'
& .\build.ps1 -OutputDirectory $build -LocalCandidate -Smoke
$stage=(New-Item -ItemType Directory -Path (Join-Path $qa 'portable')).FullName
$source=Join-Path $build 'DeltaVT-2.2.0-rc.5.exe'
$exe=Join-Path $stage 'DeltaVT.exe'
Copy-Item -LiteralPath $source -Destination $exe
$version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString()
if($version -ne '2.2.0.0'){throw "Incorrect assembly version: $version"}
$meta=[Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
if($meta.ProductVersion -ne '2.2.0-rc.5'){throw "Incorrect product version: $($meta.ProductVersion)"}

$public=[Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $PWD 'DeltaVT.cer'))
$signer=Get-Item "Cert:\CurrentUser\My\$($public.Thumbprint)" -ErrorAction SilentlyContinue
$sdk=Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Windows Kits\10\bin\*\x64\signtool.exe'
$sign=Get-ChildItem -Path $sdk -ErrorAction SilentlyContinue | Sort-Object {[version]$_.Directory.Parent.Name} | Select-Object -Last 1
if($null -eq $signer -or !$signer.HasPrivateKey -or $null -eq $sign){throw 'Existing DeltaVT signing identity or SDK is unavailable.'}
& ($sign.FullName) sign /fd SHA256 /sha1 $signer.Thumbprint $exe
if($LASTEXITCODE){throw 'Local Authenticode signature failed. No package was produced.'}
$signature=Get-AuthenticodeSignature -LiteralPath $exe
if(($signature.SignerCertificate.Thumbprint -ne $public.Thumbprint) -or ($signature.Status -in @('NotSigned','HashMismatch','NotSupportedFileFormat'))) {
 throw "Bad local Authenticode signature: $($signature.Status)"
}

$execHash=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$notes=Join-Path $stage 'README.txt'
@'
DeltaVT 2.2.0-rc.5 · Windows x64 便携候选版

使用方法
解压后双击 DeltaVT.exe。普通权限直接进入「三角洲行动」页并自动检测，不需要安装，也不会弹出提权。
「启动模式」可选游戏/开发模式并直接应用，也可用分步调整：检查当前状态 → 应用选中的模式 → 另行确认重启。仅在应用/恢复时申请管理员权限。原设置的磁盘与启动项校验、首次备份和恢复保留。
游戏模式只改变原有默认启动配置，会暂停 WSL2/Docker 和依赖监控程序的 Windows 安全功能；不操作游戏及反作弊组件。候选版不自动更新，不替换已安装的 DeltaVT。

「符合游戏配置」按四个条件打分：CPU 虚拟化、固件公开 I/O 虚拟化、当前 Windows 虚拟机监控程序关闭、下次启动配置为游戏。待核实不等于不符合，VBS/内存完整性不计分。分数不判断游戏能否运行或 ACE 1005 是否修复。
三角洲页能一键应用该 Windows 启动配置；核对启动项是单独的只读入口。固件只能查看指引，不会自动写入。已配置不重复改，尚未重启单独显示。

「符合游戏配置」的 I/O 项现在核对固件是否将 IOMMU 公开给 Windows。读取当前 ACPI DMAR / IVRS，校验表长、校验和与硬件条目；运行态 DMA 重映射另报，不回用旧日志，也不把 DMA 能力等同于运行。
下次启动项受 Windows 保护。点「授权读取启动项」并确认 UAC 后只读回填；取消授权与读取失败分别显示。此按钮不应用配置。

这次变更
- 修复中文版 Windows 中启动项的「标识符」导致英文解析失败：优先原生结构化 BCD，兼容读取按 GUID 与加载器结构核对。
- 启动项授权、Windows 拒绝、超时、默认启动项异常和输出异常分开显示；授权读取不应用设置。

- DawnUI 风格重做界面：首屏的四张状态卡、报告与细节按需展开。没有打包 DawnUI 的源码或素材。
- 自动交叉核对 CPU 固件位与当前启动事件；识别 I/O 重映射、监控程序、VBS 和内存完整性。
- 详情分开显示 Hyper-V / 虚拟机平台 / 沙盒、WSL 组件及服务。普通权限查不到默认 BCD 时直说原因。
- 仅凭 ACE 1005 不能确认根因；本候选版不代表游戏报错已解决。

校验
使用原版的本地 Authenticode 签名证书。该证书为自签名，Windows 可能不信任发布者；无需更改系统信任。
对照 SHA256SUMS.txt 核对解压后的 DeltaVT.exe。未上传 GitHub 或自动更新渠道。
'@ | Set-Content -LiteralPath $notes -Encoding UTF8
"$execHash  DeltaVT.exe" | Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Encoding ascii
Copy-Item -LiteralPath 'Lucide-LICENSE.txt' -Destination $stage
$bundle=Join-Path $qa $releaseName
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $bundle
$extracted=Join-Path $qa 'extracted'
Expand-Archive -LiteralPath $bundle -DestinationPath $extracted
$unpacked=Join-Path $extracted 'DeltaVT.exe'
if((Get-FileHash -LiteralPath $unpacked -Algorithm SHA256).Hash.ToLowerInvariant() -ne $execHash){throw 'Archive round-trip hash failed.'}
$members=@(Get-ChildItem -LiteralPath $extracted -File | ForEach-Object Name | Sort-Object)
if(($members -join ',') -ne 'DeltaVT.exe,Lucide-LICENSE.txt,README.txt,SHA256SUMS.txt'){throw 'Unexpected archive payload.'}
$winPS=Join-Path $env:windir 'System32\WindowsPowerShell\v1.0\powershell.exe'
& $winPS -NoProfile -MTA -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'verify-local-rc.ps1') -Exe $unpacked -Count 2
if($LASTEXITCODE){throw 'Cold-start verification of extracted package failed. No final candidate was copied.'}
Copy-Item -LiteralPath $bundle -Destination $final
$zipHash=(Get-FileHash -LiteralPath $final -Algorithm SHA256).Hash.ToLowerInvariant()
@("$zipHash  $releaseName","$execHash  DeltaVT.exe (inside ZIP)") | Set-Content -LiteralPath (Join-Path $drop 'SHA256SUMS.txt') -Encoding ascii
[pscustomobject]@{
 Version=$meta.ProductVersion; PortableZip=$final; ZipSha256=$zipHash; ExecutableSha256=$execHash
 AuthenticodeStatus=$signature.Status; VerifiedSigner=$signature.SignerCertificate.Thumbprint; Validation=$qa
} | Format-List
