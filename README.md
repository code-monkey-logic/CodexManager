# CodexManager

一款基于 .NET 10 和 WPF 的 Windows 桌面工具，用于管理 Codex 等应用的本地代理配置、查看连接状态和诊断网络问题。

![浅色主题，示例数据](docs/light.png)

## 下载与更新

[下载 Windows x64 单文件版](https://github.com/code-monkey-logic/CodexManager/releases/latest/download/CodexManager.exe)，放到可写目录后运行。首次启动会扫描本机应用、v2rayN 和原版启动器。可在「设置」中重新扫描，无需手动进入本机模式。

在「设置」点击「检查更新」。发现新版后，确认下载即可校验 GitHub 提供的 SHA-256、备份旧程序为 CodexManager.exe.bak 并重启。更新需要访问 GitHub 及可用的 Windows PowerShell。v2.0.0 用户需要先手动下载一次。

## 使用

1. 启动本地代理客户端，在「代理配置」中填写协议和端口。默认使用 HTTP 127.0.0.1:10808。
2. 在「应用管理」中选择应用，指定代理或跟随默认配置。
3. 如需调用 v2rayN 或原版启动器，在「设置」中选择对应的可执行文件。仓库不包含这些外部程序。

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
