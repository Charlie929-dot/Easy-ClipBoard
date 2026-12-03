# runFullTrust 能力申请说明

> 粘贴到 Partner Center「Why do you need the runFullTrust capability」文本框。建议用英文，审核团队按英文处理。

## 短版（421 字符，字段约 500 字符上限时用这个）

```text
Easy-ClipBoard is a clipboard history app (WPF + Desktop Bridge). runFullTrust is required for Win32 APIs sandboxed apps cannot use: OpenClipboard/GetClipboardData/SetClipboardData for text, images and file lists; a WH_KEYBOARD_LL hook to detect hold-Ctrl+V; SendInput to paste into other windows; and Shell_NotifyIcon for the tray. No network, telemetry, ads or accounts; history stays local and is deleted on uninstall.
```

## English (paste this)

```text
Easy-ClipBoard is a clipboard history utility for Windows, built as a WPF desktop application and packaged with the Desktop Bridge (MSIX). runFullTrust is required because the product's core features rely on Win32 APIs that sandboxed UWP apps cannot use.

1. Clipboard access
The app monitors the Windows clipboard and reads/writes text (CF_UNICODETEXT), images (CF_DIB) and file lists (CF_HDROP) through OpenClipboard, GetClipboardData and SetClipboardData. Keeping a local history of copied items is the product's main purpose.

2. Low-level keyboard hook
The signature interaction is "tap Ctrl+V to paste normally, hold Ctrl+V for about 180 ms to open history". Detecting press-and-hold requires a WH_KEYBOARD_LL hook, which only full-trust desktop processes can install. The hook intercepts Ctrl+V, and while the history panel is open it also handles navigation keys (arrow keys, Enter, Esc, digits and letters) so the panel can be used without taking focus. Every other keystroke is passed through unchanged. Keystrokes are never logged or stored; an optional diagnostic log can only be enabled explicitly through an environment variable and records just V-key timing.

3. Pasting into the foreground application
When the user picks an entry, the app writes it back to the clipboard and sends Ctrl+V to the window that had focus, using GetForegroundWindow, SetForegroundWindow and SendInput. An optional setting can type text as keystrokes instead of overwriting the clipboard; images and files always use normal paste.

4. Tray and window behavior
The app runs in the notification area (Shell_NotifyIcon), positions its panel near the cursor (GetCursorPos) or at a position the user pinned, and can start with Windows through a StartupTask.

The app declares no network capability. It has no telemetry, ads, analytics, cloud sync or user accounts, and does not access the camera, microphone, location, contacts or other personal data. Clipboard history is stored only in the app's local package container as JSON/PNG files and is removed when the package is uninstalled or reset. Privacy policy: https://github.com/Charlie929-dot/Easy-ClipBoard/blob/master/PRIVACY.md

Without runFullTrust the app could not read the clipboard, detect the hold gesture, or paste into other applications, so it would not function. No restricted capability other than runFullTrust is used.
```

## 中文对照（仅供参考，不建议直接填）

```text
Easy-ClipBoard 是一个 Windows 剪贴板历史工具，采用 WPF 桌面应用并以 Desktop Bridge（MSIX）打包。需要 runFullTrust，是因为核心功能依赖 UWP 沙箱无法使用的 Win32 API：

1. 剪贴板读写
通过 OpenClipboard、GetClipboardData、SetClipboardData 读取和写回文本（CF_UNICODETEXT）、图片（CF_DIB）与文件列表（CF_HDROP），用于保存本地历史并再次粘贴。

2. 低层键盘钩子
核心交互是“轻按 Ctrl+V 原生粘贴，长按约 180 毫秒唤出历史”。检测长按需要 WH_KEYBOARD_LL 钩子，只有完整信任的桌面进程才能安装。钩子拦截 Ctrl+V；历史面板打开时还处理方向键、Enter、Esc、数字和字母，以便不抢焦点也能操作；其余按键原样放行。不记录、不保存键入内容；只有用户显式设置环境变量时才生成仅包含 V 键时序的诊断日志。

3. 粘贴到前台应用
用户选中条目后，应用写回剪贴板并向当时有焦点的窗口发送 Ctrl+V（GetForegroundWindow、SetForegroundWindow、SendInput）。可选的“模拟键盘输入”模式会把文本作为按键输入而不覆盖剪贴板；图片和文件始终使用普通粘贴。

4. 托盘与窗口
应用通过 Shell_NotifyIcon 常驻通知区域，用 GetCursorPos 在光标附近定位面板或使用用户固定的位置，并可通过 StartupTask 选择开机自启。

应用不声明任何网络能力，不含遥测、广告、统计、云同步或账号，不访问摄像头、麦克风、位置、通讯录等个人数据。历史仅保存在应用包容器内的 JSON/PNG 文件，卸载或重置时由系统删除。隐私声明：https://github.com/Charlie929-dot/Easy-ClipBoard/blob/master/PRIVACY.md

没有 runFullTrust，应用无法读取剪贴板、无法识别长按、也无法向其他应用粘贴，产品无法运行。除 runFullTrust 外未使用其他受限能力。
```

## 精简版（约 1,850 字符，字数受限时用这个）

```text
Easy-ClipBoard is a clipboard history utility for Windows, built as a WPF desktop app and packaged with the Desktop Bridge (MSIX). runFullTrust is required because the product depends on Win32 APIs unavailable to sandboxed UWP apps:

1. Clipboard access. The app reads and writes text (CF_UNICODETEXT), images (CF_DIB) and file lists (CF_HDROP) through OpenClipboard, GetClipboardData and SetClipboardData to keep a local history of copied items.

2. Low-level keyboard hook. The core interaction is "tap Ctrl+V to paste normally, hold ~180 ms to open history". Detecting press-and-hold requires a WH_KEYBOARD_LL hook, only available to full-trust desktop processes. The hook intercepts Ctrl+V and, while the panel is open, handles navigation keys (arrows, Enter, Esc, digits, letters); all other keystrokes pass through. Keystrokes are never logged or stored.

3. Pasting. When the user picks an entry, the app writes it back to the clipboard and sends Ctrl+V to the focused window using GetForegroundWindow, SetForegroundWindow and SendInput. An optional mode types text as keystrokes; images and files use normal paste.

4. Tray. The app runs in the notification area (Shell_NotifyIcon), positions its panel near the cursor, and can start with Windows via a StartupTask.

No network capability is declared. There is no telemetry, ads, analytics, cloud sync or account system, and no access to camera, microphone, location or contacts. History stays in the local package container as JSON/PNG and is removed on uninstall or reset. Privacy policy: https://github.com/Charlie929-dot/Easy-ClipBoard/blob/master/PRIVACY.md

Without runFullTrust the app cannot read the clipboard, detect the hold gesture or paste into other apps, so it would not function. No other restricted capability is used.
```
