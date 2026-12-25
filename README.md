# Cat cursor Lite（方案 2 实现：C# WinForms + WebView2）

Cat cursor（catcursor.space）的 Windows 复刻版 —— **小体积版**。
上一次的 Electron 版需要打包一整份 Chromium + Node（357.8 MB）；这一版把外壳换成 C# WinForms，
用系统自带的 WebView2 运行时渲染猫，动画引擎 `cat_lib.js` / `sound.js` **一字未改**；
`overlay.html` / `overlay.js` 只在末尾加了「拔河猫」的接入点，动作本身在新增的 `web\tug.js` 里。

> 仓库：https://gitee.com/chendapao007/catcursor

| | Electron 版（`..\CatCursor`） | **Lite 版（本目录）** |
|---|---|---|
| 发行体积 | 357.8 MB（约 150 个文件） | **1.09 MB（11 个文件）** |
| 运行时 | 自带 Chromium + Node | 系统 WebView2 Runtime（Win11 自带，本机 159.0.4402.78） |
| 主进程 | Electron main.js | C#（.NET Framework 4.8，`csc.exe` 编译） |
| 透明置顶窗口 | Electron `transparent` 窗口 | 每屏一个 WinForms 无边框 Form + **WebView2 Composition Controller + 自建 DirectComposition 树**（逐像素透明、无白底） |
| 点击穿透 / 不抢焦点 | `setIgnoreMouseEvents` | `WS_EX_LAYERED｜WS_EX_TRANSPARENT｜WS_EX_NOACTIVATE｜WS_EX_TOOLWINDOW｜WS_EX_NOREDIRECTIONBITMAP` |
| 鼠标事件 | WebContents.sendInputEvent | 进程内 `WH_MOUSE_LL` 全局钩子（替代 Electron 的 MouseHook.exe 子进程） |
| 隐藏系统光标 | MouseHook.exe → SetSystemCursor | 进程内 `CursorHider`（SetSystemCursor × 14 / SPI_SETCURSORS 恢复） |
| 托盘菜单 | 12 项 | 12 项（中文，去掉了「官网」，新增「拖动窗口时使劲」），同一份设置文件 `%APPDATA%\Cat cursor\settings.json` |
| 多屏高 DPI | ✓ | ✓ PerMonitorV2（本机 2560×1440@100% + 1600×2560@175% 实测） |

## 运行

直接双击 `dist\CatCursorLite.exe`（必须和 `dist` 里的其他文件放在一起）。绿色免安装。

- 系统要求：Windows 10/11 x64 + **WebView2 Runtime**（Win11 自带；缺失时去微软官网装 "WebView2 Evergreen Runtime"）。
- 首次启动会在 `%LOCALAPPDATA%\Cat cursor lite\WebView2` 建浏览器缓存目录，第一次出现猫会慢 1～2 秒，之后正常。
- **不要和 Electron 版（`..\CatCursor\dist\CatCursor-win32-x64\CatCursor.exe`）同时运行**：两版共用设置文件、共抢系统光标，会出两只猫。用哪版先退出另一版。
- 打包/分享时请把整个 `dist` 文件夹（或 `CatCursorLite-win-x64.zip`，解压即用）一起带走。

## 功能

