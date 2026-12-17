# Findings — WPF 更新批次 2026-12-16

## 现状摸底（Phase 1）

### Shell.cs（主窗，674 行）
- PlaceBeside() 已存在（12-12 修的「贴边不居中」）：PointFromScreen 方案，右侧优先、越界翻转、DIP 安全。
- WindowChrome(ResizeBorderThickness=10, CaptionHeight=0) + 右下 24px 可见抓手（手动拖拽，写 settings.winRect）→ 缩放尾巴已修。
- 标题栏：tbLeft（标题+功能岛 BtnMode/BtnRules/BtnSettings）+ tbRight（最小化 — / 关闭 ✕）→ 关闭/设置按钮尾巴已修。
- 贴桌面模式（Skin.IsWallpaper）：藏 tbLeft/island/WeekBar/BtnTrash/tbRight，标题行收 30px；**SearchBox 未藏**；DoneHead 未藏（默认 DoneListPane collapsed）；留 gearBtn 安静逃生口（规则/切回普通/收起）。
- ToggleMini()：Alt+N 现行为=切 mini（藏 SearchBox/WeekBar/BtnTrash/DoneHead），与用户新要求（恢复正常窗口）不符 → Phase 3 改。
- ApplyUiScale 防抖 350ms；RebuildUi 后 Pane.RebindInputs/Rules.Rebind/Pane.Reload(true)。

### Program.cs（319 行）
- harness 齐全：--uirender [--rebuild] [--skin wp-dark|wp-light]、--animrender、--petrender、--nl/--nlfile。
- 输出 PNG 固定路径 C:\Users\YUZQ\AppData\Local\Temp\wpf-ui-render.png。
- 单实例 Mutex「WallpaperMemo.SingleInstance」。

## 坑位提醒（沿用 skill + 历史）
- C#5：禁 $"" / out var / nameof / 二维数组字面量；lambda 内重名变量换名。
- cmd /c build.bat 判成败看输出 BUILD OK/FAILED 文本，不信退出码。
- 重编译前 taskkill /IM Memo.exe /F（exe 占用=CS0016）。
- RebuildUi 家族：事件绑定必须在 BuildUi 内；TodoPane 跨 RebuildUi 复用；注入元素要 Rebind。
- 弹窗禁止 CenterScreen（Loaded 赋 Left/Top 会被 CenterScreen 覆盖）；统一走 PlaceBeside。
- WinGate.Register 单例弹窗（skill 提到，待确认本项目是否已有）。
- 托盘角标：替换 NotifyIcon.Icon 前先 DestroyIcon 旧句柄。
- 数据安全：Memo.exe 正在跑、8 条待办；动 exe 前备份 data/ JSON。

## 改动清单（2026-12-16 批次，全部已编译+验证）
1. 透明度特殊规则：废弃 shell.Opacity 整窗拖灰 → Skin.UserOpacity(0.5-1) + Skin.KeyOpacity=1-(1-v)/2；ApplyOpacity() 唯一出口（BuildUi 末尾+滑条实时）；Root 底色/描边按 alpha 缩放；启动从 settings.opacity 恢复（旧版重启即丢的隐藏 bug 一并修掉）。
2. Alt+N：RestoreNormal()（贴桌面→SetMode("normal")+激活；普通→唤回托盘隐藏窗）。贴桌面极简收紧：SearchBox/DoneHead/标题条(含齿轮)全 Collapsed，标题行高 0，只留 TodoInput+TodoListPane；二者+内部文字吃 KeyOpacity。旧 ToggleMini/miniMode 删除。
3. 托盘：MakeBadgeIcon 重绘=圆角奶白便签纸+蓝头行+两墨行+右下白圈红角标；不再依赖 icon.ico（文件保留作初始兜底）；右键菜单首项「未完成待办 N 条」点击开主窗，menu.Opening 即时重算，无待办显示「暂无未完成待办 ✓」。
4. 尾巴核对（读码确认，非假设）：PlaceBeside 已用于 Rules/Settings/Trash/WeekStats 四窗；关闭✕/最小化—/设置齿轮在标题栏；WindowChrome 10px 拉伸带+24px 抓手+三档尺寸预设均在。无需改动。
5. harness 增配：--probe <file>（元素 opacity/visibility 断言）、--iconrender <png> [count]（托盘图标真渲染）。与既有 --uirender 家族同约定，CLI-only。

