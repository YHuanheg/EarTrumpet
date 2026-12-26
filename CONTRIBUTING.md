# 反馈与参与

本仓库是 [File-New-Project/EarTrumpet](https://github.com/File-New-Project/EarTrumpet) 的一个
**个人自编译分支**，相对上游多了一组改动（见 [README](./README.md) 的差异表）。所以反馈分两路走，
别投错地方：

## 本分支引入的问题 → 提到本仓库

比如「记住蓝牙音量」「音量浮层」「便携模式」「安装器」这些**上游没有的功能**，或者升级到本分支后
出现的问题 —— 请提到 **[本仓库的 Issues](https://github.com/YHuanheg/EarTrumpet/issues)**。

提交时尽量带上：

* 版本号 —— **看 exe 的 `ProductVersion`**，不是文件名也不是 `FileVersion`（为什么见
  [BUILD-CSHARP.md](./BUILD-CSHARP.md) 的「版本号」）；
* 安装形态（`setup.exe` / 便携版 / MSIX）—— 三种形态的设置落点不一样，直接影响排查；
* 托盘右键 →「Troubleshoot」导出的那段文本（它是本机的，不含任何上报数据）。

## 上游本来就有的问题 → 提到上游

播放设备枚举、音频会话、托盘图标、快捷键这些**上游原有**部分若有问题，提到
上游仓库更合适，那儿才有原始作者和维护者。

## 版权

EarTrumpet 的版权归 "Rafael Rivera, David Golden, David "Dave" Amenta, and Contributors" 所有。
本分支以 MIT 协议发布，与上游一致；全部功劳属于上游项目及其贡献者。

## 上游的贡献流程（本分支不采用）

上游要求：先开 issue 或复用已有 issue → 取得团队同意 → 声明认领 → fork → 从 **dev** 分支切分支
（分支名要能表达意图，如 `issue-123`）→ 在 `Debug` / `Release` / `VSDebug` 三种配置下都保持干净构建
→ PR 打到 **dev** 分支（可以先提 `[WIP]`）。

本分支是个人分支，不跟着这条流程走，也不通过 `team@eartrumpet.app` 收件。
