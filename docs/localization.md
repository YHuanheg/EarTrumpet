# 语言文件夹与资源加载

本分支把 **32 个语言目录收进了 `Language\`**，让安装目录顶层不再被 32 个文件夹摊满。这件事看着只是
搬文件，实际上是全项目**唯一一处偏离 .NET 约定**的地方 —— 这篇说明为什么必须这么绕，以及哪些地方
碰了就会静默坏掉。

## 为什么不能只搬文件

.NET 的附属程序集（每种语言一个 `EarTrumpet.resources.dll`）**只能**放在 `<程序目录>\<语言>\`：
CLR 的探测路径是写死的，而且这条路径**不经过** `AppDomain.AssemblyResolve`。这不是推测 —— 实测过，
在解析器里返回搬走后的程序集会被直接忽略，界面静默回落到英文。所以搬完必须**自己接管资源加载**。

## 方案

| 组件 | 职责 |
| --- | --- |
| `relocate-satellites.ps1` | 编译后把语言目录收进 `Language\`。**幂等**：只处理名字形如 `zh-CN` / `bs-latn-ba` 且里面确实是 `EarTrumpet.resources.dll` 的目录（免得误伤 `Assets`）；重复构建时若目标已存在则合并内容再删源目录 |
| `EarTrumpet/LanguageFolderResourceManager.cs` | `ResourceManager` 的子类，重写 `InternalGetResourceSet`，从 `Language\<文化>\` 取卫星 |
| `EarTrumpet/Properties/Resources.Designer.cs` | **唯一的接线点** —— 它构造的是 `LanguageFolderResourceManager` 而不是标准 `ResourceManager` |

两个设计取舍：

* **取不到就退回基类。** `InternalGetResourceSet` 先试 `Language\`，拿不到就交给
  `base.InternalGetResourceSet` 走标准探测。所以**两种布局都能跑**，旧安装目录不会因为这次改动失效。
* **自己缓存。** 重写 `InternalGetResourceSet` 会跳过基类自带的缓存，而它每次查找都会被调用，
  所以类里自己维护了一个 `Dictionary<string, ResourceSet>`。

## 三个踩过的坑

**① 资源名不能从 `culture.Name` 拼。** 编译器按 **.resx 文件名**给资源命名（`EarTrumpet.Properties.Resources.bs-latn-ba.resources`），
而 `CultureInfo.Name` 是规范形式（`bs-Latn-BA`）—— 清单查找**区分大小写**，这个大小写差异曾让
`bs-latn-ba` 静默回落到英文。正确做法是**问卫星自己持有什么名字**
（`GetManifestResourceNames`），不要去拼。文化目录的解析同样做了显式的大小写不敏感匹配，
因为 NTFS 会替我们解析、但网络共享不会。

**② 定位到文化目录后要确认文件真在。** `TryLoadFromLanguageFolder` 先看 `EarTrumpet.resources.dll`
是否存在，不存在就返回 `null` 交给基类 —— 而不是抛。

**③ 本地化出问题时绝不把程序拉下去。** 整条路径包在 `try/catch` 里，失败只 `Trace.WriteLine`
然后回落英文。

## 硬校验：`verify-localization.ps1`

`Resources.Designer.cs` 是**生成文件**。在 Visual Studio 里编辑任意 `.resx` 会让它重新生成，
把那一行改回标准 `ResourceManager` —— 后果是**界面静默变回英文**，非常难发现。所以
`make-package.ps1` 打包前会跑这个脚本，把这种回归变成**打包失败**：

```powershell
powershell -File verify-localization.ps1 -AppDirectory Build\Release -RequireRelocated
```

它做四件事：

1. **先排掉假阴性**：如果顶层还残留着传统布局的文化目录，运行时的标准探测就能满足查找，
   测试**证明不了搬迁生效** —— 这种情况直接判失败（`layout`）。
2. **逐个语言比对**：挑一个**该语言卫星里确实有的键**，把「程序自己解析出来的值」和
   「卫星里真实存在的值」相比，任何一处对不上就失败。
3. **走一遍生成属性的路径**：用 zh-CN 的 `DeviceSettingsPageText` 读 `Properties.Resources.X` ——
   那才是 UI 实际走的路径。
4. **报告有多少语言真的与英文不同**（拿中性资源表做基准）。

两个必须知道的细节：

* **不要用固定的资源键做探针。** 翻译通常滞后于英文 `.resx`，像 `DeviceSettingsPageText` 这种后加的键，
  32 个语言里可能只有中文有 —— 拿它去比会得到一片"回落英文"的假警报。脚本的做法是每个语言
  **从自己的卫星里挑**。
* **脚本必须纯 ASCII**，因为它自己用 32 位 PowerShell 重新拉起自己（程序集是 x86）时依赖
  PowerShell 按 OEM 代码页读取无 BOM 的 `.ps1`。

## 改翻译的正确顺序

```
改 Properties\Resources.<文化>.resx
  → build-release.bat        （注意：增量构建只会重编卫星程序集，主 exe 不重编，这是正常的）
  → make-package.ps1         （内含归集 + 校验，校验不过会拒绝打包）
  → 安装
```

验证不必靠目测：资源在卫星程序集里以 **UTF-8** 字节存放，直接搜字节即可
（`zh-CN\EarTrumpet.resources.dll` 里能搜到 `使用对数音量刻度` 的 UTF-8 序列就说明生效）。

## 已知缺陷：`no-NO` 语言包无效

csproj 声明了 **33** 份本地化资源，但只生成 **32** 个卫星程序集。少的是 `no-NO`（挪威语）：
Windows/.NET 里挪威语的真实区域名是 `nb-NO`（博克马尔）/ `nn-NO`（尼诺斯克），**`no-NO` 不是有效区域**。
`CultureInfo.GetCultureInfo("no-NO")` 返回的是「未知区域设置」，所以这份翻译**永远不会被查找**
（挪威用户拿到的是英文回退），并且以约 13 KB 的死重量被当成**中性资源**嵌进了主程序。

**这是上游缺陷，本分支未修**（上游用 Visual Studio 编也是同样结果）。修法只是改两处 ——
`Resources.no-NO.resx` → `Resources.nb-NO.resx`，并把 csproj 里那条
`<EmbeddedResource Include="Properties\Resources.no-NO.resx" />` 改成 `nb-NO` —— 但更该提给上游，
因为 Crowdin 是按文件名映射的。完整证据链见 [BUILD-CSHARP.md](../BUILD-CSHARP.md) 开头。
