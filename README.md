# CodexManager

一款基于 .NET 10 和 WPF 的 Windows 桌面工具，用于管理 Codex 等应用的本地代理配置、查看连接状态和诊断网络问题。

![浅色主题，示例数据](docs/light.png)

## 下载与更新

[下载 Windows x64 单文件版](https://github.com/code-monkey-logic/CodexManager/releases/latest/download/CodexManager.exe)，放到可写目录后运行。在总览选择「一键初始化」扫描应用、验证代理并检查防直连规则，无需额外启动器。

在「设置」点击「检查更新」。发现新版后，确认下载即可校验 GitHub 提供的 SHA-256、备份旧程序为 CodexManager.exe.bak 并重启。更新需要访问 GitHub 及可用的 Windows PowerShell。v2.0.0 用户需要先手动下载一次。

## 使用

1. 安装 Codex 和配置好节点的本地代理客户端。支持识别 v2rayN、Clash Verge、Clash for Windows 和 Mihomo 等常用进程。首次扫描会通过候选本机端口请求 Codex 接口以验证协议，支持无需身份验证的 HTTP 和 SOCKS5。
2. 首次使用时，根据提示检查 Codex 防直连规则。只有用户确认并通过 Windows 管理员授权后，才会添加缺失规则。规则持续阻止相应程序访问非回环地址（含局域网）。可在「安全防护」移除本工具创建的规则。
3. 点击「打开 Codex」。端口未监听时可确认并启动代理客户端，检测通过后启动 Codex。已运行的应用要完全退出后才能应用新的启动参数。
4. 便携版、非标准路径或自定义端口未识别时，在「设置」选择代理客户端，或在「代理配置」手动设置协议及端口。手动编辑的配置不会被重新扫描覆盖。

预览模式使用示例数据。端口监听状态不能证明应用的全部流量都经过代理。修改防火墙规则前请核对目标应用和规则范围。

## 连接诊断与修复

在「连接诊断」选择「开始诊断」。程序读取 Codex 近 15 分钟的重试、超时、WebSocket 握手及疑似中断次数，用未登录请求检查接口可达性。无握手记录可能是连接复用，不能据此断定断线。导出诊断报告只包含状态、计数和建议。单独导出的运行日志可能包含应用名，请另行检查。

「一键修复」重新发现客户端、验证代理并复测，需要时请求授权启动代理或引导配置规则。可在设置中单独开启自动恢复。连续两次检查失败后，管理器最多每五分钟恢复一次，仅启动已获授权的客户端，只调整开启自动识别的内置配置。接口探测返回 429 或 5xx 时，暂停后台自动测速和恢复五分钟。不会强制退出 Codex。

## AI 服务（可选）

![AI 服务配置页](docs/providers.png)

1. 打开「AI 服务」，选择预设或「自定义」。支持 OpenAI Responses、Chat Completions、Anthropic Messages、Gemini generateContent 和 Azure OpenAI v1 Chat。使用服务商提供的 API Key，不要填写网页登录令牌。
2. 为每个账号起不同的名字，确认 Base URL 和协议，填入模型 ID，或点击「获取模型」。部分平台需要手动填写模型或部署名。Azure 请先替换资源名。Ollama、LM Studio 可使用本机地址。
3. 首个保存的配置会成为当前配置。使用「测速」发送简短请求，耗时含生成时间。点击「切换」只改变管理器内部的诊断服务，不修改其他软件的登录或配置。
4. 在「连接诊断」完成检测后点「AI 分析」，核对目标地址和发送摘要再确认。外部服务可能计费。密钥作为认证信息发送至所选服务，诊断正文不包含密钥、原始日志、聊天记录、IP、应用路径或账号。AI 仅返回文字建议。
5. 可停用或删除配置。服务配置使用 Windows 当前用户的数据保护机制加密保存到 providers.dat，请勿分享该文件。更换地址或协议时需要重新输入密钥。远程服务仅允许 HTTPS，使用本机代理需在配置内勾选。

仓库测试使用临时回环服务验证协议。各平台的区域、模型权限和兼容性取决于实际账号。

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
