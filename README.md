# Cat cursor Lite（方案 2 实现：C# WinForms + WebView2）

Cat cursor（catcursor.space）的 Windows 复刻版 —— **小体积版**。
上一次的 Electron 版需要打包一整份 Chromium + Node（357.8 MB）；这一版把外壳换成 C# WinForms，
用系统自带的 WebView2 运行时渲染猫，`cat_lib.js` 计算骨架和遮挡，`breeds.js` 按可见部位绘制毛色。
`overlay.js` 接收宿主的绘制请求并传回猫咪局部图像，「拔河猫」动作在 `web/tug.js` 中。

> 仓库：https://gitee.com/chendapao007/catcursor

| | Electron 版（`..\CatCursor`） | **Lite 版（本目录）** |
|---|---|---|
| 发行体积 | 357.8 MB（约 150 个文件） | **1.17 MB（14 个文件）** |
| 运行时 | 自带 Chromium + Node | 系统 WebView2 Runtime（Win11 自带，本机 159.0.4402.78） |
| 主进程 | Electron main.js | C#（.NET Framework 4.8，`csc.exe` 编译） |
| 透明置顶窗口 | Electron 透明窗口 | 后台 WebView2 Canvas + 共享缓冲区 + Win32 小型分层窗口 |
| 点击穿透 / 不抢焦点 | `setIgnoreMouseEvents` | `WS_EX_LAYERED`、`WS_EX_TRANSPARENT`、`WS_DISABLED` 和禁止激活，指针热点附近清空 alpha |
| 鼠标事件 | WebContents.sendInputEvent | Raw Input 消息窗口（`RIDEV_INPUTSINK`，保留系统正常的鼠标消息） |
| 隐藏系统光标 | MouseHook.exe → SetSystemCursor | 普通指针使用黑点，缩放及移动使用猫耳金瞳光标，退出时通过 SPI_SETCURSORS 恢复 |
| 托盘菜单 | 12 项 | 中文菜单，含品种、心情和窗口拔河，同一份设置文件 `%APPDATA%\Cat cursor\settings.json` |
| 多屏高 DPI | ✓ | ✓ PerMonitorV2（本机 2560×1440@100% + 1600×2560@175% 实测） |

## 运行

直接双击 `dist\CatCursorLite.exe`（必须和 `dist` 里的其他文件放在一起）。绿色免安装。

- 系统要求：Windows 10/11 x64 + **WebView2 Runtime**（Win11 自带；缺失时去微软官网装 "WebView2 Evergreen Runtime"）。
- 首次启动会在 `%LOCALAPPDATA%\Cat cursor lite\WebView2` 建浏览器缓存目录，第一次出现猫会慢 1～2 秒，之后正常。
- **不要和 Electron 版（`..\CatCursor\dist\CatCursor-win32-x64\CatCursor.exe`）同时运行**：两版共用设置文件、共抢系统光标，会出两只猫。用哪版先退出另一版。
- 打包/分享时请把整个 `dist` 文件夹（或 `CatCursorLite-win-x64.zip`，解压即用）一起带走。

## 猫咪心情和日常动作

鼠标停下后，猫会先张望、坐下，几秒后自己做一个日常动作。闲置超过 10 秒会开始拨动鼠标。每追上 5 次，猫会退开几步，做完一个日常动作再继续玩。移动鼠标、点击、滚轮和窗口拔河都能打断玩耍。

- 每只猫都有 13 个日常动作，包括揣手手、踩奶、洗脸、伸懒腰、狩猎预备、打哈欠、追尾巴、做个小梦、蹭鼠标、翻肚皮、喵喵叫、歪头和扑跳。品种和心情影响顺序，每轮会把所有动作选过一遍。
- [斜下奔跑的半速对照](design/tail-up.mp4)展示向右下、向左下和中途换向。斜下奔跑时尾根竖起，尾尖微弯并跟随步伐轻摆，转回正下方时尾巴逐渐回到背部中线。
- [正下方奔跑的半速对照](design/straight-run.mp4)展示直跑、从左下和右下转回直跑时的尾巴。
- [走路和落脚修复对照视频](design/walking-comparison.mp4)展示蹭指针的往返、扑跳后退步和追尾巴转弯。蹭指针时猫会先走近，再停下蹭脸。屏幕下方空间较少时会缩短行程并低头。
- **猫咪心情** 默认使用「自动变化」。黑猫偏爱伏低蓄力，橘猫爱打哈欠，英短喜欢揣手，暹罗猫会冒出喵叫气泡，布偶猫会蹭指针，美短银虎斑会扑跳，三花猫追尾巴，奶牛猫翻肚皮。后续动作会随活动和休息变化。
- 也可以选「精力充沛」「好奇」「撒娇」「犯困」，或在「自定义」里设置精力、好奇心、兴奋度、亲密度和困意，点「应用」保存。固定心情会覆盖自动偏好，切回「自动变化」即可恢复。旧设置缺少 `mood` 时默认自动变化。
- `web/life.js` 负责目光、耳尖和头部跟随、呼吸、眨眼、动作衔接、惯性和休息节奏。拔河沿用八方向锚点，心情影响发力节奏。网页设计稿 `Cat-Motion-Studio.html` 可单独打开。

