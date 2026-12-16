# DeltaVT 2.1.1

在同一台 Windows 电脑上玩三角洲、用 WSL2 写代码？先查看当前虚拟化状态，再决定是否切换下次启动配置。

**[下载 Windows x64 免安装版](https://github.com/sunset051216/DeltaVT/releases/latest/download/DeltaVT-win-x64.zip)** · [三角洲行动专题](DeltaForce.md) · [版本与校验值](https://github.com/sunset051216/DeltaVT/releases/latest)

![模拟诊断示例](delta.png)

## 从旧版升级

2.1.1 修复旧版「未能创建 SSL/TLS 安全通道」：更新检查和安装都使用 Windows 的默认 TLS 策略，网络暂时超时会重试一次。系统安全设置、证书校验与更新签名校验不变。

如果 2.0 或 2.1.0 本身无法检查更新，请从上方链接手动下载一次，核对 ZIP 的 SHA-256，退出旧版后解压到新文件夹并打开新版。无需修改注册表或安装根证书。

## 第一次使用

1. 面向 Windows 10/11 x64、.NET Framework 4.8、标准单系统 UEFI Windows。下载 ZIP，核对发布页的 SHA-256，解压后普通双击 DeltaVT.exe，再确认管理员权限。v1 用户需手动下载本版。
2. 打开“三角洲行动”，根据固件、监控程序及 VBS 状态排查。只打开窗口不会修改启动配置。若没有相关报错，建议保留原设置。
3. 确认保存后，应用会核对默认 Windows 启动项，首次修改前保存原值，写入后回读。重启另行确认。托盘右键可切换，双击图标返回窗口，关闭窗口退出。
4. 需要回到原状态时点击“恢复原配置”，再手动重启。删除程序不会撤销配置。

| 默认配置 | 影响 |
| --- | --- |
| 游戏模式 Off | 下次启动阻止 Windows 监控程序加载。WSL2、相关 Docker 后端、虚拟机及依赖虚拟化的安全保护可能无法工作 |
| 开发模式 Auto | 允许监控程序启动，实际状态还取决于系统功能、策略和固件 |
| 系统默认 | 没有显式设置 hypervisorlaunchtype。恢复此状态时只删除该字段 |

![启动模式示例](test.png)

## 其他游戏

“游戏检查”读取安全启动和 TPM 2.0 启用状态，供 [无畏契约的 VAN 9001 / 9003](https://support.riotgames.com/en-us/riot/performance/vanguard-error-codes) 和 [使命召唤战区](https://support.activision.com/articles/trusted-platform-module-and-secure-boot/) 排查使用。只检查部分前置条件，不检测游戏安装、账号、驱动或实际对局。未知值显示待核实。请遵循对应游戏最新要求。

![部分环境检查示例](games.png)

## 安全边界与备份

- 仅供个人设备排查。请勿在多系统、虚拟磁盘或组织管理的电脑上使用。无法确认系统盘完全解密时拒绝写入。请勿为运行工具关闭磁盘保护或安全启动。
- 通过 BCDEdit 只改默认 Windows 项的 hypervisorlaunchtype，不改 BIOS、游戏或反作弊组件。存在一次性启动安排、目标异常或配置变化时会中止。
- 备份存放在 HKLM\SOFTWARE\DeltaVT\Original 下，按启动项标识符区分。只保存首次修改前的单个值，后续切换不覆盖。没有完整 BCD 备份，也无法撤销 v1 或其他工具做过的更改。[BCDEdit 说明](https://learn.microsoft.com/windows-hardware/drivers/devtest/bcdedit--set)
- 启动时连接 GitHub Releases 检查稳定版。仅下载发布元数据，不上传诊断结果。网络故障不阻止本地功能。普通双击启动后可确认更新，普通权限进程重新检查最新版本，验证签名清单与 EXE 哈希后替换程序，旧版保留为 .bak。重新打开生效。目录需可写。直接以管理员身份启动时请手动升级。
- 使用项目自签名 Authenticode 证书。Windows 可能提示未知发布者。请勿将该证书导入受信任根。更新清单使用 RSA-3072 和 SHA-256，内嵌公钥用于验证后续版本。首次下载请通过可信渠道核对文件。公钥证书 DeltaVT.cer 的 SHA-256 为 A27406F3BD66F346D6CCF1BB3E33A31AA1FB309ABA5DD0BF0EBC07029443D157。

## 构建

Windows x64 PowerShell 执行 ./build.ps1，生成 out/DeltaVT.exe 并执行 --test。使用模拟数据测试启动项解析、诊断、恢复指令、窗口和无效更新，生成三张示例图。release.ps1 仅供持有对应私钥和 Windows SDK 的维护者发布使用。未在多台机器上完成写入重启验证。

独立第三方项目，与各游戏发行商无隶属关系。图标来自 [Lucide](https://github.com/lucide-icons/lucide)，见 [许可文件](Lucide-LICENSE.txt)。
