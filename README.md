# Easy-ClipBoard

一个常驻托盘的 Windows 剪贴板历史工具。**轻按 `Ctrl+V` 就是原生粘贴**，和平时完全一样、不弹面板；**按住 `Ctrl+V` 约 180 ms** 才唤出历史面板，`↑` / `↓` 选择，**再按一次 `V` 把选中内容粘贴到当前窗口**。面板平时是无焦点置顶窗口，不会抢走光标，也不会打断你正在输入的应用；只有点击搜索框时会临时接管键盘，退出搜索立即归还。

界面是统一的暗色圆角卡片：卡片铺满窗口、没有外围透明边框，渐入缩放动画、清晰分层的选中态、像素级平滑滚动（`↑` / `↓` / 数字直达会自动把选中行滚进视野）、圆角深色托盘菜单与设置窗口。**置顶项固定在列表最前**；面板标题栏可拖动，位置会被记住（设置里可切回跟随鼠标）；设置窗口内容支持鼠标滚轮，小屏也能看全。**左键单击托盘图标即可打开面板**，搜索框点击后可直接输入。界面支持**简体中文 / English**，默认跟随 Windows 显示语言，也可在设置中固定。

> 🔒 本应用运行时不联网、不上传任何数据，剪贴板历史仅保存在本机。详见 [PRIVACY.md](PRIVACY.md)。

## 安装

从 GitHub Releases 下载最新的 `Easy-ClipBoard-Setup-*-win-x64.exe`，退出正在运行的旧版后运行安装程序。安装包适用于 64 位 Windows，包含 .NET 运行时，无需单独安装 .NET；默认安装到当前用户的 `%LOCALAPPDATA%\Programs\Easy-ClipBoard`。安装后可从开始菜单启动，也可在 Windows 的应用设置中卸载。卸载不会删除剪贴板历史和设置。

