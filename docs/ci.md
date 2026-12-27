# GitHub Actions 构建与发布流水线

工作流文件：`.github/workflows/build.yml`（workflow 名称 `Build`）。

## 触发条件

| 事件 | 行为 |
| --- | --- |
| push 到 `master` | 编译 x86 Release、打包并上传 workflow artifact `EarTrumpet-packages` |
| pull_request 目标为 `master` | 同上（只做验证与预览产物，不发布 Release） |
| push tag `build-*` | 编译打包后创建或更新对应的 GitHub Release，上传四个产物 |
| `workflow_dispatch` | 手动运行构建（不发布 Release） |

`concurrency` 按 `github.ref` 分组；PR 的新提交会取消仍在跑的旧构建，master/tag 不自动取消。

## 构建 job（windows-2022）

1. `actions/checkout`：`fetch-depth: 0` 且取回 tags，GitVersionTask 需要完整历史计算版本号。
2. 在 tag / PR 构建中先执行 `git checkout -B master`：checkout 出来的 HEAD 是 detached，
   GitVersion 需要分支名才能按 master 的规则产出正常版本号。tag 构建还会在本地删除该 tag 引用
   （`git tag -d $GITHUB_REF_NAME`）。此外 GitVersionTask 的 GitHubActions 代理会读取
   `GITHUB_REF` 等环境变量，光改本地分支还不够——Build 步骤只在子进程里把 `GITHUB_REF` 临时设为
   `refs/heads/master`（PR 同时清空 `GITHUB_HEAD_REF`），否则 tag 构建会算出 `2.3.0-tags-build-…`
   并把包名版本解析成 `2.3.0.0` 之类的错误值。这个覆盖不会影响 runner 自身环境。
3. `NuGet/setup-nuget` 然后 `nuget restore EarTrumpet\packages.config -PackagesDirectory packages`
   （新克隆的 `packages/` 不入库，必须先还原）。
4. 确保 `.NET Framework 4.6.2` 的 `al.exe` 和引用程序集存在；缺失时用 `choco install netfx-4.6.2-devpack` 安装。
   （没有 `al.exe` 时 `build-release.bat` 会退化成没有卫星程序集的英文构建，随后 `make-package.ps1`
   的本地化硬校验会失败。）
5. 确保 NSIS 3.10 可用（runner 已装则直接用；缺失时下载 nsis-3.10.zip 到
   `%USERPROFILE%\.workbuddy\tools\nsis`，正好是 `make-package.ps1` 会找的位置）。
6. 可选：从 secrets `MSIX_PFX_BASE64` / `MSIX_PFX_PASSWORD` 导入 MSIX 签名证书（见下）。
7. 执行 `build-release.bat`（x86 Release，MSBuild 由脚本自动定位）。
8. 从 `Build\Release\EarTrumpet.exe` 的 `ProductVersion` 解析四段版本号（如 `2.3.0.155`）。
8. 执行 `make-package.ps1`：归集语言卫星、跑本地化硬校验、生成并签名 MSIX、便携版 zip、NSIS `setup.exe`。
9. 校验并暂存四个产物到 `dist/`，用 `actions/upload-artifact` 上传（保留 14 天）：
   `EarTrumpet-<版本>-setup.exe`、`EarTrumpet-<版本>-portable-x86.zip`、
   `EarTrumpet-<版本>-x86.msix`、`eartrumpet-local.cer`。

## 发布 job（ubuntu-latest，仅 tag `build-*`）

- 下载 `EarTrumpet-packages` artifact。
- 用内置 `GITHUB_TOKEN`（`contents: write`）和 `gh`：
  - Release 不存在则 `gh release create <tag> dist/* --title "EarTrumpet <版本>(自行编译版)" --generate-notes`；
  - 已存在则 `gh release upload <tag> dist/* --clobber`，重复运行可更新资产。
- 产物只进 GitHub Release / Actions artifact，**不入库**；`Build/` 始终被 `.gitignore` 忽略。

## 发布新版本的操作

```bash
# 1) 在 master 上完成并推送代码；确保工作区干净
git push
# 2) 用 ProductVersion 的四段版本打 tag（不要用版本号形状，否则 GitVersion 计数会归零）
git tag build-2.3.0.155
git push origin build-2.3.0.155
```

tag 推送后 workflow 自动构建并发布 Release；也可先在 Actions 页面用 `workflow_dispatch` 验证构建。

## MSIX 签名 Secrets

MSIX 使用自签证书 `CN=YHuanheg`。为了让每次 CI 产出的 MSIX 都由同一张已受用户信任的证书签名，
仓库在 **Settings → Secrets and variables → Actions** 配置两项（可选；不配置时 `make-package.ps1`
会在 runner 上临时生成一张新的自签证书并导出对应 `.cer`，功能可用但用户每次都要重新信任证书）：

| Secret | 内容 |
| --- | --- |
| `MSIX_PFX_BASE64` | 带私钥的 PFX 文件（`Export-PfxCertificate`）的 Base64 |
| `MSIX_PFX_PASSWORD` | 导出 PFX 时设置的密码 |

本仓库当前已配置这两项，证书与 Release `build-2.3.0.155` 的 `eartrumpet-local.cer` 相同。
不要提交 PFX 或密码到仓库。

## 常见排查

- 构建时出现 `The reference assemblies for .NETFramework,Version=v4.6.2 were not found`：runner 缺少 4.6.2
  Developer Pack，检查工作流第 4 步是否成功安装了 `netfx-4.6.2-devpack`。
- `make-package.ps1` 报本地化校验未通过：先看构建日志里是否出现 `AL : not found`（没有生成卫星程序集）。
- Release 资产名称带版本号，若 tag 名称与 `ProductVersion` 解析出的四段版本不一致，先看构建日志
  里的 `ProductVersion` / `Package version` 两行。