- 猫跟着鼠标跑：走 → 追 → 停 1 秒坐下 → 久了趴下睡觉；鼠标点击 → 挥爪；双击（<320ms）→ 喵叫；滚轮 → 打滚。
- **「拔河猫」拖动窗口改大小**（`design\拖动窗口大小-动作设计稿.md` 的方案 A，首版左右 → 8 方向旋转版 → 现 8 方向专属姿态版）：按住任意可缩放窗口的边/角往外拖时，猫**站在拖动方向那一侧**（向左拖 → 猫在指针左边；向右拖 → 右边；向上拖 → 指针上方；向下拖 → 下方；斜向同理，共 8 个方向），面朝指针/边框、嘴/爪扒住指针位置使劲——
  - **← / →**：侧视拔河姿态（沿用首版设计），左拖猫在指针左边面朝右、右拖是它的左右镜像（猫在右边面朝左，不再整体旋转 180° 画成倒立）。
  - **↑ / ↗ / ↖**：正脸「伸懒腰」式 —— 两只前爪趴在指针上，脸在指针上方、屁股翘高、尾巴竖直，越拖越往上撑开，后腿在身体两侧随节拍小蹬。
  - **↓ / ↘ / ↙**：正脸挂着 —— 两只前爪扒在指针两侧（比头宽，看得见），脸贴在指针下方（眯眼笑 + 吐舌），身体吊在下面越拉越长，后腿乱蹬、尾巴甩动。
  - **斜向**：在 ↑/↓ 姿态基础上按对角线方向倾身（`root.roll ±30°`）+ 身体略偏向拖动一侧，下半身顺着对角线甩出去；不旋转画布，影子保持水平椭圆、不再出现斜灰条或侧躺猫。
  - 拉伸量随拖动距离增大（拖 190px 拉满，从 0.30 起拉），越拉越长、抖动越凶；拖得越快节拍越快（0.62s/拍 → 0.44s/拍）；每拍猛拉一下冒用力线 + 两颗汗滴（汗滴在指针上方左右飞溅，不随方向旋转）。
  - 方向切换：拖动中拐弯切扇区时，两套姿态用 `CatPose.lerp` 交叉过渡（0.16s，锚点同步插值），不会瞬移/翻面；进入/退出时姿态、位置按 fade 连续过渡（进入 0.16s、松手 0.20s）。
  - 松手 0.2 秒内「嘣」地弹回原形；拖出 8px 才算拖动，边框上原地单击不触发（照常挥爪/双击喵叫）；拖标题栏/选字/拖文件不触发。拖动中屏蔽 press/scroll/meow 和 controller 状态音，只留拔河自己的音效。
  - 视口/屏幕边缘的裁剪照旧（猫画在所在屏幕的 overlay 里）；跨屏拖动会交接给目标屏的 overlay；暂停或关掉开关时立即收回。
  - 音效（跟随「音效」开关）：「嗯—」低吼 + 松手「嘣」的弹回声，由 `web\tug.js` 用 WebAudio 合成，没有新增音频文件。
  - 托盘菜单新增开关「拖动窗口时使劲」（默认开，设置键 `windowTug`）。
- 托盘图标右键菜单（中文）：暂停猫猫 / 恢复猫猫、毛色（黑猫 / 橘色虎斑猫）、大小（小 / 中 / 大）、音效、隐藏系统指针、拖动窗口时使劲、开机自启、喵一声、退出猫猫指针（没有「官网」项，打开网页的代码也已移除）。
- 设置读写同一份 `%APPDATA%\Cat cursor\settings.json`（paused / coat / scale / sound / hideCursor / windowTug；autoStart 以注册表为准）。旧设置文件没有 `windowTug` 键时按默认开处理。
- 声音由 `sound.js` + `tug.js` 用 WebAudio 合成，未新增音频文件。
- 喵叫气泡里的 "MEOW!" 是 `cat_lib.js` 里用矢量笔画手绘的字母（`Ht` 字符表），属于原站画面资产，保持原样未翻译。

## 目录结构

