# CatCursor 黑猫桌宠开发交接

更新于 2026-12-28。以下状态以当前工作区和本次复测为准。

## 接手先读

- 当前维护的是 **CatNative 原生黑猫版**。运行环境为 Windows 10/11 x64、.NET Framework 4.8，使用 WinForms 和 SkiaSharp 在 CPU 上绘制。迁移的主要目标是降低常驻内存，运行时无需 WebView2 或 Node.js。
- 项目根目录为 `C:\Users\Administrator\PycharmProjects\catcursor`。优先读 [原生版说明](native/README.md)、[使用说明](native/使用说明.txt) 和 [自动验证](native/Checks.cs)。旧版 WebView2 宿主源码、`build.ps1`、`web/` 前端页面、`dist/`、`CatCursorLite-win-x64.zip` 及 `_sdk/pkg/` 已全部移除。
- **本次交付基线为 [CatNative-20261228-172058.exe](CatNative-20261228-172058.exe)**，包含毛线球和按实际整圈计数的眩晕修复。根目录 `CatNative.exe` 是更早的版本。交接时最新 EXE 与 `dist-native/CatNative.exe` 的 SHA-256 一致，均为 `3B20DC59865681F36E9162947BE50DEBDF8E7C785240DC8E3F410CD911C2B6CB`。
- 用户喜欢直接拿到一个可运行的 EXE，无需 ZIP。修改时聚焦当次要求，保留其他交互和设置。交付时给出脚本实际输出文件的链接、验证结果和未实测部分。不要强制结束正在运行的旧实例。
- 最近一轮已完成代码和离屏验证。**优先待实机确认的是拨球时系统指针能否可靠切换、用户输入后能否立刻恢复**。其余功能按用户下一条需求继续，无需自行启动大规模迁移。

## 工作区与版本历史

根目录的 Git 分支为 `main`，交接时没有提交，也没有配置远端。大量文件显示为未跟踪，不能依靠根目录的 Git 恢复当前代码。修改前建议先保存涉及的源文件副本。

`tests/out/` 中有历史备份。`tests/out/gitee-history/` 是独立仓库，`tests/out/catcursor-main.bundle` 是历史归档，二者在本机查到的 `main` 提交均为 `15f5674`。这不代表最新原生代码已推送。**不要整目录清空 `tests/out/`，也不要在根目录执行 `git clean -fdx`。**

