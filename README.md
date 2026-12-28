# 三国台词插件（Windows 电脑版）

保留你熟悉的 **搜狗输入法 / 微软拼音** 词库与打字习惯，在微信、QQ、浏览器、记事本等任意 Windows 输入框中，点一下贴边不抢焦点的朱红 **三国** 悬浮钮（或按全局热键 `Alt + Q`），即可将日常白话原地改写为纯正 **94 版央视《三国演义》** 舞台腔台词——**保护原剪贴板、只改写不代发**。

![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D4?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET%20Framework-4.x%20Built--in-512BD4)
![Release](https://img.shields.io/badge/Release-v1.8-91271B)
![License](https://img.shields.io/badge/License-MIT-blue)

## 用 `#要求#` 指定这一次怎么写

- `快来帮我#语气急切#`：只改写「快来帮我」。要求可放在句首、句中或句尾，也可连写，如 `#委婉些##十字以内#`。
- `#写一句鼓舞队友的话#`：直接创作台词。两种用法都保持 94 版《三国演义》正剧风格。
- 用同一行内成对的半角 `#` 标记要求。空标记和落单的 `#` 按正文处理。长文分段时每段都使用本次要求；再次点击扩写时不再附带要求。回退到原稿时保留标记。

## 连点「三国」写成文章

输入白话，点一次「三国」，等文字替换完成后再点。同一份稿件每次以约 `1.5～2.2` 倍弹性扩写，从高文采、强张力的 94 老三国正剧台词逐步升华为对偶排比工整、起承转合分明的古风雄文。只改不发。首轮原文 `≤ 1200` 字先走改写而非直接扩写；超过 `1200` 字时智能分段改写。

- 仅在运行期间记住最近一份稿件（兼容微信/QQ 换行折叠）。改写的文字与上版不一致或换到另一应用时，按新稿处理。若只处理部分文字，每次需重新选中对应部分。
- 不设整篇固定字数上限。长文优先按段落→句号→逗号切分，带上初稿、前后文线索与按轮次匹配的 `<94版原剧长篇陈词参考>`，全部完成后一次回填。每一轮必须换新开场句并重组句式，避免照抄上轮开头；每段在拼接前检查句尾、异常字符和提示词残留。检测到异常或篇幅偏离较大时，只重试该段一次；仍失败或取消时保留原稿和回退记录。
- 截取初稿和相邻段落时保留完整的 UTF-16 字符，避免在切分处截断表情和生僻字。
- 每段单独调用已配置的模型，长文耗时和请求数会增加。实际篇幅仍受模型、输入框及系统传输能力影响。

Windows：点浮钮或按 Alt + Q，拟稿时再点为取消。右键浮钮选「回退上一版」，或按住 Shift 点浮钮再松开。

## 改写效果一览（与 Android v3.1 使用相同提示词）

`SanguoRewriter.cs`、`Expansion.cs` 与 `CorpusBank.cs` 同安卓版 [sanguo-plugin-android](https://github.com/wyjwyj114514-png/sanguo-plugin-android) `v3.1` 同步系统提示词、84 集 94 原剧动态语感库（Style-RAG）、十二时辰/时长换算规则与输出清洗逻辑（系统提示词逐字校验，清洗逻辑使用相同用例测试）：

| 日常白话 | 改写后（v1.6 · 高文采强张力 94 老三国正剧风） |
| :--- | :--- |
| `帮我下楼拿个快递，顺便带份外卖` | 有劳足下移步下楼，代取那件快递；若顺道，再捎一份外卖回来，岂不是两全其美！ |
| `别熬夜了，明天还有早八呢` | 夜深矣！岂可再挑灯熬夜，徒耗精神？明日尚须辰时起身，赴早八之课，倘若迟误，如何收场！速歇息去吧！ |
| `刚才食堂排队排了四十分钟，差点没吃上` | 方才于食堂列队候食，足足候了近三刻钟，险些竟至空腹而归，何其险也！ |
| `老板临时改需求了，今晚怕是要加班到十点半` | 老板竟于此刻临时变卦，擅改需求！观其势，今夜怕是难逃挑灯熬夜、理事至亥时之厄矣！ |
| `你发我的链接打不开，是不是权限没开啊` | 足下所发之链接，我几番点开，竟如石沉大海，杳无回响！莫非是权限未开、门禁森严，致使我不得其门而入乎？ |
| `周末要不要去爬山？听说天气不错` | 周末可愿与我同登山岳？闻得天气晴和，正是踏青览胜之时，岂不妙哉！ |
| `电脑蓝屏了，我没保存的东西全没了，服了` | 电脑竟遭蓝屏之厄，我未曾保存之物尽付东流，真真气煞我也！ |
| `你这想法太绝了，我怎么就没想到呢` | 此计之奇，真乃神出鬼没，令人拍案叫绝！我苦思良久，竟未及此，足下之智，远胜于我矣！ |

## 核心特点

- **输入法伴侣，保留搜狗 / 微软拼音**：不需要更换或魔改输入法，继续使用习惯的拼音词库；在可编辑输入框聚焦时自动于光标/框边浮现朱红金边 **三国** 悬浮钮。
- **古风朱漆牌匾悬浮钮 + 水平滑轨**：逐像素透明抗锯齿、柔和投影、双线金框、隶书鎏金「三國」题字与宣纸右键菜单（含底板缓存与约 18 FPS 拟稿扫光）；统一贴在输入框上沿只允许水平滑动并按比例记忆位置。
- **深度适配 QQNT（`QQ.exe`）、微信 4.x（`Weixin.exe`）、KOOK 与现代网页/Electron 输入框**：
  - 支持 Chromium/Electron `ProseMirror` / `contenteditable` 富文本输入框（识别 UIA `TextPattern.IsReadOnlyAttribute == false` 并从 `GetSelection()` 提取实时光标坐标，整框替换前重选 `Ctrl+A` 防止文本重复）；
  - 兼容微信 4.x Qt5 薄光标（`Height=2px`）、分步发送带硬件扫描码的 `VK_LCONTROL` 组合键，覆盖微信/QQ/TIM/企微/钉钉/飞书高输入框与 `KOOK`/`OOPZ`/`YY`/`Slack`/`Discord`/`Telegram` 紧凑底栏，并提供托盘一键「将当前应用加入支持名单」。
- **零注入游戏保护 + 独立古风快写条**：检测到已知游戏或全屏游戏时自动静默暂停后台追踪（0 干预、0 掉帧、绝不向游戏发送合成按键），并可按 `Alt + Shift + Q` 呼出独立古风快写条（只写剪贴板，切回游戏手动 `Ctrl+V`）。
- **事件驱动轻量性能**：以 `SetWinEventHook` 事件驱动替代持续轮询，配合 UIA `CacheRequest`、PID 缓存、UIA 直读与自适应按键延时、防误触 4000 字上限及设置窗/快写条懒加载。
- **不抢焦点、自动避让候选框与密码框**：悬浮钮使用 `WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TOOLWINDOW` 与 `WM_MOUSEACTIVATE → MA_NOACTIVATE`，点击不会打断原输入框焦点；通过 `UIAutomation` 跳过密码框，并自动避让搜狗 / 微软拼音候选窗。
- **剪贴板快照保护，只改不发**：有选中文字时优先只改选中段，未选中时改写当前输入框全文；读写前后自动快照并恢复原有文本、RTF、HTML、文件列表与位图剪贴板内容，绝不发送 `Enter`。
- **真·零依赖绿色单文件 `.exe`**：仅引用 Windows 系统内置的 `.NET Framework 4.x` 程序集（`236 KiB`），免安装、免管理员权限、双击即用，常驻系统托盘，支持开机自启开关与便携式配置（同目录存在 `sanguo.config.json` 时优先读取，否则保存于 `%APPDATA%\SanguoPlugin\config.json`）。
- **开放模型接口**：默认适配 DeepSeek 官方 `deepseek-flash`（自动迁移旧版 `deepseek-chat` 并为官方 `deepseek-flash` 关闭冗余思考），也支持硅基流动、豆包等兼容 OpenAI Chat Completions 格式的任意接口。

## 工作原理

```mermaid
flowchart LR
    A["用搜狗 / 微软拼音打完白话"] --> B["点击贴边「三国」悬浮钮<br/>或按下全局热键 Alt + Q"]
    B --> C["快照原剪贴板<br/>优先取选区 / 否则全选读取并立即还原剪贴板"]
    C --> D["调用 OpenAI 兼容接口<br/>（逐字同步 Android v3.1 提示词与语感库）"]
    D --> E{"目标窗口未切换?"}
    E -- "是" --> F["再快照 → 写入台词 → Ctrl+V 粘贴<br/>不按回车 → 还原原剪贴板"]
    E -- "否" --> G["台词写入剪贴板并弹出不抢焦点提示"]
```

## 快速上手

1. 前往 [Releases](https://github.com/wyjwyj114514-png/sanguo-plugin-windows/releases) 下载 `sanguo-plugin-windows-v1.8.exe`（Windows 10/11，零依赖直接双击运行）。
2. 首次启动会自动弹出配置窗口，填入 API 接口地址、你的 API Key 和模型名（默认 `https://api.deepseek.com/chat/completions` 与 `deepseek-flash`），点击 **保存配置并生效**。
3. 切到微信、QQ、浏览器、记事本等任意输入框打完白话：
   - **方式 A**：直接点击输入框上沿自动浮现的朱漆金边 **三國** 悬浮钮（可左右拖动调整水平位置，右键可回退上一版或隐藏）；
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

产物输出在 `output\SanguoPlugin.exe` 与 `output\sanguo-plugin-windows-v1.8.exe`。运行内置自动化自检（含 Android v3.1 `SanguoRewriter.kt` 与 `Expansion.kt` 提示词逐字校验、`CorpusBank` 检索、配置读写、输出清洗、本地 HTTP 回路端到端请求与错误解析、`INPUT` 结构体 ABI、硬件扫描码、QQNT/微信 4.x/KOOK 轨道与游戏全屏检测、悬浮钮缓存渲染、快写条生命周期与水平滑轨测试）：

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
    ├── CorpusBank.cs          # 94 版 84 集原剧高文采强张力语感库（Style-RAG）
    ├── Expansion.cs           # 弹性 1.5~2.2 倍渐进扩写、智能分段与单步回退
    ├── SanguoRewriter.cs      # 与 Android v3.1 逐字一致的提示词、清洗与 HTTP 请求
    ├── EditorTracker.cs       # WinEvent 事件驱动跟踪、UIA 缓存、KOOK/游戏静默与避让
    ├── FloatingButtonForm.cs  # 不抢焦点的古风朱漆金边「三國」悬浮钮（水平滑轨 + 位图缓存）
    ├── QuickComposeForm.cs    # 游戏安全独立古风快写条（只写剪贴板，绝不发送按键）
    ├── ToastForm.cs           # 不抢焦点的轻提示条
    ├── TextReplacer.cs        # 剪贴板快照保护与原地替换（只改不发）
    ├── SettingsForm.cs        # 配置、热键录制与快捷测试窗口
    └── Program.cs             # 单实例入口、系统托盘与 --self-test 套件
```

## 开源协议

[MIT License](LICENSE)