```
CatCursorLite\
├─ dist\                        发行目录（1.09 MB，整个拷走即可运行）
│  ├─ CatCursorLite.exe            89,600  主程序（.NET Framework 4.8）
│  ├─ CatCursorLite.exe.config        555  .NET 运行时/高 DPI 配置
│  ├─ Microsoft.Web.WebView2.Core.dll 713,072  WebView2 托管 SDK（net462）
│  ├─ WebView2Loader.dll          195,440  WebView2 原生加载器（win-x64）
│  ├─ icon.ico                     35,579  托盘图标
│  └─ web\
│     ├─ cat_lib.js                85,461  猫的动画引擎（原站复刻，未改）
│     ├─ overlay.js                 6,096  页面胶水（CatTug 接入：世界坐标 + 锚点偏移绘制，不旋转画布；fade 过渡；拖动中屏蔽 press/scroll/meow/状态音）
│     ├─ overlay.html                 592  页面（多引一个 tug.js）
│     ├─ sound.js                   5,003  WebAudio 音效（未改）
│     ├─ tug.js                    16,229  新增：「拔河猫」8 方向专属姿态（侧视拔河 / 伸懒腰撑起 / 挂着吊下 / 斜向倾身）/ 方向切换交叉过渡 / 节拍循环 / 汗滴 / 小音效
│     └─ shim.js                    2,058  新增：把 window.catAPI 映射到 chrome.webview 消息（多了 onTug）
├─ src\                         源码（C# 5 语法，.NET Framework 4.8 自带 csc 直接编译）
│  ├─ Program.cs                    入口：单实例 Mutex、WebView2 背景色环境变量、异常兜底恢复光标
│  ├─ TrayContext.cs                托盘菜单、设置、16ms 轮询 GetCursorPos、钩子事件分发、「拔河猫」状态机、自启动、测试钩子
│  ├─ OverlayForm.cs                每显示器一个透明 Form + WebView2 composition controller（SendTug）
│  ├─ Native.cs                     P/Invoke、CursorHider（隐藏/恢复系统光标）、MouseHook（WH_MOUSE_LL，含 ButtonUp）
│  ├─ ResizeProbe.cs                缩放热区探针：WindowFromPoint → GA_ROOT → WM_NCHITTEST(10..17)，超时/被拦时按可见边框几何兜底
│  ├─ DComp.cs                      手写 COM vtable 的最小 DirectComposition 设备/目标/视觉
│  ├─ Settings.cs                   settings.json 读写（含 windowTug）
│  └─ app.manifest                  PerMonitorV2 DPI 感知
├─ web\                         页面资产源（同 dist\web，不含 shim 以外的改动）
├─ _sdk\pkg\                    仅保留编译/打包需要的两个 WebView2 文件（见「重新编译」）
├─ build.ps1                    一键编译脚本
├─ CatCursorLite.exe.config     dist 用的配置文件源
├─ icon.ico
├─ design\                      拖动窗口大小动作「拔河猫」的设计稿（已按方案 A 实装）
│  ├─ 拖动窗口大小-动作设计稿.md
│  ├─ 设计稿-1-分镜.png / 设计稿-2-关键帧与参数.png
│  ├─ tug-pose.js               拔河猫姿态公式原型（实装版在 web\tug.js）
│  └─ sheet1.html / sheet2.html 设计稿的 canvas 生成页
└─ tests\
   ├─ run-smoke.ps1             冒烟测试：虚拟指针、点击/滚轮/配置注入、截图、写日志（-TugMs 注入合成拔河序列）
   ├─ capture.ps1               在测试背板上拍干净的演示截图到 tests\out\demo-*.png
   ├─ Backdrop.cs               capture.ps1 用的测试背板窗口（仅测试用，不属于应用）
   ├─ ResizeTarget.cs           tug-e2e.ps1 用的普通可缩放测试窗口（仅测试用）
   ├─ tug-e2e.ps1               拔河猫端到端测试：真实窗口 + 虚拟指针拖动钩子 CC_TEST_TUG_DRAG，全程走真实宿主链路，截图 5 张；支持任意起点/方向（-StartX -StartY -Dx -Dy -Name）
   ├─ tug-frames.ps1            拖动过程连拍（每 70ms 一张）+ 联系表 tests\out\frames-*.png，用来看过渡/旋转是否连贯
   ├─ tug-probe.ps1             缩放热区命中链诊断（overlay 在线时验证 WindowFromPoint/WM_NCHITTEST）+ ProbeDump.cs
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
6. **「拔河猫」实装**（对照 `design\拖动窗口大小-动作设计稿.md`）：
   - 判定（`src\ResizeProbe.cs`）：左键按下时 `WindowFromPoint → GetAncestor(GA_ROOT) → SendMessageTimeout(WM_NCHITTEST, 30ms)`，返回值落在 10..17（HTLEFT…HTBOTTOMRIGHT）才算缩放热区；HTCLIENT/HTCAPTION/滚动条等一律不算；只有消息被拦/超时才退回几何判断（`WS_THICKFRAME` 且非最大化，按 `DWMWA_EXTENDED_FRAME_BOUNDS` 可见边框内外各 8px×DPI，角 12px）。overlay 是点击穿透窗口，`WindowFromPoint` 会直接穿过它（`tests\tug-probe.ps1` 实测）。
   - 宿主状态机（`src\TrayContext.cs`）：命中热区 → `pending`（先不发 press，避免按住边框就先挥爪）→ 16ms 轮询里位移 >8px → `active`（记录拖动起点；**方向 = 起点→当前点的位移向量** `atan2(dy,dx)` 量化到 8 个扇区 `0→ 1↘ 2↓ 3↙ 4← 5↖ 6↑ 7↗`，切扇区带迟滞：位移 ≥14px 且方向进入新扇区中心 ±18°（0.32rad）才切，避免边界抖动；`e = min(1, 距离/190)`；速度 px/s ÷ 2400 做 τ=140ms 的 EMA）→ 有变化才发 `cc:tug update`；`LButtonUp`（`MouseHook` 新增 `ButtonUp` 事件）/ 窗口销毁·最小化·隐藏 / 暂停 / 关开关 → `end`。拖动中指针跨屏时给旧屏发 `end`、新屏发 `start` 交接。pending 期间原地松手（没拖出 8px）补发一次普通 press + 双击喵叫判定，所以原来点边框的单击行为不变。
   - 消息：`OverlayForm.SendTug` → `{"ch":"cc:tug","data":{"phase":"start|update|end","sector":0..7,"e":0..1,"speed":0..1}}` → `shim.js` 的 `catAPI.onTug`（`tug.js` 仍兼容旧 `dir:±1` 消息）。
   - 页面姿态（`web\tug.js` + `web\overlay.js`，`cat_lib.js` 不动）：**不旋转画布**，每个扇区由 `CatTug.buildSector(sector,k,t,impact)` 直接给出专属 3D 姿态（`root.yaw / root.roll / 关节坐标`）和锚点偏移 `{ax, ay}`（相对指针的屏幕偏移，单位 ×scale）：
     - `4→` 左拖：`buildPose(..., sx=+1)` 侧视姿态 `root.yaw=+1.57`（面朝右、猫身在指针左侧），锚点 `(-(50+21k), 19)`；`0→` 右拖：`sx=-1` 同一套姿态的左右镜像 `root.yaw=-1.57`（面朝左、猫在指针右侧），锚点 `(+(50+21k), 19)` —— 修掉了上一版 `rotate(π)` 把右拖猫画成上下颠倒的问题。
     - `6↑`：`buildUpPose`（正脸 yaw=0「伸懒腰」：前爪 `(±8.5, 1.2k, 41)`、`pelvis.y=32+6k, z=-20-4k`、`chest.y=15.5−k`、`head.y=32−1.5k, pitch=(6+10k)°`、后腿 `x=±15` 小蹬、`tail.lift=(74+10k)°` 竖起、眯眼笑）；`7↗ / 5↖` 同姿态加 `root.roll=-30° / +30°` + `lean=sx·5k` 身体侧倾、`head.yaw=sx·4°`。
     - `2↓`：`buildDownPose`（正脸「挂着」：前爪 `(±25, 66+3k, 6)` 扒在指针两侧、`head.y=56+3k, pitch=-(12+4k)°` 脸在指针下方、躯干 `chestY−(17+20k)` 越拖越吊长、后腿 `x=±13.5, hindY=pelvis.y−30, ±kick=±5k` 乱蹬、`tail.lift=-(82+8k)°` 下垂甩尾（`curlSide` 随 `sin(3t)` 摆））；`1↘ / 3↙` 同姿态加 `root.roll=+30° / −30°` + `lean=sx·5k`。
     - 锚点：正脸姿态由两前爪中点 `(0, pawY+4.6, pawZ)` 经 `root.roll` 旋转后再做 rig 的 22° 俯视投影、取负得到 `{-px, -py}`，保证前爪/嘴正好扣住指针；影子、汗滴都在世界（屏幕）坐标系里画，不再有斜灰影条。`overlay.drawTug`：`translate(px,py)` → 位置从 controller 当前位置相对指针的偏移 `(view.x-px, view.y-py)` 线性过渡到 `(ax·sc, ay·sc)`（按 `fade`）→ `CatRig.draw(pose)`（`fade<1` 时 `CatPose.lerp(controller, tug, fade)`）→ `drawSweat` 在指针上方左右各飞一滴汗（`(-24,2)→(-36,-24)`、`(22,0)→(32,-26)` ×sc/1.35）。
     - 方向切换过渡：`onMessage` 里 `setSector` 记 `sectorFrom` 并清零 `blend`，`update` 用 `BLEND_DUR=0.16s` 线性推进后 smoothstep 作为权重，`buildBlended` 对两扇区的 pose 做 `CatPose.lerp`、锚点线性插值；过渡中途再切换时取离当前显示更近的一端作为起点，不跳变。
   - 页面手感（`web\tug.js`）：`k = (0.30+0.70·e)·(0.66+0.34·b)`，`b` 是拍内 `0.5−0.5cos(2π·beat)`；拍长 `0.62s→0.44s` 随速度插值；`e` τ=80ms、`k` τ=55ms、`speed` τ=120ms 平滑；fade 入 0.16s / 出 0.20s（smoothstep）；猛拉拍（beat 越过 0.5）触发 `fx.impactL/R` 和汗滴；拖动中 `onPress/onScroll/onMeow` 被忽略，controller 的 `state`/`hit` 音效也被静音，只留拔河音效：开始「嗯—」低吼（锯齿波 165→120Hz + 17Hz 颤音 + 520Hz 低通），松手「嘣」（正弦 420→110Hz 下滑），跟随音效开关。导出新增 `buildSector`；`buildPose(k,t,impact,shadowK,sx)` 保持旧签名兼容（`sx` 默认 +1）。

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
| 缩放热区命中（overlay 在线 + 普通可缩放窗口） | ✓ `tug-probe.ps1`：右边框→HTRIGHT(11)、左边框→HTLEFT(10)、右上角→HTTOPRIGHT(14)、窗口内部→HTCLIENT(1)，`WindowFromPoint` 穿过 overlay 命中目标窗口 |
| 拔河猫端到端（虚拟指针走真实宿主链路，8 方向全测） | ✓ `tug-e2e.ps1` 8 个扇区逐个实测通过（`-Name n-right/n-left/n-down/n-up/n-dr/n-dl/n-ur/n-ul`）：日志 `tug start sector=N<符号> hwnd=… overlay=DISPLAY2` → `[tug] start sector=N` → 拖满松手 `tug end (mouse up) e=… sector=N` → `[tug] end`，app 退出码 0；保持帧截图汇总 `tests\out\tug-8dir-v3.png`（全图 4×2）与 `tests\out\tug-8dir-v3-zoom.png`（指针附近放大）：← 猫在左面朝右拉长；→ 猫在右面朝左拉长（已改为左右镜像，不再倒立）；↑ 猫在指针上方伸懒腰撑起（竖尾、翘臀）；↓ 猫在指针下方挂着吊长（双爪在指针两侧、吐舌笑、尾巴垂甩）；↖↗ 斜上倾身 30° 撑拉；↙↘ 斜下倾身 30° 挂着甩；8 张里均无侧躺猫、无斜灰影条 |
| 拔河猫连拍（过渡/连贯性） | ✓ `tug-frames.ps1`（每 70ms、31 帧）复测 4 个非左右方向并人工逐帧检查：`frames-f-down.png`（坐/站 → 0.16s 姿态淡入 → 挂着吊长循环 → 松手 0.2s 弹回站立）、`frames-f-up.png`（伸懒腰撑起 → 回弹）、`frames-f-dr.png`（↘ 倾身 30° 吊拉，中途可见两颗汗滴散开）、`frames-f-ur.png`（↗ 倾身撑拉 + 汗滴）；方向切换的交叉过渡用 node 桩测试验证（`2↓ → 1↘` 中途切扇区 0.16s 后 `root.roll` 平滑到 +30°），无 JS 异常 |
| 拔河猫合成序列（覆盖拉满拍、用力线、汗滴、松手淡出） | ✓ `run-smoke.ps1 -TugMs 2200` + `CC_TEST_TUG_SECTOR=5`：`[tug] start sector=5 e=0.15` → updates e=0.45/0.75/1.0 → `[tug] end`，无 JS 报错；普通 press/双击/滚轮冒烟回归通过 |
| 托盘菜单项点击 / 开机自启写注册表 | 代码与 Electron 版一致，未做 UI 自动化逐项点击验证（本次新增「拖动窗口时使劲」项已出现在 `menu:` 日志里） |
| 拔河猫音效（「嗯—」+「嘣」） | 与既有音效同一套 WebAudio 通道（autoplay 限制已解除），未做录音级验证 |

演示截图（`tests\out\`，测试背板为 `tests\Backdrop.cs` 生成的纯测试窗口，不属于应用）：

- `demo-01-sit.png` 停在指针旁坐好；`demo-02-meow.png` 双击喵叫；`demo-03-roll.png` 滚轮打滚；`demo-04-orange.png` 橘猫 Large；`demo-05-dpi175.png` 175% 副屏。

复跑测试：

```powershell
.\tests\run-smoke.ps1 -Pointer "3380,950" -ShotOut "tests\out\x.png" -ShotAtMs 3000   # 冒烟 + 截图
.\tests\run-smoke.ps1 -Pointer "3380,950" -TugMs 2200 -ShotAtMs 2930 -ShotOut "tests\out\tug-syn.png" -QuitMs 4300   # 合成拔河序列
.\tests\check-hit.ps1                                                                   # 点击穿透检查
.\tests\tug-probe.ps1                                                                   # 缩放热区命中链诊断（真实窗口 + overlay 在线）
.\tests\tug-e2e.ps1                                                                     # 拔河猫端到端（默认：右边框向右拖 190px）
.\tests\tug-e2e.ps1 -StartX 2901 -StartY 760 -Dx -190 -Dy 0 -Name left                  # 左拖（猫应在指针左边）
.\tests\tug-e2e.ps1 -StartX 3280 -StartY 1019 -Dx 0 -Dy 170 -Name down                  # 下拖
.\tests\tug-e2e.ps1 -StartX 3280 -StartY 501 -Dx 0 -Dy -150 -Name up                    # 上拖
.\tests\tug-e2e.ps1 -StartX 3659 -StartY 501 -Dx 140 -Dy -140 -Name ur                  # 右上角 ↗
.\tests\tug-e2e.ps1 -StartX 2901 -StartY 1019 -Dx -140 -Dy 140 -Name dl                 # 左下角 ↙
.\tests\tug-frames.ps1 -StartX 2901 -StartY 760 -Dx -190 -Dy 0 -HoldMs 100 -Name left   # 连拍联系表 frames-left.png
.\tests\capture.ps1                                                                     # 拍 5 张干净演示图
# 音效诊断：带远程调试端口启动后，用 CDP 在页面里查 AudioContext 状态
$env:CC_TEST_INSTANCE='probe'; $env:CC_TEST_WEBVIEW_ARGS='--remote-debugging-port=9333'
.\tests\cdp-eval.ps1 -Expr "new AudioContext().state"     # 期望 running
```

测试脚本会临时把设置里的 `hideCursor` 改为 `false`（不碰真实光标），结束后还原原来的 `settings.json`。带 `CC_DEBUG` 时日志会打印一行 `menu: 暂停猫猫() | 毛色(黑猫*,橘色虎斑猫) …` 列出托盘菜单全部文字与勾选状态；设置环境变量 `CC_TEST_INSTANCE=xxx` 可绕过单实例互斥锁，在已运行一个实例的情况下再起一个测试实例。拔河相关测试钩子：`CC_TEST_TUG_MS`（合成消息序列，见上；`CC_TEST_TUG_SECTOR=0..7` 选方向）、`CC_TEST_TUG_DRAG="x,y,dx,steps,stepMs,holdMs[,dy]"`（虚拟指针走完整宿主链路，触发时间取 `CC_TEST_TUG_MS`）——都不注入真实鼠标事件，不会干扰正在使用电脑的人。

## 已知限制

- 依赖系统 WebView2 Runtime；没有它程序起不来（会弹缺少运行时的错误）。
- 独占全屏游戏 / 锁屏 / UAC 安全桌面盖不住（和 Electron 版一致，Windows 限制）。
- 与 Electron 版共用 `%APPDATA%\Cat cursor\settings.json`，不要同时运行两版。
- 未做代码签名，首次运行 SmartScreen 可能提示「未知发布者」。
- 没有打包安装程序，就是一个绿色文件夹。