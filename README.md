# Codex Token Monitor

Windows 版在 Codex 窗口顶栏空白处显示无边框速率条。沿顶栏空白处按住鼠标拖动即可移动原窗口。中央显示输出速率、首字等待时间和剩余额度。新数据到达前保留各项最近一次有效读数，过期额度标注「上次」。透明浮层不拦截鼠标，原有按钮和可拖动区域保持不变。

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

### 预计重置时间

在「顶栏内容…」中单独勾选两项，时间按本地时区显示，当天只显示时分，次日标注「明日」，其余日期显示月日和时分。速率与首字等待并排显示，用圆点分隔。剩余额度与个人恢复时间同样合并显示。窄窗口会优先保留原有指标。

- **个人恢复时间**（回转时钟图标）取自本机 Codex 日志中当前额度窗口的 resets_at。时间过期或尚无记录时显示「待更新」，等待下一条有效记录。
- **官方预告（联网）**（扩音器图标）默认关闭。启用后，在 Codex 窗口可见时每 15 分钟并行查询 [Resets.Page](https://resets.page/) 和 [@thsottiaux](https://x.com/thsottiaux) 的 X 公开帖子。仅向 Resets.Page 发送进程内随机标识，不发送本地日志、账号或格言。显示最近的未来预告，「前」表示最晚时间。无有效预告或查询失败时自动隐藏。公告不保证适用于个人账户。

X 监控读取公开时间线，并从 [Codex Resets](https://codex-resets.com/)、[GPT Resets](https://gpt-resets.com/) 和 [TiboSay](https://tibosay.com/cli) 获取帖子索引。这些索引用于补充 @thsottiaux 的帖子。每个账号按 ID 去重，每轮最多核对 4 条三天内的帖子。优先通过 X oEmbed 获取原文。若请求失败，至少两家不同索引收录的同一帖子正文须解析出相同时间和类型，才作为 X 通道的备用结果。索引可能转述同一消息，不代表独立确认。GPT Resets 数据由 [GPT Resets](https://gpt-resets.com/) 按 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) 提供，客户端自行提取并转换时间。

同一个联网开关还控制以下公开来源。仅处理明确提到 Codex 额度、用量或限制的重置消息，常规修复与发布不作为额度恢复依据。

- [@OpenAI](https://x.com/OpenAI)、[@OpenAIDevs](https://x.com/OpenAIDevs)、[@sama](https://x.com/sama) 在首次查询 3 分钟后开始轮询，每 5 分钟查一个账号，每个账号约 15 分钟一次。公开时间线可能被限流。
- [OpenAI 服务状态](https://status.openai.com/feed.rss) 每 15 分钟更新，[Codex 更新日志](https://learn.chatgpt.com/docs/changelog/rss.xml) 每 6 小时更新。只解析最近三天的条目。

本机额度检测无需联网。勾选「个人恢复时间」后，同一会话、套餐和额度周期时长下，两次采样相隔不超过 1 小时，距离原定恢复超过 5 分钟，剩余额度增加至少 30 个百分点且达到 90% 时，显示「疑似恢复」10 分钟。切换同套餐账号仍可能误判。此提示不代表全体用户获得重置。

公告按发帖时的太平洋日期解析 today、tonight、tomorrow 和明确的 PT、PST、PDT 时间。合并时优先采用发布时间较新的有效公告。「约」表示大致时间，「前」表示截止时间。新帖明确说明已完成、取消或延期时，可隐藏旧预告。各渠道都可能延迟或限流，复杂措辞、删帖和范围不同的公告可能导致漏报或误报。可从「重置预告来源」打开原站核实。

## 休息提醒

右侧倒计时从 Codex 进程启动时算起，默认 60 分钟。切换到后台、最小化或离开电脑时也会计时。最后 2 分钟倒计时变为黄色。到点后，顶栏显示橙色「☕ 休息一下」按钮，背景缓慢变色，文字保持黑色粗体。点击任意一个窗口的提醒，所有窗口同步重新计时。倒计时不会拦截鼠标，只有到点后的按钮接收点击。窗口隐藏时不会弹出独立通知。

在 Windows 托盘右键速率条图标，或点击 Mac 菜单栏的脉冲图标，打开「休息提醒」。可选预设时长、自定义 1–720 分钟、立即试提醒、重新计时或关闭。修改时长会从当下重新计时。间隔保存在本机，重启速率条后按 Codex 启动时间重新计算。

## 多窗口

每个可见的 Codex 主窗口都有自己的顶栏标记，单独跟随移动和缩放。最小化或关闭一个窗口不会影响其他窗口。Windows 顶栏不显示外边框。所有窗口共用颜色设置。Windows 版按所在显示器的 DPI 探测标题栏连续可拖动区域。检测到区域变化时，通过 UI Automation 核对顶栏控件的类型和位置，避免滚动聊天内容时速率条左右跳动，并给菜单、搜索框和窗口按钮留出空间。空间不足时依次收起可选文字和部分指标，连倒计时都放不下时隐藏顶栏。通过系统无障碍接口只读获取各窗口的文档标题（MSAA 读不到时再用 UI Automation），与本机 `session_index.jsonl` 中的会话名称精确匹配。速率、TTFT、额度和个人恢复时间取自匹配会话的日志。同账号的额度可能相同。标题重复、索引缺失或未取得会话时显示「待测」或「待更新」。倒计时固定为 96 × 28 个逻辑像素，顶栏会校正意外的尺寸变化。macOS 版仍共用最近会话的读数。

## 修改颜色

macOS 默认边框为蓝色 `#0285FF`，文字为紫色 `#B475FF`。分别选择「文字颜色」和「边框颜色」，下次启动会保留设置。「恢复默认颜色」可一次重置两项。

- Windows 用户右键系统托盘中的渐变脉冲图标 **Codex Token Monitor**。设置保存在 `%LOCALAPPDATA%\CodexTokenMonitor\colors.txt`。
- Mac 用户点击菜单栏中的脉冲图标。设置保存在当前用户的应用偏好中。

Windows 托盘图标随玻璃主题或自定义主色变化。Windows 极简透明模式可单独设置「托盘图标颜色」，Mac 菜单栏图标跟随边框色。应用文件图标保持蓝紫渐变。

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

Windows 版通过 Windows 应用包 OpenAI.Codex_2p2nqsd0c76g0!App 启动客户端，使用独立的 WPF 透明窗口和 Windows 窗口移动通知跟随顶栏。最小化、窗口过小或顶栏空间不足时隐藏浮层。顶栏高度为 32 个逻辑像素，窗口至少需要 460 × 320 个逻辑像素。不同版本的顶栏布局可能有差异。

统计仅在本机完成，读取 `CODEX_HOME\sessions`，默认是 `%USERPROFILE%\.codex\sessions` 中的 JSONL 文件。不上传日志，不需要 API Key，不修改 Codex 安装目录。

- **t/s** 使用本轮累计输出 Token 数除以本轮经过的秒数，包含等待和工具调用时间，随日志刷新。它是整轮平均速度。
- **TTFT** 读取 task_complete 中的 time_to_first_token_ms，显示为秒。当前轮未结束时保留该会话上一次有效测量，没有历史数据时显示「待测」。
- **多个对话** 在最近修改的 80 个日志文件中选择最近发起请求的桌面用户会话。切换历史对话不会切换统计。工具无法识别当前选中的标签页。

适配 Windows 10/11 x64、.NET Framework 4.8 和具有上述包标识及日志结构的 Codex 桌面版。暂不支持 Linux、网页、CLI、IDE 扩展或非打包客户端。Windows 程序未签名，可对照发布页提供的 SHA-256 或自行编译。

## 从源代码构建

macOS 安装 Xcode 命令行工具后，在源码根目录运行 `bash macOS/build.sh`。通用应用和压缩包位于 `dist/`。

在 Windows PowerShell 中进入源码目录并运行 `.\build.ps1`，使用系统 .NET Framework 的 C# 编译器生成 EXE。无需第三方 NuGet 依赖。使用 `.\CodexTokenMonitor.exe --test` 执行统计与渲染测试，需要至少一条本机会话记录。使用 `--test-motion` 测试屏外窗口移动通知。
