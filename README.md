# Codex Token Monitor

用一圈 **1 像素蓝线** 标出 Codex 窗口顶栏，方便找到拖动位置。沿顶栏空白处按住鼠标拖动即可移动原窗口。中央显示输出速率、首字等待时间和剩余额度。新数据到达前保留各项最近一次有效读数，过期额度标注「上次」。透明浮层不拦截鼠标，原有按钮和可拖动区域保持不变。

## 随 Codex 自动启动（master 构建）

首次双击时选择「开启」或「是」。之后从桌面、任务栏、开始菜单或 Dock 打开 Codex 都能显示速率条。登录系统时只加载监听程序。关闭 Codex 后浮层消失，托盘或菜单栏保留图标，每秒检查一次，空闲时不再读取会话。再次打开 Codex 时重新计算休息时间。

- Windows 会复制 EXE 至 `%LOCALAPPDATA%\CodexTokenMonitor`，并在当前用户的启动文件夹创建 `CodexTokenMonitor.lnk`。无需改动原版 Codex。首次运行的下载文件在退出后可删除。
- macOS 请先将应用移入「应用程序」。如系统提示授权，请在「系统设置」的登录项中允许该应用。启用后直接打开 Codex 即可。
- 选择取消可继续手动使用。右键 Windows 托盘图标或点击 Mac 菜单栏图标，可切换「随 Codex 自动启动」。关闭开关会移除登录项。「退出速率条」仅停止本次运行，再次登录或手动打开速率条即可恢复。
- 「卸载速率条」需要确认，移除登录项和本工具的安装副本（Mac 移至废纸篓），保留个人设置、下载文件及 Codex。Windows 更新前请先从托盘退出。

