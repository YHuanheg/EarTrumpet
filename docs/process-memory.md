# 进程内存优化记录

> 分支：`perf/reduce-process-memory`（从 `master` e6f307c6 切出）。日期：2026-12-26。
> 所有数字均为本机 x86 Release 构建的实测值；内存随系统状态有小幅波动，表中给出量级与典型值。

## 结论

EarTrumpet 常驻内存的大头不是托管堆（空闲时只有约 2.5 MiB），而是**启动时就常驻的托盘浮层
`FlyoutWindow`**：它带着完整的视觉树、窗口句柄、渲染表面与额外的 WPF 线程。把浮层窗口改为
首次打开时才创建、并在隐藏回托盘约 1 秒后自动回收（从视觉隐藏算起约 1.4 秒），同时在回收后修剪工作集，常驻态显著下降：

| 指标（冷启动后空闲、尚未打开过浮层） | master 基线 | 优化后 | 变化 |
| --- | ---: | ---: | ---: |
| 工作集 Working Set | 92.1 MiB | 51.3 MiB | −44% |
| 专用工作集 Private Working Set（任务管理器「内存」） | 27.7 MiB | 11.0 MiB | −60% |
| 私有字节 Private Bytes（提交） | 54.7 MiB | 19.7 MiB | −64% |
| 托管堆（CLR 计数器） | 2.7 MiB | 1.3 MiB | −52% |
| 线程数 | 28 | 14 | −50% |
| 句柄数 | 808 | 471 | −42% |

基线数据来自同一构建脚本（`build-release.bat`，Release x86）重建的 master 版本；两次基线运行
Working Set 为 92.1–93.2 MiB，Private Bytes 为 54.7–55.7 MiB。优化后冷启动空闲为 50.5–51.3 MiB /
18.9–19.7 MiB。

## 开关：轻量模式（设置 → 通用 → 社区设置）

社区设置页新增复选框 **轻量模式**，说明文字为 **在托盘时释放界面内存**（英文资源：Lightweight mode /
Release interface memory while in the tray）。配置键 `LightweightMode`，默认开启。

- **开启（默认）**：即本文实测的行为——浮层窗口首次打开才创建；浮层隐藏到托盘约 1 秒后（`FlyoutIdleTimeout`，
  另加关闭过程的 300 ms 去抖；从视觉隐藏算起实测约 1.4 秒）关闭窗口、GC 并用 `EmptyWorkingSet` 修剪工作集。
- **关闭**：恢复原先的常驻行为——启动时就创建 `FlyoutWindow` 并一直保留，首次打开约 0.47 秒，
  空闲占用回到约 92 MiB 工作集 / 55 MiB 私有字节。实测（`LightweightMode=false` 冷启动）：
  WS 92.82 MiB、PB 55.25 MiB、28 线程、808 句柄，首次打开 470 ms。
- **运行中切换立即生效**：关闭时若浮层已被回收，会在下一次 UI 分发时重建并常驻；开启时若浮层已隐藏，
  进入约 1 秒空闲倒计时后回收并修剪（实测勾选后 2 秒内窗口已消失、WS 已降到约 5 MiB）。
- 设置同时支持常规（注册表 / MSIX）与便携模式（`settings.json`）。

## 首次打开浮层后的行为（重要）


WPF 运行时与原生缓存在第一次真正打开浮层后就常驻下来，**关闭窗口不会把这部分提交还给系统**。
因此优化分成两段收益：

| 阶段 | 工作集 | 私有字节 | 线程 | 句柄 |
| --- | ---: | ---: | ---: | ---: |
| 冷启动空闲（未打开过） | 约 50.5–51.3 MiB | 约 19 MiB | 14 | 471 |
| 第一次打开并稳定后 | 约 92.3 MiB | 约 55.7 MiB | 30 | 约 830 |
| 关闭后、回收前（约 1.4 秒内短暂缓存） | 约 92 MiB | 约 55–56 MiB | 29–30 | 约 800–830 |
| 回收 + 修剪后（视觉隐藏后约 1.4 秒） | 约 3.9–5.1 MiB | 约 55.0–55.6 MiB | 29 | 约 798 |

