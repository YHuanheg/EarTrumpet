# 安装包体积构成与瘦身候选

> 测量日期：2026-12-26，基于本机 `Build\Release` 的 2.3.0.147 产物。
> 这是一份审计与候选清单：**截至写成时没有任何瘦身改动落地**，`make-package.ps1` 仍把
> `Build\Release` 原样打进三种包。落地前请按文末的复验项重测。

## 结论

最划算的一步是**打包白名单**：只把运行需要的文件放进三种包，保留 `Build\Release` 原样用于调试。
实测（在 `%TEMP%` 里组装临时载荷，不碰仓库产物）：

| 形态 | 现状 | 只过滤非运行时文件后 | 降幅 |
| --- | ---: | ---: | ---: |
| 便携版 zip | 3,345,409 B（3.19 MiB） | 1,047,417 B（1.00 MiB） | −68.7% |
| MSIX | 3,442,372 B（3.28 MiB） | 1,095,422 B（1.04 MiB，未签名探针） | −68.2% |
| 向导式 setup.exe | 2,475,408 B（2.36 MiB） | 1,013,054 B（0.97 MiB） | −59.1% |

过滤前未压缩总内容约 11.85 MB，过滤后约 2.69 MB（36 个运行时文件，语言卫星全保留）。
下面四项是非运行时文件，占了未压缩包约四分之三：

| 文件 | 大小 | 为什么不进包 |
| --- | ---: | --- |
| `Windows.winmd` | 7,433,216 B（7.09 MiB） | 编译期 WinRT 元数据引用，运行时不加载；`EarTrumpet.csproj` 的 HintPath 指向它 |
| `EarTrumpet.pdb` | 1,205,760 B（1.15 MiB） | 调试符号，运行不需要 |
| `Newtonsoft.Json.xml` | 713,541 B（0.68 MiB） | 依赖包附带的 IntelliSense 文档 |
| `XamlAnimatedGif.pdb` | 28,980 B（0.03 MiB） | 调试符号 |

## 运行时文件构成（过滤后还剩什么）

| 文件 | 大小 | 说明 |
| --- | ---: | --- |
| `EarTrumpet.exe` | 1,375,744 B | 主程序；内嵌 XAML/BAML、多语言中性资源与图片素材 |
| `Newtonsoft.Json.dll` | 711,952 B | JSON 库，见下 |
| `XamlAnimatedGif.dll` | 96,768 B | 欢迎页 GIF 动画 |
| `Language\<文化>\EarTrumpet.resources.dll` | 32 个，共约 555 KB | 本地化卫星（目录已归集到 `Language\`） |
| `EarTrumpet.exe.config` | 684 B | 运行时与绑定重定向配置 |

`Build\Release` 顶层另有上述 `.pdb` / `.xml` / `.winmd`；`Language\` 之外不应再进任何东西。

## 一、立即做：打包白名单（只动 `make-package.ps1`）

三处都把 `$release` 整个目录往外拷，需要先派生一个暂存目录 `$runtime`：

- MSIX 布局：`Copy-Item (Join-Path $release "*") (Join-Path $layout "EarTrumpet") -Recurse -Force`
- 便携版：`Copy-Item (Join-Path $release "*") $zipRoot -Recurse -Force`
- NSIS：`/DPAYLOAD=$release`，而 `installer/setup.nsi` 是 `File /r "${PAYLOAD}\*.*"`

做法：在两条本地化校验都通过之后、组装三种包之前，构建 `$runtime` 只收白名单，
然后上述三处都把 `$release` 换成 `$runtime`。示意：

```powershell
$runtime = Join-Path $env:TEMP "EarTrumpet-$version-runtime"
if (Test-Path $runtime) { Remove-Item $runtime -Recurse -Force }
New-Item -ItemType Directory -Path $runtime -Force | Out-Null
Get-ChildItem $release -File |
    Where-Object { $_.Extension -in '.exe', '.dll', '.config' } |
    Copy-Item -Destination $runtime -Force
