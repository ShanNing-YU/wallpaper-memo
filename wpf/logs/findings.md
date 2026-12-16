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