## 验证证据
- 探针: probe-normal(input.op=0.75/list.op=0.75/search.op=0.5) / probe-wpdark(search/doneHead/week/grip/titlebar=Collapsed, input/list=0.75) / probe-wpdark-re 同 → 三份全符合规格
- 图标像素断言: cream>420px、blue=30px、红角标 47px 全部右下象限、count=0 无红无圈
- 冒烟: pid 13240 存活、内存 88MB、无 crash.log、winRect [2258,536,400,580] 节流落盘

## 待用户实测（本会话视觉模型不可用，观感类无法自证）
- Alt+N 实按（贴桌面切回/普通唤回）、托盘图标观感、拖拽排序、字体滑杆、托盘双击

## 坑位（下次直接用）
- WSL 起 Windows GUI: 不要 cmd start+管道（GUI 继承管道→WSL 等 EOF→timeout 连带杀掉刚起的应用×2）；用 PowerShell Start-Process 本地路径。
- WSL 侧查 Windows 进程: tasklist /FO CSV 落文件再 WSL grep——cmd 管道+findstr 在 bash 引号下多次损坏输出，曾连误报 3 次「未运行」。
- bash 双引号吃 \\：UNC 路径命令一律 bash 单引号包裹。

## 数据提示
- 旧本地目录删除时旧 data/（8 条待办+设置）未入库未备份，已查 repo/_archive/G:\hermes-backup 均无 → 待办数据已丢失，除非用户另有导出备份（设置窗「导出」产物）。

## 终检记录（2026-12-16）
- 用户定位拍板：WPF 版 = 无猫爪的朴素备忘录，不新增功能。
- 死码/残留核查：ToggleMini/miniMode 0；shell.Opacity 仅存注释；deadcode_audit 39 定义 0 零引用。
- 已知 bug 核对（memory 提过「设置窗字体滑条显示 1」）：现行代码 Value = Ui.V，构造时 Ui.V 已从 settings 恢复，无此问题。
- wrapup 审计 8 段：仅 [1] 报 wpf/data/backup/2026-12-16 —— 判定为应用自管滚动备份（有 prune 逻辑），生产数据，否决清理；本仓库本轮无归档动作（无文件搬移），故无归档登记行。
- push 前状态：master ahead 1（4e7f0ce）+ 本次终检提交；v1.0.0-wpf-lite Release 附件勘误（Electron 包误挂 → 换 Memo.exe）单独执行。

---

# 2026-12-17 功能复查轮（用户指令：克隆回来查功能问题）

## 静态审查结论：14 个 .cs 全读，发现 8 个真 bug + 2 个记录项

### 真 bug（本轮修）
1. **旧 toast 复活永驻**（Todos.cs Render 首两行）：Toast() 设 Tag=1 且文本常驻 → 定时器收起后，任何一次 Render()（勾选完成/拖拽排序/扫描器触发提醒/对账）都会把旧 toast 重新置 Visible，而 toastTimer 已停 → 旧提示永久卡在窗口底部。触发链：添加待办(出toast)→收起→勾选另一条(无toast)→旧toast复活。
2. **规则删除✕被误读为编辑→规则复活**（Rules.cs）：del.MouseLeftButtonDown 未设 Handled → 冒泡到 li（点按载入编辑）→ 删掉的规则被填回表单 + 弹「已载入」toast；用户再点保存 → rules.Find 找不到 → new Rule 同 id 复活。
3. **卡片拖拽排序被窗口 DragMove 劫持**（Todos.cs + Shell.cs）：card.MouseLeftButtonDown 未设 Handled → 冒泡到 Shell 窗口级 DragMove → 普通模式下按住卡片拖动=移窗口，DoDragDrop 永远不触发（12-10 起就标记「待用户实测」从未真测过）。DoneHead 同族（点头部切折叠同时触发窗口拖动）。Electron 版语义=整卡 interactive 不拖窗，WPF 要对齐。
4. **框选提醒区域虚线框不跟手**（PetStage.cs RegionPicker）：sel 放在 Grid 里却用 Canvas.SetLeft/Top 定位——Grid 忽略这两个附加属性 → 拖动时虚线框停在错误位置不跟随（保存的坐标本身是对的，GetLeft 读附加属性值）。视觉反馈坏了，用户会盲拖。
5. **提醒编辑器重复间隔串号**（Remind.cs）：RepeatEveryMin 是 static，OpenFor 打开第二条 repeat="every" 的待办时按钮标签显示上一条的间隔（numBox 显示对的）→ 标签与输入框不一致，直到用户手动改。
6. **导入备份重启竞态→应用可能直接消失**（Tray.cs Import + Program.cs）：Process.Start 新实例后旧实例 Shutdown；新实例撞单实例 Mutex（旧的还没释放）→ 走 ShowExisting（空 TODO）→ 静默退出 → 旧的也退了 → 应用没了，用户得手动重开。
7. **双击 exe 不唤回窗口**（Program.cs）：注释承诺「another running copy just brings its window up」，实际 Native.ShowExisting() 是 Phase 7 空占位 → 应用在托盘藏着时双击桌面快捷方式毫无反应。
8. **扫描器重复顺延无 guard**（Remind.cs Scan）：while 循环无上限（编辑器里有 100000 guard，扫描器没有）——repeat="every"+1分钟间隔+remindAt 很旧时 UI 线程空转几十万次。低概率但一旦触发界面卡死。