## 功能

- [向上追逐、转向与连续拨球演示](design/pursuit.mp4)。猫咪沿移动方向追在指针后面，向上跑时黑点在耳朵前方。指针移到猫身上并停留片刻，猫会根据移入速度迈步避让或跳开。眩晕时不会躲闪。
- 鼠标闲置超过 10 秒，猫会直接拨弄并连续追逐指针圆点（精灵图内仅绘制移动中的投影，避免出现滞后的第二个球），交替轻拨、拍远和绕到另一边。**系统指针会随拨弄在当前屏幕上移动**，可能触发桌面或应用的悬停效果。猫不会模拟点击。手动移动、按键或滚轮会打断闲置拨弄，按住鼠标或暂停桌宠时不触发。

- 猫跟着鼠标跑：走 → 追 → 停 1 秒坐下 → 自己做动作、追逐指针；鼠标点击 → 挥爪；双击（<320ms）→ 喵叫；滚轮 → 打滚。
- **「拔河猫」拖动窗口改大小**（`design\拖动窗口大小-动作设计稿.md` 的方案 A，首版左右 → 8 方向旋转版 → 现 8 方向专属姿态版）：按住任意可缩放窗口的边/角往外拖时，猫**站在拖动方向那一侧**（向左拖 → 猫在指针左边；向右拖 → 右边；向上拖 → 指针上方；向下拖 → 下方；斜向同理，共 8 个方向），面朝指针/边框、嘴/爪扒住指针位置使劲——
  - **← / →**：侧视拔河姿态（沿用首版设计），左拖猫在指针左边面朝右、右拖是它的左右镜像（猫在右边面朝左，不再整体旋转 180° 画成倒立）。
  - **↑ / ↗ / ↖**：正脸「伸懒腰」式 —— 两只前爪趴在指针上，脸在指针上方、屁股翘高、尾巴偏向身侧，越拖越往上撑开，后腿在身体两侧随节拍小蹬。
  - **↓ / ↘ / ↙**：正脸挂着 —— 两只前爪扒在指针两侧（比头宽，看得见），脸贴在指针下方（眯眼笑 + 吐舌），身体吊在下面越拉越长，后腿乱蹬、尾巴甩动。
  - **斜向**拖动时，斜上倾身 30°，斜下随发力从 30° 加到 36°。斜下的尾巴向外侧摆动，前爪绕开脸颊，汗滴画在身体后方。
  - 拉伸随距离增加，190px 拉满。发力节奏随速度从 0.78 秒缩短到 0.41 秒。后腿交替蹬地，头、耳朵和尾巴有延迟。停住时收起蹬腿和汗滴，保持呼吸。
  - 转向时从上一帧实际姿势过渡，按前爪尖的投影中点定位。进入约 0.19 秒，换向约 0.21 秒。
  - 松手 0.32 秒内「嘣」地弹回原形；拖出 8px 才算拖动，边框上原地单击不触发（照常挥爪/双击喵叫）；拖标题栏/选字/拖文件不触发。拖动中屏蔽 press/scroll/meow 和 controller 状态音，只留拔河自己的音效。
  - 视口/屏幕边缘的裁剪照旧（猫画在所在屏幕的 overlay 里）；跨屏拖动会交接给目标屏的 overlay；暂停或关掉开关时立即收回。
  - 音效（跟随「音效」开关）：「嗯—」低吼 + 松手「嘣」的弹回声，由 `web\tug.js` 用 WebAudio 合成，没有新增音频文件。
  - 托盘菜单新增开关「拖动窗口时使劲」（默认开，设置键 `windowTug`）。