安装包未经数字签名，Windows 可能显示 SmartScreen 提示。源码构建安装包需要 .NET 10 SDK 和 Inno Setup 6 或 7：运行 `build-installer.bat`，结果位于 `release\`。

Microsoft Store 只收 MSIX，仓库里不再生成 per-machine 的 EXE 安装包。运行 `build-msix.bat`（会先把自包含版本发布到 `dist-msix\`，再调用 `makeappx` 打包），结果位于 `release\Easy-ClipBoard_1.8.2.0_x64.msix`。版本号也可以作为第一个参数传入：`build-msix.bat 1.8.3.0`。清单里的 Identity/Publisher 只是占位，提交前用 Partner Center 保留的值重新打包即可；完整步骤见 [`msix/README.md`](msix/README.md)。

**数据放在哪：** 桌面版和便携版共用 `%APPDATA%\Easy-ClipBoard\`（`history.json`、`images\`、`settings.json`），与安装目录无关，覆盖安装或换版本都不会丢。首次启动会把旧版 `ClipboardWB` 目录里的历史按内容去重合并进来；如果列表还是空的，会从 Windows 自带的 `Win+V` 历史里带入最近 25 条。设置窗口底部可以直接打开这个文件夹。MSIX 版受 Windows 包容器限制，`%APPDATA%` 会被重定向到包内目录，所以它在首次启动时做同样的合并来接手桌面版数据。

## 快速开始

```bat
build.bat        :: 发布自包含版到 dist\（首次会联网拉取 win-x64 运行时包）
run.bat          :: 启动；之后常驻托盘，左键单击打开面板，右键可设置 / 清空 / 退出
```

自包含版 **不需要系统安装 .NET**，但请保留 `dist\` 整个文件夹（WPF 的原生 DLL 和 `app.ico` 必须和 exe 放在一起）。

开发时也可以直接用 SDK 编译运行（以下命令在仓库根目录执行，`.tools` 位于仓库的上级目录）：

```bat
set DOTNET_ROOT=..\.tools\dotnet
..\.tools\dotnet\dotnet.exe build src\Easy-ClipBoard\Easy-ClipBoard.csproj
src\Easy-ClipBoard\bin\Debug\net10.0-windows10.0.19041.0\Easy-ClipBoard.exe
```

`build.bat fx` 会额外产出一个不打包运行时的轻量版到 `dist-fx\`，用 `run.bat fx` 启动（依赖本机 `.tools` 里的 .NET 10 运行时）。

## 操作

| 按键 | 作用 |
| --- | --- |
| **轻按 `Ctrl+V`** | 默认原生粘贴；可在设置中启用文本模拟键盘输入，**不弹面板** |
| **长按 `Ctrl+V`** | 按住约 180 ms 唤出历史面板，默认选中最新一条 |
| `↑` / `↓` | 在历史中循环移动选择（自动滚动到可见区域） |
| `V` / `Enter` | 粘贴选中项（面板打开时，`Ctrl` 按住或松开都可以；搜索框聚焦时 `V` 用于输入，粘贴请按 `Enter`） |
| `1` – `9` | 直达第 N 条并粘贴（搜索框聚焦时数字用于输入关键词） |
| `Ctrl` + `F` / 点击搜索框 | 进入搜索并可直接打字（`Esc` 退出并把焦点还给原窗口），输入关键词即时过滤（英文、数字、空格，大小写不敏感） |
| `Esc` | 关闭面板；搜索状态下第一次 `Esc` 只退出搜索，不关闭面板，也不改动剪贴板 |
| 鼠标单击 / 双击 | 选中 / 粘贴 |
| `★` | 置顶该条，固定在列表最前，且不被容量淘汰 |
| 拖动面板标题栏 | 自定义面板位置并自动记住（设置里可改回「跟随鼠标」） |

- **粘贴到「确认选择那一刻有焦点」的窗口**：面板平时是无焦点窗口，打开后你可以先切到另一个程序再选，内容会粘到新窗口，不会跑回打开面板的那个窗口；搜索时会临时接管键盘，退出搜索后同样按当时的前台窗口粘贴。
- 设置 → 「文本模拟键盘输入」：默认关闭。开启后，轻按 Ctrl+V 和选择历史文本时会模拟输入，不覆盖剪贴板；输入法关闭时，需要 Shift 的常见英文字符会按目标窗口的键盘布局发送按键组合，其余文本使用 Unicode 键盘事件。输入法开启或状态无法确认时，为防止标点被转换，改用 Unicode 事件且不修改输入法状态；对于只识别实体按键的程序，请先将输入法切换为英文。图片和文件仍使用普通粘贴。程序会等待 Ctrl、Shift、Alt 和 Win 键松开，输入期间如果前台窗口或修饰键状态变化会中断，可能只输入一部分。
- 模拟输入的换行会发送真实的 Enter 按键，可能触发聊天或表单提交；开启前请确认目标应用对 Enter 的处理。部分程序不接受 Unicode 注入事件，此时请关闭该选项使用普通粘贴。
- 置顶项永远排在非置顶项之前：新复制的内容插在「置顶区」之后，粘贴过的条目也只会在非置顶区内前移。
- 判定阈值是 `KeyboardHook.HoldMilliseconds`（默认 180 ms）；短按不会弹面板，长按也不会误粘贴。
- 设置 → 「面板跟随鼠标」：关闭后拖动标题栏即可固定位置；重新开启会恢复跟随鼠标并清掉记住的坐标。
- 面板在松开 `Ctrl` 后仍会停留，方便用鼠标选；键盘或鼠标操作会重新计时，鼠标位于面板内或拖动面板时不会自动隐藏，鼠标离开后重新开始 12 秒倒计时。
- 搜索只过滤显示，不会删除历史。点击搜索框或按 `Ctrl+F` 进入：搜索瞬间面板会临时接管键盘（边框高亮、显示光标），点击后直接打字即可；按 `Esc` 退出搜索并把焦点还给原来的窗口，`Enter` 粘贴选中项，`↑`/`↓` 在结果中导航（搜索框聚焦时 `V` 和数字都用于输入，粘贴请按 `Enter` 或双击）。结果行号按可见位置显示为 1..N，退出搜索后恢复原有序号，`1`–`9` 也恢复为直达快捷键。搜索框禁用了输入法以保证控制键可靠，因此中文关键词暂不支持，可用英文或数字片段定位。
- 点击面板外部、按 `Esc`、或完成粘贴都会关闭面板；搜索状态下第一次 `Esc` 只退出搜索，再按才关闭。
- 支持 **文本 / 图片 / 文件列表**，相同内容自动去重并移到最前，历史持久化到磁盘。
- 托盘图标左键单击打开历史面板，右键菜单提供打开面板、设置、清空历史、开机自启和退出；历史容量在设置窗口中调整（10–120 条）。

## 实现要点

| 模块 | 文件 | 说明 |
| --- | --- | --- |
| 全局热键 | `Services/KeyboardHook.cs` | `WH_KEYBOARD_LL` 低层钩子；扣住 `Ctrl+V` 的 `V` keydown，短按在松键时补发一次带 magic 标记的原生 `Ctrl+V`，长按 180 ms 用 `DispatcherTimer` 唤出面板（排队到下一轮消息循环，不阻塞钩子）；`Win+V`、`Ctrl+Shift+V` 以及面板未打开时的普通字母 `v` 全部放行 |
| 剪贴板监听 | `Services/ClipboardMonitor.cs` | 轮询 `GetClipboardSequenceNumber`，避开剪贴板查看器链；文本 / 图片 / 文件分别读取并做 SHA-256 去重 |
| 粘贴 | `Services/PasteService.cs` + `App.xaml.cs` | 默认回写剪贴板并模拟 `Ctrl+V`；可选文本根据目标键盘布局发送 Shift 组合键或 Unicode 事件、换行发送 Enter，输入前等待修饰键松开并检查前台窗口；图片和文件仍普通粘贴 |
| 历史存储 | `Services/HistoryStore.cs` | `ObservableCollection` + 防抖 JSON 持久化；图片单独存 PNG 且按需加载（重载时不把原始 PNG 读进内存）；新增 / 去重 / 粘贴 / 切换置顶 / 加载都维护「pinned 前缀」不变式，置顶项不参与容量淘汰 |
| 弹窗 | `Views/HistoryWindow.xaml` | 平时是 `ShowActivated=False` + `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` 的无焦点置顶窗口，按光标或记住的位置定位并做工作区收敛；标题栏用物理光标坐标拖动（header 必须 `Background=Transparent` 才能命中空白区域），松手后写入 `settings.json`；点击搜索框时临时移除 `WS_EX_NOACTIVATE` 并激活窗口，把真实键盘焦点交给 `TextBox`（禁用输入法以保证 `Esc` / `Enter` 可靠），`Esc` 退出时恢复原前台窗口，列表通过 `ICollectionView.Filter` 过滤 |
| 键盘滚动 | `Views/HistoryWindow.xaml.cs`、`Views/SmoothScrollViewer.cs` | 按选中行的实测位置算出目标偏移，再用 `CompositionTarget.Rendering` 缓动滚动；不依赖 `ScrollIntoView`（无焦点窗口 + 物理滚动下它不生效） |
| 设置 / 托盘 | `Views/SettingsWindow.xaml`、`Services/TrayService.cs` | 暗色自绘菜单、开关、容量滑杆、注册表开机启动项 |

其他细节：单实例 Mutex、剪贴板写入重试、预创建 HWND 并离屏预热首次布局（首次长按不卡顿）、DWM 暗色模式与圆角、异常兜底日志（`%TEMP%\clipboardwb-error.log`）。

## 自检与演示

```bat
dist\Easy-ClipBoard.exe --selftest   :: 无界面自检，结果写到 selftest.log 和 %TEMP%\clipboardwb-selftest.log
dist\Easy-ClipBoard.exe --demo       :: 用临时目录的示例数据展示面板，不安装钩子
dist\Easy-ClipBoard.exe --demo --settings :: 用隔离的临时配置展示设置窗口
dist\Easy-ClipBoard.exe --demo --menu     :: 直接弹出托盘菜单（不显示面板）
dist\Easy-ClipBoard.exe --shot [目录]     :: 不显示窗口，把面板/设置/托盘菜单渲染成 PNG
```

`--demo` 会把历史与设置都重定向到 `%TEMP%\Easy-ClipBoard.Demo`，不会碰真实配置。

自检覆盖：钩子安装/卸载、去重、容量淘汰、JSON 持久化与重载、三个窗口的 XAML 解析与托盘菜单开关回归、**鼠标交互下的自动隐藏**、**置顶排序不变式**（含切换置顶后重载、淘汰不删置顶项）、**图片按需加载**（重载后不保留原始 PNG 但缩略图可用）、**搜索过滤**（大小写不敏感、过滤后选中行）、**模拟键盘输入**（Shift 组合键、Unicode 注入到真实输入框）、**键盘导航滚动**（0→3→7→11→15→19→0 逐一验证目标偏移让选中行落在视口内，含回绕）、**设置窗口滚动**（小屏高度下能滚到最后一行并验证其可见）、**面板位置**的配置往返与工作区收敛，以及**粘贴目标窗口解析**（A 窗口打开 / 切到 B 窗口粘贴时不激活 A）。

端到端脚本：

```bat
python scripts\hotkey_e2e.py            :: 真实模拟 长按Ctrl+V → ↓ → V，校验剪贴板回写
python scripts\scroll_e2e.py --seed    :: 预置 18 条编号历史（会备份原 history.json）
start dist\Easy-ClipBoard.exe
python scripts\scroll_e2e.py           :: 连按 12 次 ↓、4 次 ↑，逐步截图
python scripts\scroll_e2e.py --restore :: 恢复原始历史
```

`scroll_e2e.py` 的截图可用来肉眼确认高亮项始终停在卡片可视区域内。

轻按 / 长按的判定用真实的 Win32 输入框验证（不是只看截图）：

```bat
start dist\Easy-ClipBoard.exe
python scripts\tap_hold_e2e.py
```

它依次验证：轻按把当前剪贴板内容**原生粘贴**进输入框、长按不粘贴且弹出面板、`↓` + `V` 粘贴较旧条目，最后恢复原剪贴板。

跨窗口粘贴用两个独立的 Win32 输入框验证：

```bat
start dist\Easy-ClipBoard.exe
python scripts\cross_window_e2e.py
```

基线在 A 窗口打开并粘贴（A 必须收到内容）；随后在 A 打开面板、**切到 B 再按 `V`**，断言焦点确实在 B、B 收到历史条目且 A 保持为空。这能防住「粘贴跑回打开面板的窗口」这类回归。

排查按键问题时可设 `CLIPBOARDWB_KEYLOG=<日志文件路径>` 后启动，钩子会把每次 `V` 的按下/松开、180 ms 判定和补发动作写入日志。

## 数据与配置

```
%APPDATA%\Easy-ClipBoard\history.json     历史记录
%APPDATA%\Easy-ClipBoard\images\          图片条目
%APPDATA%\Easy-ClipBoard\settings.json    容量、开机自启、面板位置、文本模拟键盘输入
HKCU\...\CurrentVersion\Run\Easy-ClipBoard  开机启动项
```

## 隐私

Easy-ClipBoard 将剪贴板历史保存在本机，应用本身不上传历史内容，也不含账号、云同步、广告或第三方统计分析组件。历史文件未由应用额外加密，且退出或卸载应用不会自动删除；敏感内容、日志和手动删除方式详见[隐私声明](PRIVACY.md)。

## 已知限制

- **轻按会有一个按键时长的延迟**：为了区分长按，钩子先扣住 `V`，在松开瞬间才补发原生 `Ctrl+V`，所以粘贴比系统默认晚约 50–120 ms（即你按住 `V` 的时长）。这是「短按原生粘贴 + 长按唤出面板」无法避免的代价；习惯后基本无感。
- 目标窗口若以**管理员权限**运行，普通权限进程无法向它注入按键（UIPI），此时会弹出托盘提示；把本工具也以管理员身份启动即可。
- 终端类应用常用 `Ctrl+Shift+V`，本工具对带 `Shift` 的组合键直接放行，可用原生快捷键。
- 如果系统里还运行着别的剪贴板工具（例如 `clipboard-dsh`），它也会监听 `Ctrl+V`，可能和本工具的短按补发 / 长按弹窗冲突，建议只保留一个。
- 自包含发布是「单文件 exe + 少量 WPF 原生 DLL」，不是绝对的单文件，见上文 `dist\` 说明。
- 搜索框为保证 `Esc` / `Enter` 等控制键可靠而禁用了输入法，因此只支持英文、数字和空格，暂不支持中文关键词。

## 版本

用 git 管理，提交按功能、修复与文档拆分；`git log --oneline` 可查看。
远程仓库：<https://github.com/Charlie929-dot/Easy-ClipBoard>（公开）。

`v1.3.1`–`v1.4.1` 是在本地连续迭代的版本，未单独打 tag 或发布安装包；仓库中可下载的正式版本为 `v1.0.0`、`v1.0.1`、`v1.1.0`、`v1.2.0`、`v1.2.1`、`v1.3.0` 和 `v1.5.0`。

- `v1.0.0` 初始版本
- `v1.0.1` 修复 ↑↓ 键盘导航不自动滚动
- `v1.1.0` 交互改为「轻按原生粘贴 / 长按 180 ms 唤出历史」
- `v1.2.0` 置顶项固定最前、设置窗口可滚动、面板可拖动并记住位置
- `v1.2.1` 修复跨窗口粘贴：内容跟随确认选择时的焦点窗口，不再跑回打开面板的窗口
- `v1.3.0` 可选文本模拟键盘输入，提供 Windows x64 安装包
- `v1.3.1` 修正模拟键盘输入的 Shift 组合键；完善鼠标交互下的自动隐藏、托盘菜单与主界面样式，并提供隐私声明
- `v1.4.0` 面板搜索、图片按需加载、开机自启路径校验；详细变更见 [CHANGELOG.md](CHANGELOG.md)
- `v1.4.1` 修复搜索框无法用鼠标点击进入输入状态
- `v1.5.0` 搜索改为真实键盘焦点（点击即输入、中文外可搜）、托盘左键单击打开面板；详细变更见 [CHANGELOG.md](CHANGELOG.md)
- `v1.5.1` 修复搜索状态下点击星标后 `Enter` 无法粘贴，修正文档中的数字直达说明
- `v1.6.0` 中英双语界面（跟随系统或手动切换）、`--lang` 预览参数；详细变更见 [CHANGELOG.md](CHANGELOG.md)
- `v1.6.1` 增加 MSIX 打包与 StartupTask 自启（Microsoft Store 版），数据目录随包容器重定向；详细变更见 [CHANGELOG.md](CHANGELOG.md)
- `v1.7.0` 产品更名为 **Easy-ClipBoard**，旧版历史自动迁移到新数据目录；详细变更见 [CHANGELOG.md](CHANGELOG.md)