### 顺手修的小项
9. 标题栏 ✕ 的 tooltip 写「退出」，实际行为=收进托盘（Closing cancel+Hide）→ 改「收起（到托盘）」。
10. pending.Sort 不稳定排序（≥16 条时 List.Sort 用快排，同 pin 状态元素可能乱序）→ 改 OrderBy（稳定），配合 bug3 修复后拖拽排序才真正可靠。

### 记录项（不修）
- 齿轮按钮（gearBtn）整块是死代码：贴壁纸模式父容器 tbWrap 被 Collapsed（12-16 用户拍板 deskmode 只留待办+输入框），普通模式自身 Collapsed → 永远不可见。功能由 Alt+N+托盘覆盖，是用户决策，代码留着无害，删除收益低。
- Trash 窗口打开期间扫描器若触发提醒，Trash 按钮回写的是打开时的旧列表 → 提醒 firedAt 可能被覆盖（竞态窗口秒级，架构性问题不在本轮动）。
- 「今晚8点」解析成明早8点：与 Electron 版 parseNaturalTime 行为一致（renderer.js:502 同样只认 下午|晚上），是移植保真不是 WPF bug。

## 修复验证（2026-12-17，全部实跑）
- 编译 BUILD OK。两轮编译错都是 C#5/.NET4 老编译器坑：①EventResetMode 成员实为 AutoReset/ManualReset（没有 Reset；反射核实），且 waiter 循环必须用 AutoReset 单次脉冲（ManualReset 会反复触发）②Thread(delegate{}) 在 ThreadStart/ParameterizedThreadStart 间二义 → 改 lambda ③args.Length>1 写错（单参数旗标应为 >0），T2 实测抓出。
- **toast 双向行为验证**（tests/ToastTest.cs：引用 Memo.exe 编独立 exe，离屏建 Shell+Pump dispatcher）：基线版 staysHiddenAfterRender=False（bug 复现）→ 修复版四项全 True（且 Toast() 本身功能未误删）。
- **单实例实测**（PowerShell + Win32 IsIconic/ShowWindow）：修复版 T1=最小化后双击 exe→B 自退、A 窗口被唤回（True）；基线版 T1=False（旧版「双击没反应」实证）；修复版 T2=--import-restart 启动后强杀 A→B2 经 AbandonedMutex 路径接管 mutex 存活运行（导入竞态修复生效）；清理后 0 残留进程。
- 渲染回归：--uirender ×{normal, wp-dark, wp-light, --rebuild} 无错误日志；探针矩阵与 12-16 基线完全一致（wp-dark@0.7 → input/pendingList=0.85=KeyOpacity 公式值，其余 Collapsed）。
- iconrender 0/3 正常；vision 自检三皮肤渲染无垃圾（wp-light 面板透明系设计，与 12-16 验收一致）。
- 未实测项（鼠键注入不可靠）：卡片拖拽真实手感、规则✕点击、框选虚线跟手——三者均为 e.Handled/Canvas 定位类确定性修复，编译+回归矩阵兜底，交用户实测。

## 交付物
- 修复版 Memo.exe → wpf/Memo.exe（gitignore 内，不入库）；源码改动已本地 commit（未 push，等用户验收）
- tests/ToastTest.cs 入库（含编译命令注释，下轮回归直接复用）

