# Codex Token Monitor

适用于 Windows x64 的第三方 Codex 桌面速率条。顶栏中间显示输出速度和首字延迟，沿整个顶栏绘制一圈 1 像素紫色细线。窗口背景透明，鼠标可以穿透。

## 快速使用

1. 从 [最新版 Release](https://github.com/gaoyang5323/CodexTokenMonitor/releases/latest) 下载 **CodexTokenMonitor.exe**。需要安装脚本时下载 **CodexTokenMonitor-win-x64.zip** 并完整解压。
2. 双击 EXE，同时打开 Codex 和速率条。在 Codex 窗口中发送一条消息，等待本地日志更新。
3. 想每天使用，可将 EXE 放在固定目录，右键创建快捷方式，以后从这个快捷方式启动。原 Codex 图标仍按原来的方式工作。

## 其他集成方法

- **仅附加到已打开的 Codex**。在程序所在文件夹打开 PowerShell，执行 `.\CodexTokenMonitor.exe --attach`。未找到窗口时约 45 秒后自动退出。
- **安装到当前账户**。在解压目录运行 `.\install.ps1`。脚本将程序复制到 `%LOCALAPPDATA%\CodexTokenMonitor`，在桌面和开始菜单创建独立的 **Codex + Token Monitor** 快捷方式。无需管理员权限。若系统不允许运行脚本，可直接使用便携版。
- **更新和移除**。关闭所有 Codex 窗口，等待速率条退出。便携版直接替换或删除 EXE。脚本安装版重新运行安装脚本更新，运行 `.\restore.ps1` 移除本工具及其快捷方式。旧版覆盖过的快捷方式会从备份恢复。

## 工作原理与限制

程序通过 Windows 应用包 OpenAI.Codex_2p2nqsd0c76g0!App 启动客户端，使用独立的 WPF 透明窗口和 Windows 窗口移动通知跟随顶栏。Codex 失去焦点、最小化或窗口过小时隐藏。默认顶栏高度为 40 个逻辑像素，窗口至少需要 640 × 320 个逻辑像素。不同版本的顶栏布局可能有差异。

统计仅在本机完成，读取 `CODEX_HOME\sessions`，默认是 `%USERPROFILE%\.codex\sessions` 中的 JSONL 文件。不上传日志，不需要 API Key，不修改 Codex 安装目录。

- **t/s** 使用本轮累计输出 Token 数除以本轮经过的秒数，包含等待和工具调用时间，随日志刷新。它是整轮平均速度。
- **TTFT** 读取 task_complete 中的 time_to_first_token_ms，显示为秒。当前轮未结束时保留该会话上一次有效测量，没有数据时显示短横线。
- **多个对话** 在最近修改的 80 个日志文件中选择最近发起请求的桌面用户会话。切换历史对话不会切换统计。工具无法识别当前选中的标签页。

适配 Windows 10/11 x64、.NET Framework 4.8 和具有上述包标识及日志结构的 Codex 桌面版。暂不支持 macOS、Linux、网页、CLI、IDE 扩展或非打包客户端。程序未签名，可对照发布页提供的 SHA-256 或自行编译。

## 从源代码构建

在 Windows PowerShell 中进入源码目录并运行 `.\build.ps1`，使用系统 .NET Framework 的 C# 编译器生成 EXE。无需第三方 NuGet 依赖。使用 `.\CodexTokenMonitor.exe --test` 执行统计与渲染测试，需要至少一条本机会话记录。使用 `--test-motion` 测试屏外窗口移动通知。
