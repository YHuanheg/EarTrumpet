# 隐私说明（本分支）

> 上游 EarTrumpet 会经 Bugsnag 把崩溃报告发送到上游项目，并有一份对应的隐私政策。
> **本分支把整条上报链路移除了**，所以那份政策不适用于这里。上游原文见
> [File-New-Project/EarTrumpet 的 PRIVACY.md](https://github.com/File-New-Project/EarTrumpet/blob/master/PRIVACY.md)。

## 结论：不收集、不上报

EarTrumpet（本分支）**不会向你之外的任何一方发送数据**。没有遥测、没有崩溃上报、
没有匿名统计、没有检查更新。

具体移除了什么（可逐一在代码里核对）：

| 移除项 | 位置 |
| --- | --- |
| Bugsnag 客户端 | `EarTrumpet/Diagnosis/ErrorReporter.cs` 不再创建客户端 |
| 依赖包引用 | `EarTrumpet/EarTrumpet.csproj`、`EarTrumpet/packages.config` |
| 配置节与上游 API key | `EarTrumpet/App.config` |
| "发送崩溃数据"设置项 | `AppSettings` 里的 `IsTelemetryEnabled` 及其默认值 |
| 关于页 / 欢迎页的勾选框 | 关于页与欢迎页的 XAML |

> **为什么连开关一起删掉**：不上报却留着开关，比没有开关更容易误导 —— 用户以为关掉就在本地，
> 实际上那个开关控制的客户端已经不存在了。

## 仍然保留的：只在本机的诊断

托盘右键 →「Troubleshoot」会把当前状态导出成一段文本。它读的是**内存里**的一个环形缓冲
（`CircularBufferTraceListener`），**内容不会自动写到磁盘、也不会发出去** —— 只有你主动复制/
另存，它才会离开这个进程。是否把它贴到 issue 里，完全由你决定。

## 本地保存了哪些数据

设置只存在你自己的机器上，按安装形态落在三处之一（详见 [BUILD-CSHARP.md](./BUILD-CSHARP.md)
的「设置存在哪」）：

| 安装形态 | 落点 |
| --- | --- |
| `setup.exe` 安装 | 注册表 `HKCU\Software\EarTrumpet` |
| 便携版 | 程序目录下的 `settings.json` |
| MSIX | Windows 打包应用的 `ApplicationData.LocalSettings` |

里面除了窗口位置、快捷键、各项开关之外，还有一个值得单独说明的：

**蓝牙音量记忆**会为每副记录过的蓝牙耳机保存 —— 设备显示名、枚举器名（`BTHENUM` /
`BTHHFENUM` / `BTHLEENUM`）、上次记录时间、以及音量百分比。目的是在耳机重连时把音量还给你。
它**只写在本机的上述三处之一**，不上传；在「设置 → 设备」里可以对任何一条点「忘记此设备」删掉它。
不想让它记录，把该页的开关关掉即可（关掉后既不记忆也不恢复）。

想彻底清干净：卸载时选择一并删除设置，或手动删除 `HKCU\Software\EarTrumpet`
（便携版则是 `settings.json`）。

## 免责声明

EarTrumpet 按「原样」提供，不附带任何形式的明示或默示担保，包括但不限于对适销性、
特定用途适用性及非侵权的担保。完整条款见 [LICENSE](./LICENSE)。

---

# Privacy (this fork)

**This fork of EarTrumpet does not collect or transmit any data.** There is no telemetry,
no crash reporting, no usage statistics and no update check. The Bugsnag client, its package
references, its config section, the upstream API key and the "send crash data" setting have
all been removed from the build — the table above names the exact files.

The one diagnostic surface that remains ("Troubleshoot") reads an **in-memory** ring buffer
and only leaves the process if you copy it out yourself.

Settings live only on your machine, in one of three places depending on how you installed it
(registry `HKCU\Software\EarTrumpet`, a `settings.json` next to the portable build, or packaged
`ApplicationData` for the MSIX). The Bluetooth volume memory stores a device's display name,
enumerator, last-seen time and volume percentage locally, so the volume can be restored when
the device reconnects; it is never uploaded and can be deleted per device from
Settings → Devices.

Upstream's privacy policy describes **upstream's** behaviour and does not apply here.
