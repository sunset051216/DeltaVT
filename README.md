# DeltaVT 2.2.0

Windows 上的虚拟化状态检查与可恢复的启动配置切换工具。

**[下载 Windows x64 免安装版](https://github.com/sunset051216/DeltaVT/releases/latest/download/DeltaVT-win-x64.zip)** · [三角洲行动诊断说明](DeltaForce.md) · [发布与校验值](https://github.com/sunset051216/DeltaVT/releases)

## 使用
1. 面向 Windows 10/11 x64、.NET Framework 4.8 和标准单系统 UEFI Windows。核对 ZIP 完整性并解压，双击 DeltaVT.exe 就进入诊断；打开窗口不要求管理员权限、不改系统。
2. 三角洲页分别显示 CPU 虚拟化、固件 IOMMU、Windows 虚拟机监控程序和下次启动配置。VBS/内存完整性另行显示。符合分数只表示配置状态，不判断游戏能否运行，也不等于修复 ACE 1005。
3. 点「授权读取启动项」并确认 UAC 后，只读核对默认启动项。优先用 Windows 结构化 BCD，兼容读取支持中文「标识符」，取消授权、系统拒绝、超时和输出异常会分别显示。
4. 「启动模式」中选游戏或开发模式，再点应用并确认，才申请管理员权限。也可用「分步调整」先检查、再应用、最后单独决定重启；已是目标配置不会重复写入。「恢复原配置」还原首次备份值。

| 配置 | 影响 |
| --- | --- |
| 游戏模式 Off | 下次启动不加载 Windows 虚拟机监控程序；WSL2、相关 Docker 后端、虚拟机及依赖虚拟化的 Windows 安全功能可能不可用 |
| 开发模式 Auto | 允许 Windows 加载监控程序，实际状态还取决于系统功能、策略和固件 |
| Windows 默认 | 未显式设置 hypervisorlaunchtype；恢复这一状态只删除该字段 |

## 安全与更新

- 写入只针对默认 Windows 启动项的 hypervisorlaunchtype。多系统、虚拟磁盘、受管设备不建议使用。系统盘保护或启动项检查未通过时不写入；不要为使用此工具关闭磁盘保护或安全启动。
- 首次应用保留原值，按启动项存放于 HKLM\SOFTWARE\DeltaVT\Original；不是完整 BCD 备份。软件不改 BIOS、安全启动、VBS、内存完整性或游戏及反作弊组件的独立设置，不会自动重启。
- 稳定版通过 GitHub Releases 检查更新。确认安装后，检查 HTTPS、RSA-3072 签名清单与 EXE 的 SHA-256，旧程序保留为 .bak；当前目录需要可写。检查更新不上传诊断数据。
- EXE 使用项目的自签名 Authenticode 证书，Windows 可能提示未知发布者。不需要导入证书或更改信任策略。首次下载请核对发布页的 SHA-256。

## 构建

Windows x64 PowerShell 执行 ./build.ps1，默认生成正式 DeltaVT.exe 和只读诊断预览，并运行模拟规则和界面测试。加 -Smoke 验证该机的只读启动诊断。维护者用 ./release.ps1 在隔离目录签名打包；脚本不上传或发布。

界面设计参考 [DawnUI](https://github.com/csuyincs-creator/dawnui)，未包含其代码或素材。图标来自 [Lucide](https://lucide.dev)，见 [许可](Lucide-LICENSE.txt)。独立第三方项目，与游戏发行商无隶属关系。
