# 本分支相对上游改了什么

上游是 [File-New-Project/EarTrumpet](https://github.com/File-New-Project/EarTrumpet)，本分支基于
上游 **2.3.0.0** 自行编译。这里按主题列全所有改动，**每一项都能在代码里核对**。

版本历史按发布记在 [CHANGELOG.md](../CHANGELOG.md)；每一项的详细设计、参数与踩坑在
[BUILD-CSHARP.md](../BUILD-CSHARP.md)。上游架构见 [EarTrumpet/README.md](../EarTrumpet/README.md)。

## 一、新增功能

### 1. 记住蓝牙设备音量

蓝牙耳机断电时音频端点会被销毁，重连时重建，Windows 为端点维护的音量随之丢失（通常回到蓝牙栈
决定的默认值，往往大得吓人）。本分支在应用层替它记账：给每个蓝牙端点按 **端点 GUID** 建一条
「音量百分比」记录，重连时写回。

* 实现：`EarTrumpet/DataModel/BluetoothVolumeMemory.cs`
* 只对枚举器名以 `BTH` 开头的端点生效（`BTHENUM` 立体声 / `BTHHFENUM` 免手持 / `BTHLEENUM` LE Audio）
* **音量 0 永不记忆** —— 很多蓝牙栈在断开过程中会把端点打到 0，记住它等于还给用户一副静音耳机
* 设置页「设备」列出所有记录过的设备（含当前未连接的），显示记忆音量、当前音量、连接状态、
  蓝牙类型、上次见到的时间，并可逐条**「忘记此设备」**
* 开关：`AppSettings.RememberBluetoothVolume`，默认开。关掉后既不记忆也不恢复

### 2. 设备重连时的音量浮层

恢复音量时显示一个与系统音量键浮层外观一致的提示。

* 实现：`EarTrumpet/UI/Views/VolumeOsdWindow.xaml`
* **是自己画的，不是系统那个**：原生浮层归 `ShellExperienceHost.exe` 私有，没有任何公开 API；
  Win10 时代那个能由软件改音量触发的竖条 OSD（`SndVolSSO`）在 Win11 已被删除
* 几何与配色是从原生浮层截图**逐项量出来**的复刻（屏为 125% 缩放）；含 1px 描边与投影
* 跟随**系统**主题（`SystemUsesLightTheme`）而不是应用主题（`AppsUseLightTheme`）
* 触发规则：设备重连且有记忆音量 → 弹；首次连接、以及程序启动时已经连着的设备 → 不弹；
  A2DP + 免手持两个端点同时恢复时**原地刷新**而非弹两次
* 预览：`EarTrumpet.exe --volume-osd-preview 50`（可加 `--light` / `--dark`）

### 3. 开机自启动开关

托盘右键菜单与设置里都能开关。

* 实现：`EarTrumpet/Interop/Helpers/StartupHelper.cs` + `RunKeyStartupRegistration.cs`
* 打包安装时用 WinRT 的启动任务，非打包时写注册表 `HKCU\...\Run`

## 二、安装目录与分发

| 改动 | 要点 |
| --- | --- |
| **语言文件夹收进 `Language\`** | 32 个语言目录不再摊在安装目录顶层。运行时由 `LanguageFolderResourceManager` 接管加载 —— 见 [localization.md](./localization.md) |
| **便携模式** | 程序目录里有 `portable.txt`（便携版 zip 自带）时，设置写在同目录的 `settings.json`。首次启用会把注册表里的现有设置搬过来，**但不删注册表**；删掉 `settings.json` 即回到注册表。反过来便携模式的改动不回写注册表，避免两台机器互相污染 |
| **安装器改进** | 覆盖安装/卸载时若程序在运行，**询问是否结束它**而不是直接拒绝；结束用「先礼后兵」（先 `taskkill` 不带 `/F`，让程序把设置写完，没退再强杀）；`LOCKED`（权限问题）单独提示，因为结束进程解决不了权限 |
| **修掉一个从未生效的占用检测** | 原检测用 `GENERIC_READ + share=0`，而正在运行的 exe 的读权限本来就是共享的 → 恒返回"未占用"，安装器会直接覆盖正在运行的程序。改为按**写入**去要权限 |
| **静默卸载不再删用户设置** | 卸载时"是否同时删除设置"的对话框没写 `/SD`，静默卸载会取第一个按钮（「是」）→ 无人值守卸载会默默清空设置。已加 `/SD IDNO`，默认保留 |
| **MSIX 用本分支自己的身份** | 上游用商店分配的 `40459File-New-Project.EarTrumpet` + 他们的发布者证书；照搬会让本分支的包**冒充上游发布者**。现为 `YHuanheg.EarTrumpet` / `CN=YHuanheg`。**副作用：装上去与官方版是「并列」关系，不再顶替；而且换了发布者名就要重新信任新证书** |
| **MSIX 版本号不再写死** | 以前 `setup.nsi` 写死版本号，手工编译会得到"自称某版本"的包并把错版本写进「设置 → 应用」。现由 `make-package.ps1` 从 exe 的 `ProductVersion` 读出后传入 |
| **删除上游的商店签名密钥** | 仓库里跟过一份上游的 `.pfx`，已删除（含 wapproj 里的引用） |

## 三、隐私

**整条上报链路移除**：Bugsnag 客户端、`packages.config` 与 csproj 里的依赖、`App.config` 的配置节
与上游 API key、`AppSettings.IsTelemetryEnabled` 及那个区分欧盟地区的默认值、关于页与欢迎页的
「发送崩溃数据」勾选框 —— 全部删掉。只保留本机诊断（Troubleshoot 读内存里的环形缓冲）。

**不上报却留着开关比没有开关更糟**，所以开关一起删了。详见 [PRIVACY.md](../PRIVACY.md)。

> 注意 `packages/` 目录里还躺着 `Bugsnag.2.2.0` 与 `Bugsnag.ConfigurationSection.2.2.0` 两个文件夹，
> 那是移除前的残留 —— 已无任何引用，可删。

## 四、品牌与元信息

* README 重写为**本分支自己的**说明（分支差异表 + 下载/安装 + 自己构建 + 许可），不再夹带上游正文
* 关于页同时展示**两个仓库**，并把「了解更多」指向本分支（附加功能写在这里）
* 「发送反馈」指向本分支自己的 issue 跟踪器；`ISSUE_TEMPLATE/config.yml` 去掉了指向上游
  Discussions 的两条跳转
* 上游的 `.github/workflows/*` 与 `.azure-pipelines.yml` 已移除：它们引用已删除的
  `Package.StoreAssociation.xml`、往已删除的 `bugsnag` 配置节注入 secret、写死上游发布者身份，
  且 `translators.yml` / `sponsors.yml` 会覆写 README 并向 master 推送。现由本分支自己的
  `.github/workflows/build.yml` 负责 CI：push master/PR 构建并上传 artifact，推送 `build-*` tag
  自动发布 GitHub Release（见 [ci.md](./ci.md)）
* 补上 zh-CN 缺失的 2 条翻译：`CommunitySettingsPageText`（社区设置）、
  `UseLogarithmicVolume`（使用对数音量刻度）

## 五、已知未处理

* **`no-NO` 语言包无效（上游缺陷，本分支未修）。** csproj 声明了 33 份本地化资源但只生成 32 个
  卫星程序集：Windows/.NET 里挪威语的真实区域名是 `nb-NO` / `nn-NO`，`no-NO` 不是有效区域，
  所以这份翻译永远不会被查找（挪威用户拿到的是英文回退），并且以约 13 KB 的死重量躺在主程序里。
  修法是 `Resources.no-NO.resx` → `Resources.nb-NO.resx` 并同步 csproj 那一行，但更该提给上游
  （Crowdin 按文件名映射）。判定证据链见 [BUILD-CSHARP.md](../BUILD-CSHARP.md) 开头。

## 六、与上游的关系

`origin` 的 **fetch 指上游、push 指 fork**。要拉上游更新：

```bash
git fetch origin && git merge origin/master
```

本仓库对上游文件采取「就地改写」（README / PRIVACY / COMPILING / CONTRIBUTING / `.gitignore` /
`ISSUE_TEMPLATE/config.yml` 都改过），merge 时这几处会冲突 —— 冲突解决时以本分支的版本为准。