用户此前指定的仓库为 [Gitee catcursor](https://gitee.com/chendapao007/catcursor.git)。交接时未联网核对远端。将来用户要求提交时，先核对远端历史和待提交文件，避免把缓存、旧包、备份或凭据一起提交。历史对话曾包含访问令牌，建议用户撤销并重发，交接材料不包含该令牌。

## 构建、验证和交付

在项目根目录使用 PowerShell。交接机上的 PowerShell 为 7.6.10，Node.js 为 24.21.0。脚本直接调用 .NET Framework 的 `Framework64\v4.0.30319\csc.exe`，按 C# 5 兼容语法编写。新增 C# 文件要在 [native/build.ps1](native/build.ps1) 的编译命令中列出。首次构建缺少缓存时需从 NuGet 下载依赖，脚本会核对哈希。

| 目标 | 在根目录执行 | 结果 |
|---|---|---|
| 开发构建 | `& .\native\build.ps1` | 生成 `dist-native/` 下的 EXE 和依赖，调试时保留同目录 DLL |
| 生成正式单文件 | `& .\native\package.ps1` | 自动构建、在独立目录以新缓存运行 `--verify`，通过后复制到根目录 |
| 性能对照 | `& .\native\benchmark.ps1` | 用于比较渲染开销，不能代替真实桌面帧率和长期占用测试 |

发布脚本优先写入 `CatNative.exe`。文件被占用时会改用 `CatNative-yyyyMMdd-HHmmss.exe`。以脚本末尾打印的文件名为准。构建可能出现 `System.Memory` 的 CS1702 警告，脚本包含版本绑定处理，仍需检查编译退出码和单文件验证。运行时原生库及许可缓存位于 `%LOCALAPPDATA%\CatNative\runtime`。

### 只复测现有 EXE

下面的命令已在交接机执行过。复测新版本时只需替换文件名。测试在独立目录写出报告和抽帧图，不启动常驻桌宠。`--verify` 需要一个输出文件参数，参数不完整可能进入正常桌宠模式。

```powershell
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path '.\CatNative-20261228-172058.exe').Path
$dir = Join-Path $PWD ('tests\out\native\handoff-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = $exe
$start.WorkingDirectory = $dir
$start.UseShellExecute = $false
$start.WindowStyle = 'Hidden'
$start.EnvironmentVariables['LOCALAPPDATA'] = Join-Path $dir 'local'
$start.Arguments = '--verify result.txt'
$p = [Diagnostics.Process]::Start($start)
$p.WaitForExit()
if ($p.ExitCode -ne 0) { throw "验证失败，请检查 $dir\result.txt.error.txt" }
Get-Content -LiteralPath (Join-Path $dir 'result.txt')
```

本次复测报告有 16 条 PASS，覆盖 5,760 帧追逐、大小和 DPI、转向、拔河、点击、气泡、闲置流程、眩晕及恢复等。指针图像、热点及句柄经过实际创建和读取，系统指针替换、回退、锁屏通知与拨球输入采用模拟。未在真实 Win10、Win11 桌面分别完成全链路验收。

## 代码导航

| 要改什么 | 先看哪里 | 关键职责 |
|---|---|---|
| 托盘、帧循环、跨屏、置顶 | [Prototype.cs](native/Prototype.cs) | `RunPet`、`Animate`、`PaintFrame`。活跃约 60 FPS，部分静止状态约 24 FPS |
| 输入、窗口穿透、边框识别 | [Native.cs](src/Native.cs)、[SpriteSurface.cs](src/SpriteSurface.cs)、[ResizeProbe.cs](src/ResizeProbe.cs) | 原始输入消息、透明分层窗口、边框命中测试。`src/` 中这些文件由两版共享 |
| 跟随、步态、转身 | [Motion.cs](native/Motion.cs)、[Turning.cs](native/Turning.cs) | `Follow → Go → AnimateStride`，肩胸和腰胯分段转向，四肢交替支撑 |
| 拍击、翻滚、眩晕、回避 | [Interactions.cs](native/Interactions.cs) | `Step` 分配动作优先级，`Press`、`Release`、`Scroll` 处理输入，`AdvanceRoll` 按完成圈数计时 |
| 拔河、后坐、急刹、连点 | [ActionDetails.cs](native/ActionDetails.cs) | `Pull`、`BeginGripTurn`、`BendTail`、`UpdateMomentum`、`ExcitedPose` |
| 注意力、日常、睡眠、拨球 | [Life.cs](native/Life.cs) | `IdleStep`、`PointerMoved`、`Startle`、`Watch`、`PrepareBat`、`PlayStep` |
| 眼神、表情、耳朵、轮廓 | [Expressions.cs](native/Expressions.cs)、[Renderer.cs](native/Renderer.cs) | `LookAt` 跟踪真实热点，`FacePose` 在显示副本叠加表情，`EarFrame` 保持耳根和形状稳定 |
| 气泡与落爪特效 | [Feedback.cs](native/Feedback.cs)、[export-feedback.js](native/export-feedback.js) | 增词时同步更新词表、字形、选择逻辑和 `VerifyWords`，无需安装字体 |
| 黑猫指针、毛线球 | [CatCursor.cs](src/CatCursor.cs)、[YarnCursor.cs](native/YarnCursor.cs) | 绘制图案、指定热点、备份与恢复八种常用指针。`CursorHider` 在 `src/Native.cs` |
| 资源与发布 | [export-motion.js](native/export-motion.js)、[SingleFile.cs](native/SingleFile.cs)、[package.ps1](native/package.ps1) | 采样关节、嵌入资源、加载依赖、验证独立 EXE |

`Motion` 是跨文件的 `partial class`。定位行为时先看 `Prototype.Animate` 如何采集输入，再追踪 `Motion.Step` 进入了哪个分支。屏幕位置使用 `X/Y` 加上模型坐标投影和缩放。鼠标位置以热点为准，避免把身体中心直接对齐指针。

### 修改骨骼和动画资源时

- 构建时 Node.js 会读取 `native/motion-data/cat_lib.js`、`breeds.js`、`life.js`、`tug.js` 和 `pursuit.js`。保留这些源文件。生成的 `_sdk/native/motion.bin` 与 `feedback.bin` 会被嵌入 EXE，直接编辑生成物会在下次构建时丢失。
- `J[0..4]` 为骨盆到头部，`5..7` 为头部坐标轴，四肢从 `8、13、18、23` 开始，每肢 5 项。尾巴为 `28..40`，共 12 段，每段长度 `52/12`。`41、42` 是耳朵局部角度。
- 动作采样每帧 47 个通道。交互片段的 `43、44` 是前爪接触点，日常片段同位置保存根节点和特效，`45、46` 保存眼睛及表情。固定片段顺序为三种拍爪、翻滚、眩晕、八方向发力、八方向停抓，之后才是发声和具名日常数据。变更顺序时同步修改导出和读取逻辑。
- 表情与兴奋摆尾只应叠加在显示副本上。连续换向时保留动作过渡，限制尾节转速，避免把上一帧已经叠加的抬爪、喘气再累加到下一帧。

## 用户已确认的交互基线

| 场景 | 预期行为 |
|---|---|
| 桌面操作 | 猫咪窗口保持透明穿透、无激活。桌面文件、快捷方式、右键菜单、窗口边框都应可操作。普通桌面尽量置顶，系统锁屏、登录和 UAC 安全桌面无法覆盖 |
| 跟随与避让 | 追逐指针热点，保持猫爪接近目标。指针真正停在身体上才避让，快速移入会跳开。眩晕时禁止乱跳。避让后轻移鼠标要走回来，朝下及斜下跑时尾巴保持立起 |
| 目光与闲置 | 日常动作需连续闲置超过 5 秒。附近两个身位约 176 个模型单位内，先注视再决定是否追逐。睡觉时先惊醒，再锁定目标。蹭鼠标要走过去。13 个日常动作自动轮换，睡眠有蜷睡、侧睡、仰睡、抖耳和翻身 |
| 点击 | 左右键分别单爪，中键双爪。移动中点击也要完成落爪，再接回追逐。连续快点从第三次开始逐渐兴奋。左键双击间隔小于 320 毫秒触发气泡，共 10 个词，连续快速双击至少间隔 0.9 秒才换词 |
| 拔河 | 拖动可调整大小的窗口边框或四角触发。已经抓住后按最近一段运动判断方向，直边反拉约 6 像素即可换边。速度影响姿态和表情，停住抓握喘气，换向抬起一爪转身再抓，松手按力度后坐 |
| 翻滚与眩晕 | 沿起滚朝向翻滚，每圈 0.30 秒，两圈 0.60 秒。**最近 10 秒内实际完成 20 圈**才触发滚轮眩晕。正反向完整圈相加，半圈折返、点击打断的部分、合并丢弃的输入不算。快速绕猫画圈和大幅甩动另有触发逻辑，三者共享 30 秒抗性 |
| 托盘 | 保留小、中、大三档，默认中，系数为 0.72、0.95、1.25。大小和黑猫指针偏好保存于 `%LOCALAPPDATA%\CatNative\size.txt` 和 `pointer.txt`。不恢复站立、行走、奔跑或日常动作手动预览菜单 |

### 最近两处改动特别容易回归

**翻滚计数。** 旧版收到 20 格滚轮输入便会眩晕，动画一次最多排两圈。新版 `Scroll` 负责安排动画，`AdvanceRoll` 在跨过完整一圈时记录落地时间，`completedTurns` 保留有效记录。持续最快播放也要约 6 秒才可能完成 20 圈。检查时让指针静止，避免另外两种眩晕手势干扰结果。

**闲置拨球。** 用户明确选择仅开启「闲置拨球」时变球，每次启动默认关闭。开启后约 10 秒进入玩耍，金色毛线球球心对应指针热点。仅在爪子拍中后移动真实指针，每追上 5 次穿插日常动作，再继续玩。拨球可能触发悬停，不模拟点击。保留 `SetCursorPos` 前对输入时间、按键、指针位置和屏幕边界的检查。用户移动、点击、滚动、按键、打开托盘菜单或退出时要及时恢复原指针。应用自带指针和忙碌等特殊状态可能保持原样。

## 下一次实机验收建议

1. 从托盘正常退出旧实例，避免多只猫同时修改系统指针。先关闭拨球，闲置超过 10 秒，确认指针不变球、不自行移动。测试桌面快捷方式双击、右键和拖动窗口边框。
2. 分别在黑猫指针开启和关闭时启用拨球。观察球心与落爪点、首次移动时机及追逐。分别用轻微移动、点击、滚轮、键盘打断，检查指针样式、热点和操作响应。再测锁屏解锁、关闭拨球及正常退出。
3. 静止指针后快速滚轮，核对第 19 圈和第 20 圈落地前后的状态。交替正反转、半途点击、间隔超过 10 秒再滚，并验证眩晕后 30 秒内能翻滚且不会重复眩晕。
4. 涉及动作时复查慢移、上下转向、快速绕圈、左右交替点击、斜下拖动、原地停抓和短距离反拉。涉及窗口时补测 Win10/11、不同 DPI、跨屏和屏幕边缘。
5. 若进程被强制终止后系统指针残留，可在 Windows 鼠标属性中重新应用原指针方案。真实桌面验收和自动验证的结果分开说明。

**当前边界。** 原生版目前只有黑猫。其他品种、桌面快捷方式搬运与躲猫猫、声音及旧版完整设置尚未迁移。当前需求是保持桌面快捷方式可正常点击，桌面图标联动属于另一项功能。

外观参考可看 [黑猫指针](design/native-cursors.png)、[毛线球](design/native-yarn.png)、[十种气泡](design/native-words.png)、[日常动作](design/native-daily.png)、[转身对照](design/native-turns.mp4) 和 [惊醒与注视](design/native-watch.mp4)。历史演示只作视觉参考，时序以当前源码和验证为准。
