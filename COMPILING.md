# 编译 EarTrumpet（本分支）

本分支走一条**最小路线**：用命令行一次编出 x86 Release 的主程序，不需要在 IDE 里切平台，
也不需要 UWP / DesktopBridge 那一整套。全程细节（含降级模式、MSBuild 怎么定位、`al.exe`
找不到时怎么办）写在 [BUILD-CSHARP.md](./BUILD-CSHARP.md)。

## 需要装什么

| 组件 | 用途 | 必需? |
| --- | --- | --- |
| Visual Studio Build Tools（含 .NET desktop build tools） | 提供 `MSBuild.exe` | **必需** |
| Git for Windows | 版本号由 GitVersion 从 git 历史推出 | **必需** |
| .NET Framework 4.6.2 Developer Pack（约 70 MB） | 提供 `al.exe` 与官方 net462 参考程序集 | 不装也能编，但会**降级成只有英文界面**（32 种语言的附属程序集编不出来） |
| Windows SDK | 只在打 MSIX 时需要 `makeappx` / `signtool` | 打 MSIX 才需要 |

> `.NET Framework 4.6.2 参考程序集` 有替代品：脚本会在官方路径缺失时退回到
> `%USERPROFILE%\.nuget\refasm`。但 `al.exe` 没有替代品，它只能靠 Developer Pack 提供。

## 编译

```bat
build-release.bat
```

产物在 `Build\Release\EarTrumpet.exe`（GUI 子系统，不会弹控制台）。
构建完脚本会自动把 32 个语言目录收进 `Language\`。

## 打包

```powershell
powershell -File make-package.ps1
```

一次产出三种形态到 `Build\Package\`：向导式 `setup.exe`、便携版 `-portable-x86.zip`、`-x86.msix`。
其中 MSIX **不是**通过 `EarTrumpet.Package` 那个 wapproj 构建的 —— 本路线不编 wapproj，
MSIX 由脚本手工组装布局后用 `makeappx` 打包。

## 上游的原始编译方式（本分支未采用）

上游要求 Visual Studio 2017（或更新）并安装 `.NET desktop development` 与
`Universal Windows Platform development` 两个工作负载，再在 IDE 里把目标平台切到 `x86`，
构建 `EarTrumpet.Package` 工程。这条路本分支没有验证过；上面那条最小路线是实际在用的。
