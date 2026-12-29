# CodexManager

一款基于 .NET 10 和 WPF 的 Windows 桌面工具，用于管理 Codex 等应用的本地代理配置、查看连接状态和诊断网络问题。

![浅色主题，示例数据](docs/light.png)

## 下载与更新

[下载 Windows x64 单文件版](https://github.com/code-monkey-logic/CodexManager/releases/latest/download/CodexManager.exe)，放到可写目录后运行。首次启动会扫描本机应用和代理，不需要其他启动器。可在「设置」中重新扫描，无需手动进入本机模式。

在「设置」点击「检查更新」。发现新版后，确认下载即可校验 GitHub 提供的 SHA-256、备份旧程序为 CodexManager.exe.bak 并重启。更新需要访问 GitHub 及可用的 Windows PowerShell。v2.0.0 用户需要先手动下载一次。

## 使用

1. 安装 Codex 和配置好节点的本地代理客户端。支持识别 v2rayN、Clash Verge、Clash for Windows 和 Mihomo 等常用进程。首次扫描会通过候选本机端口请求 Codex 接口以验证协议，支持无需身份验证的 HTTP 和 SOCKS5。
2. 首次使用时，根据提示检查 Codex 防直连规则。只有用户确认并通过 Windows 管理员授权后，才会添加缺失规则。规则持续阻止相应程序访问非回环地址（含局域网）。可在「安全防护」移除本工具创建的规则。
3. 点击「打开 Codex」。端口未监听时可确认并启动代理客户端，检测通过后启动 Codex。已运行的应用要完全退出后才能应用新的启动参数。
4. 便携版、非标准路径或自定义端口未识别时，在「设置」选择代理客户端，或在「代理配置」手动设置协议及端口。手动编辑的配置不会被重新扫描覆盖。

预览模式使用示例数据。端口监听状态不能证明应用的全部流量都经过代理。修改防火墙规则前请核对目标应用和规则范围。

## 构建与测试

在 Windows x64 上安装 .NET 10 SDK，进入仓库根目录运行以下 PowerShell 命令。

```powershell
dotnet test Tests/Tests.csproj -c Release
dotnet publish Desktop/Manager.csproj -c Release -o publish
.\publish\CodexManager.exe
```

配置、日志与历史记录保存在 `%LOCALAPPDATA%\CodexManagerV2`。请勿将这些文件提交到仓库。

## 深色模式

![深色主题，示例数据](docs/dark.png)

界面内嵌 [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono)，字体遵循 [SIL Open Font License 1.1](Desktop/Assets/OFL.txt)。