也就是说：

- **启动后还没点过托盘** 时，占用约为原来的一半。
- **用过一次浮层后**，提交内存（Private Bytes）与改造前基本相当（约 55 MiB）；WPF 的托管对象与窗口
  已释放一部分（线程、句柄下降，托管存活对象减少），但原生缓存不随窗口关闭而释放。
- **隐藏到托盘约 1.4 秒后**，工作集被修剪到几 MiB（页面按需换出，属于真实的可回收物理内存占用），
  但提交值仍保留；页面会在下次使用时缺页调回，实测回收后再次打开从托盘消息到浮层可见且未 cloak 约 159 ms。

## 打开延迟（代价）

用同一脚本从第一条托盘回调消息计时到浮层可见且未被 cloak：

| 场景 | master 基线 | 优化后（轻量模式开启，默认） |
| --- | ---: | ---: |
| 启动后第一次打开 | 497 ms | 2350 ms |
| 紧接着第二次打开（窗口已缓存） | 468 ms | 460 ms |
| 回收并修剪后再次打开（单条托盘消息计时） | — | 约 160 ms（运行时已预热，重建很快） |

关闭「轻量模式」后行为与 master 基线一致：启动即常驻浮层，首次打开实测 470 ms；代价是失去冷启动空闲收益。

预算：只有**冷启动后的第一次打开**多花约 1.85 秒（一次性 WPF 初始化 + 窗口实例化）；之后单次打开约 0.2 秒起，
与原来同量级。如果无法接受这一次性延迟，可在设置中关闭「轻量模式」，恢复启动时预创建（等于放弃冷启动空闲收益）。

## 改动清单

### 1. 浮层窗口按需创建、空闲回收（主要收益）

- `EarTrumpet/App.xaml.cs`
  - `ContinueStartup` 不再 `new FlyoutWindow(...).Initialize()`，只创建轻量 `FlyoutViewModel`。
  - 托盘左键与浮层热键改为调用 `OpenFlyout(InputType)`，首次调用时创建并初始化窗口。
    托盘滚轮判定把 `FlyoutViewState.NotLoaded` 与 `Hidden` 同等视为「已关闭」，保证窗口尚未创建时滚轮仍可调音量。
  - `_flyoutIdleTimer`（`DispatcherTimer`，`FlyoutIdleTimeout = 1 秒`）：浮层完全 `Hidden` 时启动倒计时，任一非 Hidden 状态取消。
    到点后 `DisposeForIdle()` 真正关闭窗口并置空 `FlyoutWindow`，随后 `GC.Collect` + `WaitForPendingFinalizers`
    + `EmptyWorkingSet`（`psapi.dll`）把工作集还给系统。视觉隐藏后先经过关闭流程的 300 ms 去抖才进入 `Hidden`，
    所以从视觉隐藏到实际回收约 1.4 秒（实测 1.36–1.40 秒）。
  - `ShutdownMode = ShutdownMode.OnExplicitShutdown`：否则关闭最后一个窗口（被回收的浮层）会触发 WPF
    默认的「最后窗口关闭即退出」。应用退出仍由托盘菜单的 `Shutdown()` 显式触发（代码未变）。
- `EarTrumpet/UI/Views/FlyoutWindow.xaml.cs`
  - `Initialize()` 在视图模型已是 `Hidden`（回收后重建）时不再重复 `ChangeState(Hidden)`。
  - 主题变更处理器改为命名方法 `OnThemeChanged`，可退订；新增 `DisposeForIdle()` 退订视图模型事件与主题事件后
    `Close()`。
- `EarTrumpet/UI/ViewModels/FlyoutViewModel.cs`、`IFlyoutViewModel.cs`
  - 接口增加 `IsDisposing`。程序主动回收窗口时 `OnClosing` 不再 `e.Cancel = true`（用户/系统关闭仍走原来的
    隐藏逻辑）。

### 2. 音量浮层（OSD）按需创建

