# Cat cursor Lite（方案 2 实现：C# WinForms + WebView2）

Cat cursor（catcursor.space）的 Windows 复刻版 —— **小体积版**。
上一次的 Electron 版需要打包一整份 Chromium + Node（357.8 MB）；这一版把外壳换成 C# WinForms，
用系统自带的 WebView2 运行时渲染猫，动画引擎 `cat_lib.js` / `overlay.html` / `overlay.js` / `sound.js` **一字未改**。

> 仓库：https://gitee.com/chendapao007/catcursor

| | Electron 版（`..\CatCursor`） | **Lite 版（本目录）** |
|---|---|---|
| 发行体积 | 357.8 MB（约 150 个文件） | **1.07 MB（10 个文件）** |
| 运行时 | 自带 Chromium + Node | 系统 WebView2 Runtime（Win11 自带，本机 159.0.4402.78） |
| 主进程 | Electron main.js | C#（.NET Framework 4.8，`csc.exe` 编译） |
| 透明置顶窗口 | Electron `transparent` 窗口 | 每屏一个 WinForms 无边框 Form + **WebView2 Composition Controller + 自建 DirectComposition 树**（逐像素透明、无白底） |
| 点击穿透 / 不抢焦点 | `setIgnoreMouseEvents` | `WS_EX_LAYERED｜WS_EX_TRANSPARENT｜WS_EX_NOACTIVATE｜WS_EX_TOOLWINDOW｜WS_EX_NOREDIRECTIONBITMAP` |
| 鼠标事件 | WebContents.sendInputEvent | 进程内 `WH_MOUSE_LL` 全局钩子（替代 Electron 的 MouseHook.exe 子进程） |
| 隐藏系统光标 | MouseHook.exe → SetSystemCursor | 进程内 `CursorHider`（SetSystemCursor × 14 / SPI_SETCURSORS 恢复） |
| 托盘菜单 | 12 项 | 11 项（中文，去掉了「官网」），同一份设置文件 `%APPDATA%\Cat cursor\settings.json` |
| 多屏高 DPI | ✓ | ✓ PerMonitorV2（本机 2560×1440@100% + 1600×2560@175% 实测） |

## 运行

直接双击 `dist\CatCursorLite.exe`（必须和 `dist` 里的其他文件放在一起）。绿色免安装。

- 系统要求：Windows 10/11 x64 + **WebView2 Runtime**（Win11 自带；缺失时去微软官网装 "WebView2 Evergreen Runtime"）。
- 首次启动会在 `%LOCALAPPDATA%\Cat cursor lite\WebView2` 建浏览器缓存目录，第一次出现猫会慢 1～2 秒，之后正常。
- **不要和 Electron 版（`..\CatCursor\dist\CatCursor-win32-x64\CatCursor.exe`）同时运行**：两版共用设置文件、共抢系统光标，会出两只猫。用哪版先退出另一版。
- 打包/分享时请把整个 `dist` 文件夹（或 `CatCursorLite-win-x64.zip`，解压即用）一起带走。

## 功能（与 Electron 版一致）

- 猫跟着鼠标跑：走 → 追 → 停 1 秒坐下 → 久了趴下睡觉；鼠标点击 → 挥爪；双击（<320ms）→ 喵叫；滚轮 → 打滚。
- 托盘图标右键菜单（中文）：暂停猫猫 / 恢复猫猫、毛色（黑猫 / 橘色虎斑猫）、大小（小 / 中 / 大）、音效、隐藏系统指针、开机自启、喵一声、退出猫猫指针（没有「官网」项，打开网页的代码也已移除）。
- 设置读写同一份 `%APPDATA%\Cat cursor\settings.json`（paused / coat / scale / sound / hideCursor；autoStart 以注册表为准）。
- 声音由 `sound.js` 用 WebAudio 合成，未新增音频文件。
- 喵叫气泡里的 "MEOW!" 是 `cat_lib.js` 里用矢量笔画手绘的字母（`Ht` 字符表），属于原站画面资产，保持原样未翻译。

## 目录结构

