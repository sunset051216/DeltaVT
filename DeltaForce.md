# 三角洲行动诊断说明

出现「CPU 虚拟化未开启或被占用」时，先看两项硬件能力与两项 Windows 状态。它们不是同一个开关。

| 项目 | 证据和处理 |
| --- | --- |
| CPU 虚拟化 | Windows 固件状态或当前启动日志能提供证据。未启用时，按电脑厂商指引核对 Intel VT-x 或 AMD SVM；DeltaVT 不更改 BIOS。 |
| I/O 虚拟化固件 | ACPI DMAR/IVRS 校验能确认固件公开 IOMMU；不会据此声称 Windows 运行态重映射已启动。 |
| Windows 虚拟机监控程序 | 显示当前是否运行。运行不单独证明游戏报错由它导致。 |
| 下次启动配置 | 普通权限可能不能读取；点击「授权读取启动项」只读回填。与当前是否运行是两个不同状态。 |

配置分数不是进游戏测试。ACL 拒绝、缺少证据或等待重启不会被当作已验证的游戏结果。VBS 和内存完整性不计分。

- 只在个人设备上、了解 WSL2、Docker 与依赖虚拟化 Windows 防护可能受影响后，再选择游戏模式。保存与重启分别确认；如果已保存，无需重复应用。
- 「恢复原配置」使用 DeltaVT 首次记录的启动项值。若仍弹出 ACE 1005，请保留完整报错并参考官方说明；软件不假定它只有一个根因，不更改游戏或反作弊组件。
- 设备由单位管理或系统盘受保护时，不要为了使用该工具更改保护设置。

[腾讯游戏安全中心设置指引](https://gamesafe.qq.com/article/1181.shtml) · [Microsoft：启用 Windows 虚拟化](https://support.microsoft.com/en-us/windows/experience/enable-virtualization-on-windows) · [返回说明](README.md)