## Win+D 缩小贴壁纸窗口修复（2026-12-17 用户实测报告）
- 用户报告：Win+D 会把贴壁纸模式的窗口缩小。排查结论：Win+D 的最小化**不走任何可拦截消息**（社区 Spy++ 实证无 WM_SYSCOMMAND/WM_WINDOWPOSCHANGING；本机合成按键 Win+D 也复现不了 shell 行为——keybd_event 注入不触发 shell 热键，对照组前台窗口全程未最小化）。
- 方案对比：TopMost 能躲过 Win+D（Widget Launcher/画中画同款）但会让墙盖住所有应用窗口（Electron 版明确非置顶，否决）；SetWindowPlacement 实测无法解除最小化（否决）；**最终=修复式**：壁纸模式已有的 120ms ctTimer 顺路加 IsIconic 检查 → ShowWindow(SW_SHOWNOACTIVATE=4) 自动恢复，与底层消息机制无关，任何最小化路径都兜住。
- 实测（windfix-test）：壁纸模式 path1 外部 ShowWindow 最小化→40ms 恢复；path2 SC_MINIMIZE 消息→120ms 恢复；普通模式两路径均保持最小化（行为不变）；清理 0 残留。
- 已知取舍：恢复后窗口会拿到焦点（WPF 恢复时自动激活，SW_SHOWNOACTIVATE 也拦不住）——按 Win+D 后键盘焦点可能落到备忘录输入框，可接受（墙本身点击即用）。
- 测试脚本教训×3：①MainWindowHandle 在 WSL→PowerShell 链路时好时坏，找窗口一律 EnumWindows+pid+可见+尺寸过滤 ②Add-Type 编译错被 >/dev/null 吞掉→假「no window」，脚本 stderr 必须留 ③PowerShell 输出是 utf-16le，iconv 转了再读。

## 第二轮：Win+D 真保留桌面探索 + 效率/占用/流畅度/美观体检（2026-12-17）

### Win+D 终极方案排查（用户要求：不置顶、真保留桌面）
- **WorkerW 桌面层嵌入（壁纸引擎路线）→ 实测否决**：探针实证 0x052C 后出现双全屏 WorkerW（1115618 托管图标 SHELLDLL_DefView / 1377758 为嵌入层）；嵌入后窗口 vis=True 位置正确，但 WindowFromPoint 证明**图标层在嵌入层之上，桌面空白处点击全被 SysListView32 接走**——需要输入交互的备忘录无法在那层存活。渲染质量因被终端遮挡未确证，但点击已死，路线终结。
- **最终答案 = 自愈升级**：修复从「搭 120ms click-through 轮询」升级为**专用 40ms 轻量定时器**（只做 IsIconic 一个 ~1µs 调用）→ 实测两条最小化路径均 **20ms 恢复**（首个采样格就抓到），闪烁不可感知。墙永不置顶、Win+D 后自动回桌面 = 用户要求的确切形态。
- 合成按键注不进 shell 热键（keybd_event Win+D 对照组全程未最小化）→ 本机无法复现真实 Win+D，终验需用户真机按一次。

### 效率/占用实测（壁纸模式，90 秒采样）
- 内存：WS 103.4-103.5MB / Private 92.3-92.5MB，**90 秒完全平稳无泄漏**（±0.1MB 噪声级）；比 12-10 基线（83-86MB）高约 17MB，为壁纸模式皮肤+光晕+新定时器的正常开销，仍远低于 Electron 版 ~400MB。
- CPU：90 秒累计 0.77s 且**全程零增长**（18 个采样点全是 0.77）= 空闲负载低于测量分辨率，≈0。
- 句柄：638-647 平稳无增长。清理后 0 残留。
- 代码级小发现（用户量级下不值得动，仅记录）：①托盘角标图标每 15s 无条件重绘（可按 count 缓存）②搜索框每键全列表重建（100+ 条才会卡，当前 8-10 条无感）③每张卡片每次渲染新建 SolidColorBrush/光晕效果（GC 微耗）。三者都属「记录不修」。

### 美观体检（注入 10 条真实形态待办 → 三皮肤离屏渲染 → vision 逐张审）
- 数据渲染正确性顺带验证：8 待办+2 完成、周统计「新增 7 · 完成 2」、徽章「8 待办」、长标题省略截断、子项（3项）tooltip、已提醒金色 chip 全部正常。
- wp-dark：可读性好、置顶暖色可辨、chips 颜色区分清楚、无垃圾。wp-light：深字+白光晕可辨（合成背景偏深是离屏特性，真实浅色壁纸上更佳）、无错误。
- normal 皮肤 vision 评审 6.5/10，可执行项与既有决策冲突项分开列（交用户拍板，不擅自改）：
  - 可改小项：①「建 x/x」时间戳灰字对比度偏低（alpha 130）②待办徽章金色与置顶暖色底撞色 ③卡片间距呼吸感（当前密度是 12-12 起用户验收过的紧凑风格，动=改方向）
  - 不建议动：子项手风琴展开（=新功能，违反 lite「不新增模块」定位；现状 tooltip 显示是 Electron 移植保真）、回收站条样式（Electron 同款布局）、提醒 chips 三色语义（12-16 用户验收过的设计）