- **桌面图标互动（全部六阶段）**：托盘新增开关「桌面图标互动」（默认开，设置键 `desktopIcons`），仅读取桌面图标位置/分类/位图，绝不修改、移动、打开或删除任何真实快捷方式。
  - **第一阶段（感知 / 观察 / 嗅闻 / 蹭脸）**：只读采样 `SysListView32` 图标与多屏 DPI 坐标，自动跳过被窗口遮挡、选中或打开右键菜单时的图标，靠近进行观察、嗅闻与蹭脸。
  - **第二阶段（点击 / 启动 / 02 帮忙搬运快捷方式）**：单击轻拍、双击启动触发对应应用反应；拖动图标支持左右推、向上扒底沿、向下咬上沿拽、斜向交替后腿蹬、高速被拖着跑、突然松开向前扑倒翻滚。
  - **第三阶段（03 专属应用反应）**：覆盖文件夹（探头钻进去）、回收站（扒边翻找再嫌弃甩头）、音乐（耳朵/尾巴打拍子）、游戏（伏低狩猎）、浏览器（伸爪试探）、编程（端坐敲空气）、图片（歪头欣赏）、压缩包（像睡纸箱一样趴睡）。
  - **第四阶段（01 图标躲猫猫 / 04 图标成为家具）**：躲猫猫完整实现发现 → 压低靠近 → 躲到图标后方（Canvas `destination-out` 透明遮罩按真实图标位图抠出前后遮挡）→ 先露耳朵再侧面探头（尾巴从另一侧露出来）→ 鼠标靠近缩回 → 离开再次探头；家具利用支持单图标凳子、双图标挤睡、横排平衡走、竖列攀爬滑落、四图标猫窝、助跑跳上图标。
  - **第五阶段（05 行为记忆与偏好）**：本地持久化 `%APPDATA%\Cat cursor\icon_memory.json`，记录常用应用熟悉度、常睡猫窝，结合 8 品种性格选目标；新增图标主动跑去检查，移动后去旧位置寻找，消失后在原位低头嗅闻张望。
  - **第六阶段（偷走桌面图标彩蛋）**：长时间闲置后左右张望 → 压低靠近 → 用嘴叼起图标**视觉副本**（真实图标完全不动）→ 跑到另一侧放下拨弄 → 鼠标恢复操作时心虚愣住、丢下渐隐副本后逃跑。
- 托盘图标右键菜单（中文）：暂停猫猫 / 恢复猫猫、品种与花色（黑猫 / 橘色虎斑猫 / 英短蓝猫 / 暹罗猫 / 布偶猫 / 美短银虎斑 / 三花猫 / 奶牛猫）、猫咪心情、大小（小 / 中 / 大）、音效、隐藏系统指针、拖动窗口时使劲、桌面图标互动、开机自启、喵一声、退出猫猫指针（没有「官网」项，打开网页的代码也已移除）。
- 设置读写同一份 `%APPDATA%\Cat cursor\settings.json`（paused / coat / mood / scale / sound / hideCursor / windowTug / desktopIcons；autoStart 以注册表为准）。旧设置文件缺少 `windowTug` 或 `desktopIcons` 键时均按默认开处理。
- 声音由 `sound.js` + `tug.js` 用 WebAudio 合成，未新增音频文件。
- 喵叫气泡里的 "MEOW!" 是 `cat_lib.js` 里用矢量笔画手绘的字母（`Ht` 字符表），属于原站画面资产，保持原样未翻译。

## 猫咪造型

右键托盘图标，打开「品种与花色」即可切换。选择会保存在原有的 `coat` 设置中，旧版黑猫和橘猫设置仍然有效。

![新增造型预览](design/breeds.png)

[八只猫的修复前后对照图](design/coat-fixes.png)展示站立、侧身、翻滚和斜向拔河。金色圆点表示指针位置。

[奔跑与落座慢放对照](design/stride-comparison.mp4)使用相同的鼠标轨迹，以三分之一速度回放。运行 `node tests/check-stride.js dist/web` 可在 30、60 和 120 帧下检查收腿间距、伸展幅度、尾巴位置和坐稳后的脚步。

在 Node.js 可加载 `@napi-rs/canvas` 的环境中，运行 `node tests/render-breeds.js dist/web` 可检查 512 帧并更新造型预览。运行 `node tests/check-occlusion.js dist/web` 可检查尾巴位置、前爪抓握、爪耳间距，以及四种多色猫的可见部位颜色。桌宠运行时无需安装 Node.js。

## 目录结构

