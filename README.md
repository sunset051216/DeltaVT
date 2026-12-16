# DeltaVT

给同时玩《三角洲行动》和使用 WSL2、Docker 的 Windows 用户。通过一个小窗口查看虚拟机监控程序的运行状态，选择下次启动时是否允许 Hyper-V 启动。

**[下载 Windows x64 免安装版](https://github.com/sunset051216/DeltaVT/releases/latest/download/DeltaVT-win-x64.zip)** · [版本与校验值](https://github.com/sunset051216/DeltaVT/releases/latest) · [腾讯官方排障指引](https://gamesafe.qq.com/article/1181.shtml)

![DeltaVT 界面示例，尚未保存游戏模式](test.png)

## 先判断是否适用

适用于游戏提示 CPU 虚拟化未开启或被占用，且已确认 BIOS 虚拟化开启、Windows 虚拟机监控程序正在运行的情况。监控程序正在运行只能说明存在冲突可能。请通过重启前后的游戏表现验证。

- 在任务管理器的「性能 → CPU」检查虚拟化。若显示已禁用，先按电脑厂商文档检查 BIOS 中的 VT-x 或 SVM，以及游戏要求的 VT-d 或 IOMMU。DeltaVT 不改固件。
- 如果没有检测到监控程序，优先退出模拟器、沙盒和其他虚拟机软件，再参考官方指引。此时切换游戏模式未必有帮助。
- 请在个人电脑上使用。需要依赖虚拟化的安全保护或受单位策略管理时，请保留开发模式。

## 使用

1. 下载 ZIP 并解压。程序未签名，请先核对发布页的 SHA-256，确认来源后运行 DeltaVT.exe。Windows 会请求管理员权限。只打开窗口不会修改启动配置。
2. 记下原来的「默认启动配置」。选中卡片后点击底部按钮，阅读影响并确认保存。选择「否」可稍后重启。
3. 保存工作并选择 Windows 的「重启」。重新打开工具核对当前状态，再启动游戏验证。若无改善，请恢复原设置。

| 模式 | 写入的 hypervisorlaunchtype | 重启后的影响 |
| --- | --- | --- |
| 游戏 | Off | 阻止 Windows 虚拟机监控程序启动。WSL2、依赖它的 Docker 后端、虚拟机及基于虚拟化的安全保护可能无法工作 |
| 开发 | Auto | 允许监控程序自动启动。相关组件、固件和安全策略仍需满足各自要求 |

**设置跨重启保留。删除程序不会还原设置。** 切回开发模式并重启即可重新允许 Hyper-V 启动。如果原先显示「系统默认」，表示启动项未显式指定该字段。Auto 是显式设置。需要精确恢复未指定状态时，仅在确认默认项仍为原来的 Windows 且该字段由本工具新增的情况下，在管理员终端运行以下命令并重启。

```powershell
bcdedit.exe /deletevalue "{default}" hypervisorlaunchtype
```

## 适用范围与保护措施

- 面向 Windows 10/11 x64、UEFI 标准 Windows 启动项和 .NET Framework 4.8。仅在 Windows 11 x64 上验证过界面与实际读取。未完成跨机型或发布版写入重启测试。
- 使用 WMI 读取状态，使用 BCDEdit 核对默认项标识符、系统盘及加载器路径。只设置默认 Windows 项的 hypervisorlaunchtype，写入后回读。不会创建额外启动项或修改游戏、反作弊组件、注册表和 Windows 可选功能。
- 存在一次性启动安排、无法确认系统盘完全解密、默认项异常或无法确认配置时，程序会阻止相关操作。请勿为了运行工具而关闭 BitLocker 或安全启动。多系统、虚拟磁盘启动、非标准引导环境请勿使用。
- 若保存后回读失败，请先核对启动配置。详见 [Microsoft BCDEdit 文档](https://learn.microsoft.com/windows-hardware/drivers/devtest/bcdedit--set) 和 [Hyper-V 冲突说明](https://learn.microsoft.com/troubleshoot/windows-client/application-management/virtualization-apps-not-work-with-hyper-v)。

## 源码构建与测试

在 Windows x64 上进入源码目录，使用 PowerShell 执行 `./build.ps1`。脚本调用系统 .NET Framework 编译器生成 DeltaVT.exe，再运行 `DeltaVT.exe --test`。测试使用模拟启动项，覆盖模式选择、异常配置和固件状态，生成示例图 test.png，不写入系统启动配置。重新构建前请关闭正在运行的程序。

独立第三方工具，与腾讯及游戏发行方无隶属关系。界面图标改编自 [Lucide](https://github.com/lucide-icons/lucide)，许可见 [Lucide-LICENSE.txt](Lucide-LICENSE.txt)。