- `App.xaml.cs`：不再在启动时 `new VolumeOsdWindow()`；第一次真正有设备恢复记忆音量时才在 UI 线程创建。
- `--volume-osd-preview` 路径不受影响（本来就自行创建窗口）。

### 3. 主题绑定不再强引用已关闭窗口

这几处原本会让**每次打开设置/混音器等窗口后的元素无法回收**，也会在反复关闭重建时累积订阅：

- `EarTrumpet/UI/Themes/Brush.cs`：附加属性表从 `Dictionary<DependencyObject, ThemeBindingInfo<...>>` 改为
  `ConditionalWeakTable` 弱键（.NET Framework 的弱表不可枚举，另维护 `List<WeakReference<ThemeBindingInfo>>`
  用于主题刷新，每 128 次新增清理一次死亡项）。原实现对每个元素订阅 `Manager.Current.ThemeChanged`，
  现改为单一应用级订阅统一 `Refresh()` 所有存活绑定。
- `EarTrumpet/UI/Themes/ThemeBindingInfo.cs`：去掉每实例事件订阅；新增 `Refresh()` 供 `Brush` 调用。
- `EarTrumpet/UI/Themes/AcrylicBrush.cs`：`ThemeChanged` 的匿名订阅在窗口关闭时退订并停止计时器（原来无法取消）。

### 4. 轻量模式设置项

- `EarTrumpet/AppSettings.cs`：新增 `LightweightMode`（默认 `true`，键 `LightweightMode`）与 `LightweightModeChanged` 事件。
- `EarTrumpet/UI/ViewModels/EarTrumpetCommunitySettingsPageViewModel.cs`：暴露可双向绑定的 `LightweightMode`。
- `EarTrumpet/UI/Views/SettingsWindow.xaml`：社区设置页加入「轻量模式」复选框与说明文字。
- `EarTrumpet/Properties/Resources.resx`、`Resources.zh-CN.resx`、`Resources.Designer.cs`：新增
  `SettingsLightweightMode`（Lightweight mode / 轻量模式）与 `SettingsLightweightModeDescription`
  （Release interface memory while in the tray. / 在托盘时释放界面内存）；其余语言回落中性英文资源。
- `EarTrumpet/App.xaml.cs`：轻量模式关闭时在启动阶段 `EnsureFlyoutWindow()` 预创建并常驻；开启时保持按需创建，
  空闲回收仅在开启时进行；运行中切换通过 `OnLightweightModeChanged` 立即处理。

## 验证记录


- 构建：`cmd /c build-release.bat` 成功（MSBuild x86 Release，含 32 个语言卫星归集）。
- 内存：`.workbuddy/measure-eartrumpet-memory.ps1`（CLR/.NET 计数器 + 进程计数）与
  `.workbuddy/verify-flyout-idle.ps1`（托盘回调冒烟 + 内存采样）；对比基线是同一提交 `e6f307c6` 在独立
  worktree 中构建的 exe。
- 功能冒烟（自动化，使用临时可移植目录，不写用户注册表/配置）：
  - 启动后确认没有浮层窗口；发送与 Shell 相同的托盘回调消息后，窗口出现且 `IsWindowCloaked = 0`；
  - 再次点击关闭（可见性 false）、重新打开（可见）、再关闭（可见性 false）均正常；
  - 关闭后约 1.4 秒窗口被销毁，期间进程保持存活；再点击可重新创建并正常显示。ClrMD 扫描显示回收后
    `HwndSource` 计数归零（8 → 0），托管对象从约 9.7 万降到约 4.1 万（冷启动约 0.84 万）；仍有部分 WPF
    模板/类型缓存对象留存，托管存活堆比冷启动多约 1 MiB，与提交内存仍保留的事实一致；
  - 托盘右键菜单 → 「设置」通过 UI Automation 调用后，标题为「设置」的窗口出现，进程存活，无异常退出。