## 第三轮：Win+D Win11 真机复验失败 → 尽力修复 + 飞行记录器（2026-12-17）
- 用户 Win11 实测：Win+D 后墙消失，点任务栏最小化项才出来 → 与 Markpad#957 症状逐字吻合：墙被最小化→自愈恢复了→但恢复落回原 Z 槽位=在被抬升的桌面层**下面**→「已恢复但被盖住」；点任务栏退出桌面态→桌面落底→墙可见。
- Win10 沙箱复现折腾（ZTester 六轮）：Progman 抬不动（特殊窗口）/图标 WorkerW 可抬（SetWindowPos TOP）/PostMessage WM_USER+83 触发不了真实 show-desktop/合成按键无效——**且该沙箱里 app 窗口对一切 Z 操作行为不一致**（TOPMOST 位置位但 Z 链不动、BOTTOM 动过一次、insert-after 从不动、位置移动正常；跨进程与进程内结果互相矛盾）→ 沙箱不可信，本地证明路线终止。
- 最终方案（尽力修复 + 真机取证）：
  1. iconic→SW_SHOWNOACTIVATE 恢复（已证有效）+ Markpad 实证 raise 序列 TOP→TOPMOST→NOTOP（全 NOACTIVATE 不抢焦点），每事件一次性 + 1.5s cooldown 防 Z 战争
  2. 只读 walk 检测「桌面层在我上面」：COVERED_BY(类名+步数)/STILL_COVERED/NO_LONGER_COVERED 全记录
  3. 离屏移动变体（SO#65028303 的 -32000）：检测+恢复 last-good rect
  4. **飞行记录器 data/windlog.txt**（64KB 轮转，只记事件）：MINIMIZE_DETECTED(带rect)/COVERED_BY/RAISE(三步返回值)/STILL_COVERED/NO_LONGER_COVERED/OFFSCREEN
- 下一步数据驱动：Win11 真机按 Win+D 后看 windlog——若 STILL_COVERED 持续→按 COVERED_BY 的真实窗口做 band-aware 修复（覆盖期间保持 TOPMOST、解除后降回）；若连 MINIMIZE_DETECTED 都没有→Win11 用的是别的机制（DWM cloak 等），下轮加 DwmGetWindowAttribute 探针。
- 教训：WPF 窗口在沙箱里的 Z 行为不可复现真实 shell 状态时，停止猜测式修复，改「尽力修+全量遥测」一轮拿数据。

## 第四轮：Win11 真机 windlog 判读 → band-aware 稳定方案（2026-12-17）
- 用户回传 windlog.txt（22 秒片段）判读：①Win11 抬起的是 **Progman**（不是 Win10 沙箱的 WorkerW）②三轮的 TOP→TOPMOST→NOTOP 舞步在振荡：NOTOP 把墙 DROP 回普通带=topmost 带桌面之下→shell 再抬→再抬，1.5s 一循环=**用户看到的闪**；covered 相位的点击被 Progman 接走=**输入框要点好几遍**③steps 6~48 波动=Progman 位置不定。
- 第四轮设计（结构性消除振荡）：covered→**一次性 TOPMOST 提升并保持**（桌面显示态下其他全最小化，置顶不盖任何东西）；episode 结束双信号=记录在案的覆盖窗沉底（NEXT 为空或只剩桌面层）**或**前台回到真实应用（可见非桌面非菜单窗）→NOTOPMOST+插到该应用下方一次。sticky 期间不再 walk/不再打架=零振荡。
- 沙箱验证（wptest 四阶段）：tick 活、最小化修复有效（restore 后 iconic=False）、稳态无持续误报（Win10 特有的 1377758 WorkerW 常态罩顶引发 37ms 促降 blip 后自愈，Win11 正常态无此现象——用户日志正常态无 COVERED_BY）、0 崩溃 0 残留。**沙箱无法合成 Progman 抬升（Progman 拒动 SetWindowPos）→ 真实场景本地不可复现，按构造正确性发布，记录器保留**：Win11 若再闪，新日志（PROMOTED_TOPMOST/DEMOTED reason=...）直接定位。
- 已知残余风险（接受）：episode 结束若两个信号都不触发（极端边角），墙保持置顶直到用户点任意应用（一次点击自愈）。