```
CatCursorLite\
├─ dist\                        发行目录（1.07 MB，整个拷走即可运行）
│  ├─ CatCursorLite.exe            78,336  主程序（.NET Framework 4.8）
│  ├─ CatCursorLite.exe.config        555  .NET 运行时/高 DPI 配置
│  ├─ Microsoft.Web.WebView2.Core.dll 713,072  WebView2 托管 SDK（net462）
│  ├─ WebView2Loader.dll          195,440  WebView2 原生加载器（win-x64）
│  ├─ icon.ico                     35,579  托盘图标
│  └─ web\
│     ├─ cat_lib.js                85,461  猫的动画引擎（原站复刻，未改）
│     ├─ overlay.js                 3,694  页面胶水（未改）
│     ├─ overlay.html                 561  页面（未改）
│     ├─ sound.js                   5,003  WebAudio 音效（未改）
│     └─ shim.js                    2,008  新增：把 window.catAPI 映射到 chrome.webview 消息
├─ src\                         源码（C# 5 语法，.NET Framework 4.8 自带 csc 直接编译）
│  ├─ Program.cs                    入口：单实例 Mutex、WebView2 背景色环境变量、异常兜底恢复光标
│  ├─ TrayContext.cs                托盘菜单、设置、16ms 轮询 GetCursorPos、钩子事件分发、自启动、测试钩子
│  ├─ OverlayForm.cs                每显示器一个透明 Form + WebView2 composition controller
│  ├─ Native.cs                     P/Invoke、CursorHider（隐藏/恢复系统光标）、MouseHook（WH_MOUSE_LL）
│  ├─ DComp.cs                      手写 COM vtable 的最小 DirectComposition 设备/目标/视觉
│  ├─ Settings.cs                   settings.json 读写
│  └─ app.manifest                  PerMonitorV2 DPI 感知
├─ web\                         页面资产源（同 dist\web，不含 shim 以外的改动）
├─ _sdk\pkg\                    仅保留编译/打包需要的两个 WebView2 文件（见「重新编译」）
├─ build.ps1                    一键编译脚本
├─ CatCursorLite.exe.config     dist 用的配置文件源
├─ icon.ico
├─ design\                      拖动窗口大小动作的设计稿（待确认，尚未实装）
│  ├─ 拖动窗口大小-动作设计稿.md
│  ├─ 设计稿-1-分镜.png / 设计稿-2-关键帧与参数.png
│  ├─ tug-pose.js               拔河猫姿态公式原型
│  └─ sheet1.html / sheet2.html 设计稿的 canvas 生成页
└─ tests\
   ├─ run-smoke.ps1             冒烟测试：虚拟指针、点击/滚轮/配置注入、截图、写日志
   ├─ capture.ps1               在测试背板上拍干净的演示截图到 tests\out\demo-*.png
   ├─ Backdrop.cs               capture.ps1 用的测试背板窗口（仅测试用，不属于应用）
   ├─ check-hit.ps1             点击穿透检查（WindowFromPoint + 窗口样式枚举）
   ├─ cdp-eval.ps1              通过 DevTools 协议在 overlay 页面里执行 JS（音效诊断用）
   └─ out\demo-01…05.png        演示截图
```

## 重新编译

```powershell
cd <仓库根目录>          # 本 README 所在目录
.\build.ps1
```

`build.ps1` 用系统自带的 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（.NET Framework 4.8，C# 5 语法）编译 `src\*.cs`，再拷贝 WebView2 两个 DLL、`web\*`、图标和 config 到 `dist\`。源码是 UTF-8 无 BOM 且含中文菜单字面量，所以 csc 带了 `/codepage:65001`，否则菜单会乱码。

