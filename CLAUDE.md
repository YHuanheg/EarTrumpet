# CLAUDE.md

给在这个仓库里干活的 AI 看的规则。人类请从 [README.md](./README.md) 开始。

## 这是什么

上游 [File-New-Project/EarTrumpet](https://github.com/File-New-Project/EarTrumpet)（Windows 音量控制）
的**个人自编译分支**，仓库 `YHuanheg/EarTrumpet`。相对上游多了一组功能，清单见
[docs/fork-changes.md](./docs/fork-changes.md)。C# / WPF / .NET Framework 4.6.2，**只编 x86**。

**本仓库对上游文件采取"就地改写"而不是"另加一层"**：README、PRIVACY、COMPILING、CONTRIBUTING、
`.gitignore`、`.github/ISSUE_TEMPLATE/config.yml` 都已按本分支的实际情况改过。所以改上游文件是这个
仓库的既有习惯，不必回避；但要清楚代价 —— 将来 merge 上游时会在这几处产生冲突。

## 命令

```bat
build-release.bat                  :: 编译 → Build\Release\EarTrumpet.exe
powershell -File make-package.ps1  :: 打包 → Build\Package\ 三种形态
```

打包产出的三种形态与适用场景见 [BUILD-CSHARP.md](./BUILD-CSHARP.md) 的「打包」一节。

## 红线

**别用 `dotnet build`。** .NET Core 的 MSBuild 编不了 WPF，会报 CS0103 / CS5001 之类的签名错误。
必须走 `MSBuild.exe`（`build-release.bat` 已经负责定位它，包括 `vswhere` 回退）。

**`EarTrumpet/Properties/Resources.Designer.cs` 是生成文件。** 在 Visual Studio 里编辑任意 `.resx`
都会重新生成它，把其中 `new LanguageFolderResourceManager(...)` 那行改回标准 `ResourceManager` ——
后果是**界面静默变回英文**，很难发现。改完翻译必须重跑
`verify-localization.ps1 -AppDirectory Build\Release -RequireRelocated` 复验。

**`make-package.ps1` 里的两条校验不要绕过。** 它会先跑 `relocate-satellites.ps1` 归集语言目录，再跑
`verify-localization.ps1 -RequireRelocated`；任何语言对不上就**拒绝打包**。这个 fail-closed 行为是
刻意的，用来把"静默变英文"变成打包失败。

**发布 Release 的 tag 绝不能写成版本号形式。** 打 `v2.3.0.140` 这种 tag 会让 GitVersion 的
`CommitsSinceVersionSource` 归零，版本掉回 `2.3.0`，下一个 MSIX 会因为"版本号不够大"而装不上。
一律用 `build-<版本>`（如 `build-2.3.0.147`），真实版本写在 Release 标题里。

**读版本号要读 `ProductVersion`，不是 `FileVersion`。** GitVersion 的 `assembly-versioning-scheme` 是
`MajorMinorPatchTag`，`FileVersion` **恒为 `x.y.z.0`**；提交数只出现在 `ProductVersion`（`2.3.0-ci.147+…`）。
读错会往 MSIX 清单里写一个比已装版本还小的号，升级直接被拒。**交付新版本必须先提交**，否则版本号不变。

**不要引入任何上报/遥测。** Bugsnag 客户端、依赖包、`App.config` 配置节、上游 API key 与
`IsTelemetryEnabled` 设置都已整链移除，这是本分支的卖点之一。细节见 [PRIVACY.md](./PRIVACY.md)。

**不要动 MSIX 身份，也不要再引入 Store 关联文件。** 清单身份是 `YHuanheg.EarTrumpet` /
`CN=YHuanheg`；用上游身份会让本分支的包冒充上游发布者。`Package.StoreAssociation.xml` 与
`Package.xml` 都已删除，别再让它们回来。

## 不入库的东西

`packages/`（NuGet 包）、`Build/`、`EarTrumpet/obj/`、`.workbuddy/` 都在 `.gitignore` 里，
`git ls-files` 查为 0。**后果：新克隆一份仓库直接编译会失败**，得先把 NuGet 包还原到 `packages/`。
改 `.gitignore` 时别把这几条解开。

## 远端与发布

`origin` 的 **fetch 指上游、push 指 fork**（一条远端两套 URL）：

```bash
git fetch origin && git merge origin/master   # 拉上游
git push                                      # 推 fork（push URL 已配好）
```

用 `gh` 时必须显式带 `--repo YHuanheg/EarTrumpet` —— 不要让 `gh` 自己猜仓库。

**CI 是 `.github/workflows/build.yml`（name: Build）。** 上游的 `translators.yml` / `sponsors.yml`
等会覆写 README／向 master 推送的工作流不要恢复。push `master` / PR 触发 x86 Release 编译、打包
并上传 workflow artifact；push `build-<版本>` tag 会创建或更新 GitHub Release 并上传四个产物。
详见 [docs/ci.md](./docs/ci.md)。release tag 仍必须用 `build-<版本>`，不要用版本号形状。

## 脚本编码约束（踩过，会再踩）

| 约束 | 原因 |
| --- | --- |
| `.bat` 文件必须**纯 ASCII** | cmd.exe 按 OEM 代码页解码，UTF-8 中文会让 `&` 落单变成命令分隔符 |
| `verify-localization.ps1` 必须**纯 ASCII** | PowerShell 以 OEM 代码页读无 BOM 的 `.ps1` |
| 含非 ASCII 的 `.nsi` 必须带 **UTF-8 BOM** | 否则 `makensis` 报 `Bad text encoding` |
| 从 Git Bash 调 `makensis /D...` 会被路径转换 | 用 Python `subprocess` 调，别在 Bash 里直接调 |
| 别在 `.bat` 里用 `python -m main.py` | `-m` 后面必须跟模块名而不是文件名 |

## 文档地图

| 想了解 | 看 |
| --- | --- |
| 编译、打包、安装器行为、设置存储与便携模式、音量浮层、版本号规则、排查 | [BUILD-CSHARP.md](./BUILD-CSHARP.md) |
| 上游的模块职责与架构（本分支沿用） | [EarTrumpet/README.md](./EarTrumpet/README.md) |
| 本分支相对上游到底改了什么 | [docs/fork-changes.md](./docs/fork-changes.md) |
| `Language\` 布局与资源加载是怎么接管过来的 | [docs/localization.md](./docs/localization.md) |
| 安装包体积构成与尚未实施的瘦身候选 | [docs/size-reduction.md](./docs/size-reduction.md) |
| GitHub Actions 构建/发布流程与签名 Secrets | [docs/ci.md](./docs/ci.md) |
| 收集了哪些数据（答案：没有） | [PRIVACY.md](./PRIVACY.md) |
| 编译前置条件 | [COMPILING.md](./COMPILING.md) |
| 反馈该提到哪 | [CONTRIBUTING.md](./CONTRIBUTING.md) |

<!-- neat-freak: initialized at 2026-10-01 -->