## 第五轮：桌面锚定不变量（用户澄清终极目标后重构，2026-12-17）
- 用户对第四轮判词：不闪了 ✓ 但「置顶泄漏」（用其他应用墙也在上方）✗；并重申终极目标=**跟壁纸融合、在桌面里、显示桌面也不隐藏、绝不盖应用**。结论：promote/demote 状态机保证不了这个形态，换成单一锚定不变量：**墙永远坐在桌面层正上方**。
- 第五轮架构（200ms 心跳）：①walk 向上找桌面层（Progman/WorkerW）在我上方 → 显示桌面进行中 → `shell.Topmost=true`（WPF 属性路径；显示桌面态下其他全最小化，置顶不盖任何东西）②没找到 → 清 episode 置顶（信号：桌面壳沉底 / 用户回到真实应用 / 2s 迟滞）+ 胶回「图标宿主 WorkerW 正上方」槽位 = 桌面级 resting place（在 SysListView32 之上保证点击、在所有应用之下保证不盖）。桌面层抬升墙跟着抬、沉底墙跟着沉——置顶零泄漏、零打架。
- **第四轮泄漏根因修正**：raw SetWindowPos(NOTOPMOST) 与 WPF 缓存的窗口状态打架 → topmost 翻面一律走 `shell.Topmost` 属性（WPF 标准路径，状态自洽）。
- insert-after 语义（实测钉死）：`SetWindowPos(h, X)` = h 落到 X **下方**（X precedes h）；要落到 X 上方必须锚 `GetWindow(X, GW_HWNDPREV)`。
- 沙箱冒烟（wptest2 四阶段）：BUILD OK；最小化修复有效；TOPMOST_CLEARED（shellBottom/cameBack 两信号）触发正常；WPF 属性路径真把 topmostBit 置起来了；appAboveIconW 全程 True；0 残留 0 崩溃。稳态 COVERED/UNCOVERED 抖动=Win10 沙箱特有（1377758 WorkerW 常态罩顶+Progman 永不抬升）——用户 Win11 日志证明正常态干净，不迁移到真机判断。
- Win11 侧待用户终验三点：①Win+D 墙留在桌面不闪 ②回应用/再按 Win+D 后墙沉回桌面级、不盖应用 ③输入框一遍点中。若仍有问题，windlog 的 COVERED_BY/TOPMOST_CLEARED 序列直接定位。

## 第六轮：置顶「点了没变化」——探针翻案 + 真根因是反馈缺失（2026-12-17）
- 用户报告：点置顶没反应。第一假设（TextBlock 无 Background 不可点）被 **HitTestProbe 双向探针推翻**：null Background 的 TextBlock 其字形盒**照样命中**（三点全中 TextBlock）；加 Transparent 不改变命中性。教训：WPF 命中行为必须探针实证，不能凭记忆断言（第一次探针还踩了「同进程第二窗口 InputHitTest 全 null」的坑——一进程一副本才拿到干净数据）。
- **ClickProbe（引用 Memo.exe 打真实应用树）**证明处理链全程健康：pin 命中 TextBlock ✓ → RaiseEvent → 磁盘 pin=False→True + toast「已置顶」✓。点击链路没死。
- **真根因=反馈缺失**：①点 📌 → TogglePin → Render() 重建卡片 → hover 动作行回到 Collapsed → **你刚点的 📌 立刻消失**②置顶的持久视觉=alpha 30（12%）暖色，几乎不可见③若该条已在顶部→无排序变化④Electron 原版有 `.t-pin.pinned{opacity:.9}`（**不 hover 也常显 📌**）——WPF 移植时丢了，动作行改成 hover-only 后置顶就没有任何常驻标识。
- 修复：①时间行加**常驻金色「📌 已置顶」chip**（t.pin && !done；可点击取消置顶；自动化名「取消置顶:」）②MiniAct/title/remind/DoneHead 四处加 Background=Transparent（点击盒确定性加固——探针证明非必需但无害且对 12px 小目标更宽容；注释已按探针事实改写，不留错误归因）③ClickProbe 扩为全链验证：pin→chip 出现→chip 命中→chip 取消 pin→磁盘回写，全绿；渲染+vision 目检 chip 清晰无错位。
- 探针入库：wpf/tests/{HitTestProbe.cs, ClickProbe.cs}（编译命令见 ClickProbe 头注释思路：/r:Memo.exe + WPF 引用；ClickProbe 需 exe 同目录 data/todos.json）。

