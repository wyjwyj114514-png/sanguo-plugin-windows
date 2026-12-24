# 三国台词插件（Windows 电脑版）

保留你熟悉的 **搜狗输入法 / 微软拼音** 词库与打字习惯，在微信、QQ、浏览器、记事本等任意 Windows 输入框中，点一下贴边不抢焦点的朱红 **三国** 悬浮钮（或按全局热键 `Alt + Q`），即可将日常白话原地改写为纯正 **94 版央视《三国演义》** 舞台腔台词——**保护原剪贴板、只改写不代发**。

![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D4?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET%20Framework-4.x%20Built--in-512BD4)
![Release](https://img.shields.io/badge/Release-v1.3-91271B)
![License](https://img.shields.io/badge/License-MIT-blue)

## 连点「三国」写成文章

输入白话，点一次「三国」，等文字替换完成后再点。同一份稿件每次以约两倍为目标，从台词、铺陈逐步写成古风文章。只改不发。短稿首轮保留原有规则；超过 160 个 UTF-16 单元的初稿直接按文章处理，不压缩成两句。

- 仅在运行期间记住最近一份稿件。改写的文字与上版不一致或换到另一应用时，按新稿处理。若只处理部分文字，每次需重新选中对应部分。
- 不设整篇固定字数上限。长文按标点分段，带上初稿、前后文线索，全部完成后一次回填。初稿较长时用首尾摘录。单段长度偏差过大时重试一次；分段失败或取消不回填半成品。
- 每段单独调用已配置的模型，长文耗时和请求数会增加。实际篇幅仍受模型、输入框及系统传输能力影响。

Windows：点浮钮或按 Alt + Q，拟稿时再点为取消。右键浮钮选「回退上一版」，或按住 Shift 点浮钮再松开。

## 改写效果一览（与 Android v2.8 完全一致）

`SanguoRewriter.cs` 与安卓版 [sanguo-plugin-android](https://github.com/wyjwyj114514-png/sanguo-plugin-android) `v2.8` **逐字同步**系统提示词、十二时辰/古风全转译规则与输出清洗逻辑（已通过自动化逐字一致性校验）：

| 日常白话 | 改写后（94 老三国纯正舞台腔） |
| :--- | :--- |
| `哥们，晚上7点一起吃火锅吗` | 贤弟！今宵戌时，可愿随某围炉沸鼎，痛饮一番？ |
| `等我10分钟，马上到` | 仁兄且慢，宽候一炷香工夫，某即刻快马赶至！ |
| `下午3点半开会，别忘了发PPT` | 申时二刻便要升帐议事，足下切莫忘了呈上文书！ |
| `明天早上8点半一起去喝奶茶` | 贤弟！明日辰时正，可愿随某同往，共饮一盏香茗？ |
| `我点了个外卖，20分钟到，你先吃吧` | 某已命驿卒送达膳食，约莫一炷香工夫便至，足下且先动箸，不必相候！ |
| `昨晚打游戏连输5把，气死我了` | 昨夜沙场连折五阵，直教某怒发冲冠，气煞吾也！ |
| `不好意思刚刚忘回消息了` | 万望海涵！某方才一时疏忽，竟怠慢了足下飞书！ |
| `你是谁啊，在干嘛呢` | 阁下究竟是何方神圣？眼下在此意欲何为？ |

## 核心特点

- **输入法伴侣，保留搜狗 / 微软拼音**：不需要更换或魔改输入法，继续使用习惯的拼音词库；在可编辑输入框聚焦时自动于光标/框边浮现朱红金边 **三国** 悬浮钮。
- **深度适配 QQNT（`QQ.exe`）、微信 4.x（`Weixin.exe`）与现代网页/Electron 输入框**：
  - 支持 Chromium/Electron `ProseMirror` / `contenteditable` 富文本输入框（识别 UIA `TextPattern.IsReadOnlyAttribute == false` 并从 `GetSelection()` 提取实时光标坐标，整框替换前重选 `Ctrl+A` 防止文本重复）；
  - 兼容微信 4.x Qt5 薄光标（`Height=2px`）、分步发送带硬件扫描码的 `VK_LCONTROL` 组合键，并覆盖 QQ/微信/企业微信/钉钉/飞书/Telegram/Discord 主窗口兜底锚点。
- **不抢焦点、自动避让候选框与密码框**：悬浮钮使用 `WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TOOLWINDOW` 与 `WM_MOUSEACTIVATE → MA_NOACTIVATE`，点击不会打断原输入框焦点；通过 `UIAutomation` 跳过密码框，并自动避让搜狗 / 微软拼音候选窗。
- **剪贴板快照保护，只改不发**：有选中文字时优先只改选中段，未选中时改写当前输入框全文；读写前后自动快照并恢复原有文本、RTF、HTML、文件列表与位图剪贴板内容，绝不发送 `Enter`。
- **真·零依赖绿色单文件 `.exe`**：仅引用 Windows 系统内置的 `.NET Framework 4.x` 程序集（`~113 KB`），免安装、免管理员权限、双击即用，常驻系统托盘，支持开机自启开关与便携式配置（同目录存在 `sanguo.config.json` 时优先读取，否则保存于 `%APPDATA%\SanguoPlugin\config.json`）。
- **开放模型接口**：默认适配 DeepSeek 官方 `deepseek-flash`（自动迁移旧版 `deepseek-chat` 并为官方 `deepseek-flash` 关闭冗余思考），也支持硅基流动、豆包等兼容 OpenAI Chat Completions 格式的任意接口。

## 工作原理

```mermaid
flowchart LR
    A["用搜狗 / 微软拼音打完白话"] --> B["点击贴边「三国」悬浮钮<br/>或按下全局热键 Alt + Q"]
    B --> C["快照原剪贴板<br/>优先取选区 / 否则全选读取并立即还原剪贴板"]
    C --> D["调用 OpenAI 兼容接口<br/>（逐字同步 Android v2.8 提示词）"]
    D --> E{"目标窗口未切换?"}
    E -- "是" --> F["再快照 → 写入台词 → Ctrl+V 粘贴<br/>不按回车 → 还原原剪贴板"]
    E -- "否" --> G["台词写入剪贴板并弹出不抢焦点提示"]
```

## 快速上手

1. 前往 [Releases](https://github.com/wyjwyj114514-png/sanguo-plugin-windows/releases) 下载 `sanguo-plugin-windows-v1.3.exe`（Windows 10/11，零依赖直接双击运行）。
2. 首次启动会自动弹出配置窗口，填入 API 接口地址、你的 API Key 和模型名（默认 `https://api.deepseek.com/chat/completions` 与 `deepseek-flash`），点击 **保存配置并生效**。
3. 切到微信、QQ、浏览器、记事本等任意输入框打完白话：
   - **方式 A**：直接点击输入框旁自动浮现的红色 **三国** 悬浮钮（可拖动调整相对偏移，右键可切换「智能跟随 / 固定位置」或隐藏）；
   - **方式 B**：按下全局热键（默认 `Alt + Q`，可在设置页自由录制修改）。
4. 改写后的台词会自动替换留在输入框内，确认无误后再自己按发送。关闭配置窗口会最小化到系统托盘。

## 隐私与安全

- 不注入任何第三方进程 DLL，不修改搜狗 / 微软拼音或微信 / QQ 客户端文件。
- API Key 仅保存在本机配置文件中，无任何第三方中转服务器；仅在你主动点击「三国」悬浮钮或按下热键时，才会把当前草稿发送至你自行配置的接口地址。
- 密码输入框与配置页的 URL / Key / 模型输入框会自动隐藏悬浮钮并拒绝触发。
- 诊断日志（`%APPDATA%\SanguoPlugin\debug.log`，超过 64 KB 自动轮转）仅记录窗口类名、长度与状态码，**不记录任何 API Key 或聊天正文**。

## 本地零依赖构建与自检

仅需 Windows 10/11 自带的 `.NET Framework 4.x` 编译器 `csc.exe`，无需安装 Visual Studio：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

产物输出在 `output\SanguoPlugin.exe` 与 `output\sanguo-plugin-windows-v1.3.exe`。运行内置自动化自检（含 Android v2.8 `SanguoRewriter.kt` 提示词逐字校验、配置读写、输出清洗、本地 HTTP 回路端到端请求与错误解析、`INPUT` 结构体 ABI、硬件扫描码、QQNT/微信 4.x 兜底锚点与离屏过滤、Qt5 薄光标、`TextPattern` 判空保护与悬浮钮非激活窗口样式）：

```powershell
.\output\SanguoPlugin.exe --self-test --android-rewriter "..\sanguo-plugin-android\project\app\src\main\java\com\sanguo\plugin\SanguoRewriter.kt"
```

> 提示：若在带低完整性标签（Low Mandatory Level）的沙盒目录中运行，请将 `.exe` 复制到桌面、下载目录等常规用户目录后启动或执行 `--self-test`。

## 项目结构

```text
sanguo-plugin-windows/
├── assets/sanguo.ico          # 朱红金边「三」字多尺寸图标（16–256 px）
├── build.ps1                  # .NET Framework 4.x csc.exe 一键编译脚本
└── src/
    ├── app.manifest           # asInvoker + Per-Monitor V2 DPI 清单
    ├── NativeMethods.cs       # Win32 P/Invoke（热键、DPI、SendInput、GUIThreadInfo）
    ├── AppConfig.cs           # 配置持久化、Endpoint 迁移、开机自启与热键格式化
    ├── SanguoRewriter.cs      # 与 Android v2.8 逐字一致的提示词、清洗与 HTTP 请求
    ├── EditorTracker.cs       # 后台 UIAutomation 输入框跟踪与密码框/候选窗避让
    ├── FloatingButtonForm.cs  # 不抢焦点的朱红金边「三国」悬浮钮
    ├── ToastForm.cs           # 不抢焦点的轻提示条
    ├── TextReplacer.cs        # 剪贴板快照保护与原地替换（只改不发）
    ├── SettingsForm.cs        # 配置、热键录制与快捷测试窗口
    └── Program.cs             # 单实例入口、系统托盘与 --self-test 套件
```

## 开源协议

[MIT License](LICENSE)