Copy-Item (Join-Path $release 'Language') (Join-Path $runtime 'Language') -Recurse -Force
```

要点：

- 过滤只限定顶层文件；`Language\` 必须整体保留，并且 `verify-localization.ps1` 校验的仍是 `$release`。
- 不要删 `Build\Release` 里的 PDB/XML/winmd，那里还用于排查问题（pdb 配合崩溃/调试）。
- 之后若新增运行时依赖（例如新的 `.dll`），白名单扩展名已覆盖；若新增数据文件（`.json` 等）要记得单独加。
- 可选：给 csproj 的 `Windows.winmd` 引用加 `<Private>False</Private>` 可让编译输出也不带它，但打包过滤才是主保障。

## 二、进一步削减（按收益/风险排序）

### 1. 去掉 Newtonsoft.Json（约 0.68 MiB，风险中低）

真正引用只有两处：

- `EarTrumpet/Extensibility/EarTrumpetAddon.cs`：`JsonConvert.DeserializeObject<AddonManifest>` 读插件目录里的 `AddonManifest.json`。
- `EarTrumpet/DataModel/Storage/Internal/JsonFileSettingsBag.cs`：用 `JObject` 读写便携模式的 `settings.json`，
  格式是 `{"version":1,"values":{...}}`，同时兼容裸的顶层键值对象。

迁移目标可以是 .NET Framework 自带的 `DataContractJsonSerializer`/手写小型读写器或源码内置的小 JSON 库；
需要保住上面的 settings 格式与裸对象兼容，以及插件清单反序列化。`App.config` 里的 `Newtonsoft.Json`
绑定重定向、`packages.config` 与 csproj 引用随后一并删。第三方插件如果自己依赖 `Newtonsoft.Json.dll`，
移除共享目录里的这份 DLL 可能影响它们，落地前要确认插件的加载方式。

### 2. 图片素材（`EarTrumpet.exe` 内嵌，数百 KB 级，零逻辑风险）

- `Icon-Light.ico` 230,826 B、`Icon-Dark.ico` 240,323 B：每个有 21 帧，且各有 3 个 256×256 帧。
  去重并只保留常用尺寸（16/24/32/48/64/128/256）后重压即可；它们同时作为 WPF `Resource` 嵌在 exe 里，
  其中 `Icon-Light.ico` 还是 `ApplicationIcon`，改完要重新检查托盘/窗口/安装器图标。
- `Welcome.gif` 137.8 KB：如可接受减少帧数/缩小尺寸/降色板，用 gifsicle 之类优化后再看效果。
- 这两类合计源文件约 609 KB（都在 exe 里）；实际减多少以重建后的 exe 为准。

### 3. 其余小块

- `XamlAnimatedGif.dll` 96,768 B：只用于欢迎页 `Welcome.gif` 动画。若接受静态欢迎图可一并去掉，收益小、要改 XAML。
- `Resources.no-NO.resx` 约 13 KB：`no-NO` 不是有效区域名，这份翻译被当成中性资源嵌进主 exe（见 [localization.md](./localization.md)）。
  改名成 `nb-NO` 是修正确性（会变成约 13 KB 的卫星），不是净减体积；直接删除才减，但会失去挪威语。
- 32 个语言卫星共约 555 KB：全保留。只留 `zh-CN` 的探针 zip 为 841,542 B（0.80 MiB），即再砍约 0.20 MiB，
  以多语言支持换这点体积不划算。

### 4. 不建议

- 用 UPX 等加壳压 exe：不减运行时内存，对 WPF/CLR 与杀软误报风险不划算。
- 迁到 .NET Core / .NET 8 的 WPF 自包含发布：WPF 不支持 trimming，自带运行时会让包膨胀到几十 MB。
  `.NET Framework 4.6.2`（系统自带运行时）已经是分发体积最省的托管路线。

## 三、参考 SmartPodVolume（运行时内存层面）

[szx04271/SmartPodVolume](https://github.com/szx04271/SmartPodVolume) 的 x86 发布 zip 为 1,020,540 B，
里面是 `SmartPodVolume.exe` 828,928 B（原生 C++/MFC，常驻后台）+ `SmartPodVolumeWizard.exe` 181,760 B
（C# WPF 向导）+ `Newtonsoft.Json.dll` 721,320 B 和另外 7 个 .NET 依赖 DLL（合计约 635 KB）。
可见它包小并不是用了压缩壳或黑科技，而是：

- 常驻功能用原生 C++，只有一次性向导是 WPF；
- `publish.py` 只拷 `.dll/.exe/.config`，不带 PDB/XML（没有类似 `Windows.winmd` 的编译引用）；
- x86 与 x64 分开发布，一个包只含一个架构。

所以上面的「打包白名单」让 EarTrumpet 的便携包（1.00 MiB）几乎追平 SmartPodVolume（0.97 MiB）。
若「运行体积」指**内存占用**，那是另一条路线：EarTrumpet 现在把托盘、设备监听与 WPF 界面放在同一个
.NET/WPF 常驻进程里，静态打包优化不会减少它的进程内存。需要显著内存收益时，只能像 SmartPodVolume 那样
把常驻部分改成原生 Win32/CoreAudio 进程、WPF 面板按需启动（或整体原生重写）——工作量大、与上游合并冲突大，
应单独立项评估。`GCSettings`/`SetProcessWorkingSetSize` 之类只是把页换出，不减少真实占用。

## 复验清单

1. 过滤后执行 `make-package.ps1`，确认 `verify-localization.ps1 -RequireRelocated` 仍通过、安装后各语言界面正常。
2. 对比三种包的体积与打包前未压缩内容，确认 `*.pdb`、`*.xml`、`*.winmd` 不再出现。
3. 启动安装版与便携版，至少冒烟：托盘图标、音量面板、蓝牙设备重连音量恢复、`--volume-osd-preview 50`、卸载/覆盖安装。
4. 动 Newtonsoft 时额外验证：首次启动、便携模式下重启后设置保留、插件列表加载、关于页/反馈链接。