## 第七轮：隐藏不重要的待办（提醒不变）——用户新功能需求（2026-12-17）
- 需求原话：「是不是有些待办可以隐藏掉？不是特别重要那些。但是提醒不变，比如到点吃饭那些」。
- **机制核心（为什么提醒不受影响）**：hidden 只是视图层折叠——Todo 加 `bool hidden` 字段，status 保持 "pending"；Remind.cs 扫描每轮从磁盘重读 todos.json、只看 `deletedAt==null && status=="pending" && remindAt 到期 && 未 fired` → 隐藏项照样命中，**重复提醒的 roll-forward 也照常**（重复逻辑同样只认 status）。Remind.cs 零改动。
- 实现：①hover 动作行加 🙈（隐藏，tooltip 明示「提醒照常响」）②Render 分流出 HiddenListPane + 「🙈 已隐藏 (N) ▸」折叠头（N>0 才显示，点击展开/收起，复用 DoneHead 模式）③隐藏卡动作 = [↩ 恢复, ✕ 删除]（标题暗色；无 📌🙈）④贴壁纸模式隐藏区整体不显示（墙=纯 todo，提醒照常弹 toast）⑤搜索对隐藏区同样生效⑥置顶 chip 在隐藏卡上不显示。
- **ClickProbe 全链验证绿**：隐藏→pendingPane=0/hiddenPane=1/头「已隐藏 (1) Visible」/磁盘 status=pending+hidden=True→**把 Remind.cs 扫描谓词原样套在磁盘状态上：reminder would fire while hidden=True（测试数据 remindAt=90s 前）**→↩ 恢复→pendingPane=1/头自动隐藏/磁盘 hidden=False。pin/chip 回归同跑全绿。
- 渲染+vision：头部样式协调（小灰字、位置在 todo 与已完成之间、无错位）。
- 已知口径（非 bug）：周统计/「N 待办」徽章把隐藏项计入未完成（数据事实——它们仍 pending 仍会提醒）；用户若要徽章排除隐藏项，一行改动。

## 工作流规则（2026-12-17 用户定，长期有效）
- **推送门控**：所有改动先在本地开发+构建，交用户真机验证，**验证通过后才 push GitHub / 刷 Release**。此前（第 1-7 轮）是「推了再验」——因为 GitHub/Release 就是用户拉取测试构建的通道；用户现在明确改为「验完再推」。
- 后续交付方式：构建好的 Memo.exe 走飞书附件发给用户验证（或用户索要时再推）；用户回「没问题」后才 push + 刷 Release。
- 已推送状态（门控规则生效前的存量）：master=915dc82（含第五轮 Win+D 锚定 / 第六轮置顶 chip / 第七轮隐藏功能），Release Memo.exe=122368B。用户当前可拉取验证的就是这些。

## 第八轮：应用窗口在前时墙一闪一闪+点不了（Win11 结构修正，2026-12-17）
- 用户症状：打开应用窗口后墙一闪一闪、点击被吞；只有把应用挪开露出桌面墙才稳定显示。「你这个做的也不行啊」。
- **根因（两个振荡源）**：①用户的 Win11 上桌面层（Progman/WorkerW）**常态位于墙的胶合槽位上方**（佐证：露出桌面才需要显示=墙平时被桌面层压着）→ round-5「桌面在上方就无条件 Topmost」与应用窗口抢 Z：提升（盖应用）→解除→被盖→再提升=闪；提升相位吞点击=「点不了」。②`uncoveredBeats>=10` 盲迟滞在长 episode 中途把墙降回再提升=2s 周期振荡。
- **修复**：①提升加前台门控——cameBack（真实应用在前台）时绝不提升，让应用自然盖住墙（墙属于桌面）②删盲迟滞——清置顶只认「桌面壳沉底 || 用户回到应用」③降置顶后 1.5s 冷却防乒乓④新增 PROMOTED 日志标记。
- 沙箱验证受限（如实记录）：wptest3 伪窗口法失败（CreateWindowEx 返回 0，Add-Type hInstance/结构体 marshaling 问题）+ notepad 句柄拿不到 + 沙箱桌面层时有时无——**沙箱本就复现不了 Win11 shell Z 行为（skill 既有结论）**。已验证：BUILD OK、minimize 修复仍有效、COVERED_BY 日志路径正常、0 崩溃 0 残留。门控逻辑为纯读码可验证的分支（covered+cameBack→return）。
- **真机判读路径**：若仍闪——windlog 里 `PROMOTED` 与 `TOPMOST_CLEARED` 若成对高频出现=还有第三个振荡源（把日志发我）；若墙在应用挪开后不显示=PROMOTED 没出现（门控误杀，查 cameBack 判定的前台窗口类名）。
- 交付：exe 已放 wpf/Memo.exe（用户 UNC 路径不变），commit 仅本地（推送门控：用户验证通过才推）。

