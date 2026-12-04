# MacroForge 键鼠宏工坊

> 一个 Windows 桌面小工具，把「连点器 + 键鼠录制回放 + 键盘宏 + 宏脚本」合在一个深色界面里。
> 绿色免安装，所有数据都在程序目录下，不写注册表。

[![Release](https://img.shields.io/github/v/release/FunnyGold/MacroForge)](https://github.com/FunnyGold/MacroForge/releases)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4)
![.NET](https://img.shields.io/badge/.NET-8%20WPF-512BD4)
![Size](https://img.shields.io/badge/单文件-545%20KB-success)
![License](https://img.shields.io/badge/license-MIT-green)

![连点器界面](docs/screenshot-clicker.png)

## 功能

| 模块 | 能做什么 |
|---|---|
| **连点器** | 左/右/中/侧键单击或双击；间隔 ↔ CPS 互算；随机间隔抖动；跟随鼠标或固定坐标（3 秒拾取）；随机落点半径；次数上限，到点自动停 |
| **键鼠录制** | 全局录制鼠标轨迹与键盘，可调采样间隔；变速回放（0.1x–10x）、平滑补间、循环；重命名 / 导入导出；一键转成可编辑的宏脚本 |
| **键盘宏** | 多个方案；触发键支持键盘键与鼠标侧键；按下后按顺序发送一串按键；可按住重复、可吞掉触发键 |
| **宏脚本** | 7 种步骤（按键 / 文本 / 移动 / 点击 / 滚轮 / 等待 / 备注）；上下排序、双击编辑；循环次数、速度调节；JSON 导入导出 |
| **设置** | 4 个全局热键（每个都能设为「无」）；托盘、自启动最小化、窗口置顶、提示音、扫描码兼容、接受模拟输入；运行日志；版本与自动更新 |

## 下载与运行

1. 到 [Releases](https://github.com/FunnyGold/MacroForge/releases/latest) 下载 `MacroForge.exe`（单文件，约 545 KB）
2. 需要安装 [.NET 8 桌面运行时](https://dotnet.microsoft.com/download/dotnet/8.0)（Windows Desktop Runtime x64）
3. 放到任意文件夹双击运行；首次运行会在旁边生成 `data\`

> 想放到 U 盘随身带？整个文件夹拷走即可，`data` 跟着走，换台机器接着用。

## 自动更新

设置 → **版本与更新** → 检查更新：

- 读 GitHub Release 上的 `macroforge-update.json`（版本 / 下载地址 / SHA256 / 大小 / 更新说明）
- 有新版本会先弹框说明改了什么，确认后才下载
- 下载完成校验 **SHA256 + 文件大小**，对不上直接丢弃
- 校验通过：自己改名 `.old` → 新版放回原位 → 启动新进程 → 旧进程退出 → 下次启动清理 `.old`；中途失败自动回滚
- `data` 里的设置、宏、录制不会被碰

「启动时自动检查更新」默认开启，但**只会在状态栏提示，不会偷偷安装**。

## 全局热键

| 功能 | 默认键 | 说明 |
|---|---|---|
| 连点器开/关 | `F6` | |
| 开始/停止录制 | `F8` | |
| 回放选中的录制 | `F7` | |
| 停止全部 | `F12` | 优先级最高 |

- 每个热键右侧有「无」按钮，可以彻底关掉某个热键
- 组合键被别的软件占用时，自动降级成 `Ctrl+原键` / `Ctrl+Alt+原键`，并把**实际生效**的键显示出来
- 设置失败（被占用、和别的功能重复、按了鼠标键）会弹框说明，并退回上一个可用的键
- 程序会忽略自己注入的按键，所以宏里发送 `F6`/`F8` 不会把开关误触发

## 更多截图

| 宏脚本 | 设置 |
|---|---|
| ![宏脚本](docs/screenshot-script.png) | ![设置](docs/screenshot-settings.png) |

## 从源码构建

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```bat
:: 双击 构建.bat 也行，输出目录写在脚本里的 OUT 变量上
dotnet publish -c Release -r win-x64 --self-contained false ^
  -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false ^
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o MacroForge
```

产物：`MacroForge\MacroForge.exe`（约 0.5 MB，依赖 .NET 8 桌面运行时）。

想要**免运行时的独立版**（约 150 MB，拷到任何 Win10/11 x64 直接跑）：

```bat
dotnet publish -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -o MacroForge-standalone
```

## 发布新版本

```bat
:: 1) 一起改 MacroForge.csproj 里的 <Version> / <FileVersion> / <AssemblyVersion>
:: 2) 编译到 MacroForge 目录（见上）
:: 3) 打 GitHub Release
powershell -ExecutionPolicy Bypass -File tools\publish-release.ps1 -NotesFile tools\release-notes.txt
```

脚本会从 Windows 凭据管理器取 token，自动计算 SHA256、生成 `macroforge-update.json`、建 tag 并上传资产。
`releases/latest/download/macroforge-update.json` 永远指向最新一份清单，客户端读的就是它。

## 已知限制

| 现象 | 原因 / 处理 |
|---|---|
| 某些程序里点了没反应 | 目标程序以管理员权限运行，Windows 的 UIPI 会丢弃低权限进程的模拟输入 → 以管理员身份运行本程序 |
| 游戏里无效或被反作弊警告 | 内核级反作弊会拦截 `SendInput`，本工具不做驱动级注入 |
| 全局热键设不了鼠标侧键 | 系统 `RegisterHotKey` 只支持键盘；侧键可用在「键盘宏」的触发键上 |
| 只能开一个实例 | 两个实例会各装一套键鼠钩子，一次点击会变成两次 |
| 录制上限 30 万个事件 | 内存保护 |
| 停止有一小段延迟 | 连点/回放的「按住时长」正在执行中 |
| 日志变大 | 超过 512 KB 会在下次启动时自动清空 |

## 目录结构

```
.
├─ App.xaml(.cs)            程序入口：单实例、主题、异常兜底、启动检查更新
├─ MainWindow.xaml(.cs)     无边框主窗口：标题栏、侧边导航、状态栏、托盘
├─ Themes/Theme.xaml        深色主题：调色板、控件样式、图标几何
├─ Controls/                NumberBox（带单位/上限的数字框）、HotkeyBox（热键录入）
├─ Views/                   五个页面 + 输入框/步骤编辑对话框
├─ Core/
│  ├─ AppServices.cs        服务容器、钩子路由、状态栏、热键应用
│  ├─ ClickerEngine.cs      连点引擎（独立高优先级线程、绝对时间基准）
│  ├─ MacroPlayer.cs        宏 / 录制回放
│  ├─ Recorder.cs           键鼠录制（采样、去重、上限）
│  ├─ QuickMacroService.cs  键盘宏（触发匹配、按住重复）
│  ├─ InputHook.cs          全局低级钩子（独立线程 + 消息泵）
│  ├─ InputSender.cs        SendInput 封装（绝对坐标、扫描码、Unicode 文本）
│  ├─ GlobalHotkeys.cs      RegisterHotKey 封装
│  ├─ UpdateService.cs      自动更新（清单、下载、校验、替换重启）
│  ├─ Storage.cs            原子读写（临时文件 + File.Replace）与日志
│  ├─ Models.cs             设置 / 宏 / 步骤 / 录制 / 键盘宏数据模型
│  ├─ KeyNames.cs           按键名与组合键解析
│  └─ Native.cs             P/Invoke 声明
├─ tools/                   图标生成、截图、发布脚本、自动化测试脚本
├─ docs/                    README 用截图
├─ 构建.bat
└─ 使用说明.md              面向使用者的完整中文手册
```

## 技术实现

- **.NET 8 + WPF**，纯 code-behind，无第三方 NuGet 依赖，单文件发布 545 KB
- 输入注入走 `SendInput`（绝对坐标 / 相对位移 / 扫描码 / Unicode 文本）
- 输入监听走 `WH_KEYBOARD_LL` / `WH_MOUSE_LL`，挂在独立线程的消息泵上，不拖累界面计时
- 全局热键走 `RegisterHotKey` + 隐藏的 `HwndSource`；模拟输入触发的热键会被过滤
- 连点与回放各跑独立线程，用 `CancellationToken` + 高精度等待（1ms 计时器分辨率）
- 数据用 `System.Text.Json` 落盘，写入走「临时文件 + `File.Replace`」保证不写坏
- 单实例用命名互斥量；自动更新时新进程会等旧进程退出最多 3 秒
- 窗口圆角/深色标题栏走 `DwmSetWindowAttribute`，Per-Monitor V2 DPI 自适应

## 许可

[MIT](LICENSE) © 2026 FunnyGold

可以自由使用、修改、分发（含商用），保留版权声明即可。

> 提醒一句：连点/宏这类工具在某些游戏或平台的服务条款里是被禁止的，用之前自己判断风险。