```
CatCursorLite\
├─ dist\                        发行目录（1.17 MB，整个拷走即可运行）
│  ├─ CatCursorLite.exe            89,600  主程序（.NET Framework 4.8）
│  ├─ CatCursorLite.exe.config        555  .NET 运行时/高 DPI 配置
│  ├─ Microsoft.Web.WebView2.Core.dll 713,072  WebView2 托管 SDK（net462）
│  ├─ WebView2Loader.dll          195,440  WebView2 原生加载器（win-x64）
│  ├─ icon.ico                     35,579  托盘图标
│  └─ web\
│     ├─ cat_lib.js                        猫的动画引擎，提供可见表面的投影参数
│     ├─ breeds.js                         六种新增造型，按骨架位置绘制毛色和花纹
│     ├─ life.js                           注意力、体态、性格、情绪和日常动作
│     ├─ pursuit.js                        指针间距、像素命中避让、跳开和闲置拨弄指针
│     ├─ icon_memory.js                    桌面图标拓扑分析（家具布局）与本地行为记忆
│     ├─ icons.js                          桌面图标互动引擎（六阶段：感知/搬运/8类反应/躲猫猫遮挡/家具/偷图标彩蛋）
│     ├─ overlay.js                        页面胶水（CatTug 接入：世界坐标 + 锚点偏移绘制，不旋转画布；fade 过渡；拖动中屏蔽 press/scroll/meow/状态音）
│     ├─ overlay.html                      页面入口（载入品种、声音、拔河和渲染脚本）
│     ├─ sound.js                   5,003  WebAudio 音效（未改）
│     ├─ tug.js                            「拔河猫」8 方向专属姿态（侧视拔河 / 伸懒腰撑起 / 挂着吊下 / 斜向倾身）/ 方向切换交叉过渡 / 节拍循环 / 汗滴 / 小音效
│     └─ shim.js                    2,058  新增：把 window.catAPI 映射到 chrome.webview 消息（多了 onTug）
├─ src\                         源码（C# 5 语法，.NET Framework 4.8 自带 csc 直接编译）
│  ├─ Program.cs                    入口：单实例 Mutex、WebView2 背景色环境变量、异常兜底恢复光标
│  ├─ TrayContext.cs                托盘菜单、设置、16ms 轮询 GetCursorPos、Raw Input 事件分发、「拔河猫」状态机、自启动、测试钩子
│  ├─ OverlayForm.cs                后台 WebView2、共享缓冲区、透明小窗口
│  ├─ CatCursor.cs                  猫耳金瞳光标绘制及方向识别
│  ├─ Native.cs                     P/Invoke、CursorHider（隐藏/恢复系统光标）、MouseInput（WM_INPUT，含 ButtonUp）
│  ├─ ResizeProbe.cs                缩放热区探针：WindowFromPoint → GA_ROOT → WM_NCHITTEST(10..17)，超时/被拦时按可见边框几何兜底
│  ├─ DesktopIcons.cs               只读桌面图标采样、遮挡/菜单判定、分类、图标位图提取与记忆持久化
│  ├─ SpriteSurface.cs              32 位 DIB、屏幕边缘裁剪、UpdateLayeredWindow 呈现
│  ├─ Settings.cs                   settings.json 读写（含 windowTug）
│  └─ app.manifest                  PerMonitorV2 DPI 感知
├─ web\                         页面资产源（同 dist\web）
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

1. **透明**：WebView2 的父窗口始终隐藏，页面使用共享缓冲区输出预乘 BGRA 像素。宿主用 `UpdateLayeredWindow` 一次更新猫咪的位置和像素，不再创建全屏透明层。需要支持 `PostSharedBufferToScript` 的 WebView2 运行时。
2. **高 DPI 多屏**：用物理屏幕宽高除以 DPI 比例得到动画逻辑边界。画布以猫为中心，边长为 320 × DPI 比例，最多 640 个物理像素，跨屏时按显示器边界剪裁。
3. **状态同步**：页面收到共享缓冲区后通知宿主发送设置。16ms 定时器驱动隐藏页面，上一帧完成后再请求下一帧。
4. **隐藏系统光标**：启用时普通指针显示为带白边的黑点。应用请求标准缩放或移动光标时，显示直立的黑猫头和金色方向标记（水平、垂直、两种对角线或四向）。按下左键时猫咪眯眼、箭头外展，松开后恢复。应用自绘的光标保持原样。方向提示与「拖动窗口时使劲」开关独立。只有首帧显示成功后才更换，暂停和退出时恢复。
5. **音效（曾经没声音）**：WebView2 默认沿用 Chromium 自动播放策略，页面没有用户手势时 `AudioContext` 一直是 `suspended`；而 overlay 是点击穿透窗口，永远不可能收到页面点击，所以 `sound.js` 的 `ac.resume()` 一直被拒 → 静音。修复：`OverlayForm.BrowserArgs` 加上 `--autoplay-policy=no-user-gesture-required`（与 Electron 版的启动参数一致）。复测：页面里新建 `AudioContext` 与 `Sound.meow(1)` 创建的 context 状态由 `suspended` 变 `running`，`currentTime` 正常走动。
6. **「拔河猫」实装**（对照 `design\拖动窗口大小-动作设计稿.md`）：
   - 判定（`src\ResizeProbe.cs`）：左键按下时 `WindowFromPoint → GetAncestor(GA_ROOT) → SendMessageTimeout(WM_NCHITTEST, 30ms)`，返回值落在 10..17（HTLEFT…HTBOTTOMRIGHT）才算缩放热区；HTCLIENT/HTCAPTION/滚动条等一律不算；只有消息被拦/超时才退回几何判断（`WS_THICKFRAME` 且非最大化，按 `DWMWA_EXTENDED_FRAME_BOUNDS` 可见边框内外各 8px×DPI，角 12px）。overlay 是点击穿透窗口，`WindowFromPoint` 会直接穿过它（`tests\tug-probe.ps1` 实测）。
   - 宿主状态机（`src\TrayContext.cs`）：命中热区 → `pending`（先不发 press，避免按住边框就先挥爪）→ 16ms 轮询里位移 >8px → `active`（记录拖动起点；**方向 = 起点→当前点的位移向量** `atan2(dy,dx)` 量化到 8 个扇区 `0→ 1↘ 2↓ 3↙ 4← 5↖ 6↑ 7↗`，切扇区带迟滞：位移 ≥14px 且方向进入新扇区中心 ±18°（0.32rad）才切，避免边界抖动；`e = min(1, 距离/190)`；速度 px/s ÷ 2400 做 τ=140ms 的 EMA）→ 有变化才发 `cc:tug update`；`LButtonUp`（`MouseHook` 新增 `ButtonUp` 事件）/ 窗口销毁·最小化·隐藏 / 暂停 / 关开关 → `end`。拖动中指针跨屏时给旧屏发 `end`、新屏发 `start` 交接。pending 期间原地松手（没拖出 8px）补发一次普通 press + 双击喵叫判定，所以原来点边框的单击行为不变。
   - 消息：`OverlayForm.SendTug` → `{"ch":"cc:tug","data":{"phase":"start|update|end","sector":0..7,"e":0..1,"speed":0..1}}` → `shim.js` 的 `catAPI.onTug`（`tug.js` 仍兼容旧 `dir:±1` 消息）。
   - 页面姿态（`web\tug.js` + `web\overlay.js`）：**不旋转画布**，每个扇区由 `CatTug.buildSector(sector,k,t,impact)` 直接给出专属 3D 姿态（`root.yaw / root.roll / 关节坐标`）和锚点偏移 `{ax, ay}`（相对指针的屏幕偏移，单位 ×scale）：
     - `4←` 与 `0→` 采用镜像侧身动作，位置由实际前爪计算。
     - `6↑`：`buildUpPose`（正脸 yaw=0「伸懒腰」：前爪 `(±8.5, 1.2k, 41)`、`pelvis.y=32+6k, z=-20-4k`、`chest.y=15.5−k`、`head.y=32−1.5k, pitch=(6+10k)°`、后腿 `x=±15` 小蹬、尾巴向身侧弯曲、眯眼笑）；`7↗ / 5↖` 同姿态加 `root.roll=-30° / +30°` + `lean=sx·5k` 身体侧倾、`head.yaw=sx·4°`。
     - `2↓`、`1↘`、`3↙` 使用悬挂姿态。抬起前爪时先转身，悬空时用 `root.floorDrop` 将接触面移到后脚下方，避免脚掌压平或合并。运行 `node tests/check-diagonal.js dist/web` 可检查斜拉、停顿和换向。可查看[上一版与当前版本的分帧对照](design/diagonal-fixes.png)。
     - `CatRig.solve` 求出两只前爪尖的位置，`CatRig.project` 将它们投影到屏幕上。用投影中点的反向偏移对齐指针，计入关节活动范围和身体旋转。
     - 切换方向时，`setSector` 保存上一帧实际姿态，用约 0.21 秒逐渐过渡到目标姿态。每一帧都根据混合后的骨架重新计算抓握位置。
   - 用 `node tests/check-tug-motion.js` 检查换向、抓握位置、停顿和重新抓握。用浏览器打开 `design/tug-compare.html` 并排比较新旧动作，也可打开独立文件 `Tug-Preview.html`。

## 桌面点击修复与验证

- 通过仅接收消息的窗口注册 Raw Input，保留正常鼠标消息。拔河检测跳过桌面和任务栏，鼠标按键和滚轮事件不再经过全局低级钩子。
- 页面准备好后只显示指针所在屏幕的覆盖层。覆盖层禁用输入，保留分层透明、禁止激活等样式。窗口显示成功后才按设置隐藏系统指针。
- 暂停时注销鼠标监听、停止计时器、恢复系统指针并销毁覆盖层。暂停状态会保存到设置文件，重启后可从托盘选择「恢复猫猫」。
- `node tests/check-run-tail.js dist/web` 检查八只猫直跑时尾巴的位置、斜跑时与耳朵的间距、减速和换向。
- `node tests/check-pursuit.js dist/web` 检查八只猫向上追逐、换向、避让、跳开、连续拍打指针、闲置动作轮换、眩晕保护、屏幕边界与鼠标打断。`tests/check-input.ps1` 使用虚拟指针验证 Windows 宿主的坐标换算和接管逻辑。
- `node tests/check-footing.js dist/web` 检查接近指针、回程、转弯和扑跳的落脚位置，检查睡醒前的身体位置。
- `node tests/check-life.js dist/web` 检查八只猫的动作、心情、休息与打断。加上动作层的奔跑和落座测试用 `node tests/check-stride.js dist/web --life`。
- `tests/check-input.ps1` 检查输入、暂停、恢复、窗口裁剪和移动中命中下层窗口。会短暂创建两扇小型测试窗口，不发送鼠标输入。`node tests/check-sprite.js` 用模拟画布验证动画和传输协议。`tests/check-render.ps1` 使用独立临时目录验证真实 WebView2 的 60 帧离屏呈现。
- 实机回归时在 Windows 10 和 11 分别检查运行、暂停、恢复、退出四种状态。单击桌面图标应选中，双击文件夹应打开，空白处右键应显示桌面菜单，拖动空白区域应能框选。再检查普通窗口边框拖动、猫咪挥爪、双击喵叫、滚轮打滚和跨屏切换。若使用动态壁纸，分别记录开启和关闭时的结果。

## 旧版验证记录（Windows 11 + 双屏 100% / 175%，不代表本次实机回归结果）

| 项目 | 结果 |
|---|---|
| 主屏 2560×1440@100% 渲染与定位 | ✓ 猫与圆点精确落在指针处，逐像素透明无底色 |
| 副屏 1600×2560@175% 渲染与定位 | ✓ 视口 915×1463、dpr=1.75，猫/圆点位置误差 ≤2px |
| 点击穿透 / 不抢焦点 | `setIgnoreMouseEvents` | `WS_EX_LAYERED`、`WS_EX_TRANSPARENT`、`WS_DISABLED` 和禁止激活，指针热点附近清空 alpha |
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

测试脚本会临时把设置里的 `hideCursor` 改为 `false`（不碰真实光标），结束后还原原来的 `settings.json`。带 `CC_DEBUG` 时日志会打印一行 `menu: 暂停猫猫() | 品种与花色(黑猫*,橘色虎斑猫,…) …` 列出托盘菜单全部文字与勾选状态；设置环境变量 `CC_TEST_INSTANCE=xxx` 可绕过单实例互斥锁，在已运行一个实例的情况下再起一个测试实例。拔河相关测试钩子：`CC_TEST_TUG_MS`（合成消息序列，见上；`CC_TEST_TUG_SECTOR=0..7` 选方向）、`CC_TEST_TUG_DRAG="x,y,dx,steps,stepMs,holdMs[,dy]"`（虚拟指针走完整宿主链路，触发时间取 `CC_TEST_TUG_MS`）——都不注入真实鼠标事件，不会干扰正在使用电脑的人。

## 已知限制

- 依赖系统 WebView2 Runtime；没有它程序起不来（会弹缺少运行时的错误）。
- 独占全屏游戏 / 锁屏 / UAC 安全桌面盖不住（和 Electron 版一致，Windows 限制）。
- 与 Electron 版共用 `%APPDATA%\Cat cursor\settings.json`，不要同时运行两版。
- 未做代码签名，首次运行 SmartScreen 可能提示「未知发布者」。
- 没有打包安装程序，就是一个绿色文件夹。