旧版 v1.3.0 不含此功能。可从 [Actions](https://github.com/gaoyang5323/CodexTokenMonitor/actions/workflows/build.yml) 中选择最新成功构建，登录 GitHub 后下载对应平台的 Artifacts，或按文末说明编译。

## 顶栏内容与位置

右键 Windows 托盘图标或点击 Mac 菜单栏图标，选择「顶栏内容…」。输出速率、首字等待（TTFT）、剩余额度、休息倒计时和个人格言可自由组合。输入格言后会自动勾选，取消勾选可保留文字并暂时隐藏。隐藏倒计时后，到点仍会提醒，彻底关闭请使用「休息提醒」菜单。

用「左、中、右」快速定位，或拖动滑块微调。格言默认跟在指标右边，取消「格言跟随指标」后可以单独移动。调整时预览所有窗口，取消恢复原样。保存后各窗口按自己的宽度计算位置，给窗口按钮和提醒留出空间。长格言会显示省略号，空间不足时会暂时隐藏。Windows 设置保存在 `%LOCALAPPDATA%\CodexTokenMonitor\toolbar.txt`，Mac 使用本机应用偏好。

## 休息提醒

右侧倒计时从 Codex 进程启动时算起，默认 60 分钟。切换到后台、最小化或离开电脑时也会计时。到点后，顶栏显示缓慢变亮变暗的橙色「休息一下」。点击任意一个窗口的提醒，所有窗口同步重新计时。倒计时不会拦截鼠标，只有到点后的按钮接收点击。窗口隐藏时不会弹出独立通知。

在 Windows 托盘右键速率条图标，或点击 Mac 菜单栏的脉冲图标，打开「休息提醒」。可选预设时长、自定义 1–720 分钟、立即试提醒、重新计时或关闭。修改时长会从当下重新计时。间隔保存在本机，重启速率条后按 Codex 启动时间重新计算。

## 多窗口

每个可见的 Codex 主窗口都有自己的顶栏标记，单独跟随移动和缩放。最小化或关闭一个窗口不会影响其他窗口。前台窗口使用选定的边框颜色，后台边框不透明度降至 55%。所有窗口共用颜色设置。**各窗口显示同一组速率和 TTFT**，取自最近发起请求的桌面会话，无法通过窗口位置判断对应会话。

## 修改颜色

默认边框为蓝色 `#0285FF`，文字为紫色 `#B475FF`。分别选择「文字颜色」和「边框颜色」，下次启动会保留设置。「恢复默认颜色」可一次重置两项。

- Windows 用户右键系统托盘中的渐变脉冲图标 **Codex Token Monitor**。设置保存在 `%LOCALAPPDATA%\CodexTokenMonitor\colors.txt`。
- Mac 用户点击菜单栏中的脉冲图标。设置保存在当前用户的应用偏好中。

Windows 托盘图标随玻璃主题或自定义主色变化。极简透明模式和 Mac 菜单栏图标跟随边框色。应用文件图标保持蓝紫渐变。

## macOS 13 及以上（Apple 芯片、Intel）

从 [Release](https://github.com/gaoyang5323/CodexTokenMonitor/releases/latest) 下载 **CodexTokenMonitor-macOS-universal.zip**，解压后将应用移到「应用程序」，双击启动。请先安装 Codex.app。应用使用本地临时签名，未获 Apple 公证。如系统阻止打开，可用下方源码在本机编译。

Mac 版用 AppKit 显示浮层，通过系统窗口列表读取可见 Codex 窗口的位置，不抓取屏幕图像。日志默认位于 `~/.codex/sessions`。从菜单栏退出速率条后可将应用移至废纸篓。

## Windows x64 快速使用

1. 从 [最新版 Release](https://github.com/gaoyang5323/CodexTokenMonitor/releases/latest) 下载 **CodexTokenMonitor.exe**。需要安装脚本时下载 **CodexTokenMonitor-win-x64.zip** 并完整解压。
2. 双击 EXE，同时打开 Codex 和速率条。在 Codex 窗口中发送一条消息，等待本地日志更新。
3. 如使用支持自动启动的版本，请按上方说明选择是否开启。

## Windows 其他集成方法

- **仅附加到已打开的 Codex**。在程序所在文件夹打开 PowerShell，执行 `.\CodexTokenMonitor.exe --attach`。未开启自动启动时，约 45 秒未找到窗口会自动退出。
- **安装到当前账户**。在解压目录运行 `.\install.ps1`。脚本将程序复制到 `%LOCALAPPDATA%\CodexTokenMonitor`，在桌面和开始菜单创建独立的 **Codex + Token Monitor** 快捷方式。无需管理员权限。若系统不允许运行脚本，可直接使用便携版。
- **更新和移除**。从托盘退出速率条。便携版直接替换或删除 EXE。脚本安装版重新运行安装脚本更新，运行 `.\restore.ps1` 移除本工具及其快捷方式。旧版覆盖过的快捷方式会从备份恢复。

## 工作原理与限制

Windows 版通过 Windows 应用包 OpenAI.Codex_2p2nqsd0c76g0!App 启动客户端，使用独立的 WPF 透明窗口和 Windows 窗口移动通知跟随顶栏。仅对最小化或尺寸过小的窗口隐藏浮层。默认顶栏高度为 40 个逻辑像素，窗口至少需要 640 × 320 个逻辑像素。不同版本的顶栏布局可能有差异。

统计仅在本机完成，读取 `CODEX_HOME\sessions`，默认是 `%USERPROFILE%\.codex\sessions` 中的 JSONL 文件。不上传日志，不需要 API Key，不修改 Codex 安装目录。

- **t/s** 使用本轮累计输出 Token 数除以本轮经过的秒数，包含等待和工具调用时间，随日志刷新。它是整轮平均速度。
- **TTFT** 读取 task_complete 中的 time_to_first_token_ms，显示为秒。当前轮未结束时保留该会话上一次有效测量，没有历史数据时显示「待测」。
- **多个对话** 在最近修改的 80 个日志文件中选择最近发起请求的桌面用户会话。切换历史对话不会切换统计。工具无法识别当前选中的标签页。

适配 Windows 10/11 x64、.NET Framework 4.8 和具有上述包标识及日志结构的 Codex 桌面版。暂不支持 Linux、网页、CLI、IDE 扩展或非打包客户端。Windows 程序未签名，可对照发布页提供的 SHA-256 或自行编译。

## 从源代码构建

macOS 安装 Xcode 命令行工具后，在源码根目录运行 `bash macOS/build.sh`。通用应用和压缩包位于 `dist/`。

在 Windows PowerShell 中进入源码目录并运行 `.\build.ps1`，使用系统 .NET Framework 的 C# 编译器生成 EXE。无需第三方 NuGet 依赖。使用 `.\CodexTokenMonitor.exe --test` 执行统计与渲染测试，需要至少一条本机会话记录。使用 `--test-motion` 测试屏外窗口移动通知。