## 第九轮：用户 windlog 金矿 → 两个垃圾信号实锤 → appsVisible 门控 + Z 槽位插入（2026-12-17）
- **用户真机 windlog（wpf/data/windlog.txt，20:25-20:27，round-8 构建）直接实锤两个信号在 Win11 上是垃圾**：①覆盖者是**杂散 WorkerW**（steps=3/9/12/15/32 不等），常态位于墙胶合槽位上方——"桌面在上方"是 Win11 常态而非 episode → round-8 的 cameBack 门控挡不住"点桌面（fg=桌面类→cameBack=false）→PROMOTE→跳到应用上方"=用户本轮投诉；②`TOPMOST_CLEARED shellBottom=True` 高频出现——**Win11 上 Progman 恒在最底 → shellBottom 恒真 → 每次提升后立刻被降回 → PROMOTED/CLEARED 成对振荡**（round-8 仍在闪的根因）。
- **Round 9 重设计（数据驱动）**：弃用 shellBottom 与"桌面在上方=episode"假设。新信号：`appsVisible`=存在任何可见的非桌面/非任务栏/非本进程窗口（EnumWindows 早退扫描，200ms/次）；`cameBack`=真实应用在前台。决策表：被覆盖+有应用可见 → **SLOTTED_ABOVE：把墙插到覆盖层正上方的 Z 槽位（纯 SetWindowPos，不碰 topmost 带）→ 墙在桌面层之上、所有应用之下，不跳不闪**；被覆盖+无应用可见（=真 episode，显示桌面把所有应用最小化）→ WPF 属性提升骑上去；解除置顶只认 cameBack（删 shellBottom）；胶合目标改为"下方最近桌面层正上方"（向下 walk），不再锚定图标 WorkerW。
- SetMode 加固：切普通模式强制 `shell.Topmost=false`（防 episode 中途切换带残留置顶）+ MODE_SET 入 windlog。
- **沙箱验证边界（如实）**：round-9 构建编译过、运行零崩溃、uncovered 态无误提升、minimize 修复在；但 covered+slot 路径沙箱触发不了（杂散 WorkerW 时有时无 + makefake 伪窗口 CreateWindowEx 两次失败）——与 skill 既有结论一致（shell Z 行为只认真机遥测）。用户机 windlog 将记录 SLOTTED_ABOVE/COVERED_BY/PROMOTED 全序列。
- **沙箱互斥锁事件（记录防再踩）**：测试期间所有新实例 handoff 静默退出（code 0 无日志）——排查 40 分钟才用插桩 trace 定位=**用户自己 20:25 从 UNC 路径启动的实例（pid 15924）合法持有 SingleInstance 互斥锁**。教训：①"进程秒退 code 0 无日志"先想 handoff ②测试机上有用户真实实例时，验证一律走 dbg 旁路构建（MEMO_DBG_IGNORE_MUTEX）③**绝不杀用户实例**。用户实例数据目录=repo wpf/data/（windlog/settings 都在那）。
- 附带发现（未修，记录）：用户实例有第二个隐藏 1920x1029 HwndWrapper 窗口来源不明（vis=False，疑似某 dialog/overlay 残留）；主窗口 400x580 正常。不影响本轮机制。
- 交付：exe 覆盖/新放用户路径（运行中实例锁文件则放 Memo-new.exe + 让用户退出后替换）；commit 本地（门控生效中）。

## 第十轮：第九轮真机翻车 → 按用户要求回退 round-8（2026-12-17）
- **用户 windlog 实录（20:51:20-23，round-9 构建）**：Win+D 测试时 SLOTTED_ABOVE 连发 14 次/2.8s（appsVisible 被某个 Win11 常驻可见窗口骗成 true → 走了插位分支而非提升分支），随后心跳静默、墙从用户视野消失（「Windows加D直接给它退出来了」）。无 MINIMIZE_DETECTED（这次 Win+D 没有最小化墙）、无 crash.log。
- **疑因（未定论）**：心跳静默+Z-walk 正常+用户看不见 → 疑 DWM cloak（IsIconic=false 的隐形机制，round-3 就列过探针假设，一直没验）。appsVisible 具体被谁骗中：未知——**下轮诊断版必须先记录它看到的窗口类名**。
- **处置**：用户拍板回退。exe 已用 d3109cf 源码重建覆盖回用户路径（122368B=round-8 原尺寸）；repo 源码同步回退（commit 259b4f5，本地）；round-9 代码留在历史 e758f08 不删。推送门控继续生效（ahead 4 未推）。
- **纪律入库（skill 已 patch）**：shell Z/可见性新信号 → 先出「只记日志不改行为」诊断版拿真机数据再改逻辑；沙箱验不了的分支不得当已验证交付；DWMWA_CLOAKED=14 探针待用。
- round-8 现状（用户已接受）：Win+D 正常；已知缺点=开着应用点桌面会跳到应用上方（round-9 本要修的那个）。