依赖的 WebView2 SDK 来自 NuGet 包 `Microsoft.Web.WebView2` **1.0.4443.33**，本目录 `_sdk\pkg\` 下只留了需要的两个文件：

- `_sdk\pkg\lib\net462\Microsoft.Web.WebView2.Core.dll`
- `_sdk\pkg\runtimes\win-x64\native\WebView2Loader.dll`

如果这两个文件丢了，重新下载即可：

```powershell
Invoke-WebRequest "https://www.nuget.org/api/v2/package/Microsoft.Web.WebView2/1.0.4443.33" -OutFile _sdk\wv2.zip
Expand-Archive _sdk\wv2.zip -DestinationPath _sdk\pkg -Force
# 需要 lib\net462\Microsoft.Web.WebView2.Core.dll 与 runtimes\win-x64\native\WebView2Loader.dll
```

## 实现要点（复刻时踩过的坑）

1. **透明**：WebView2 窗口化模式（`EnsureCoreWebView2Async`）是子 HWND，没法逐像素透明；必须走 Composition Controller：`CreateCoreWebView2CompositionControllerAsync(hwnd)` + 自己建 DirectComposition 设备/目标/视觉（`DComp.cs`），设 `controller.DefaultBackgroundColor = 透明`、`controller.RootVisualTarget = visual`，窗口加 `WS_EX_NOREDIRECTIONBITMAP`；进程启动时设 `WEBVIEW2_DEFAULT_BACKGROUND_COLOR=0x00000000` 防止白闪。只加 `WS_EX_LAYERED` 不透明，只加 `WS_EX_TRANSPARENT` 不穿透，两个都要。
2. **高 DPI 多屏**：`controller.Bounds` 按**物理像素**解释，`controller.RasterizationScale = DpiScale`（168dpi → 1.75）；页面 CSS 视口 = 物理尺寸 / 缩放（1600×2560 → 915×1463 CSS，dpr=1.75）。指针坐标同样除以 DpiScale 再发给页面。
3. **状态同步**：`NavigationCompleted` 之后才开始下发 config/pointer，否则消息会丢；`web\shim.js` 把 `window.catAPI`（onPointer/onPress/onScroll/onMeow/onConfig…）桥接到 `chrome.webview.postMessage`，所以 `overlay.js` 不用改。
4. **隐藏系统光标**：`SetSystemCursor` 把 14 个 OCR_* 光标换成全透明 32×32 光标；退出（含异常/未处理异常）时 `SystemParametersInfo(SPI_SETCURSORS)` 恢复。
5. **音效（曾经没声音）**：WebView2 默认沿用 Chromium 自动播放策略，页面没有用户手势时 `AudioContext` 一直是 `suspended`；而 overlay 是点击穿透窗口，永远不可能收到页面点击，所以 `sound.js` 的 `ac.resume()` 一直被拒 → 静音。修复：`OverlayForm.BrowserArgs` 加上 `--autoplay-policy=no-user-gesture-required`（与 Electron 版的启动参数一致）。复测：页面里新建 `AudioContext` 与 `Sound.meow(1)` 创建的 context 状态由 `suspended` 变 `running`，`currentTime` 正常走动。

## 已验证（本机，Windows 11 + 双屏 100% / 175%）

| 项目 | 结果 |
|---|---|
| 主屏 2560×1440@100% 渲染与定位 | ✓ 猫与圆点精确落在指针处，逐像素透明无底色 |
| 副屏 1600×2560@175% 渲染与定位 | ✓ 视口 915×1463、dpr=1.75，猫/圆点位置误差 ≤2px |
| 点击穿透 | ✓ 覆盖区域内 `WindowFromPoint` 返回底层窗口（Edge/豆包等），不是 overlay；窗口 exstyle=0x082900A8 |
| 隐藏/显示切换 | ✓ 隐藏后重新显示 rAF 恢复、猫重新绘制 |
| 点击 / 双击喵叫 / 滚轮打滚 | ✓ 状态机日志 `pawLeft ← walk`、`meow`、`roll` 正常，截图见 demo-02、demo-03 |
| 音效（meow / swat / purr） | ✓ 加 `--autoplay-policy=no-user-gesture-required` 后 `AudioContext.state = running`、`currentTime` 递增（修复前为 `suspended`，即没声音的原因） |
| Colour=orange + Size=Large(1.25) | ✓ 截图见 demo-04 |
| 默认设置（Hide system pointer=true） | ✓ 日志 `hidden 14`，退出 `cursor restored ok=True`，系统光标恢复 |
| 托盘菜单项点击 / 开机自启写注册表 | 代码与 Electron 版一致，未做 UI 自动化逐项点击验证 |

演示截图（`tests\out\`，测试背板为 `tests\Backdrop.cs` 生成的纯测试窗口，不属于应用）：

- `demo-01-sit.png` 停在指针旁坐好；`demo-02-meow.png` 双击喵叫；`demo-03-roll.png` 滚轮打滚；`demo-04-orange.png` 橘猫 Large；`demo-05-dpi175.png` 175% 副屏。

复跑测试：

```powershell
.\tests\run-smoke.ps1 -Pointer "3380,950" -ShotOut "tests\out\x.png" -ShotAtMs 3000   # 冒烟 + 截图
.\tests\check-hit.ps1                                                                   # 点击穿透检查
.\tests\capture.ps1                                                                     # 拍 5 张干净演示图
# 音效诊断：带远程调试端口启动后，用 CDP 在页面里查 AudioContext 状态
$env:CC_TEST_INSTANCE='probe'; $env:CC_TEST_WEBVIEW_ARGS='--remote-debugging-port=9333'
.\tests\cdp-eval.ps1 -Expr "new AudioContext().state"     # 期望 running
```

测试脚本会临时把设置里的 `hideCursor` 改为 `false`（不碰真实光标），结束后还原原来的 `settings.json`。带 `CC_DEBUG` 时日志会打印一行 `menu: 暂停猫猫() | 毛色(黑猫*,橘色虎斑猫) …` 列出托盘菜单全部文字与勾选状态；设置环境变量 `CC_TEST_INSTANCE=xxx` 可绕过单实例互斥锁，在已运行一个实例的情况下再起一个测试实例。

## 已知限制

- 依赖系统 WebView2 Runtime；没有它程序起不来（会弹缺少运行时的错误）。
- 独占全屏游戏 / 锁屏 / UAC 安全桌面盖不住（和 Electron 版一致，Windows 限制）。
- 与 Electron 版共用 `%APPDATA%\Cat cursor\settings.json`，不要同时运行两版。
- 未做代码签名，首次运行 SmartScreen 可能提示「未知发布者」。
- 没有打包安装程序，就是一个绿色文件夹。