- 轻量模式开关（UI Automation + 真实鼠标点击 + 临时便携配置）：
  - 默认启动：`LightweightMode` 未写入时按开启处理，空闲 WS 约 51 MiB、无浮层窗口；
  - 设置 → 通用 → 社区设置：找到复选框「轻量模式」、状态 On，说明文字「在托盘时释放界面内存」存在；
  - 取消勾选：`settings.json` 写入 `LightweightMode=false`，进程立即创建并常驻浮层窗口（进程存活，
    打开着的设置窗口也在内存里，此时 WS 约 107 MiB / PB 约 65 MiB）；
  - 重新勾选：`settings.json` 写入 `LightweightMode=true`，2 秒内浮层窗口已消失、WS 回落到约 5 MiB（约 1 秒空闲定时器 + 关闭去抖），
    进程仍存活；
  - 以 `LightweightMode=false` 冷启动：起始即存在隐藏的浮层窗口，空闲 WS 92.82 MiB / PB 55.25 MiB / 28 线程，
    首次打开 470 ms（原常驻行为）。
  - 本地化：`verify-localization.ps1 -AppDirectory Build\Release -RequireRelocated` 通过（32/32 语言，32 种与英文不同）。
- 快速回收定时（`.workbuddy/measure-quick-reclaim.ps1`，无调试探针的干净构建，单条托盘回调触发，默认轻量模式）：
  - 关闭 #1：视觉隐藏 4 ms；窗口销毁 + 工作集修剪 1402 ms（视觉隐藏→销毁约 1398 ms）；回收后 +150 ms：
    WS 5.05 MiB、PB 55.01 MiB、29 线程、798 句柄；
  - 回收后立即重开：从托盘消息到可见且未 cloak 159 ms；稳定后 WS 33.71 MiB、PB 55.59 MiB、30 线程（页面按需调回）；
  - 关闭 #2：视觉隐藏 29 ms；销毁 1361 ms（视觉隐藏→销毁约 1332 ms）；回收后 +150 ms：WS 3.86 MiB、PB 55.58 MiB、29 线程、798 句柄；
  - 冷启动空闲仍为 WS 50.42 MiB / PB 18.91 MiB / 14 线程 / 471 句柄；首次冷打开 2490 ms；
  - 对比：修改前 `FlyoutIdleTimeout = 30 秒`，窗口在视觉隐藏后约 30 秒才销毁、工作集才回落；现在缩短到约 1.4 秒。
- 关闭轻量模式（`LightweightMode=false`）复测：空闲 WS 92.25 MiB / PB 54.49 MiB / 28 线程，首次打开 502 ms，
  关闭后 2 秒窗口仍保留（不回收），说明缩短超时没有影响非轻量模式。
- 未能自动化、建议发布前人工过一遍的项目：蓝牙设备真实重连时的 OSD、实际键盘热键触发（代码路径同为
  `OpenFlyout(InputType.Keyboard)`）、反复切换系统深浅色主题后的主题刷新效果。


## 复测方法

```powershell
cmd /c build-release.bat
powershell -NoProfile -ExecutionPolicy Bypass -File .workbuddy\measure-eartrumpet-memory.ps1 -ExeDir Build\Release -WarmupSeconds 10 -Samples 3
powershell -NoProfile -ExecutionPolicy Bypass -File .workbuddy\verify-flyout-idle.ps1 -ExeDir Build\Release -WarmupSeconds 10 -EvictTimeoutSeconds 45
powershell -NoProfile -ExecutionPolicy Bypass -File .workbuddy\measure-quick-reclaim.ps1
```

（脚本位于被 `.gitignore` 忽略的 `.workbuddy/`，仅作本机复测用；关键数值与步骤已记录在本文件。）

## 后续可做（本次未做）

- 想把「用过浮层之后」的约 55 MiB 提交也降下来，需要像 SmartPodVolume 那样把常驻托盘/音频监听改为原生进程，
  或把 WPF 浮层放到独立可按需退出的进程；仅靠关窗口改变不了 WPF 的原生缓存留存。
- 也可评估对托管堆的 LOH 紧缩或调整 GC 延迟模式，但空闲托管堆只有约 1–3 MiB，收益上限很小。
